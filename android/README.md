# Android client (front-end)

Kotlin + Jetpack Compose client of the File Streaming Monitor server: connect to a server, browse the file
catalog, download files with pause, resume, cancel and automatic recovery after a network drop, see progress,
speed and remaining time, and play videos directly from the server.

* Architecture, user flows and technology choices: **[docs/architecture.md](docs/architecture.md)**
* API used by the client: [../docs/api/reference/openapi.yaml](../docs/api/reference/openapi.yaml)

## Build and run

Requirements: Android Studio (Ladybug 2024.2 or newer) with Android SDK 35, JDK 17 (bundled with Android Studio).

1. **File → Open** the `android` folder (this folder, not the repository root) and wait for Gradle Sync.
2. Start the server (repository root: `docker compose up --build`) and put a few files into `data/files/`.
3. Run the `app` configuration on an emulator or a phone.
4. On the first screen enter the server address:
   * emulator: `10.0.2.2:8080` (the computer that runs the emulator);
   * phone in the same Wi-Fi: the computer's IP address, e.g. `192.168.1.20:8080`.

Command line (Windows: `gradlew.bat`):

```bash
./gradlew assembleDebug          # APK: app/build/outputs/apk/debug/app-debug.apk
./gradlew testDebugUnitTest      # unit tests (JVM)
./gradlew connectedDebugAndroidTest   # UI tests (needs a running emulator or a connected phone)
```

The debug APK is signed with the local debug key of Android Studio; no signing keys or passwords are stored in
the repository.

## Where the front-end requirements are implemented

| Requirement | Where |
|---|---|
| **Modern framework** | Jetpack Compose + Material 3 — all screens in [`app/src/main/java/edu/ehu/fsm/ui`](app/src/main/java/edu/ehu/fsm/ui) |
| **Architecture diagram** | [docs/architecture.md §1](docs/architecture.md#1-architecture), [diagrams/architecture.png](docs/diagrams/architecture.png) |
| **User flows** | [docs/architecture.md §2](docs/architecture.md#2-user-flows) (download with network drop, pause, cancel; video streaming) |
| **Tech stack justification** | [docs/architecture.md §3](docs/architecture.md#3-technology-choices) |
| **Screens** | `ui/connect/ConnectScreen.kt`, `ui/catalog/CatalogScreen.kt`, `ui/file/FileScreen.kt`, `ui/player/PlayerScreen.kt` |
| **Reusable UI components** | `ui/components/`: `FileRow`, `TransferPanel`, `ConfirmDialog`, `AppTopBar`, `LoadingView`, `ErrorView`, `EmptyView` |
| **Services for API calls** | `data/api/FileStreamingApi.kt`, `data/FileRepository.kt` |
| **Business logic, MVVM** | ViewModels `ui/*/…ViewModel.kt`; `data/download/TransferManager.kt`, `DownloadEngine.kt`; `domain/` |
| **Forms with validation** | Connect form: `ui/connect/ConnectScreen.kt` + `domain/ServerAddressValidator.kt` (empty, scheme, host, IPv4, port 1–65535, no path; message under the field, shown after the first submit and updated while typing; server check before saving); consent checkbox (M0) |
| **Global error handling** | `domain/AppError.kt` (`ErrorMapper` — one mapping for every failure), `ui/error/ErrorBus.kt` + snackbar in `MainActivity.kt` (`AppRoot`), `CoroutineExceptionHandler` in `AppContainer.kt` |
| **Loading states** | `LoadingView`, refresh bar in `CatalogScreen`, spinner in the connect button, buffering in `PlayerScreen`, progress in `TransferPanel` |
| **Unit tests (≥ 3 key components)** | [`app/src/test`](app/src/test/java/edu/ehu/fsm): `DownloadEngineTest` (resume with Range/If-Range, 200/206/416, Problem Details), `ServerAddressValidatorTest`, `SpeedEstimatorTest`, `ErrorMapperTest`, `CatalogViewModelTest`, `ConnectViewModelTest`, `FormatTest` |
| **UI tests (1–2)** | [`app/src/androidTest`](app/src/androidTest/java/edu/ehu/fsm): `ConnectScreenTest` (form validation and connect), `CatalogScreenTest` (error → retry → list → filter → open) |
| **APK / video** | APK built by `./gradlew assembleDebug`; attached to the submission and to the GitHub release |

## Accessibility (from the UX specification)

* Touch targets ≥ 48 dp (Material 3 buttons, list rows, checkbox row).
* Text scales with the system font size (all sizes in `sp` through Material typography).
* Status changes are announced: `liveRegion` on transfer state, errors and the connect result.
* Every icon button has a content description; decorative icons have none.
* Colours of the specification with contrast ≥ 4.5:1; state is never shown by colour alone (text + colour).
