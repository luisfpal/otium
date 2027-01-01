package io.github.luisfpal.otium

import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.runtime.DisposableEffect
import android.os.Looper
import android.os.Handler
import android.net.Network
import android.net.ConnectivityManager
import android.annotation.SuppressLint
import android.content.Context
import android.content.MutableContextWrapper
import android.graphics.Bitmap
import android.net.Uri
import android.os.SystemClock
import android.view.ViewGroup
import android.webkit.CookieManager
import android.webkit.WebChromeClient
import android.webkit.WebResourceError
import android.webkit.WebResourceRequest
import android.webkit.WebView
import android.webkit.WebViewClient
import android.widget.Toast
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.unit.dp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.content.edit
import androidx.webkit.WebViewCompat
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.MainScope
import kotlinx.coroutines.plus
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull
import kotlinx.serialization.Serializable

/** YouTube's own pages, for finding things. Watching happens in the app's player. */
@SuppressLint("SetJavaScriptEnabled")
class YouTube(app: Context, private val onVideo: (String, String?, List<Film>) -> Unit, private val onKeep: (String, String?) -> Unit, private val onList: (String, String?) -> Unit) {
    private val place = MutableContextWrapper(app)
    var canGoBack by mutableStateOf(false)
        private set
    var progress by mutableStateOf(1f)
        private set
    private val account = Account(app)
    private val scope = MainScope() + safely
    private var isTested = false
    val isSignedIn get() = account.isIn || isTested
    var failure by mutableStateOf<String?>(null)
        private set
    private var address by mutableStateOf<String?>(null)

    /** The playlist or channel on the screen, which can be saved whole. */
    val list get() = address?.let(Links::find)?.firstOrNull()?.takeIf { "/playlist?" in it }

    @Serializable private class Tap(val link: String? = null, val keep: String? = null, val list: String? = null, val mark: String? = null, val marks: Marks? = null, val about: About? = null, val title: String = "", val items: List<Tap>? = null, val channels: List<Channel>? = null, val stale: Boolean = false, val menu: Boolean = false, val after: List<Tap>? = null, val say: String? = null)

    /** One of his playlists on YouTube, and whether the video is in it. */
    @Serializable data class Mark(val id: String, val title: String, val on: Boolean)
    @Serializable private class Marks(val id: String, val lists: List<Mark>? = null, val problem: String? = null)

    /** The video he is putting in his playlists, while the sheet for that is open. [lists] come from YouTube. */
    class Marking(val id: String, val title: String?) {
        var lists by mutableStateOf<List<Mark>?>(null)
        var problem by mutableStateOf<String?>(null)
        var isMaking by mutableStateOf(false)
    }
    var marking by mutableStateOf<Marking?>(null)
        private set

    fun mark(link: String, title: String?) {
        marking = Marking(Links.videoId(link) ?: return, title)
        if (isSignedIn) askLists()
    }
    fun closeMarks() { marking = null }

    fun askLists() {
        val id = marking?.id ?: return
        marking?.problem = null
        // Without a page yet, the first one asks again as it arrives.
        if (page.url == null) goHome() else page.evaluateJavascript("window.otiumPage?.marks(${quoted(id)})", null)
    }

    /** Shown at once. YouTube says so if it did not take it, and then the truth is asked for. */
    fun put(mark: Mark) {
        val now = marking ?: return
        now.problem = null
        now.lists = now.lists?.map { if (it.id == mark.id) it.copy(on = !mark.on) else it }
        agree()
        page.evaluateJavascript("void window.otiumPage?.put(${quoted(now.id)},${quoted(mark.id)},${!mark.on})", null)
    }

    fun make(name: String) {
        val now = marking ?: return
        now.problem = null
        now.isMaking = true
        page.evaluateJavascript("window.otiumPage?.make(${quoted(now.id)},${quoted(name.trim())})", null)
    }

    private fun quoted(text: String) = Shared.json.encodeToString(text)

    private fun heard(marks: Marks) {
        val now = marking?.takeIf { it.id == marks.id } ?: return
        now.isMaking = false
        now.lists = marks.lists
        now.problem = marks.problem
        agree()
    }

    @Serializable data class Maker(val id: String, val title: String = "", val on: Boolean = false)
    @Serializable data class About(val id: String, val like: String? = null, val channel: Maker? = null, val next: String? = null, val problem: String? = null)
    /** What he thinks of the video that plays, and whether he follows who made it. YouTube says it, so [About.like] is null until then. */
    var about by mutableStateOf<About?>(null)
        private set
    /** He swiped to the right on the page. */
    var onMenu: () -> Unit = {}
    /** One sentence for the top of the screen. */
    var onSay: (String) -> Unit = {}

    fun lookAt(link: String?) {
        val id = link?.let(Links::videoId)
        if (id != about?.id) { about = id?.let { About(it) }; wish = null }
        if (isSignedIn && about != null && about?.like == null) askAbout()
    }

    private fun askAbout() {
        val id = about?.id ?: return
        if (page.url == null) goHome() else page.evaluateJavascript("void window.otiumPage?.about(${quoted(id)})", null)
    }

    /** What he tapped before YouTube said how things are. It is told as soon as YouTube has. */
    private var wish by mutableStateOf<String?>(null)
    val like get() = wish ?: about?.like

    /** LIKE or DISLIKE. The same again takes it back. */
    fun rate(how: String) {
        val now = about ?: return
        val next = if (like == how) "INDIFFERENT" else how
        if (now.like == null) { wish = next; return askAbout() }
        about = now.copy(like = next)
        page.evaluateJavascript("void window.otiumPage?.rate(${quoted(now.id)},${quoted(next)})", null)
    }

    private fun heard(said: About) {
        // Asked twice, the second answer may be older than what he tapped since the first.
        if (said.id != about?.id || (about?.like != null && said.problem == null)) return
        val wanted = wish
        wish = null
        about = said
        if (said.problem != null) onSay(said.problem)
        else if (wanted != null && said.like != null && wanted != said.like) {
            about = said.copy(like = wanted)
            page.evaluateJavascript("void window.otiumPage?.rate(${quoted(said.id)},${quoted(wanted)})", null)
        }
    }

    /** "Liked videos" in the sheet and the thumb are one thing. */
    private fun agree() {
        val now = about?.takeIf { it.id == marking?.id && it.like != null } ?: return
        val isLiked = marking?.lists?.firstOrNull { it.id == "LL" }?.on ?: return
        if (isLiked != (now.like == "LIKE")) about = now.copy(like = if (isLiked) "LIKE" else "INDIFFERENT")
    }

    fun follow() {
        val now = about ?: return
        val maker = now.channel ?: return
        about = now.copy(channel = maker.copy(on = !maker.on))
        if (maker.on) channels = channels.filter { it.id != maker.id }
        page.evaluateJavascript("void window.otiumPage?.follow(${quoted(now.id)},${quoted(maker.id)},${!maker.on},${quoted(maker.title)})", null)
    }

    /** From the menu, without watching anything of theirs. */
    fun follow(channel: Channel, on: Boolean) {
        val at = channels
        channels = if (on) at + channel else at - channel
        about = about?.let { if (it.channel?.id == channel.id) it.copy(channel = it.channel.copy(on = on)) else it }
        page.evaluateJavascript("void window.otiumPage?.follow('',${quoted(channel.id)},$on,${quoted(channel.title)})", null)
    }

    /** A channel he follows. */
    @Serializable data class Channel(val link: String, val title: String, val picture: String? = null) { val id get() = link.substringAfterLast('/') }

    private var reading: CompletableDeferred<Engine.VideoList?>? = null
    /** The one video that may play in the page, because the app could not get it. */
    private var allowed by mutableStateOf<String?>(null)

    private val memory = app.getSharedPreferences("youtube", Context.MODE_PRIVATE)
    /** The channels he follows, kept so that they are there before YouTube is. */
    var channels by mutableStateOf(memory.getString("channels", null)?.let { Shared.json.decodeFromString<List<Channel>>(it) }.orEmpty())
        private set
    private var channelsAsked: Long? = null

    /** The list of channels is unfolded. */
    private val unfolded = mutableStateOf(memory.getBoolean("channelsShown", true))
    var showsChannels: Boolean
        get() = unfolded.value
        set(new) { unfolded.value = new; memory.edit { putBoolean("channelsShown", new) } }

    private fun keep(found: List<Channel>) { channels = found; memory.edit { putString("channels", Shared.json.encodeToString(found)) } }

    /** Videos in the basket, whose buttons show a tick. */
    var kept = emptyList<String>()
        set(new) { if (field != new) { field = new; if (page.url != null) mark() } }

    /** Videos he has already, or that are on their way. */
    var had = emptyList<String>()
        set(new) { if (field != new) { field = new; if (page.url != null) mark() } }

    /** Playlists being read, whose buttons turn. */
    var beingRead = emptyList<String>()
        set(new) { if (field != new) { field = new; if (page.url != null) mark() } }

    /** The page speaks his language too. */
    fun speak() { if (page.url != null) page.evaluateJavascript("window.otiumPage?.speak(${quoted(Tongue.language)},${Shared.json.encodeToString(Tongue.all)})", null) }

    private fun mark() = page.evaluateJavascript("window.otiumPage?.keep(${Shared.json.encodeToString(kept)},${Shared.json.encodeToString(had)});window.otiumPage?.busy(${Shared.json.encodeToString(beingRead)})", null)

    /** What the page on the screen calls itself. */
    val pageName get() = page.title?.replace(Regex("^\\(\\d+\\)\\s*|\\s-\\sYouTube$"), "")?.ifBlank { null }

    private fun heard(tap: Tap) {
        fun clean(link: String?) = link?.let(Links::find)?.firstOrNull()
        val title = tap.title.ifEmpty { null }
        if (tap.stale) introduce(isStale = true)
        if (tap.menu) onMenu()
        tap.say?.let(onSay)
        clean(tap.link)?.let { link -> onVideo(link, title, tap.after.orEmpty().mapNotNull { one -> clean(one.link)?.let { Film(it, one.title) } }) }
        clean(tap.keep)?.let { onKeep(it, title) }
        clean(tap.list)?.let { onList(it, title) }
        clean(tap.mark)?.let { mark(it, title) }
        tap.marks?.let(::heard)
        tap.about?.let(::heard)
        tap.items?.let { items ->
            val entries = items.mapNotNull { item -> clean(item.link)?.let { Engine.Entry(it, item.title, null, null) } }
            reading?.complete(if (entries.isEmpty()) null else Engine.VideoList(title, entries))
        }
        // Nothing found means that YouTube changed its page sooner than that he left every channel.
        tap.channels?.mapNotNull { one -> clean(one.link)?.let { one.copy(link = it) } }?.takeIf { it.isNotEmpty() }?.let(::keep)
    }

    /** Opens a playlist that only he can see and reads it from the page, down to its end. */
    suspend fun read(list: String): Engine.VideoList? {
        if (!isSignedIn || "/playlist" !in list || reading != null) return null
        val found = CompletableDeferred<Engine.VideoList?>().also { reading = it }
        page.loadUrl(list.replace("www.", "m."))
        return try { withTimeoutOrNull(600_000) { found.await() } } finally { reading = null }
    }

    internal fun signedInForTests() { isTested = true }
    internal fun hearForTests(message: String) = heard(Shared.json.decodeFromString<Tap>(message))

    private fun askPage(what: String) = page.evaluateJavascript("void window.otiumPage.$what()", null)

    private fun arrived(url: Uri) {
        // A page that did not come also "arrives".
        if (failure != null || url.host?.endsWith("youtube.com") != true) return
        speak()
        mark()
        introduce()
    }

    /** The page is given his pass and draws his own things with it. */
    private fun introduce(isStale: Boolean = false) {
        scope.launch {
            var pass = account.access(isStale)
            // One failed request does not make him a stranger.
            for (wait in 1..3) { if (pass != null || !account.isIn) break; delay(wait * 2_000L); pass = account.access() }
            if (pass == null && account.isIn) return@launch
            if (isStale) { if (pass == null) return@launch; channelsAsked = null }
            page.evaluateJavascript("window.otiumPage?.pass(${Shared.json.encodeToString(pass)})", null)
            if (reading != null) askPage("read")
            if (pass != null && marking?.lists == null) askLists()
            if (pass != null && about?.like == null) askAbout()
            val now = SystemClock.elapsedRealtime()
            if (!isSignedIn) {
                if (channels.isNotEmpty()) keep(emptyList())
                channelsAsked = null
            } else if (now - (channelsAsked ?: -HOUR) >= HOUR) {
                channelsAsked = now
                askPage("channels")
            }
        }
    }

    private val page by lazy {
        WebView(place).apply {
            layoutParams = ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)
            settings.javaScriptEnabled = true
            settings.domStorageEnabled = true
            // Chrome's name with ours at the end, as other browsers built on this view do.
            settings.userAgentString = settings.userAgentString.replace("; wv)", ")").replace("Version/4.0 ", "") + " Otium"
            settings.mediaPlaybackRequiresUserGesture = true
            CookieManager.getInstance().setAcceptCookie(true)
            WebViewCompat.addWebMessageListener(this, "otium", setOf("https://*.youtube.com")) { _, message, _, _, _ ->
                heard(Shared.json.decodeFromString<Tap>(message.data.orEmpty()))
            }
            WebViewCompat.addDocumentStartJavaScript(this, app.assets.open("youtube.js").bufferedReader().readText(), setOf("https://*.youtube.com"))
            webViewClient = object : WebViewClient() {
                override fun shouldOverrideUrlLoading(view: WebView, request: WebResourceRequest): Boolean {
                    val url = request.url
                    val link = Links.find(url.toString()).firstOrNull()
                    if (link != null && link == allowed && url.fragment == "otium") return false
                    if (link != null && !Links.isList(link)) { onVideo(link, null, emptyList()); return true }
                    val host = url.host.orEmpty()
                    // YouTube's own buttons for signing in lead to the same place as ours.
                    if (host == "accounts.google.com") { if (!isSignedIn) signIn(); return true }
                    return url.scheme != "https" || (listOf("youtube.com", "google.com", "youtu.be").none { host == it || host.endsWith(".$it") } && ".google." !in host)
                }

                override fun doUpdateVisitedHistory(view: WebView, url: String?, isReload: Boolean) { address = url; canGoBack = view.canGoBack() }
                override fun onPageStarted(view: WebView, url: String?, icon: Bitmap?) { failure = null; address = url; if (url?.endsWith("#otium") != true) view.settings.mediaPlaybackRequiresUserGesture = true }
                override fun onPageFinished(view: WebView, url: String?) {
                    CookieManager.getInstance().flush()
                    url?.let { arrived(Uri.parse(it)) }
                }
                override fun onReceivedError(view: WebView, request: WebResourceRequest, error: WebResourceError) {
                    if (request.isForMainFrame) failure = if (error.errorCode == ERROR_HOST_LOOKUP || error.errorCode == ERROR_CONNECT) tr("No connection.") else error.description.toString()
                }
            }
            webChromeClient = object : WebChromeClient() { override fun onProgressChanged(view: WebView, part: Int) { this@YouTube.progress = part / 100f } }
        }
    }

    /** One page for the life of the app, so he comes back to where he was. */
    fun view(activity: Context): WebView {
        place.baseContext = activity
        (page.parent as? ViewGroup)?.removeView(page)
        return page
    }

    fun start() { if (page.url == null) goHome(); scope.launch { account.prepare() } }
    fun goHome() { page.loadUrl("https://m.youtube.com/") }
    fun goBack() { page.goBack() }
    fun watch(link: String, at: Long) { allowed = link; page.settings.mediaPlaybackRequiresUserGesture = false; page.loadUrl(link.replace("www.", "m.") + "&t=${at / 1000}#otium") }

    fun signIn() {
        val from = place.baseContext
        scope.launch {
            account.signIn(from)?.let { Toast.makeText(from, it, Toast.LENGTH_LONG).show() }
            if (isSignedIn) goHome()
        }
    }
    fun signOut() { account.signOut(); goHome() }
    val isAsking get() = account.isAsking
    private var skipsSignIn by mutableStateOf(memory.getBoolean("skipsSignIn", false))
    /** Until he signs in or says that he does not want to. A video that he sent here comes first. */
    val isWelcoming get() = !isSignedIn && !skipsSignIn && allowed == null
    fun skipSignIn() { skipsSignIn = true; memory.edit { putBoolean("skipsSignIn", true) } }
    fun show(link: String) = page.loadUrl(link.replace("www.", "m."))
    fun reload() { if (page.url == null) goHome() else page.reload() }

    internal fun openForTests(link: String) = page.loadUrl(link)
    internal val historyForTests get() = page.copyBackForwardList().let { list -> List(list.size) { list.getItemAtIndex(it).url } }

    private companion object {
        const val HOUR = 3_600_000L
    }
}

@Composable
fun YouTubeScreen(youTube: YouTube, waiting: Int, openMenu: () -> Unit, onList: (String) -> Unit, onSave: () -> Unit) = Column(Modifier.fillMaxSize().underTheClock()) {
    LaunchedEffect(Unit) { youTube.start() }
    Row(Modifier.fillMaxWidth().padding(horizontal = 4.dp).height(Look.touch), verticalAlignment = Alignment.CenterVertically) {
        RoundButton(R.drawable.ic_menu, tr("Your YouTube"), colors.onBackground, action = openMenu)
        RoundButton(R.drawable.ic_return, tr("Back"), colors.onBackground, enabled = youTube.canGoBack) { youTube.goBack() }
        Spacer(Modifier.weight(1f))
        youTube.list?.let { list ->
            Capsule(colors.surfaceContainer, { onList(list) }, Modifier.padding(end = Look.gap), 40.dp) {
                Row(Modifier.padding(horizontal = Look.edge), Arrangement.spacedBy(8.dp), Alignment.CenterVertically) {
                    Icon(painterResource(R.drawable.ic_save), null, tint = colors.primary)
                    Text(tr("Save all"), style = Look.action, color = colors.onSurface)
                }
            }
        }
        if (waiting > 0) Capsule(colors.primary, onSave, Modifier.padding(end = Look.gap), 40.dp) {
            Text(tr("Save {}", waiting), Modifier.padding(horizontal = Look.edge), style = Look.action, color = colors.onPrimary)
        }
        if (!youTube.isSignedIn && !youTube.isWelcoming) RoundButton(R.drawable.ic_person, tr("Sign in to YouTube"), colors.onBackground) { youTube.signIn() }
    }
    Box(Modifier.fillMaxWidth(if (youTube.progress < 1f) youTube.progress else 0f).height(2.dp).background(colors.primary))
    Box(Modifier.weight(1f)) {
        // Without the clip its error page is white over the whole screen.
        AndroidView(youTube::view, Modifier.fillMaxSize().clipToBounds())
        if (youTube.isWelcoming) Welcome(youTube)
        val context = LocalContext.current
        if (youTube.failure != null) DisposableEffect(Unit) {
            // It loads by itself once there is a connection again. The first call is about the one there is now.
            val phone = context.getSystemService(ConnectivityManager::class.java)
            var isFirst = phone.activeNetwork != null
            val heard = object : ConnectivityManager.NetworkCallback() { override fun onAvailable(network: Network) { if (isFirst) isFirst = false else Handler(Looper.getMainLooper()).postDelayed({ if (youTube.failure != null) youTube.reload() }, 1_500) } }
            phone.registerDefaultNetworkCallback(heard)
            onDispose { phone.unregisterNetworkCallback(heard) }
        }
        youTube.failure?.let {
            Column(Modifier.fillMaxSize().background(colors.background), Arrangement.spacedBy(Look.edge, Alignment.CenterVertically), Alignment.CenterHorizontally) {
                Text(it, style = Look.headline, color = colors.onBackground)
                Capsule(colors.surfaceContainer, youTube::reload, height = Look.touch) { Text(tr("Try again"), Modifier.padding(horizontal = 24.dp), style = Look.action, color = colors.onSurface) }
            }
        }
    }
}
