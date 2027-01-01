package io.github.luisfpal.otium

import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.core.spring
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.slideInVertically
import androidx.compose.animation.slideOutVertically
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DrawerValue
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.ModalDrawerSheet
import androidx.compose.material3.ModalNavigationDrawer
import androidx.compose.material3.Text
import androidx.compose.material3.rememberDrawerState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.launch

/** The whole app: two places, a bar that follows him, and the player over everything. */
@Composable
fun Root(app: OtiumApp, floating: Boolean, float: () -> Unit, onLinks: () -> Unit, onPaste: () -> Unit, onSave: () -> Unit) {
    val store = app.store
    val player = app.player
    if (floating && player.now != null) return PlayerScreen(player, true, float, app.youTube) {}
    var onYouTube by rememberSaveable { mutableStateOf(false) }
    var list by rememberSaveable { mutableStateOf<String?>(null) }
    var showsSettings by rememberSaveable { mutableStateOf(false) }
    LaunchedEffect(onYouTube) { if (onYouTube) store.engine.wake() }
    LaunchedEffect(player.now, player.isOpen, app.youTube.isSignedIn) { if (player.isOpen) app.youTube.lookAt(player.now?.watched) }
    LaunchedEffect(player) { app.youTube.onSay = store::say; player.onPage = { link, at -> onYouTube = true; app.youTube.watch(link, at) } }
    BackHandler(onYouTube || list != null) {
        if (onYouTube && app.youTube.canGoBack) app.youTube.goBack() else if (onYouTube) onYouTube = false else list = null
    }

    if (!player.isOpen || player.now == null) SystemBars(clock = player.hidesClock)
    val menu = rememberDrawerState(DrawerValue.Closed)
    val scope = rememberCoroutineScope()
    LaunchedEffect(menu) { app.youTube.onMenu = { scope.launch { menu.open() } } }
    fun closeMenu() { scope.launch { menu.close() } }
    BackHandler(menu.isOpen, ::closeMenu)

    // The page itself knows a swipe for the menu from one that moves its own rows.
    CompositionLocalProvider(LocalContentColor provides colors.onBackground) { ModalNavigationDrawer(
        { ModalDrawerSheet(Modifier.width(304.dp), drawerContainerColor = colors.background) { YouTubeMenu(app.youTube, store, ::closeMenu) } }, drawerState = menu, gesturesEnabled = menu.isOpen,
    ) { Box(Modifier.fillMaxSize().background(colors.background)) {
        // Under the open player nothing is there for a screen reader either.
        Column(Modifier.fillMaxSize().then(if (player.isOpen) Modifier.clearAndSetSemantics {} else Modifier)) {
            Box(Modifier.weight(1f)) {
                if (onYouTube) {
                    val kept = store.picked.mapNotNull { it.link?.let(Links::videoId) }
                    LaunchedEffect(kept) { app.youTube.kept = kept }
                    val had = store.library.filter { it.state !is Item.State.Failed }.mapNotNull { it.link?.let(Links::videoId) }
                    LaunchedEffect(had) { app.youTube.had = had }
                    val beingRead = store.readings.filter { it.result == null }.mapNotNull { Uri.parse(it.link).getQueryParameter("list") }
                    LaunchedEffect(beingRead) { app.youTube.beingRead = beingRead }
                    YouTubeScreen(app.youTube, store.picked.size, { scope.launch { menu.open() } }, { store.add(it, app.youTube.pageName); app.isAdding = true }) { app.isAdding = true }
                }
                else Library(store, player, list, { list = it }, app.update, { showsSettings = true }, onLinks)
            }
            if (player.now != null) NowBar(player)
            Row(Modifier.fillMaxWidth().navigationBarsPadding().height(56.dp)) {
                Place(R.drawable.ic_library, tr("Library"), !onYouTube, Modifier.weight(1f)) { if (!onYouTube) list = null; onYouTube = false }
                Place(R.drawable.ic_youtube, "YouTube", onYouTube, Modifier.weight(1f)) { if (onYouTube) app.youTube.goHome(); onYouTube = true }
            }
        }
        AnimatedVisibility(player.isOpen && player.now != null, enter = slideInVertically(spring(stiffness = 400f)) { it }, exit = slideOutVertically(spring(stiffness = 400f)) { it }) {
            PlayerScreen(player, false, float, app.youTube) { player.isOpen = false; onYouTube = true; app.youTube.show(it) }
        }
        if (player.isOpen) Notice(store.notice, store.undo, Modifier.align(Alignment.TopCenter).underTheClock())
        else Notice(store.notice, store.undo, Modifier.align(Alignment.BottomCenter).navigationBarsPadding().padding(bottom = if (player.now == null) 56.dp else 120.dp))
    } } }
    CompositionLocalProvider(LocalHidesClock provides player.hidesClock) {
        MarkSheet(app.youTube)
        if (showsSettings) Settings(player, app.update, app.youTube::speak) { showsSettings = false }
        if (app.isAdding) AddSheet(store, { app.isAdding = false; store.endChoosing() }, onPaste, onSave)
    }
}

@Composable
private fun Place(icon: Int, name: String, on: Boolean, modifier: Modifier, go: () -> Unit) = Column(
    modifier.fillMaxSize().selectable(on, role = Role.Tab, onClick = go), Arrangement.Center, Alignment.CenterHorizontally,
) {
    val color = if (on) colors.primary else colors.onSurfaceVariant
    Icon(painterResource(icon), null, tint = color)
    Text(name, style = Look.badge, color = color)
}

/** What is playing, wherever he is in the app. */
@Composable
private fun NowBar(player: Player) {
    val now = player.now ?: return
    Box(Modifier.padding(horizontal = 8.dp).clip(Look.bigShape).background(colors.surfaceContainer).clickable(onClickLabel = tr("Open the player"), onClick = player::show)) {
        Row(Modifier.fillMaxWidth().height(64.dp).padding(start = 8.dp, end = 4.dp), Arrangement.spacedBy(Look.gap), Alignment.CenterVertically) {
            Cover(now.thumbnail, now.uri, now.kind, Modifier.size(78.dp, 44.dp).clip(Look.thumbnailShape))
            Column(Modifier.weight(1f)) {
                Text(now.title.ifEmpty { "YouTube" }, style = Look.small, color = colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
                now.channel?.let { Text(it, style = Look.detail, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis) }
            }
            if (player.isWaiting) Box(Modifier.size(Look.touch), Alignment.Center) { CircularProgressIndicator(Modifier.size(22.dp), colors.primary, Look.ring) }
            else RoundButton(if (player.isPlaying) R.drawable.ic_pause else R.drawable.ic_play, if (player.isPlaying) tr("Pause") else tr("Play"), colors.onSurface, 28.dp) { player.toggle() }
            // Next is one tap away and on the lock screen. The title needs the room more.
            RoundButton(R.drawable.ic_close, tr("Close the player"), colors.onSurfaceVariant) { player.stop() }
        }
        if (player.length > 0) Box(Modifier.align(Alignment.BottomStart).padding(start = 20.dp, end = 20.dp, bottom = 2.dp).fillMaxWidth().height(2.dp).background(colors.onSurface.copy(alpha = 0.12f), CircleShape)) {
            Box(Modifier.fillMaxWidth((player.time / player.length.toFloat()).coerceIn(0f, 1f)).height(2.dp).background(colors.primary, CircleShape))
        }
    }
}

/** One sentence that leaves by itself. */
@Composable
private fun Notice(text: String?, undo: (() -> Unit)?, modifier: Modifier) {
    var last by remember { mutableStateOf("") }
    var canUndo by remember { mutableStateOf(false) }
    if (text != null) { last = text; canUndo = undo != null }
    AnimatedVisibility(text != null, modifier.padding(Look.gap), fadeIn(), fadeOut()) {
        Row(Modifier.clip(Look.menuShape).background(colors.surfaceContainerHigh).padding(start = 16.dp, end = if (canUndo) 4.dp else 16.dp), verticalAlignment = Alignment.CenterVertically) {
            Text(last, Modifier.weight(1f, fill = false).padding(vertical = 10.dp), style = Look.detail, color = colors.onSurface, maxLines = 3, overflow = TextOverflow.Ellipsis)
            if (canUndo) Box(Modifier.height(Look.touch).clip(CircleShape).clickable(role = Role.Button) { undo?.invoke() }.padding(horizontal = 14.dp), Alignment.Center) { Text(tr("Undo"), style = Look.action, color = colors.primary) }
        }
    }
}
