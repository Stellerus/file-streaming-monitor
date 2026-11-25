package edu.ehu.fsm.data.download

import edu.ehu.fsm.data.api.FileStreamingApi
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.domain.ErrorMapper
import edu.ehu.fsm.domain.SpeedEstimator
import edu.ehu.fsm.domain.TransferState
import edu.ehu.fsm.ui.error.ErrorBus
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch
import java.io.File
import java.util.UUID
import java.util.concurrent.ConcurrentHashMap
import kotlin.coroutines.coroutineContext

/** What the file screen needs from the download layer; a fake implements it in tests. */
interface TransferController {
    fun state(name: String): StateFlow<TransferState>
    fun start(name: String)
    fun pause(name: String)
    fun cancel(name: String)

    /**
     * Support code of the current or last download of [name] (for example `dl-7f3a2c1e`), or null before the first start.
     * It is sent as X-Transfer-Id and kept for all resumes, so the administrator can find the session by it
     * even when the device ID is not shared (UX spec SCR-12, section 9.1).
     */
    fun supportCode(name: String): String? = null
}

/**
 * Runs downloads in the application scope, so they continue while the user moves between screens.
 * A dropped connection is retried automatically with growing delays (US-2.4); pause keeps the partial file,
 * cancel deletes it (US-2.5).
 */
class TransferManager(
    private val api: FileStreamingApi,
    private val engine: DownloadEngine,
    private val downloadsDir: File,
    private val scope: CoroutineScope,
    private val errors: ErrorBus,
    private val clock: () -> Long = System::currentTimeMillis,
) : TransferController {

    private val states = ConcurrentHashMap<String, MutableStateFlow<TransferState>>()
    private val jobs = ConcurrentHashMap<String, Job>()
    private val totals = ConcurrentHashMap<String, Long>()

    override fun state(name: String): StateFlow<TransferState> = flow(name).asStateFlow()

    override fun start(name: String) {
        if (jobs[name]?.isActive == true) return
        val job = scope.launch { run(name) }
        jobs[name] = job
        job.invokeOnCompletion { jobs.remove(name, job) }
    }

    override fun pause(name: String) {
        jobs.remove(name)?.cancel()
        flow(name).value = TransferState.Paused(partFile(name).length(), totals[name])
    }

    override fun cancel(name: String) {
        jobs.remove(name)?.cancel()
        partFile(name).delete()
        etagFile(name).delete()
        idFile(name).delete()
        totals.remove(name)
        flow(name).value = TransferState.Idle
    }

    fun finalFile(name: String): File = File(downloadsDir, name)

    private fun partFile(name: String) = File(downloadsDir, "$name.part")

    private fun etagFile(name: String) = File(downloadsDir, "$name.part.etag")

    private fun idFile(name: String) = File(downloadsDir, "$name.part.id")

    override fun supportCode(name: String): String? =
        idFile(name).takeIf { it.exists() }?.readText()?.trim()?.takeIf { it.isNotEmpty() }

    /** One code per download: created at the first start, reused after pause, retries and app restarts. */
    private fun supportCodeFor(name: String): String =
        supportCode(name) ?: ("dl-" + UUID.randomUUID().toString().take(8)).also {
            downloadsDir.mkdirs()
            idFile(name).writeText(it)
        }

    private fun flow(name: String): MutableStateFlow<TransferState> =
        states.getOrPut(name) { MutableStateFlow(initialState(name)) }

    private fun initialState(name: String): TransferState {
        val done = finalFile(name)
        val part = partFile(name)
        return when {
            done.exists() -> TransferState.Completed(done, done.length())
            part.exists() -> TransferState.Paused(part.length(), null)
            else -> TransferState.Idle
        }
    }

    private suspend fun run(name: String) {
        val state = flow(name)
        val part = partFile(name)
        val headers = api.commonHeaders() + ("X-Transfer-Id" to supportCodeFor(name))
        val estimator = SpeedEstimator()
        var attempt = 0
        var restarted = false
        var lastUpdate = 0L

        val job = coroutineContext[Job]
        downloadsDir.mkdirs()
        state.value = TransferState.Running(part.length(), totals[name], null, null)

        while (true) {
            try {
                val total = engine.download(api.contentUrl(name), part, headers) { downloaded, total ->
                    if (job?.isActive == false) return@download // paused or cancelled: keep that state
                    if (total != null) totals[name] = total
                    attempt = 0 // data is flowing again
                    val now = clock()
                    estimator.add(now, downloaded)
                    if (now - lastUpdate >= PROGRESS_INTERVAL_MS || downloaded == total) {
                        lastUpdate = now
                        state.value = TransferState.Running(
                            downloaded,
                            total,
                            estimator.bytesPerSecond(),
                            total?.let { estimator.etaSeconds(it - downloaded) },
                        )
                    }
                }

                val target = finalFile(name)
                target.delete()
                if (!part.renameTo(target)) {
                    part.copyTo(target, overwrite = true)
                    part.delete()
                }
                etagFile(name).delete()
                state.value = TransferState.Completed(target, total)
                return
            } catch (e: CancellationException) {
                throw e
            } catch (e: RestartRequiredException) {
                if (restarted) {
                    fail(name, ErrorMapper.map(e))
                    return
                }
                restarted = true
                estimator.reset()
            } catch (e: Throwable) {
                val error = ErrorMapper.map(e)
                if (error.retryable && attempt < MAX_ATTEMPTS) {
                    attempt++
                    val wait = 1L shl (attempt - 1) // 1, 2, 4, 8, 16 s
                    state.value = TransferState.Reconnecting(part.length(), totals[name], attempt, MAX_ATTEMPTS, wait)
                    estimator.reset()
                    delay(wait * 1000)
                } else {
                    fail(name, error)
                    return
                }
            }
        }
    }

    private fun fail(name: String, error: AppError) {
        flow(name).value = TransferState.Failed(error, partFile(name).length(), totals[name])
        errors.emit(error.copy(message = "“$name”: ${error.message}"))
    }

    companion object {
        const val MAX_ATTEMPTS = 5
        const val PROGRESS_INTERVAL_MS = 250L
    }
}
