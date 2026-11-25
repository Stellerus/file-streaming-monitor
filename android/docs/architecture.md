# Android client — architecture, user flows and technology choices

## 1. Architecture

![Architecture](diagrams/architecture.png)

The client follows **MVVM with a unidirectional data flow**, as recommended in the
[Android app architecture guide](https://developer.android.com/topic/architecture):

1. **UI layer (Jetpack Compose).** Screens are thin: they collect one `StateFlow` from their ViewModel and
   send user events back. Each screen has a *stateless* `…Content` composable (`ConnectContent`,
   `CatalogContent`) that the UI tests render with prepared states. Shared visual pieces are reusable
   components in `ui/components`.
2. **Presentation layer (ViewModels).** Each ViewModel owns an immutable `…UiState` data class and exposes it
   as `StateFlow`; all changes go through `update { }`. ViewModels survive rotation and never touch Android
   views.
3. **Data layer.** `FileStreamingApi` is the only class that knows the REST API
   ([`docs/api/reference/openapi.yaml`](../../docs/api/reference/openapi.yaml)); `FileRepository` hides it from the ViewModels.
   `TransferManager` runs downloads in an application-wide coroutine scope, so a download continues while the
   user moves between screens; `DownloadEngine` does one resumable HTTP attempt.
4. **Domain.** Pure Kotlin rules without Android dependencies: address validation, speed and ETA, error
   mapping, formatting. This is where most unit tests are.

**Dependency injection.** `AppContainer` creates every service once (manual DI) and the navigation graph passes
them to ViewModels through `viewModel { … }` factories. Hilt was not used: with four screens it would add
annotation processing and build time without changing the design. Every dependency of a ViewModel is an
interface (`FileRepository`, `SettingsStore`, `TransferController`), so tests replace it with a fake.

### Package structure

| Package | Content |
|---|---|
| `ui/connect`, `ui/catalog`, `ui/file`, `ui/player` | Screens and their ViewModels (one folder per feature) |
| `ui/components` | Reusable UI components: `FileRow`, `TransferPanel`, `ConfirmDialog`, `AppTopBar`, `LoadingView`, `ErrorView`, `EmptyView` |
| `ui/navigation` | `AppNavHost` and routes (A0–A5 of the UX specification) |
| `ui/error` | `ErrorBus` — application-wide error events |
| `ui/theme` | Colours of the UX specification (WCAG AA contrast) |
| `data/api` | `FileStreamingApi`, models, `ApiException`, `ServerConfig` |
| `data/download` | `DownloadEngine`, `TransferManager` |
| `data/settings` | `SettingsStore` (DataStore) |
| `data` | `FileRepository` |
| `domain` | `ServerAddressValidator`, `SpeedEstimator`, `ErrorMapper`/`AppError`, `TransferState`, `Format` |

### Error handling

All failures pass through **one function**, `ErrorMapper.map(Throwable): AppError`, which turns network errors,
timeouts, Problem Details codes from the server (`file_not_found`, …) and storage errors into a message that
says what happened and what to do, plus a `retryable` flag. No stack trace or HTTP jargon reaches the user (US-3.3).

| Where the error happens | How it is shown |
|---|---|
| Loading a screen (catalog, file details) | Full-screen `ErrorView` with **Try again** when `retryable` |
| Refresh of a list that is already shown | The list stays; a message appears above it |
| Form submit (connect) | Message under the field (validation) or under the form (connection check) |
| Download in progress | `TransferPanel` shows *Reconnecting* with automatic retries, then *Failed* with **Try again** |
| Anything outside the current screen (a background download failed, an uncaught exception in the app scope) | `ErrorBus` → snackbar in `AppRoot` (global handler; `CoroutineExceptionHandler` of the app scope) |
| Video playback | `PlaybackException` mapped to the same `AppError` messages, `ErrorView` with **Try again** |

### Loading states

| Screen | Loading state |
|---|---|
| Start | `LoadingView("Starting…")` while saved settings are read |
| Connect | Button shows a spinner and “Checking connection…”, the form is disabled |
| Catalog | First load: full-screen `LoadingView`; refresh: thin progress bar above the kept list |
| File | `LoadingView` for details; progress bar, percent, bytes, speed and ETA for the download |
| Player | Spinner over the video while buffering |

## 2. User flows

The flows implement scenarios S1 and S2 of the UX specification. Screen ids (A0–A5, M1) are the same as in
the specification and in `AppNavHost`.

### Download a file, survive a network drop, pause and cancel (S1)

![Download flow](diagrams/flow-download.png)

### Watch a video without downloading it first (S2)

![Video flow](diagrams/flow-video.png)

Diagram sources: flows in [`diagrams/*.mmd`](diagrams) (Mermaid), architecture in [`diagrams/architecture.html`](diagrams/architecture.html).

## 3. Technology choices

| Need | Choice | Why | Alternatives considered |
|---|---|---|---|
| Language | **Kotlin** | Official language for Android; coroutines and null-safety fit network code | Java — more boilerplate, no coroutines |
| UI framework | **Jetpack Compose + Material 3** | Modern declarative toolkit named in the requirements; state-driven UI matches MVVM; built-in semantics for accessibility; Compose UI tests | XML Views — more code for the same states, separate test tooling |
| Architecture | **MVVM, `ViewModel` + `StateFlow`** | Android recommended architecture; state survives rotation; ViewModels are testable on the JVM | MVI — more ceremony for four screens |
| Navigation | **Navigation Compose** | One `NavHost` mirrors the navigation scheme of the UX specification | Manual screen switching — no back stack |
| HTTP | **OkHttp 4** | Full control of headers (`Range`, `If-Range`, `X-Transfer-Id`) and streaming of response bodies, needed for resumable downloads | Retrofit — convenient for JSON but adds nothing for byte streaming; Ktor client — larger |
| JSON | **kotlinx.serialization** | Compile-time serializers, no reflection; `ignoreUnknownKeys` keeps the client working when the API adds fields | Gson/Moshi — reflection or extra codegen |
| Async | **Kotlin coroutines** | Structured concurrency: pausing a download is cancelling its coroutine | RxJava — heavier, not needed |
| Video | **Media3 ExoPlayer** | Progressive HTTP playback with range requests, seeking, error codes (US-2.2) | `MediaPlayer` — weaker error reporting and HTTP control |
| Settings | **DataStore Preferences** | Asynchronous, safe replacement for SharedPreferences | SharedPreferences — blocking I/O on the main thread |
| DI | **Manual (`AppContainer`)** | Small graph; no annotation processing | Hilt — justified for larger apps |
| Tests | **JUnit 4, kotlinx-coroutines-test, MockWebServer, Compose UI test** | Pure-JVM tests for logic and ViewModels; a real HTTP server double for the download engine; Compose tests for screens | Robolectric — slower, not needed with stateless composables |
| Minimum Android | **API 26 (Android 8.0)** | NFR-15 of the BA specification; covers practically all devices in use | — |
