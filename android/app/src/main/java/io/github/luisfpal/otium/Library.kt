package io.github.luisfpal.otium

import android.content.Context
import androidx.activity.compose.BackHandler
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.ExperimentalFoundationApi
import androidx.compose.foundation.background
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.statusBarsPadding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.itemsIndexed
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.core.content.edit
import io.github.luisfpal.otium.Item.State

private enum class Show(val label: String) { All("All"), Songs("Songs"), Videos("Videos") }
private enum class Order(val label: String) { Newest("Newest"), Title("Title"), Channel("Channel") }

/** Everything he has, or one playlist of it. */
@Composable
fun Library(store: Store, player: Player, listId: String?, openList: (String?) -> Unit, update: AppUpdate, onLinks: () -> Unit) {
    val memory = LocalContext.current.getSharedPreferences("library", Context.MODE_PRIVATE)
    var show by remember { mutableStateOf(Show.entries.firstOrNull { it.name == memory.getString("show", null) } ?: Show.All) }
    var order by remember { mutableStateOf(Order.entries.firstOrNull { it.name == memory.getString("order", null) } ?: Order.Newest) }
    // Held rows. While there are some, a tap picks and the top says what can be done with them.
    var picked by rememberSaveable { mutableStateOf(emptyList<String>()) }
    var search by rememberSaveable { mutableStateOf<String?>(null) }
    var renaming by remember { mutableStateOf<Item?>(null) }
    var renamingList by remember { mutableStateOf<Playlist?>(null) }
    var filling by remember { mutableStateOf<List<String>?>(null) }
    val pick = rememberLauncherForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { files ->
        if (files.isNotEmpty()) store.add(files) { added -> listId?.let { store.put(added.map { it.id }, it) } }
    }

    val list = store.playlists.firstOrNull { it.id == listId }
    val everything = list?.let(store::items) ?: store.library
    // With only songs, or only videos, there is nothing to choose.
    val isMixed = everything.any { it.kind == Format.Kind.Audio } && everything.any { it.kind == Format.Kind.Video }
    val shown = everything
        .filter { !isMixed || show == Show.All || (it.kind == Format.Kind.Audio) == (show == Show.Songs) }
        .filter { search.isNullOrBlank() || "${it.title} ${it.channel}".contains(search!!, ignoreCase = true) }
        .let { items ->
            when (if (list == null) order else Order.Newest) {
                Order.Newest -> items
                Order.Title -> items.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.title.orEmpty() })
                Order.Channel -> items.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.channel ?: "\uFFFF" })
            }
        }
    val byChannel = list == null && order == Order.Channel
    val chosen = shown.filter { it.id in picked }
    fun turn(id: String) { picked = if (id in picked) picked - id else picked + id }
    LaunchedEffect(listId) { picked = emptyList() }
    LaunchedEffect(shown.map { it.id }) { picked = picked.filter { id -> shown.any { it.id == id } } }

    BackHandler(search != null) { search = null }
    BackHandler(picked.isNotEmpty()) { picked = emptyList() }

    Column(Modifier.fillMaxSize().statusBarsPadding()) {
        Row(Modifier.fillMaxWidth().padding(start = if (list == null) Look.edge else 4.dp, end = 4.dp).height(64.dp), verticalAlignment = Alignment.CenterVertically) {
            if (picked.isNotEmpty()) {
                RoundButton(R.drawable.ic_close, "Stop picking") { picked = emptyList() }
                Text("${chosen.size}", Modifier.weight(1f).padding(start = 4.dp), style = Look.headline, color = colors.onBackground)
                if (chosen.any { it.uri != null }) RoundButton(R.drawable.ic_playlist, "Play next") { player.playNext(chosen); picked = emptyList() }
                MenuButton(R.drawable.ic_list_add, "Add to playlist") { close ->
                    MenuTitle("Add to playlist")
                    store.playlists.filter { it.id != listId }.forEach { MenuRow(it.name, icon = R.drawable.ic_playlist) { close(); store.put(chosen.map { one -> one.id }, it.id); picked = emptyList() } }
                    MenuRow("New playlist", icon = R.drawable.ic_add) { close(); filling = chosen.map { it.id }; picked = emptyList() }
                }
                MenuButton(R.drawable.ic_delete, "Delete") { close ->
                    if (list != null) MenuRow("Take out of playlist") { close(); chosen.forEach { store.take(it.id, list.id) }; picked = emptyList() }
                    MenuRow("Remove from library") { close(); store.discard(picked.toSet(), withFiles = false); picked = emptyList() }
                    if (chosen.any(store::isOurs)) MenuRow(if (chosen.size == 1) "Delete file" else "Delete files", colors.error) { close(); store.discard(picked.toSet(), withFiles = true); picked = emptyList() }
                }
                return@Row
            }
            if (list != null) RoundButton(R.drawable.ic_return, "Back") { openList(null) }
            if (search != null) {
                val focus = remember { FocusRequester() }
                BasicTextField(search!!, { search = it }, Modifier.weight(1f).padding(vertical = 8.dp).focusRequester(focus), textStyle = Look.headline.copy(color = colors.onBackground), singleLine = true, cursorBrush = SolidColor(colors.primary))
                LaunchedEffect(Unit) { focus.requestFocus() }
                RoundButton(R.drawable.ic_close, "Close search") { search = null }
                return@Row
            }
            if (list != null) Text(list.name, Modifier.weight(1f), style = Look.large, color = colors.onBackground, maxLines = 1, overflow = TextOverflow.Ellipsis)
            else Column(Modifier.weight(1f)) {
                Text("Library", style = Look.large, color = colors.onBackground, maxLines = 1)
                // Which Otium this is, and whether there is a newer one. A tap looks at once.
                Text(
                    if (update.ready == null && update.coming == null) "Otium ${update.installed} · ${update.says}" else "Otium ${update.installed}",
                    Modifier.clip(Look.badgeShape).clickable(onClickLabel = "Check for a newer version", role = Role.Button, onClick = update::lookNow),
                    style = Look.detail, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis,
                )
            }
            if (everything.isNotEmpty()) {
                RoundButton(R.drawable.ic_search, "Search") { search = "" }
                if (list == null) MenuButton(R.drawable.ic_filter, "Order") { close ->
                    Order.entries.forEach { MenuRow(it.label, if (it == order) colors.primary else colors.onSurface) { close(); order = it; memory.edit { putString("order", it.name) } } }
                }
            }
            if (list != null) MenuButton(R.drawable.ic_more, "Playlist") { close ->
                MenuRow("Rename playlist") { close(); renamingList = list }
                MenuRow("Delete playlist", colors.error) { close(); openList(null); store.removePlaylist(list.id) }
            } else MenuButton(R.drawable.ic_add, "Add") { close ->
                MenuRow("YouTube links", icon = R.drawable.ic_youtube) { close(); onLinks() }
                MenuRow("Files on this phone", icon = R.drawable.ic_song) { close(); pick.launch(arrayOf("audio/*", "video/*", "application/ogg", "application/octet-stream")) }
                MenuRow("New playlist", icon = R.drawable.ic_playlist) { close(); filling = emptyList() }
            }
        }
        NewVersion(update)
        if (everything.isEmpty() && (list != null || store.playlists.isEmpty())) return@Column Empty(list != null, onLinks)
        LazyColumn(Modifier.fillMaxSize(), contentPadding = PaddingValues(bottom = Look.gap)) {
            if (list == null && search == null && store.playlists.isNotEmpty()) item(key = "playlists") {
                LazyRow(contentPadding = PaddingValues(start = Look.edge, end = Look.edge, bottom = Look.gap), horizontalArrangement = Arrangement.spacedBy(Look.gap)) {
                    items(store.playlists, key = { it.id }) { one ->
                        Tile(one, store, { openList(one.id) }) { close ->
                            MenuRow("Rename playlist") { close(); renamingList = one }
                            MenuRow("Delete playlist", colors.error) { close(); store.removePlaylist(one.id) }
                        }
                    }
                }
            }
            if (isMixed) item(key = "show") {
                Row(Modifier.fillMaxWidth().padding(start = Look.edge, end = 4.dp, bottom = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    Row(Modifier.weight(1f).selectableGroup().horizontalScroll(rememberScrollState()), Arrangement.spacedBy(8.dp)) {
                        Show.entries.forEach { one -> Segment(one.label, one == show) { show = one; memory.edit { putString("show", one.name) } } }
                    }
                    if (shown.count { it.uri != null } > 1) {
                        RoundButton(R.drawable.ic_shuffle, "Shuffle", colors.primary) { player.playAll(shown, shuffled = true) }
                        RoundButton(R.drawable.ic_play, "Play all", colors.primary, 28.dp) { player.playAll(shown) }
                    }
                }
            }
            else if (shown.count { it.uri != null } > 1) item(key = "play") {
                Row(Modifier.padding(horizontal = Look.edge, vertical = Look.gap), Arrangement.spacedBy(Look.gap)) {
                    PlayAll(R.drawable.ic_play, "Play") { player.playAll(shown) }
                    PlayAll(R.drawable.ic_shuffle, "Shuffle") { player.playAll(shown, shuffled = true) }
                }
            }
            itemsIndexed(shown, key = { _, item -> item.id }) { at, item ->
                if (byChannel && item.channel != shown.getOrNull(at - 1)?.channel || byChannel && at == 0) Text(
                    item.channel ?: "Others", Modifier.padding(start = Look.edge, end = Look.edge, top = 20.dp, bottom = 4.dp).semantics { heading() },
                    style = Look.action, color = colors.onBackground, maxLines = 1, overflow = TextOverflow.Ellipsis,
                )
                ItemRow(item, store, player, Modifier.animateItem(), namesChannel = !byChannel, isPicked = if (picked.isEmpty()) null else item.id in picked, hold = { turn(item.id) }, act = {
                    if (picked.isNotEmpty()) return@ItemRow turn(item.id)
                    when (item.state) {
                        is State.Saved -> if (player.now?.id == item.id) player.show() else player.play(item, shown)
                        is State.Failed -> store.download(item.id)
                        else -> Unit
                    }
                }) { close ->
                    if (item.uri != null) MenuRow("Play next") { close(); player.playNext(listOf(item)) }
                    MenuRow("Rename") { close(); renaming = item }
                    MenuTitle("Add to playlist")
                    store.playlists.filter { it.id != listId }.forEach { MenuRow(it.name, icon = R.drawable.ic_playlist) { close(); store.put(listOf(item.id), it.id) } }
                    MenuRow("New playlist", icon = R.drawable.ic_add) { close(); filling = listOf(item.id) }
                    HorizontalDivider(color = colors.outlineVariant)
                    if (list != null) {
                        if (list.items.first() != item.id) MenuRow("Move up") { close(); store.move(item.id, list.id, -1) }
                        if (list.items.last() != item.id) MenuRow("Move down") { close(); store.move(item.id, list.id, 1) }
                        MenuRow("Take out of playlist") { close(); store.take(item.id, list.id) }
                    }
                    item.link?.let { link -> MenuRow("Share link") { close(); store.share(link) } }
                    if (item.uri != null) MenuRow("Share file") { close(); store.share(item) }
                    MenuRow("Remove from library") { close(); store.discard(setOf(item.id), withFiles = false) }
                    if (store.isOurs(item)) MenuRow("Delete file", colors.error) { close(); store.delete(item) }
                }
            }
        }
    }

    renaming?.let { item -> NameDialog("Rename", item.title.orEmpty(), "Rename", { renaming = null }) { store.rename(item.id, it) } }
    renamingList?.let { old -> NameDialog("Rename playlist", old.name, "Rename", { renamingList = null }) { store.renamePlaylist(old.id, it) } }
    filling?.let { ids -> NameDialog("New playlist", "", "Create", { filling = null }) { store.addPlaylist(it, ids) } }
}

@Composable
private fun Empty(inList: Boolean, add: () -> Unit) = Column(
    Modifier.fillMaxSize().padding(horizontal = 40.dp), Arrangement.spacedBy(Look.edge, Alignment.CenterVertically), Alignment.CenterHorizontally,
) {
    Icon(painterResource(R.drawable.ic_mark), null, Modifier.size(56.dp), tint = colors.primary)
    Text(if (inList) "Add items from the library" else "Your songs and videos, offline", style = Look.headline, color = colors.onBackground, textAlign = TextAlign.Center)
    if (!inList) Capsule(colors.primary, add, Modifier.width(160.dp)) { Text("Add", style = Look.action, color = colors.onPrimary) }
}

/** One of the few ways to see the list, all in sight. */
@Composable
private fun Segment(text: String, on: Boolean, choose: () -> Unit) = Box(Modifier.height(Look.touch).selectable(on, role = Role.Tab, onClick = choose, interactionSource = null, indication = null), Alignment.Center) {
    Text(text, Modifier.clip(CircleShape).background(if (on) colors.primary else colors.surfaceContainer).padding(horizontal = 16.dp, vertical = 7.dp), style = Look.small, color = if (on) colors.onPrimary else colors.onSurface)
}

@Composable
private fun PlayAll(icon: Int, text: String, action: () -> Unit) = Capsule(colors.surfaceContainer, action, Modifier.width(132.dp), Look.touch) {
    Icon(painterResource(icon), null, Modifier.size(20.dp), tint = colors.primary)
    Text(text, style = Look.action, color = colors.onSurface)
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
private fun Tile(list: Playlist, store: Store, open: () -> Unit, menu: @Composable (close: () -> Unit) -> Unit) = Box {
    var isAsked by remember { mutableStateOf(false) }
    val first = store.items(list).firstOrNull()
    Column(
        Modifier.width(144.dp).clip(Look.thumbnailShape).combinedClickable(role = Role.Button, onLongClickLabel = "Rename or delete", onLongClick = { isAsked = true }, onClick = open),
        Arrangement.spacedBy(6.dp),
    ) {
        Cover(first?.thumbnail, first?.uri, first?.kind ?: Format.Kind.Audio, Modifier.size(144.dp, 81.dp).clip(Look.thumbnailShape))
        Text(list.name, style = Look.title, color = colors.onBackground, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }
    Menu(isAsked, { isAsked = false }) { menu { isAsked = false } }
}

@OptIn(ExperimentalFoundationApi::class)
@Composable
fun ItemRow(item: Item, store: Store, player: Player, modifier: Modifier, act: () -> Unit, namesChannel: Boolean = true, isPicked: Boolean? = null, hold: () -> Unit = {}, menu: (@Composable (close: () -> Unit) -> Unit)?) {
    var open by remember { mutableStateOf(false) }
    val isNow = player.now?.id == item.id
    val state = item.state
    Row(
        modifier.fillMaxWidth().background(if (isPicked == true) colors.surfaceContainer else Color.Transparent)
            .then(if (isPicked == null) Modifier else Modifier.semantics { selected = isPicked })
            .combinedClickable(onLongClickLabel = "Pick", onLongClick = hold, onClick = act).padding(start = Look.edge, end = 4.dp, top = 8.dp, bottom = 8.dp),
        Arrangement.spacedBy(Look.gap), Alignment.CenterVertically,
    ) {
        Box(Modifier.size(Look.thumbnailWidth, Look.thumbnailHeight).clip(Look.thumbnailShape)) {
            Cover(item.thumbnail, item.uri, item.kind, Modifier.fillMaxSize())
            if (isPicked == true) Box(Modifier.fillMaxSize().background(colors.primary.copy(alpha = 0.85f)), Alignment.Center) { Icon(painterResource(R.drawable.ic_done), "Picked", tint = colors.onPrimary) }
            else if (isNow) Box(Modifier.fillMaxSize().background(Color.Black.copy(alpha = 0.45f)), Alignment.Center) { Icon(painterResource(if (player.isPlaying) R.drawable.ic_wave else R.drawable.ic_pause), "Playing", tint = Color.White) }
            item.seconds?.let { seconds ->
                Row(Modifier.align(Alignment.BottomEnd).padding(4.dp).background(Look.overPicture, Look.badgeShape).padding(horizontal = 4.dp), verticalAlignment = Alignment.CenterVertically) {
                    if (item.kind == Format.Kind.Audio) Icon(painterResource(R.drawable.ic_song), "Song", Modifier.size(12.dp), tint = Color.White)
                    Text(clock(seconds * 1000L), style = Look.badge, color = Color.White)
                }
                if (item.position > 0) Box(Modifier.align(Alignment.BottomStart).fillMaxWidth((item.position / (seconds * 1000f)).coerceIn(0f, 1f)).height(3.dp).background(colors.primary))
            }
        }
        Column(Modifier.weight(1f), Arrangement.spacedBy(2.dp)) {
            Text(item.title ?: item.link.orEmpty().removePrefix("https://www."), style = Look.title, color = if (isNow) colors.primary else colors.onBackground, maxLines = 2, overflow = TextOverflow.Ellipsis)
            val detail = if (state is State.Saved && !namesChannel) "" else detail(item, store)
            if (detail.isNotEmpty()) Text(detail, style = Look.detail, color = colors.onSurfaceVariant, maxLines = 2, overflow = TextOverflow.Ellipsis)
        }
        if (isPicked == null) Box {
            when (state) {
                State.Waiting, State.Saving -> StopButton(store.progress[item.id], state == State.Waiting) { store.stop(item.id) }
                is State.Failed -> Row {
                    RoundButton(R.drawable.ic_retry, "Try again", colors.primary) { store.download(item.id) }
                    if (menu != null) RoundButton(R.drawable.ic_more, "More", colors.onSurfaceVariant) { open = true }
                }
                else -> if (menu != null) RoundButton(R.drawable.ic_more, "More", colors.onSurfaceVariant) { open = true }
            }
            if (menu != null) Menu(open, { open = false }) { menu { open = false } }
        }
    }
}

private fun detail(item: Item, store: Store): String {
    val format = if (item.formatId.isEmpty()) null else store.shared.format(item.formatId).label
    return when (val state = item.state) {
        is State.Failed -> state.message
        State.Waiting -> "Waiting · $format"
        State.Saving -> (store.progress[item.id]?.let { "${(it * 100).toInt()}%" } ?: "Starting") + " · $format"
        else -> item.channel.orEmpty()
    }
}

/** What happens with the newer version, from its first byte. It also goes in by itself when he leaves the app: the button is for him who does not want to wait. */
@Composable
private fun NewVersion(update: AppUpdate) {
    val coming = update.coming
    val version = coming?.version ?: update.ready ?: return
    val canInstall = coming == null && !update.isInstalling
    Row(
        Modifier.padding(start = Look.edge, end = Look.edge, bottom = Look.gap).fillMaxWidth().heightIn(min = 64.dp).clip(Look.bigShape).background(colors.surfaceContainer)
            .clickable(enabled = canInstall, role = Role.Button) { update.install(isAsked = true) }.padding(horizontal = Look.edge, vertical = 10.dp),
        Arrangement.spacedBy(Look.gap), Alignment.CenterVertically,
    ) {
        if (canInstall) Icon(painterResource(R.drawable.ic_save), null, tint = colors.primary) else Ring(coming?.part, track = colors.onSurface.copy(alpha = 0.12f))
        Column(Modifier.weight(1f)) {
            Text(if (coming != null) "Getting Otium $version" else if (update.isInstalling) "Updating to $version" else "Otium $version is here", style = Look.title, color = colors.onSurface)
            if (update.isInstalling) Text("Otium closes for a moment", style = Look.detail, color = colors.onSurfaceVariant)
        }
        if (coming != null) Text("${(coming.part * 100).toInt()}%", style = Look.action, color = colors.onSurfaceVariant)
        else if (canInstall) Text("Update", style = Look.action, color = colors.primary)
    }
}
