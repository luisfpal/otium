package io.github.luisfpal.otium

import android.content.ActivityNotFoundException
import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.os.SystemClock
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.edit
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext
import kotlinx.serialization.SerialName
import kotlinx.serialization.Serializable
import kotlinx.serialization.SerializationException

/** His YouTube, through a browser where he is already signed in: he picks the account there and allows it, as on a television. No password comes near the app. */
class Account(app: Context) {
    @Serializable private data class Pass(val client: String, val secret: String, val refresh: String, val access: String, val until: Long)
    @Serializable private class Answer(
        @SerialName("device_code") val device: String? = null, @SerialName("user_code") val code: String? = null, val interval: Long = 5,
        @SerialName("access_token") val access: String? = null, @SerialName("refresh_token") val refresh: String? = null, @SerialName("expires_in") val seconds: Long = 0, val error: String? = null,
    )

    private val memory = app.getSharedPreferences("account", Context.MODE_PRIVATE)
    private var pass by mutableStateOf(memory.getString("pass", null)?.let { Shared.json.decodeFromString<Pass>(it) })
    private val renewing = Mutex()
    var isAsking by mutableStateOf(false)
        private set
    private var name: Pair<String, String>? = null
    private var waiting: Uri? = null
    val isIn get() = pass != null

    private fun keep(next: Pass?) { pass = next; memory.edit { putString("pass", next?.let { Shared.json.encodeToString(it) }) } }

    private suspend fun get(address: String, name: String? = null) = withContext(Dispatchers.IO) {
        val line = (URL(address).openConnection() as HttpURLConnection).apply { connectTimeout = 15_000; readTimeout = 15_000; name?.let { setRequestProperty("User-Agent", it) } }
        line.inputStream.bufferedReader().use { it.readText() }
    }

    private suspend fun post(path: String, vararg form: Pair<String, String>) = withContext(Dispatchers.IO) {
        val line = (URL("https://oauth2.googleapis.com/$path").openConnection() as HttpURLConnection).apply { connectTimeout = 15_000; readTimeout = 15_000; doOutput = true }
        line.outputStream.use { it.write(form.joinToString("&") { (name, value) -> "$name=${Uri.encode(value)}" }.toByteArray()) }
        val text = (if (line.responseCode < 400) line.inputStream else line.errorStream)?.bufferedReader()?.use { it.readText() }.orEmpty()
        // The Wi-Fi of a hotel answers with its own page.
        try { Shared.json.decodeFromString<Answer>(text.ifBlank { "{}" }) } catch (error: SerializationException) { throw IOException(error) }
    }

    /** The name that YouTube's page for televisions gives itself to Google, read from that page so that it is never an old one. */
    private suspend fun client(): Pair<String, String> {
        name?.let { return it }
        val page = get("https://www.youtube.com/tv", "Mozilla/5.0 (ChromiumStylePlatform) Cobalt/Version")
        val script = Regex("""<script\s+id="base-js"\s+src="([^"]+)"""").find(page)?.groupValues?.get(1)
        val found = script?.let { Regex("""clientId:"([^"]+)",[^"]*?:"([^"]+)"""").find(get(URL(URL("https://www.youtube.com"), it).toString())) }
        return found?.let { it.groupValues[1] to it.groupValues[2] }?.also { name = it } ?: throw IOException(tr("YouTube changed its sign-in."))
    }

    /** Asks for the name before he taps, so that the browser opens at once. */
    suspend fun prepare() { if (!isIn) try { client() } catch (_: IOException) {} }

    /** Null when it went well or he said no, else what to tell him. A second tap while Google still waits opens the same page again. */
    suspend fun signIn(from: Context): String? {
        if (isAsking) { waiting?.let { open(from, it) }; return null }
        isAsking = true
        try {
            val (client, secret) = client()
            val asked = post("device/code", "client_id" to client, "scope" to "http://gdata.youtube.com https://www.googleapis.com/auth/youtube-paid-content")
            val device = asked.device ?: return tr("Google gave no code.")
            waiting = Uri.parse("https://www.google.com/device?user_code=${asked.code}").also { open(from, it) }
            val end = SystemClock.elapsedRealtime() + asked.seconds * 1000
            while (SystemClock.elapsedRealtime() < end) {
                delay(asked.interval * 1000)
                val got = try { post("token", "client_id" to client, "client_secret" to secret, "device_code" to device, "grant_type" to "urn:ietf:params:oauth:grant-type:device_code") } catch (_: IOException) { continue }
                if (got.access != null && got.refresh != null) {
                    keep(Pass(client, secret, got.refresh, got.access, System.currentTimeMillis() + got.seconds * 1000))
                    // Closes the browser's page, which lies on top of the app.
                    from.startActivity(Intent(from, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_CLEAR_TOP or Intent.FLAG_ACTIVITY_SINGLE_TOP or Intent.FLAG_ACTIVITY_NEW_TASK))
                    return null
                }
                if (got.error == "access_denied") return null
                if (got.error != "authorization_pending" && got.error != "slow_down") break
            }
            return tr("Google did not finish the sign-in.")
        } catch (_: IOException) { return tr("The sign-in could not start.")
        } catch (_: ActivityNotFoundException) { return tr("The sign-in could not start.") // No browser.
        } finally { isAsking = false; waiting = null }
    }

    /** His usual browser. It opens over the app, not beside it. */
    private fun open(from: Context, address: Uri) {
        val page = Intent(Intent.ACTION_VIEW, address).putExtras(Bundle().apply { putBinder("android.support.customtabs.extra.SESSION", null) })
        // A browser, even where the YouTube app takes YouTube's addresses.
        page.selector = Intent(Intent.ACTION_VIEW, Uri.parse("https:")).addCategory(Intent.CATEGORY_BROWSABLE)
        from.startActivity(page)
    }

    /** What the page shows his things with. It lasts some hours, and is renewed here without him. */
    suspend fun access(isStale: Boolean = false): String? = renewing.withLock {
        val had = pass ?: return null
        if (!isStale && System.currentTimeMillis() < had.until - 300_000) return had.access
        try {
            val got = post("token", "client_id" to had.client, "client_secret" to had.secret, "refresh_token" to had.refresh, "grant_type" to "refresh_token")
            if (got.access != null) keep(had.copy(access = got.access, until = System.currentTimeMillis() + got.seconds * 1000))
            else if (got.error == "invalid_grant") keep(null) // He took the permission back.
            got.access
        } catch (_: IOException) { null } // No connection: he stays signed in.
    }

    /** Only this device forgets him. Telling Google to take the permission back could sign out his other devices too. */
    fun signOut() = keep(null)
}
