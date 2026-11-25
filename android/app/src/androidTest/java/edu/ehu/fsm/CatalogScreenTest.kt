package edu.ehu.fsm

import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.test.assertIsDisplayed
import androidx.compose.ui.test.junit4.createComposeRule
import androidx.compose.ui.test.onNodeWithTag
import androidx.compose.ui.test.onNodeWithText
import androidx.compose.ui.test.performClick
import androidx.compose.ui.test.performTextInput
import androidx.test.ext.junit.runners.AndroidJUnit4
import edu.ehu.fsm.data.api.FileItem
import edu.ehu.fsm.domain.AppError
import edu.ehu.fsm.ui.catalog.CatalogContent
import edu.ehu.fsm.ui.catalog.CatalogUiState
import org.junit.Assert.assertEquals
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith

/** UI test of the catalog states: error with retry, list, filter and opening a file. */
@RunWith(AndroidJUnit4::class)
class CatalogScreenTest {

    @get:Rule
    val compose = createComposeRule()

    private val files = listOf(
        FileItem("lecture-01.mp4", 52_428_800, "video/mp4", "2026-11-20T09:30:00+00:00"),
        FileItem("syllabus.pdf", 482_113, "application/pdf", "2026-11-18T14:05:12+00:00"),
    )

    @Test
    fun errorRetryThenListFilterAndOpen() {
        var state by mutableStateOf(
            CatalogUiState(
                isLoading = false,
                error = AppError(AppError.Kind.NO_CONNECTION, "Cannot reach the server.", retryable = true),
            ),
        )
        var opened: String? = null

        compose.setContent {
            CatalogContent(
                state = state,
                onQueryChange = { state = state.copy(query = it) },
                onRefresh = { state = CatalogUiState(isLoading = false, files = files) },
                onOpenFile = { opened = it.name },
                onSettings = {},
            )
        }

        compose.onNodeWithText("Cannot reach the server.").assertIsDisplayed()
        compose.onNodeWithText("Try again").performClick()

        compose.onNodeWithTag("file:lecture-01.mp4").assertIsDisplayed()
        compose.onNodeWithTag("filter").performTextInput("syll")
        compose.onNodeWithTag("file:syllabus.pdf").assertIsDisplayed()
        compose.onNodeWithTag("file:lecture-01.mp4").assertDoesNotExist()

        compose.onNodeWithTag("file:syllabus.pdf").performClick()
        assertEquals("syllabus.pdf", opened)
    }
}
