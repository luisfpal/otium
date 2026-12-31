package io.github.luisfpal.otium

import android.app.ForegroundServiceStartNotAllowedException
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.Build
import android.os.IBinder
import android.os.PowerManager
import androidx.compose.runtime.snapshotFlow
import androidx.core.app.NotificationCompat
import androidx.core.app.ServiceCompat
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.cancel
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.conflate
import kotlinx.coroutines.launch

/** Keeps the phone downloading with the screen off or another app in front. The work itself is in [Store]. */
class DownloadService : Service() {
    private val scope = CoroutineScope(Dispatchers.Main.immediate)
    private val lock by lazy { getSystemService(PowerManager::class.java).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "otium:download") }
    private val manager by lazy { getSystemService(NotificationManager::class.java) }

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        manager.createNotificationChannel(NotificationChannel(CHANNEL, tr("Downloads"), NotificationManager.IMPORTANCE_LOW))
        try {
            ServiceCompat.startForeground(this, NOTIFICATION, notification(0, null), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC)
        } catch (error: IllegalStateException) {
            // The six hours of today are used up. The download still runs while the process lives.
            if (!isRefusal(error)) throw error
            return stopSelf()
        }
        lock.acquire(SIX_HOURS)
        val store = (application as OtiumApp).store
        scope.launch {
            snapshotFlow { store.unfinished to store.progress.values.toList() }.conflate().collect { (left, running) ->
                if (left == 0) return@collect stopSelf()
                manager.notify(NOTIFICATION, notification(left, running.takeIf { it.isNotEmpty() }?.average()))
                delay(1_000)
            }
        }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int) = START_NOT_STICKY

    /** Android allows this kind of work six hours a day; the list resumes the next time the app opens. */
    override fun onTimeout(startId: Int, fgsType: Int) = stopSelf()

    override fun onDestroy() {
        scope.cancel()
        if (lock.isHeld) lock.release()
        super.onDestroy()
    }

    private fun notification(left: Int, fraction: Double?): Notification = NotificationCompat.Builder(this, CHANNEL)
        .setSmallIcon(R.drawable.ic_mark)
        .setContentTitle(if (left > 1) tr("Saving {} items", left) else tr("Saving"))
        .setProgress(100, ((fraction ?: 0.0) * 100).toInt(), fraction == null)
        .setOngoing(true)
        .setOnlyAlertOnce(true)
        .setContentIntent(PendingIntent.getActivity(this, 0, Intent(this, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE))
        .build()

    companion object {
        private const val CHANNEL = "downloads"
        private const val NOTIFICATION = 1
        private const val SIX_HOURS = 6 * 60 * 60 * 1000L

        fun start(context: Context) {
            try {
                context.startForegroundService(Intent(context, DownloadService::class.java))
            } catch (error: IllegalStateException) {
                // Android refuses this while the app is in the background. The download still runs while the process lives.
                if (!isRefusal(error)) throw error
            }
        }

        private fun isRefusal(error: Exception) = Build.VERSION.SDK_INT >= Build.VERSION_CODES.S && error is ForegroundServiceStartNotAllowedException
    }
}
