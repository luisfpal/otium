package io.github.luisfpal.otium

import android.Manifest
import android.app.PictureInPictureParams
import android.content.ClipboardManager
import android.content.Intent
import android.content.res.Configuration
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.util.Rational
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue

class MainActivity : ComponentActivity() {
    private val app get() = application as OtiumApp
    private val askToNotify = registerForActivityResult(ActivityResultContracts.RequestPermission()) {}
    private var floating by mutableStateOf(false)

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        // The strip under the three system buttons takes the colour of the app.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) window.isNavigationBarContrastEnforced = false
        if (savedInstanceState == null) receive(intent)
        setContent { Look.Theme { Root(app, floating, ::float, ::paste, ::save) } }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        receive(intent)
    }

    private fun receive(intent: Intent) {
        when (intent.action) {
            Intent.ACTION_SEND -> { app.store.add(intent.getStringExtra(Intent.EXTRA_TEXT).orEmpty()); app.isAdding = true }
            Intent.ACTION_VIEW -> intent.data?.let(app.player::playLent)
        }
    }

    private fun paste() {
        val clip = getSystemService(ClipboardManager::class.java).primaryClip
        app.store.add(clip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this)?.toString().orEmpty())
    }

    private fun save() {
        app.store.downloadReady()
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) askToNotify.launch(Manifest.permission.POST_NOTIFICATIONS)
    }

    // The small window over other apps

    private val wantsWindow get() = app.player.isOpen && app.player.isPlaying && app.player.now?.kind == Format.Kind.Video

    private fun float() { enterPictureInPictureMode(PictureInPictureParams.Builder().setAspectRatio(Rational(16, 9)).build()) }

    /** Leaving the app in the middle of a video keeps the video. */
    override fun onUserLeaveHint() {
        super.onUserLeaveHint()
        if (wantsWindow) float()
    }

    override fun onPictureInPictureModeChanged(isInPictureInPictureMode: Boolean, newConfig: Configuration) {
        super.onPictureInPictureModeChanged(isInPictureInPictureMode, newConfig)
        floating = isInPictureInPictureMode
    }

    override fun onStart() {
        super.onStart()
        app.update.came()
    }

    override fun onStop() {
        super.onStop()
        app.player.keepPlace()
        app.update.left()
    }
}
