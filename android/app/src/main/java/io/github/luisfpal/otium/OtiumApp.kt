package io.github.luisfpal.otium

import android.app.Application
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel

/** One thing that went wrong never closes the app, or stops the music. It is in the phone's log. */
val safely = CoroutineExceptionHandler { _, error -> Log.e("Otium", "Went wrong", error) }

class OtiumApp : Application() {
    private var scope: CoroutineScope? = null
    lateinit var store: Store
        private set
    lateinit var player: Player
        private set
    lateinit var update: AppUpdate
        private set
    val youTube by lazy {
        YouTube(this, { link, title, after -> player.watch(link, title, after) }, { link, title -> store.turn(link, title) }) { link, title -> store.add(link, title); isAdding = true }
    }

    /** The sheet for links is showing. */
    var isAdding by mutableStateOf(false)

    override fun onCreate() {
        super.onCreate()
        Tongue.open(this)
        start()
    }

    /** Also what a test calls to live through the process being killed and opened again. */
    fun start() {
        scope?.cancel()
        scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate + safely).also {
            store = Store(this, it)
            store.readSignedIn = { list -> youTube.read(list) }
            player = Player(this, store, it)
            player.onWatch = { link -> youTube.lookAt(link) }
            player.suggest = { link -> youTube.about?.takeIf { about -> about.id == Links.videoId(link) }?.next }
            update = AppUpdate(this, it) { player.isOn || store.unfinished > 0 }.also(AppUpdate::start)
        }
    }
}
