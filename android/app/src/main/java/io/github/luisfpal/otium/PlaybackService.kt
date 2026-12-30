package io.github.luisfpal.otium

import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Looper
import androidx.annotation.OptIn
import androidx.media3.common.C
import androidx.media3.common.MediaItem
import androidx.media3.common.MediaMetadata
import androidx.media3.common.PlaybackParameters
import androidx.media3.common.Player as Media3Player
import androidx.media3.common.SimpleBasePlayer
import androidx.media3.common.util.UnstableApi
import androidx.media3.session.MediaSession
import androidx.media3.session.MediaSessionService
import com.google.common.util.concurrent.Futures
import com.google.common.util.concurrent.ListenableFuture

/** Keeps the sound on with the screen locked, and gives the lock screen, the headphones and the watch their buttons. */
@OptIn(UnstableApi::class)
class PlaybackService : MediaSessionService() {
    private lateinit var session: MediaSession
    private val player get() = (application as OtiumApp).player

    override fun onCreate() {
        super.onCreate()
        val remote = Remote(player)
        val open = PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE)
        session = MediaSession.Builder(this, remote).setSessionActivity(open).build()
        addSession(session)
        player.onChange = { if (player.now == null) stopSelf() else remote.refresh() }
    }

    override fun onGetSession(controller: MediaSession.ControllerInfo) = session

    /** Swiping the app away stops it unless it is playing. */
    override fun onTaskRemoved(rootIntent: Intent?) { if (!player.isPlaying) { player.letGo(); stopSelf() } }

    override fun onDestroy() {
        player.onChange = {}
        session.release()
        super.onDestroy()
    }

    /** The app's player as Android expects to see one. */
    private class Remote(private val player: Player) : SimpleBasePlayer(Looper.getMainLooper()) {
        fun refresh() = invalidateState()

        private val commands = Media3Player.Commands.Builder().addAll(
            COMMAND_PLAY_PAUSE, COMMAND_STOP, COMMAND_SEEK_IN_CURRENT_MEDIA_ITEM, COMMAND_SEEK_BACK, COMMAND_SEEK_FORWARD, COMMAND_SEEK_TO_NEXT, COMMAND_SEEK_TO_NEXT_MEDIA_ITEM,
            COMMAND_SEEK_TO_PREVIOUS, COMMAND_SEEK_TO_PREVIOUS_MEDIA_ITEM, COMMAND_SET_SPEED_AND_PITCH, COMMAND_GET_CURRENT_MEDIA_ITEM, COMMAND_GET_TIMELINE, COMMAND_GET_METADATA,
        ).build()

        /** The one before, this one and the one after: all that a lock screen can ask for. */
        override fun getState(): State {
            val state = State.Builder().setAvailableCommands(commands)
            val now = player.now ?: return state.setPlaybackState(STATE_IDLE).build()
            val before = player.queue.previous()?.let { entry("before $it", MediaMetadata.EMPTY, 0) }
            val after = player.queue.next(auto = false)?.let { entry("after $it", MediaMetadata.EMPTY, 0) }
            val words = MediaMetadata.Builder().setTitle(now.title).setArtist(now.channel).setArtworkUri(now.thumbnail?.let(Uri::parse)).build()
            val current = entry("now ${now.id ?: now.link ?: now.uri}", words, player.length)
            return state
                .setPlaylist(listOfNotNull(before, current, after)).setCurrentMediaItemIndex(if (before == null) 0 else 1)
                .setPlayWhenReady(player.isOn, PLAY_WHEN_READY_CHANGE_REASON_USER_REQUEST)
                .setPlaybackState(if (player.failure != null) STATE_IDLE else if (player.isWaiting) STATE_BUFFERING else STATE_READY)
                .setContentPositionMs(if (player.isPlaying && !player.isWaiting) PositionSupplier.getExtrapolating(player.time, player.speed) else PositionSupplier.getConstant(player.time))
                .setPlaybackParameters(PlaybackParameters(player.speed)).setSeekBackIncrementMs(15_000).setSeekForwardIncrementMs(15_000)
                .build()
        }

        private fun entry(id: String, words: MediaMetadata, length: Long) = MediaItemData.Builder(id)
            .setMediaItem(MediaItem.Builder().setMediaId(id).setMediaMetadata(words).build())
            .setDurationUs(if (length > 0) length * 1000 else C.TIME_UNSET).setIsSeekable(true).build()

        override fun handleSetPlayWhenReady(on: Boolean): ListenableFuture<*> = done { if (on) player.play() else player.pause() }
        override fun handleStop(): ListenableFuture<*> = done { player.pause() }
        override fun handleSetPlaybackParameters(new: PlaybackParameters): ListenableFuture<*> = done { player.playAt(new.speed) }

        override fun handleSeek(index: Int, position: Long, command: Int): ListenableFuture<*> = done {
            val here = if (player.hasPrevious) 1 else 0
            when {
                index == here || index == C.INDEX_UNSET -> player.seek(if (position == C.TIME_UNSET) 0 else position)
                index > here -> player.next()
                else -> player.queue.previous()?.let(player::playQueued)
            }
        }

        private fun done(act: () -> Unit): ListenableFuture<*> { act(); return Futures.immediateVoidFuture() }
    }

    companion object {
        fun start(context: Context) {
            try {
                context.startService(Intent(context, PlaybackService::class.java))
            } catch (_: IllegalStateException) {
                // Android refuses this from the background. Then the service is already there, or he will open the app.
            }
        }
    }
}
