package io.github.luisfpal.otium

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.graphics.Color
import android.media.AudioAttributes as SystemAudio
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.net.Uri
import android.os.Handler
import android.os.Looper
import android.os.ParcelFileDescriptor
import android.os.PowerManager
import android.view.View
import androidx.annotation.OptIn
import androidx.core.content.ContextCompat
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.MediaItem
import androidx.media3.common.MimeTypes
import androidx.media3.common.PlaybackException
import androidx.media3.common.PlaybackParameters
import androidx.media3.common.Player as Media3Player
import androidx.media3.common.TrackSelectionOverride
import androidx.media3.common.Tracks
import androidx.media3.common.VideoSize
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.ui.PlayerView
import java.util.Locale
import org.videolan.libvlc.LibVLC
import org.videolan.libvlc.Media
import org.videolan.libvlc.MediaPlayer
import org.videolan.libvlc.util.VLCVideoLayout

/** What a player engine tells the app. Times are milliseconds. */
sealed interface Report {
    data class Time(val at: Long) : Report
    data class Length(val of: Long) : Report
    data class Playing(val on: Boolean) : Report
    data class Waiting(val on: Boolean) : Report
    data object Choices : Report
    data object Ended : Report
    /** The height of the picture as it comes in. */
    data class Picture(val height: Int) : Report
    /** This engine cannot play it. */
    data class Refused(val why: String) : Report
}

/** A language or a set of subtitles inside a file. */
data class Choice(val kind: Kind, val id: String, val name: String, val isOn: Boolean) {
    enum class Kind { Sound, Words }
}

/** One way to play a file: the phone's, or VLC's. */
interface Backend {
    var report: (Report) -> Unit
    fun view(context: Context): View
    fun release(view: View)
    fun open(uri: Uri, at: Long, speed: Float, subtitles: Uri? = null)
    fun play()
    fun pause()
    fun seek(to: Long)
    fun speed(new: Float)
    fun volume(new: Float)
    /** The height of the picture to ask for, or nothing to follow the connection. */
    fun quality(height: Int?) {}
    fun close()
    fun choices(): List<Choice>
    /** No id turns the subtitles off. */
    fun choose(id: String?, kind: Choice.Kind)
}

private fun language(code: String?, or: String) = code?.takeIf { it != "und" }?.let { Locale.forLanguageTag(it).displayLanguage }?.ifEmpty { null } ?: or

/** Android's own decoders through Media3: the least battery. */
@OptIn(UnstableApi::class)
class PhoneBackend(context: Context) : Backend {
    override var report: (Report) -> Unit = {}
    private val player = ExoPlayer.Builder(context)
        .setAudioAttributes(AudioAttributes.Builder().setUsage(C.USAGE_MEDIA).setContentType(C.AUDIO_CONTENT_TYPE_MOVIE).build(), true)
        .setHandleAudioBecomingNoisy(true)
        .setWakeMode(C.WAKE_MODE_NETWORK)
        .build()
    private val main = Handler(Looper.getMainLooper())
    private val clock = object : Runnable {
        override fun run() {
            report(Report.Time(player.currentPosition))
            main.postDelayed(this, 250)
        }
    }

    init {
        player.addListener(object : Media3Player.Listener {
            override fun onPlaybackStateChanged(state: Int) {
                report(Report.Waiting(state == Media3Player.STATE_BUFFERING))
                if (state == Media3Player.STATE_READY && player.duration != C.TIME_UNSET && !player.isCurrentMediaItemLive) report(Report.Length(player.duration))
                if (state == Media3Player.STATE_ENDED) report(Report.Ended)
            }

            override fun onPlayWhenReadyChanged(on: Boolean, reason: Int) = say()
            override fun onPlaybackSuppressionReasonChanged(reason: Int) = say()

            override fun onVideoSizeChanged(size: VideoSize) { if (size.height > 0) report(Report.Picture(size.height)) }

            override fun onPlayerError(error: PlaybackException) = report(Report.Refused(error.toString()))

            override fun onTracksChanged(tracks: Tracks) {
                // A sound or picture the phone cannot decode would be left out in silence.
                val lost = listOf(C.TRACK_TYPE_AUDIO, C.TRACK_TYPE_VIDEO).any { tracks.containsType(it) && !tracks.isTypeSupported(it, true) }
                if (lost) report(Report.Refused("no decoder")) else report(Report.Choices)
            }
        })
    }

    private fun say() {
        val on = player.playWhenReady && player.playbackSuppressionReason == Media3Player.PLAYBACK_SUPPRESSION_REASON_NONE
        report(Report.Playing(on))
        main.removeCallbacks(clock)
        if (on) main.post(clock)
    }

    override fun view(context: Context) = PlayerView(context).also {
        it.useController = false
        it.setShutterBackgroundColor(Color.TRANSPARENT)
        it.player = player
    }

    override fun release(view: View) { (view as PlayerView).player = null }

    override fun open(uri: Uri, at: Long, speed: Float, subtitles: Uri?) {
        val item = MediaItem.Builder().setUri(uri)
        if (".m3u8" in uri.toString() || "/hls" in uri.toString()) item.setMimeType(MimeTypes.APPLICATION_M3U8)
        player.setMediaItem(item.build(), at)
        speed(speed)
        player.prepare()
        player.play()
    }

    override fun play() = player.play()
    override fun pause() = player.pause()
    override fun seek(to: Long) {
        player.seekTo(to)
        report(Report.Time(to))
    }
    override fun speed(new: Float) { player.playbackParameters = PlaybackParameters(new) }
    override fun volume(new: Float) { player.volume = new }
    override fun quality(height: Int?) {
        player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
            .setMinVideoSize(0, height ?: 0).setMaxVideoSize(Int.MAX_VALUE, height ?: Int.MAX_VALUE).build()
    }
    override fun close() {
        player.pause() // Or the next file starts without a word that it is playing.
        player.stop()
        player.clearMediaItems()
        main.removeCallbacks(clock)
    }

    private fun groups(kind: Choice.Kind) = player.currentTracks.groups.withIndex()
        .filter { it.value.type == (if (kind == Choice.Kind.Sound) C.TRACK_TYPE_AUDIO else C.TRACK_TYPE_TEXT) && it.value.isSupported }

    override fun choices() = Choice.Kind.entries.flatMap { kind ->
        groups(kind).map { (at, group) ->
            val format = group.getTrackFormat(0)
            Choice(kind, "$at", format.label ?: language(format.language, tr("Track {}", at + 1)), group.isSelected)
        }.distinctBy { it.name }
    }

    override fun choose(id: String?, kind: Choice.Kind) {
        val type = if (kind == Choice.Kind.Sound) C.TRACK_TYPE_AUDIO else C.TRACK_TYPE_TEXT
        val group = groups(kind).firstOrNull { "${it.index}" == id }?.value
        player.trackSelectionParameters = player.trackSelectionParameters.buildUpon().clearOverridesOfType(type).setTrackTypeDisabled(type, group == null)
            .apply { if (group != null) addOverride(TrackSelectionOverride(group.mediaTrackGroup, 0)) }.build()
    }
}

/** VLC's engine, for everything else. */
class VlcBackend(private val context: Context) : Backend {
    override var report: (Report) -> Unit = {}
    private val vlc = LibVLC(context, arrayListOf("--no-video-title-show"))
    private val player = MediaPlayer(vlc)
    private val main = Handler(Looper.getMainLooper())
    private val awake = context.getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "otium:vlc").apply { setReferenceCounted(false) }
    private val manager = context.getSystemService(AudioManager::class.java)
    private val focus = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN)
        .setAudioAttributes(SystemAudio.Builder().setUsage(SystemAudio.USAGE_MEDIA).setContentType(SystemAudio.CONTENT_TYPE_MOVIE).build())
        .setOnAudioFocusChangeListener(::focusChanged, main).build()
    private val unplugged = object : BroadcastReceiver() { override fun onReceive(context: Context, intent: Intent) = pause() }
    private var listens = false
    private var resumes = false
    private var uri: Uri? = null
    private var file: ParcelFileDescriptor? = null
    private var isOver = false
    private var start = 0L
    private var speed = 1f

    init {
        player.setEventListener { event ->
            val type = event.type
            val number = if (type == MediaPlayer.Event.TimeChanged) event.timeChanged else if (type == MediaPlayer.Event.LengthChanged) event.lengthChanged else 0
            val full = type == MediaPlayer.Event.Buffering && event.buffering >= 100f
            main.post { heard(type, number, full) }
        }
    }

    private fun heard(type: Int, number: Long, full: Boolean) {
        when (type) {
            MediaPlayer.Event.TimeChanged -> report(Report.Time(number))
            MediaPlayer.Event.LengthChanged -> report(Report.Length(number))
            MediaPlayer.Event.Opening -> report(Report.Waiting(true))
            MediaPlayer.Event.Buffering -> report(Report.Waiting(!full))
            MediaPlayer.Event.Playing -> {
                if (start > 0) player.time = start
                start = 0
                player.rate = speed
                awake.acquire(TWELVE_HOURS)
                report(Report.Waiting(false))
                report(Report.Playing(true))
                report(Report.Choices)
            }
            MediaPlayer.Event.Paused, MediaPlayer.Event.Stopped -> {
                awake.release()
                report(Report.Playing(false))
            }
            MediaPlayer.Event.ESAdded -> report(Report.Choices)
            MediaPlayer.Event.EndReached -> { isOver = true; report(Report.Ended) }
            MediaPlayer.Event.EncounteredError -> report(Report.Refused("VLC's engine could not open it"))
        }
    }

    private fun focusChanged(change: Int) = when (change) {
        AudioManager.AUDIOFOCUS_GAIN -> { player.volume = 100; if (resumes) player.play(); resumes = false }
        AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK -> { player.volume = 30; Unit }
        AudioManager.AUDIOFOCUS_LOSS_TRANSIENT -> { resumes = player.isPlaying; player.pause() }
        else -> { resumes = false; player.pause() }
    }

    override fun view(context: Context) = VLCVideoLayout(context).also { player.attachViews(it, null, true, false) }
    override fun release(view: View) = player.detachViews()

    override fun open(uri: Uri, at: Long, speed: Float, subtitles: Uri?) {
        start = at
        this.speed = speed
        this.uri = uri
        begin()
        // VLC wants an address, and another app's file has none it can use, so the few lines are copied.
        subtitles?.let {
            val copy = java.io.File(context.cacheDir, "subtitles.srt")
            context.contentResolver.openInputStream(it)?.use { from -> copy.outputStream().use(from::copyTo) }
            player.addSlave(org.videolan.libvlc.interfaces.IMedia.Slave.Type.Subtitle, Uri.fromFile(copy), true)
        }
    }

    /** VLC reads a file once from start to end, so every start opens it anew. */
    private fun load(): Boolean {
        val uri = uri ?: return false
        try {
            file?.close()
            file = if (uri.scheme == "content") context.contentResolver.openFileDescriptor(uri, "r") else null
            val media = file?.let { Media(vlc, it.fileDescriptor) } ?: Media(vlc, uri)
            player.media = media
            media.release() // The player holds it now.
        } catch (failure: Exception) {
            report(Report.Refused("$failure"))
            return false
        }
        isOver = false
        return true
    }

    private fun begin(anew: Boolean = true) {
        if (anew && !load()) return
        if (manager.requestAudioFocus(focus) != AudioManager.AUDIOFOCUS_REQUEST_GRANTED) return report(Report.Playing(false))
        if (!listens) ContextCompat.registerReceiver(context, unplugged, IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY), ContextCompat.RECEIVER_NOT_EXPORTED)
        listens = true
        player.play()
    }

    override fun play() {
        if (isOver) player.stop()
        begin(anew = isOver)
    }
    override fun pause() { resumes = false; player.pause() }
    override fun seek(to: Long) {
        if (isOver) start = to else player.time = to
        report(Report.Time(to))
    }
    override fun speed(new: Float) { speed = new; player.rate = new }
    override fun volume(new: Float) { player.volume = (new * 100).toInt() }
    override fun close() {
        player.stop()
        file?.close()
        file = null
        manager.abandonAudioFocusRequest(focus)
        if (listens) context.unregisterReceiver(unplugged)
        listens = false
        if (awake.isHeld) awake.release()
    }

    override fun choices(): List<Choice> {
        val sounds = player.audioTracks.orEmpty().filter { it.id >= 0 }.map { Choice(Choice.Kind.Sound, "${it.id}", it.name, it.id == player.audioTrack) }
        return sounds + player.spuTracks.orEmpty().filter { it.id >= 0 }.map { Choice(Choice.Kind.Words, "${it.id}", it.name, it.id == player.spuTrack) }
    }

    override fun choose(id: String?, kind: Choice.Kind) {
        if (kind == Choice.Kind.Sound) id?.let { player.audioTrack = it.toInt() } else player.spuTrack = id?.toInt() ?: -1
    }

    private companion object { const val TWELVE_HOURS = 12 * 3_600_000L }
}
