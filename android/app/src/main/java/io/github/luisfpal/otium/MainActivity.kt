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
        setContent { Look.Theme { Root(app, floating, ::float, ::openLinks, ::paste, ::save) } }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        receive(intent)
    }

    /** Someone is there. */
    override fun onUserInteraction() { super.onUserInteraction(); app.player.touch() }

    private fun receive(intent: Intent) {
        when (intent.action) {
            // Opened again from the list of recent apps, Android hands over the same old link.
            Intent.ACTION_SEND -> if (intent.flags and Intent.FLAG_ACTIVITY_LAUNCHED_FROM_HISTORY == 0) {
                app.store.add(intent.getCharSequenceExtra(Intent.EXTRA_TEXT)?.toString().orEmpty())
                app.isAdding = app.store.isChoosing
            }
            Intent.ACTION_VIEW -> intent.data?.let(app.player::playLent)
        }
    }

    private val copied get() = getSystemService(ClipboardManager::class.java).primaryClip?.takeIf { it.itemCount > 0 }?.getItemAt(0)?.coerceToText(this)?.toString().orEmpty()

    private fun paste() = app.store.add(copied)

    /** A link he has just copied is already there when the sheet opens. */
    private fun openLinks() {
        val new = Links.find(copied).filter { link -> app.store.items.none { it.link == link } }
        if (new.isNotEmpty()) app.store.add(new.joinToString(" "), isHis = false)
        app.isAdding = true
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
        app.player.isSeen = !isInPictureInPictureMode
    }

    override fun onStart() {
        super.onStart()
        app.update.came()
        app.player.isSeen = true
    }

    override fun onStop() {
        super.onStop()
        app.player.keepPlace()
        app.update.left()
        app.player.isSeen = false
    }
}
