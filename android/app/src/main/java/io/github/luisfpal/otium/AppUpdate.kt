package io.github.luisfpal.otium

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import android.os.SystemClock
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.IntentCompat
import java.io.File
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.security.GeneralSecurityException
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.Signature
import java.security.spec.X509EncodedKeySpec
import java.util.Base64 as Base
import kotlin.time.Duration.Companion.hours
import kotlin.time.Duration.Companion.minutes
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerializationException
import kotlinx.serialization.Serializable

/** A new version of the app, as the signed list beside every release describes it. */
@Serializable
class Release(val version: String, val news: String, val files: Map<String, Download>) {
    @Serializable class Download(val name: String, val sha256: String)
    @Serializable private class Signed(val list: String, val signature: String)

    /** 2.10 comes after 2.9. */
    fun isNewerThan(installed: String): Boolean {
        fun numbers(version: String) = version.split('.').map { it.toIntOrNull() ?: 0 }
        val (mine, theirs) = numbers(version) to numbers(installed)
        for (i in 0 until maxOf(mine.size, theirs.size)) {
            val order = mine.getOrElse(i) { 0 }.compareTo(theirs.getOrElse(i) { 0 })
            if (order != 0) return order > 0
        }
        return false
    }

    companion object {
        /** Believes the list only when the key that the app was built with signed it. */
        fun read(signed: String, key: String): Release {
            val envelope = Shared.json.decodeFromString<Signed>(signed)
            val list = Base.getDecoder().decode(envelope.list)
            val signer = Signature.getInstance("SHA256withECDSA")
            signer.initVerify(KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(Base.getDecoder().decode(key))))
            signer.update(list)
            if (!signer.verify(Base.getDecoder().decode(envelope.signature))) throw GeneralSecurityException("The list of the new version has the wrong signature")
            return Shared.json.decodeFromString(String(list))
        }
    }
}

/**
 * Looks for a new version when the app starts and every six hours, and fetches it quietly.
 * It goes in by itself once he has left the app and nothing plays or saves. Android asks him one time whether Otium may do that.
 */
class AppUpdate(private val context: Context, private val scope: CoroutineScope, private val isBusy: () -> Boolean) {
    @Serializable private class Source(val latest: String, val files: String, val key: String)

    private val source = Shared.json.decodeFromString<Source>(context.assets.open("updates.json").bufferedReader().use { it.readText() })
    private val folder = File(context.filesDir, "update")
    val installed get() = context.packageManager.getPackageInfo(context.packageName, 0).versionName.orEmpty()
    private var file: File? = null
    private var isInFront = false
    private var asksAlways = false

    /** A new version waits for his word: Otium may not install yet, or this Android asks every time. */
    private var needsHim = false

    /** The newer version that is here and not in place yet. */
    var ready by mutableStateOf<String?>(null)
        private set
    /** Android is putting it in place. The app closes when that is done. */
    var isInstalling by mutableStateOf(false)
        private set
    /** Which one is running and whether that is the newest. */
    var says by mutableStateOf(CHECKING)
        private set
    private var isLooking = false
    private var lookedAt = 0L

    fun lookNow() { if (!isLooking) scope.launch { find() } }

    fun start() = scope.launch {
        while (true) {
            find()
            settle()
            delay(6.hours)
        }
    }

    private suspend fun find() {
        isLooking = true
        says = CHECKING
        lookedAt = SystemClock.elapsedRealtime()
        says = try {
            file = withContext(Dispatchers.IO) { fetch() }
            ready = file?.nameWithoutExtension
            ready?.let { "$it is here" } ?: "Up to date"
        } catch (_: IOException) { FAILED // Offline, or nothing published yet: the next look comes.
        } catch (_: GeneralSecurityException) { FAILED
        } catch (_: SerializationException) { FAILED
        } catch (_: IllegalArgumentException) { FAILED
        }
        isLooking = false
        look()
    }

    private fun fetch(): File? {
        val release = Release.read(open(source.latest).use { it.readBytes().decodeToString() }, source.key)
        val wanted = release.files["android"]
        if (wanted == null || !release.isNewerThan(installed)) { folder.deleteRecursively(); return null }
        val ready = File(folder, "${release.version}.apk")
        if (ready.exists() && sum(ready) == wanted.sha256) return ready
        scope.launch { says = "Getting ${release.version}…" }
        folder.deleteRecursively()
        folder.mkdirs()
        val coming = File(folder, "coming")
        open(source.files.replace("{version}", release.version) + wanted.name).use { from -> coming.outputStream().use(from::copyTo) }
        if (sum(coming) != wanted.sha256) throw IOException("${wanted.name} ${release.version} has the wrong checksum")
        if (!coming.renameTo(ready)) throw IOException("Cannot name $ready")
        return ready
    }

    private fun open(address: String) = (URL(address).openConnection() as HttpURLConnection).apply { connectTimeout = 15_000; readTimeout = 30_000; useCaches = false }.inputStream

    private fun sum(file: File): String {
        val digest = MessageDigest.getInstance("SHA-256")
        file.inputStream().use { from ->
            val part = ByteArray(1 shl 16)
            while (true) { val count = from.read(part); if (count < 0) break; digest.update(part, 0, count) }
        }
        return digest.digest().joinToString("") { "%02x".format(it) }
    }

    /** He may come back after days to an app that never closed. */
    fun came() {
        isInFront = true
        look()
        if (SystemClock.elapsedRealtime() - lookedAt > 30.minutes.inWholeMilliseconds) lookNow()
    }

    fun left() { isInFront = false; settle() }

    private fun look() { needsHim = file != null && (asksAlways || !context.packageManager.canRequestPackageInstalls()) }

    private fun settle() {
        look()
        if (file != null && !needsHim && !isInFront && !isBusy()) install()
    }

    /** Android's own question, which may not open over another app. */
    fun ask(question: Intent) {
        isInstalling = false
        if (isInFront) context.startActivity(question.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) else { asksAlways = true; look() }
    }

    /** It did not go in, so the button is there again. */
    fun stopped() { isInstalling = false }

    /** Also the button: Android then shows its own question, the first time only. */
    fun install() {
        val file = file ?: return
        if (isInstalling) return
        isInstalling = true
        scope.launch(Dispatchers.IO) {
            val installer = context.packageManager.packageInstaller
            val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply {
                setAppPackageName(context.packageName)
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
            }
            try {
                installer.mySessions.forEach { installer.abandonSession(it.sessionId) }
                val id = installer.createSession(params)
                installer.openSession(id).use { session ->
                    session.openWrite("otium", 0, file.length()).use { to -> file.inputStream().use { it.copyTo(to) }; session.fsync(to) }
                    val answer = Intent(context, UpdateAnswer::class.java)
                    session.commit(PendingIntent.getBroadcast(context, id, answer, PendingIntent.FLAG_UPDATE_CURRENT or PendingIntent.FLAG_MUTABLE).intentSender)
                }
            } catch (_: IOException) { stopped() // No room: the version in place stays.
            } catch (_: SecurityException) { stopped()
            }
        }
    }
}

private const val CHECKING = "Checking…"
private const val FAILED = "Could not check"

/** What Android says to a new version. */
class UpdateAnswer : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        val update = (context.applicationContext as OtiumApp).update
        if (intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE) != PackageInstaller.STATUS_PENDING_USER_ACTION) return update.stopped()
        val question = IntentCompat.getParcelableExtra(intent, Intent.EXTRA_INTENT, Intent::class.java) ?: return update.stopped()
        update.ask(question)
    }
}
