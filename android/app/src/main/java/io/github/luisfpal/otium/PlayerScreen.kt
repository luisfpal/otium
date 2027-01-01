package io.github.luisfpal.otium

import android.content.pm.ActivityInfo
import android.content.res.Configuration
import android.net.Uri
import androidx.activity.compose.BackHandler
import androidx.activity.compose.LocalActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.animation.AnimatedVisibility
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxScope
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.offset
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.key
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.BiasAlignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalView
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.em
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import androidx.core.view.WindowCompat
import coil3.compose.AsyncImage
import kotlin.math.roundToInt
import kotlinx.coroutines.delay

private val faint = Color.White.copy(alpha = 0.6f)

private enum class Line { Time, Speed, Sleep }

/** Only what is playing. Everything else leaves after a moment. [floating] is the small window over other apps. */
@Composable
fun PlayerScreen(player: Player, floating: Boolean, float: () -> Unit, youTube: YouTube, visit: (String) -> Unit) {
    val now = player.now ?: return
    val isVideo = now.kind == Format.Kind.Video
    val screen = LocalConfiguration.current
    val wide = screen.screenWidthDp > screen.screenHeightDp
    var shows by remember { mutableStateOf(true) }
    var line by remember { mutableStateOf(Line.Time) }
    var touched by remember { mutableLongStateOf(0L) }
    var pulled by remember { mutableFloatStateOf(0f) }
    var showsQueue by remember { mutableStateOf(false) }
    var choosing by remember { mutableStateOf(false) }
    fun touch() { touched++; shows = true }
    // The page of who made it, for a video of YouTube's.
    val maker = now.watched?.let { (now.maker ?: youTube.about?.channel?.let { one -> "https://www.youtube.com/channel/${one.id}" })?.let { link -> { visit("$link/videos") } } }

    BackHandler { player.isOpen = false }
    val activity = LocalActivity.current
    // The way he holds the phone decides again once the player is closed.
    DisposableEffect(Unit) { onDispose { activity?.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED } }
    LaunchedEffect(touched, player.isPlaying, player.isWaiting, player.asks, choosing) {
        if (player.isWaiting || player.asks || choosing) { shows = true; return@LaunchedEffect }
        delay(4_000)
        line = Line.Time
        if (isVideo && player.isPlaying) shows = false
    }
    // The strip with Android's own buttons stays for a song; over a picture nothing does.
    if (!floating) SystemBars(clock = true, buttons = isVideo)
    val window = LocalActivity.current?.window
    DisposableEffect(window) {
        val bars = window?.let { WindowCompat.getInsetsController(it, it.decorView) }
        val were = bars?.isAppearanceLightStatusBars ?: false
        bars?.isAppearanceLightStatusBars = false
        bars?.isAppearanceLightNavigationBars = false
        onDispose { bars?.isAppearanceLightStatusBars = were; bars?.isAppearanceLightNavigationBars = were }
    }

    CompositionLocalProvider(LocalContentColor provides Color.White) {
        Box(
            Modifier.fillMaxSize().offset { IntOffset(0, pulled.roundToInt()) }.background(Color.Black)
                .pointerInput(Unit) { detectTapGestures { if (shows && isVideo && !player.isWaiting) shows = false else touch() } }
                .pointerInput(Unit) {
                    detectVerticalDragGestures(onDragEnd = { if (pulled > 140.dp.toPx()) player.isOpen = false; pulled = 0f }, onDragCancel = { pulled = 0f }) { _, by -> pulled = (pulled + by).coerceAtLeast(0f) }
                },
        ) {
            val frame = if (wide || floating) Modifier.fillMaxSize() else Modifier.align(BiasAlignment(0f, -0.32f)).fillMaxWidth().aspectRatio(16f / 9)
            if (isVideo) Picture(player, frame)
            // The still that YouTube shows, until the first picture arrives.
            if (isVideo && player.isWaiting && (player.time == 0L || player.isAsking) && now.thumbnail != null) AsyncImage(now.thumbnail, null, frame, contentScale = ContentScale.Crop, alpha = 0.5f)
            if (isVideo) player.said?.let { Said(it, frame, lifted = wide && shows && !floating) }
            if (floating) return@Box
            if (!isVideo) Cover(now.thumbnail, now.uri, now.kind, Modifier.align(BiasAlignment(0f, if (wide) -0.7f else -0.36f)).padding(horizontal = 24.dp).then(if (wide) Modifier.height((screen.screenHeightDp * 0.38f).dp) else Modifier.fillMaxWidth().widthIn(max = 560.dp)).aspectRatio(16f / 9).clip(Look.bigShape))
            AnimatedVisibility(shows, Modifier.fillMaxSize(), fadeIn(), fadeOut()) {
                Box(Modifier.fillMaxSize().background(if (wide && isVideo) Color.Black.copy(alpha = 0.5f) else Color.Transparent).safeDrawingPadding()) {
                    Top(player, isVideo, wide, float, maker) { choosing = it }
                    Column(Modifier.align(Alignment.BottomCenter).widthIn(max = 720.dp).padding(horizontal = 24.dp, vertical = Look.gap), Arrangement.spacedBy(if (wide) 0.dp else Look.gap)) {
                        if (!wide || !isVideo) Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(Look.gap), Alignment.CenterVertically) {
                            Column(Modifier.weight(1f)) { Names(now, if (wide) 1 else 2, maker) }
                            if (!wide) now.watched?.let { Follow(youTube, player.store, it, now.title, ::touch) }
                        }
                        now.watched?.let { Thoughts(youTube, player.store, it, now.title, wide, ::touch) }
                        when (line) {
                            Line.Time -> TimeLine(player, ::touch)
                            Line.Speed -> ValueLine(player.speed, Player.SPEEDS, 0.05f, speedName(player.speed), tr("Speed")) { player.playAt(it); touch() }
                            Line.Sleep -> SleepLine(player, wide, ::touch)
                        }
                        Buttons(player, ::touch)
                        Chips(player, line, { line = if (line == it) Line.Time else it; touch() }, ::touch) { showsQueue = true }
                    }
                }
            }
            Middle(player)
        }
    }
    if (showsQueue) QueueSheet(player) { showsQueue = false }
}

private fun speedName(speed: Float) = "%.2f".format(java.util.Locale.ROOT, speed).trimEnd('0').trimEnd('.') + "×"

@Composable
private fun Picture(player: Player, modifier: Modifier) {
    val backend = player.backend ?: return
    val view = LocalView.current
    DisposableEffect(player.isPlaying) {
        view.keepScreenOn = player.isPlaying
        onDispose { view.keepScreenOn = false }
    }
    key(backend) { AndroidView(backend::view, modifier, onRelease = backend::release) }
}

@Composable
private fun BoxScope.Middle(player: Player) {
    val failure = player.failure
    val card = Modifier.align(BiasAlignment(0f, -0.32f)).background(Color.Black.copy(alpha = 0.7f), Look.bigShape).padding(24.dp)
    if (player.asks) Column(card, Arrangement.spacedBy(Look.gap), Alignment.CenterHorizontally) {
        Text(tr("Are you still there?"), style = Look.headline, textAlign = TextAlign.Center)
        Capsule(Color.White, player::play, height = Look.touch) { Text(tr("Keep playing"), Modifier.padding(horizontal = 24.dp), style = Look.action, color = Color.Black) }
    } else if (failure != null) Column(card, Arrangement.spacedBy(Look.gap), Alignment.CenterHorizontally) {
        Text(tr(failure), style = Look.headline, textAlign = TextAlign.Center)
        if (player.now?.id == null) {
            Capsule(Color.White.copy(alpha = 0.18f), player::play, height = Look.touch) { Text(tr("Try again"), Modifier.padding(horizontal = 24.dp), style = Look.action) }
            Capsule(Color.White.copy(alpha = 0.18f), player::watchOnYouTube, height = Look.touch) { Text(tr("Watch on YouTube"), Modifier.padding(horizontal = 24.dp), style = Look.action) }
        }
    } else if (player.isWaiting) CircularProgressIndicator(Modifier.align(BiasAlignment(0f, -0.32f)).size(44.dp), Color.White, Look.ring)
}

@Composable
private fun Top(player: Player, isVideo: Boolean, wide: Boolean, float: () -> Unit, maker: (() -> Unit)?, onMenu: (Boolean) -> Unit) = Row(Modifier.fillMaxWidth().padding(horizontal = 8.dp)) {
    val activity = LocalActivity.current
    val now = player.now
    val sounds = player.choices.filter { it.kind == Choice.Kind.Sound }
    val words = player.choices.filter { it.kind == Choice.Kind.Words }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { it?.let(player::addSubtitles) }
    RoundButton(R.drawable.ic_down, tr("Close")) { player.isOpen = false }
    if (wide && isVideo && now != null) Column(Modifier.weight(1f).align(Alignment.CenterVertically).padding(horizontal = 8.dp)) { Names(now, 1, maker) } else Spacer(Modifier.weight(1f))
    if (isVideo) {
        RoundButton(R.drawable.ic_float, tr("Small window")) { float() }
        if (sounds.size > 1 || words.isNotEmpty() || now?.uri != null) MenuButton(if (words.any { it.isOn }) R.drawable.ic_captions_on else R.drawable.ic_captions, tr("Subtitles and language"), onOpen = onMenu) { close ->
            MenuTitle(tr("Subtitles"))
            if (words.isNotEmpty()) MenuRow(tr("Off"), if (words.none { it.isOn }) colors.primary else colors.onSurface) { close(); player.choose(null, Choice.Kind.Words) }
            words.forEach { MenuRow(it.name, if (it.isOn) colors.primary else colors.onSurface) { close(); player.choose(it.id, Choice.Kind.Words) } }
            if (now?.uri != null) MenuRow(tr("From a file")) { close(); pick.launch(arrayOf("*/*")) }
            if (sounds.size > 1) {
                MenuTitle(tr("Language"))
                sounds.forEach { MenuRow(it.name, if (it.isOn) colors.primary else colors.onSurface) { close(); player.choose(it.id, Choice.Kind.Sound) } }
            }
        }
        RoundButton(R.drawable.ic_full, if (wide) tr("Leave full screen") else tr("Full screen")) {
            activity?.requestedOrientation = if (wide) ActivityInfo.SCREEN_ORIENTATION_PORTRAIT else ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        }
    }
    if (now?.watched != null && !player.isLive) SaveMenu(player, now.watched!!, onMenu)
    // When the next one starts, the menu of this one closes: a tap meant for it must not delete the other.
    now?.id?.let(player.store::item)?.let { key(it.id) { OwnMenu(player.store, it, onMenu) } }
}

/** What he can do with something of his own while it plays. */
@Composable
private fun OwnMenu(store: Store, item: Item, onMenu: (Boolean) -> Unit) {
    var naming by remember { mutableStateOf(false) }
    MenuButton(R.drawable.ic_more, tr("More"), onOpen = onMenu) { close ->
        MenuTitle(tr("Add to playlist"))
        store.playlists.forEach { list ->
            val isIn = item.id in list.items
            MenuRow(list.name, icon = if (isIn) R.drawable.ic_done else R.drawable.ic_playlist) { close(); if (isIn) store.take(item.id, list.id) else store.put(listOf(item.id), list.id) }
        }
        MenuRow(tr("New playlist"), icon = R.drawable.ic_add) { close(); naming = true }
        HorizontalDivider(color = colors.outlineVariant)
        item.link?.let { link -> MenuRow(tr("Share link")) { close(); store.share(link) } }
        MenuRow(tr("Share file")) { close(); store.share(item) }
        HorizontalDivider(color = colors.outlineVariant)
        // Seen and done with. It can be taken back for a moment.
        if (store.isOurs(item)) MenuRow(tr("Delete file"), colors.error, R.drawable.ic_delete) { close(); store.delete(item) }
        else MenuRow(tr("Remove from library"), icon = R.drawable.ic_delete) { close(); store.discard(setOf(item.id), withFiles = false) }
    }
    if (naming) NameDialog(tr("New playlist"), "", tr("Create"), { naming = false }) { store.addPlaylist(it, listOf(item.id)) }
}

/** Saves what he is watching. */
@Composable
private fun SaveMenu(player: Player, link: String, onMenu: (Boolean) -> Unit) {
    val store = player.store
    val saving = store.library.firstOrNull { it.link == link }
    var open by remember { mutableStateOf(false) }
    LaunchedEffect(open) { onMenu(open) }
    Box {
        if (saving?.isUnfinished == true) Box(Modifier.size(Look.touch).clickable(role = Role.Button) { open = true }, Alignment.Center) { Ring(store.progress[saving.id], saving.state == Item.State.Waiting) }
        else RoundButton(if (saving?.uri != null) R.drawable.ic_done else R.drawable.ic_save, tr("Save")) { open = true }
        Menu(open, { open = false }) {
            Format.Kind.entries.forEach { kind ->
                MenuTitle(tr(kind.name))
                store.shared.formats(kind).forEach { MenuRow(it.label) { open = false; store.save(link, player.now?.title, player.now?.channel, it) } }
            }
        }
    }
}

@Composable
private fun TimeLine(player: Player, touch: () -> Unit) {
    var dragged by remember { mutableStateOf<Long?>(null) }
    val time = dragged ?: player.time
    Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(Look.gap)) {
        if (player.isLive) {
            Text(tr("Live"), Modifier.padding(vertical = 15.dp), style = Look.detail, color = Look.night.primary)
        } else {
            Text(clock(time), Modifier.widthIn(min = 40.dp), style = Look.detail, color = faint)
            Slide(if (player.length > 0) time / player.length.toFloat() else 0f, tr("Position"), "${clock(time)} of ${clock(player.length)}", Modifier.weight(1f)) { at, done ->
                touch()
                val to = (at * player.length).toLong()
                dragged = if (done) null else to
                if (done && player.length > 0) player.seek(to)
            }
            Text(if (player.length > 0) "-" + clock(player.length - time) else "", Modifier.widthIn(min = 40.dp), style = Look.detail, color = faint, textAlign = TextAlign.End)
        }
    }
}

/** A time to stop, or the end of what plays. Sideways there is no height to spare, so they share a row. */
@Composable
private fun SleepLine(player: Player, wide: Boolean, touch: () -> Unit) {
    val atEnd = player.sleep == Sleep.EndOfThis
    val time = @Composable { room: Modifier ->
        Box(room.alpha(if (atEnd) 0.4f else 1f)) {
            ValueLine(player.sleepMinutes.toFloat(), 0f..Player.FARTHEST_SLEEP.toFloat(), 5f, if (player.sleepMinutes == 0) tr("Off") else "${player.sleepMinutes} min", tr("Sleep after")) {
                player.sleepAt(if (it < 1) null else Sleep.At(System.currentTimeMillis() + (it * 60_000).toLong()))
                touch()
            }
        }
    }
    val end = @Composable {
        Capsule(if (atEnd) colors.primary else Color.White.copy(alpha = 0.14f), { player.sleepAt(if (atEnd) null else Sleep.EndOfThis); touch() }, Modifier, 44.dp) {
            Text(tr("At the end of this one"), Modifier.padding(horizontal = 20.dp), style = Look.action, color = if (atEnd) colors.onPrimary else Color.White)
        }
    }
    if (wide) Row(Modifier.fillMaxWidth(), Arrangement.spacedBy(16.dp), Alignment.CenterVertically) { time(Modifier.weight(1f)); end() }
    else Column(Modifier.fillMaxWidth().padding(bottom = Look.gap), Arrangement.spacedBy(Look.gap), Alignment.CenterHorizontally) { time(Modifier); end() }
}

/** Follows who made the video. */
@Composable
private fun Follow(youTube: YouTube, store: Store, link: String, title: String?, touch: () -> Unit) {
    val maker = youTube.about?.channel
    if (youTube.isSignedIn && maker == null) return
    val on = maker?.on == true
    Capsule(if (on) Color.White.copy(alpha = 0.16f) else Color.White, {
        touch()
        if (youTube.isSignedIn) { youTube.follow(); if (on && maker != null) store.say(tr("Unsubscribed from {}", maker.title)) { youTube.follow() } } else youTube.mark(link, title)
    }, Modifier.semantics { selected = on }, height = 36.dp) {
        Text(if (on) tr("Subscribed") else tr("Subscribe"), Modifier.padding(horizontal = 14.dp), style = Look.small.copy(fontWeight = FontWeight.SemiBold), color = if (on) Color.White else Color.Black, maxLines = 1)
    }
}

/** What he can do with a video of YouTube's, as under the video there. */
@Composable
private fun Thoughts(youTube: YouTube, store: Store, link: String, title: String?, wide: Boolean, touch: () -> Unit) = Row(Modifier.fillMaxWidth(), if (wide) Arrangement.spacedBy(4.dp) else Arrangement.SpaceBetween, Alignment.CenterVertically) {
    val like = youTube.like
    val lit = Look.night.primary
    fun rate(how: String) { touch(); if (youTube.isSignedIn) youTube.rate(how) else youTube.mark(link, title) }
    if (wide) { Follow(youTube, store, link, title, touch); Spacer(Modifier.weight(1f)) }
    RoundButton(if (like == "LIKE") R.drawable.ic_liked_on else R.drawable.ic_liked, if (like == "LIKE") tr("Take the like back") else tr("Like"), if (like == "LIKE") lit else Color.White) { rate("LIKE") }
    Box(Modifier.rotate(180f)) { RoundButton(if (like == "DISLIKE") R.drawable.ic_liked_on else R.drawable.ic_liked, if (like == "DISLIKE") tr("Take the dislike back") else tr("Dislike"), if (like == "DISLIKE") lit else Color.White) { rate("DISLIKE") } }
    RoundButton(R.drawable.ic_bookmark, tr("Add to a YouTube playlist")) { touch(); youTube.mark(link, title) }
    RoundButton(R.drawable.ic_share, tr("Share")) { store.share(link) }
}

@Composable
private fun Names(now: Now, lines: Int, maker: (() -> Unit)? = null) {
    Text(now.title, style = Look.headline, maxLines = lines, overflow = TextOverflow.Ellipsis)
    now.channel?.let { name ->
        if (maker == null) Text(name, style = Look.detail, color = faint, maxLines = 1, overflow = TextOverflow.Ellipsis)
        else Row(Modifier.heightIn(min = 40.dp).clip(Look.thumbnailShape).clickable(onClickLabel = tr("More from {}", name), role = Role.Button, onClick = maker), verticalAlignment = Alignment.CenterVertically) {
            Text(name, Modifier.weight(1f, fill = false), style = Look.small, color = Color.White.copy(alpha = 0.8f), maxLines = 1, overflow = TextOverflow.Ellipsis)
            Icon(painterResource(R.drawable.ic_expand), null, Modifier.size(20.dp).rotate(-90f), tint = faint)
        }
    }
}

/** The same line, setting a number: minus, the track, plus, and the number where the time was. */
@Composable
private fun ValueLine(value: Float, range: ClosedFloatingPointRange<Float>, step: Float, label: String, name: String, set: (Float) -> Unit) {
    val span = range.endInclusive - range.start
    fun put(new: Float) = set(((new / step).roundToInt() * step).coerceIn(range))
    Row(verticalAlignment = Alignment.CenterVertically) {
        RoundButton(R.drawable.ic_minus, tr("Less")) { put(value - step) }
        Slide((value - range.start) / span, name, label, Modifier.weight(1f)) { at, _ -> put(range.start + at * span) }
        RoundButton(R.drawable.ic_add, tr("More")) { put(value + step) }
        Text(label, Modifier.widthIn(min = 60.dp), style = Look.action, textAlign = TextAlign.End)
    }
}

@Composable
private fun Buttons(player: Player, touch: () -> Unit) = Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween, Alignment.CenterVertically) {
    RoundButton(R.drawable.ic_previous, tr("Previous"), size = 34.dp) { player.previous(); touch() }
    JumpButton(R.drawable.ic_back, tr("Back {} seconds", player.back), player.back) { player.skipBack(); touch() }
    Capsule(Color.White, { player.toggle(); touch() }, Modifier.size(68.dp).semantics { contentDescription = if (player.isOn) tr("Pause") else tr("Play") }, 68.dp) {
        Icon(painterResource(if (player.isOn) R.drawable.ic_pause else R.drawable.ic_play), null, Modifier.size(36.dp), tint = Color.Black)
    }
    JumpButton(R.drawable.ic_forward, tr("Forward {} seconds", player.ahead), player.ahead) { player.skipAhead(); touch() }
    RoundButton(R.drawable.ic_next, tr("Next"), size = 34.dp, enabled = player.hasNext) { player.next(); touch() }
}

/** An arrow around the number of seconds it jumps. */
@Composable
private fun JumpButton(icon: Int, name: String, seconds: Int, jump: () -> Unit) = Box(contentAlignment = Alignment.Center) {
    RoundButton(icon, name, size = 32.dp, action = jump)
    Text("$seconds", Modifier.clearAndSetSemantics {}.offset(y = 1.5.dp), fontSize = with(LocalDensity.current) { 10.5.dp.toSp() }, fontWeight = FontWeight.Bold, lineHeight = 1.em)
}

@Composable
private fun Chips(player: Player, line: Line, turn: (Line) -> Unit, touch: () -> Unit, showQueue: () -> Unit) = Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween) {
    val repeat = player.queue.repeat
    Chip(tr("Speed"), player.speed != 1f || line == Line.Speed, { turn(Line.Speed) }) { Text(speedName(player.speed), style = Look.action, color = it) }
    Chip(listOf(tr("Repeat, off"), tr("Repeat all"), tr("Repeat this one"))[repeat.ordinal], repeat != Repeat.Off, { player.turnRepeat(); touch() }) { Icon(painterResource(if (repeat == Repeat.One) R.drawable.ic_repeat_one else R.drawable.ic_repeat), null, tint = it) }
    Chip(tr("Sleep timer"), player.sleep != null || line == Line.Sleep, { turn(Line.Sleep) }) {
        Icon(painterResource(if (player.sleep == null) R.drawable.ic_sleep else R.drawable.ic_sleep_on), null, tint = it)
        // Counting the minutes needs the clock to be read again now and then.
        if (player.sleep != null) key(player.time / 5_000) { Text(if (player.sleep == Sleep.EndOfThis) tr("End") else "${player.sleepMinutes}", style = Look.action, color = it) }
    }
    if (player.qualities.size > 1) QualityChip(player, touch)
    if (player.films.size > 1 || player.queue.items.any { it != player.queue.now }) Chip(tr("Up next"), false, showQueue) { Icon(painterResource(R.drawable.ic_playlist), null, tint = it) }
}

private fun qualityName(height: Int) = if (height == 2160) "4K" else "${height}p"

/** How sharp the picture is. Alone it follows the connection. */
@Composable
private fun QualityChip(player: Player, touch: () -> Unit) {
    var open by remember { mutableStateOf(false) }
    val quality = player.quality
    Box {
        Chip(tr("Quality"), quality != null, { open = true; touch() }) { Text(quality?.let(::qualityName) ?: tr("Auto"), style = Look.action, color = it) }
        Menu(open, { open = false }) {
            MenuRow(if (quality == null && player.height != null) "Auto (${player.height}p)" else tr("Auto"), if (quality == null) colors.primary else colors.onSurface) { open = false; player.ask(null) }
            player.qualities.forEach { height -> MenuRow(qualityName(height), if (height == quality) colors.primary else colors.onSurface) { open = false; player.ask(height) } }
        }
    }
}

/** The words being said, over the picture. They step up while the buttons are there. */
@Composable
private fun Said(text: String, frame: Modifier, lifted: Boolean) = BoxWithConstraints(frame) {
    Text(
        text, Modifier.align(Alignment.BottomCenter).padding(horizontal = 16.dp).padding(bottom = if (lifted) 172.dp else 8.dp)
            .background(Color.Black.copy(alpha = 0.7f), Look.thumbnailShape).padding(horizontal = 8.dp, vertical = 3.dp),
        style = Look.title.copy(fontSize = (maxWidth.value * 0.026f).coerceIn(if (maxWidth < 300.dp) 9f else 15f, 28f).sp, lineHeight = 1.3.em), color = Color.White, textAlign = TextAlign.Center,
    )
}

@Composable
private fun Chip(name: String, on: Boolean, action: () -> Unit, content: @Composable RowScope.(Color) -> Unit) = Row(
    Modifier.clip(CircleShape).clickable(role = Role.Button, onClick = action).semantics { contentDescription = name }.height(Look.touch).widthIn(min = 64.dp),
    Arrangement.spacedBy(4.dp, Alignment.CenterHorizontally), Alignment.CenterVertically,
) { content(if (on) Look.night.primary else faint) }

/** The videos that play after this one, and whether they do so by themselves. */
@Composable
private fun Films(player: Player) {
    Text(tr("Up next"), Modifier.padding(horizontal = Look.edge), style = Look.headline, color = colors.onBackground)
    SettingSwitch(tr("Play the next video by itself"), null, player.goesOn, player::goOn)
    LazyColumn(state = rememberLazyListState(player.at), contentPadding = PaddingValues(bottom = 56.dp)) {
        itemsIndexed(player.films, key = { _, film -> film.link }) { at, film ->
            val isNow = at == player.at
            Row(Modifier.fillMaxWidth().clickable(role = Role.Button) { player.see(at, opens = true) }.padding(horizontal = Look.edge, vertical = 8.dp), Arrangement.spacedBy(Look.gap), Alignment.CenterVertically) {
                AsyncImage("https://i.ytimg.com/vi/${Links.videoId(film.link)}/mqdefault.jpg", null, Modifier.size(Look.thumbnailWidth, Look.thumbnailHeight).clip(Look.thumbnailShape).background(colors.surfaceContainer), contentScale = ContentScale.Crop)
                Text(film.title.ifEmpty { "YouTube" }, style = Look.title, color = if (isNow) colors.primary else colors.onBackground, maxLines = 2, overflow = TextOverflow.Ellipsis)
            }
        }
    }
}

/** What plays after this. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
private fun QueueSheet(player: Player, close: () -> Unit) = Sheet(close, opensHalf = true) {
    if (player.films.size > 1) return@Sheet Films(player)
    val items = player.queue.items.mapNotNull(player.store::item)
    Row(Modifier.fillMaxWidth().padding(start = Look.edge, end = 4.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
        Text(tr("Up next"), style = Look.headline, color = colors.onBackground)
        RoundButton(R.drawable.ic_shuffle, if (player.queue.isShuffled) tr("Shuffle, on") else tr("Shuffle, off"), if (player.queue.isShuffled) colors.primary else colors.onSurfaceVariant) { player.shuffle(!player.queue.isShuffled) }
    }
    LazyColumn(state = rememberLazyListState(items.indexOfFirst { it.id == player.now?.id }.coerceAtLeast(0))) {
        items(items, key = { it.id }) { ItemRow(it, player.store, player, Modifier.animateItem(), { player.playQueued(it.id) }, menu = null) }
    }
}
