package io.github.luisfpal.otium

import android.app.Application
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.cancel

class OtiumApp : Application() {
    private var scope: CoroutineScope? = null
    lateinit var store: Store
        private set
    lateinit var player: Player
        private set
    lateinit var update: AppUpdate
        private set
    val youTube by lazy {
        YouTube(this, { link, title -> player.watch(link, title) }, { link, title -> store.turn(link, title) }) { link, title -> store.add(link, title); isAdding = true }
    }

    /** The sheet for links is showing. */
    var isAdding by mutableStateOf(false)

    override fun onCreate() {
        super.onCreate()
        start()
    }

    /** Also what a test calls to live through the process being killed and opened again. */
    fun start() {
        scope?.cancel()
        scope = CoroutineScope(SupervisorJob() + Dispatchers.Main.immediate).also {
            store = Store(this, it)
            store.readSignedIn = { list -> youTube.read(list) }
            player = Player(this, store, it)
            update = AppUpdate(this, it) { player.now != null || store.unfinished > 0 }.also(AppUpdate::start)
        }
    }
}
