package io.github.luisfpal.otium

import android.os.Build
import android.view.View
import android.view.ViewParent
import android.view.Window
import androidx.activity.compose.LocalActivity
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.WindowInsets
import androidx.compose.foundation.layout.WindowInsetsSides
import androidx.compose.foundation.layout.displayCutout
import androidx.compose.foundation.layout.only
import androidx.compose.foundation.layout.statusBars
import androidx.compose.foundation.layout.union
import androidx.compose.foundation.layout.windowInsetsPadding
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.platform.LocalWindowInfo
import androidx.compose.ui.window.DialogWindowProvider
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat

/** Keeps the phone's own [clock] line and its three [buttons] away from this window. A swipe from the edge shows them for a moment. */
@Composable
fun SystemBars(clock: Boolean, buttons: Boolean = false) {
    val window = LocalView.current.sheet ?: LocalActivity.current?.window ?: return
    // A menu or a sheet in front can bring them back.
    DisposableEffect(window, clock, buttons, LocalWindowInfo.current.isWindowFocused) {
        val bars = WindowCompat.getInsetsController(window, window.decorView)
        // The strip under the three buttons takes the colour of what is above it.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) window.isNavigationBarContrastEnforced = false
        bars.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
        if (clock) bars.hide(WindowInsetsCompat.Type.statusBars()) else bars.show(WindowInsetsCompat.Type.statusBars())
        if (buttons) bars.hide(WindowInsetsCompat.Type.navigationBars()) else bars.show(WindowInsetsCompat.Type.navigationBars())
        onDispose {}
    }
}

/** A sheet is a window of its own. */
private val View.sheet: Window? get() = generateSequence<ViewParent>(parent) { it.parent }.plus(this).filterIsInstance<DialogWindowProvider>().firstOrNull()?.window

/** Below the clock, or only below the camera where the clock is away. */
@Composable
fun Modifier.underTheClock() = windowInsetsPadding(WindowInsets.statusBars.union(WindowInsets.displayCutout).only(WindowInsetsSides.Top))

/** He wants the line with the clock away. */
val LocalHidesClock = staticCompositionLocalOf { true }

/** A sheet from below. It is a window of its own, so the clock has to be told again there. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun Sheet(close: () -> Unit, opensHalf: Boolean = false, content: @Composable ColumnScope.() -> Unit) =
    ModalBottomSheet(close, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = !opensHalf), containerColor = colors.background) {
        SystemBars(clock = LocalHidesClock.current)
        content()
    }
