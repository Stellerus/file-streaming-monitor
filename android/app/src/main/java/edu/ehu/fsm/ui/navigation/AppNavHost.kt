package edu.ehu.fsm.ui.navigation

import android.net.Uri
import androidx.compose.runtime.Composable
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.navigation.NavType
import androidx.navigation.compose.NavHost
import androidx.navigation.compose.composable
import androidx.navigation.compose.rememberNavController
import androidx.navigation.navArgument
import edu.ehu.fsm.AppContainer
import edu.ehu.fsm.ui.catalog.CatalogScreen
import edu.ehu.fsm.ui.catalog.CatalogViewModel
import edu.ehu.fsm.ui.connect.ConnectScreen
import edu.ehu.fsm.ui.connect.ConnectViewModel
import edu.ehu.fsm.ui.file.FileScreen
import edu.ehu.fsm.ui.file.FileViewModel
import edu.ehu.fsm.ui.player.PlayerScreen

/** Screens and routes of the navigation scheme in the UX specification (A0 connect, A1 catalog, A2–A4 file, A5 player). */
object Routes {
    const val CONNECT = "connect"
    const val CATALOG = "catalog"
    const val FILE = "file/{name}"
    const val PLAYER = "player/{name}"

    fun file(name: String) = "file/${Uri.encode(name)}"
    fun player(name: String) = "player/${Uri.encode(name)}"
}

@Composable
fun AppNavHost(container: AppContainer, startWithConnect: Boolean) {
    val nav = rememberNavController()
    val nameArg = listOf(navArgument("name") { type = NavType.StringType })

    NavHost(navController = nav, startDestination = if (startWithConnect) Routes.CONNECT else Routes.CATALOG) {

        composable(Routes.CONNECT) {
            val vm = viewModel {
                ConnectViewModel(container.settingsStore, container.fileRepository, container::applySettings)
            }
            // Opened from the catalog (settings): show Back. Opened at first start: nothing to go back to.
            val back: (() -> Unit)? = if (nav.previousBackStackEntry != null) {
                { nav.popBackStack() }
            } else {
                null
            }
            ConnectScreen(
                viewModel = vm,
                onConnected = {
                    nav.navigate(Routes.CATALOG) {
                        popUpTo(Routes.CONNECT) { inclusive = true }
                        launchSingleTop = true
                    }
                },
                onBack = back,
            )
        }

        composable(Routes.CATALOG) {
            val vm = viewModel { CatalogViewModel(container.fileRepository) }
            CatalogScreen(
                viewModel = vm,
                onOpenFile = { nav.navigate(Routes.file(it.name)) },
                onSettings = { nav.navigate(Routes.CONNECT) },
            )
        }

        composable(Routes.FILE, arguments = nameArg) { entry ->
            val name = entry.arguments?.getString("name").orEmpty()
            val vm = viewModel { FileViewModel(name, container.fileRepository, container.transferManager) }
            FileScreen(
                name = name,
                viewModel = vm,
                onPlay = { nav.navigate(Routes.player(name)) },
                onBack = { nav.popBackStack() },
            )
        }

        composable(Routes.PLAYER, arguments = nameArg) { entry ->
            val name = entry.arguments?.getString("name").orEmpty()
            PlayerScreen(
                name = name,
                url = container.api.contentUrl(name).toString(),
                headers = container.api.commonHeaders(),
                onBack = { nav.popBackStack() },
            )
        }
    }
}
