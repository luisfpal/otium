package io.github.luisfpal.otium

import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.selection.selectableGroup
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/** Many links at once: paste, choose picture or sound, get them all. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun AddSheet(store: Store, close: () -> Unit, onPaste: () -> Unit, onSave: () -> Unit) =
    ModalBottomSheet(close, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = colors.background) {
        val ready = store.ready
        // A playlist that was read well speaks through its videos.
        val readings = store.readings.filter { it.result != Reading.Result.Found }
        if (ready.isEmpty() && readings.isEmpty()) {
            Column(Modifier.fillMaxWidth().navigationBarsPadding().padding(horizontal = 40.dp, vertical = 48.dp), Arrangement.spacedBy(24.dp), Alignment.CenterHorizontally) {
                Text(tr("Copy one link, many links or a playlist"), style = Look.headline, color = colors.onBackground, textAlign = TextAlign.Center)
                Capsule(colors.primary, onPaste, Modifier.width(200.dp)) { PasteLabel() }
                store.notice?.let { Text(it, style = Look.detail, color = colors.onSurfaceVariant) }
            }
            return@ModalBottomSheet
        }
        if (ready.size > 1) Row(Modifier.fillMaxWidth().padding(start = Look.edge, end = 4.dp), Arrangement.SpaceBetween, Alignment.CenterVertically) {
            Text(tr("{} to save", ready.size), style = Look.headline, color = colors.onBackground)
            RoundButton(R.drawable.ic_close, tr("Leave out all"), colors.onSurfaceVariant) { store.remove(ready.map { it.id }.toSet()) }
        }
        LazyColumn(Modifier.weight(1f, fill = false)) {
            items(readings, key = { it.link }) { ReadingRow(it, Modifier.animateItem()) { store.read(it.link) } }
            items(ready, key = { it.id }) { ReadyRow(it, store, Modifier.animateItem()) }
        }
        Column(Modifier.navigationBarsPadding().padding(Look.edge), Arrangement.spacedBy(Look.gap)) {
            Row(Modifier.fillMaxWidth(), Arrangement.SpaceBetween, Alignment.CenterVertically) {
                Row(Modifier.clip(CircleShape).background(colors.surfaceContainer).padding(4.dp).selectableGroup()) {
                    Segment(tr("Video"), store.kind == Format.Kind.Video) { store.choose(Format.Kind.Video) }
                    Segment(tr("Sound"), store.kind == Format.Kind.Audio) { store.choose(Format.Kind.Audio) }
                }
                FormatMenu(store.shared.formats(store.kind), store.format, tr("Quality"), store::choose)
            }
            Row(horizontalArrangement = Arrangement.spacedBy(Look.gap)) {
                Capsule(colors.surfaceContainer, onPaste, Modifier.size(Look.button).semantics { contentDescription = tr("Paste more links") }) {
                    Icon(painterResource(R.drawable.ic_paste), null, Modifier.size(20.dp), tint = colors.onSurface)
                }
                Capsule(colors.primary, { if (!store.isReading) { onSave(); close() } }, Modifier.weight(1f).alpha(if (store.isReading) 0.4f else 1f)) {
                    Text(if (ready.size < 2) tr("Save") else tr("Save {}", ready.size), style = Look.action, color = colors.onPrimary)
                }
            }
        }
    }

@Composable
private fun PasteLabel() {
    Icon(painterResource(R.drawable.ic_paste), null, Modifier.size(20.dp), tint = colors.onPrimary)
    Text(tr("Paste"), style = Look.action, color = colors.onPrimary)
}

@Composable
private fun ReadyRow(item: Item, store: Store, modifier: Modifier) = Row(
    modifier.fillMaxWidth().padding(start = Look.edge, end = 4.dp, top = 8.dp, bottom = 8.dp), Arrangement.spacedBy(Look.gap), Alignment.CenterVertically,
) {
    val format = store.shared.format(item.formatId)
    Cover(item.thumbnail, null, item.kind, Modifier.size(Look.thumbnailWidth, Look.thumbnailHeight).clip(Look.thumbnailShape))
    Column(Modifier.weight(1f), Arrangement.spacedBy(2.dp)) {
        Text(item.title ?: item.link.orEmpty().removePrefix("https://www."), style = Look.title, color = colors.onBackground, maxLines = 2, overflow = TextOverflow.Ellipsis)
        item.channel?.let { Text(it, style = Look.detail, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis) }
    }
    FormatMenu(store.shared.formats, format, tr("Format of this one"), { store.choose(it, item.id) }) { store.remove(setOf(item.id)) }
}

@Composable
private fun Segment(text: String, selected: Boolean, choose: () -> Unit) {
    val fill by animateColorAsState(if (selected) colors.surfaceContainerHigh else colors.surfaceContainer)
    Box(
        Modifier.clip(CircleShape).background(fill).selectable(selected, role = Role.RadioButton, onClick = choose).height(40.dp).padding(horizontal = 24.dp), Alignment.Center,
    ) { Text(text, style = Look.action, color = if (selected) colors.onSurface else colors.onSurfaceVariant) }
}

@Composable
private fun FormatMenu(formats: List<Format>, chosen: Format, label: String, choose: (Format) -> Unit, remove: (() -> Unit)? = null) {
    var open by remember { mutableStateOf(false) }
    Box {
        Row(
            Modifier.clip(CircleShape).clickable(role = Role.DropdownList) { open = true }.semantics { contentDescription = "$label, ${chosen.label}" }.height(Look.touch).padding(start = 12.dp, end = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
        ) {
            if (remove != null) Icon(painterResource(if (chosen.kind == Format.Kind.Video) R.drawable.ic_film else R.drawable.ic_song), null, Modifier.padding(end = 6.dp).size(18.dp), tint = colors.primary)
            Text(chosen.label, style = Look.action, color = colors.primary)
            Icon(painterResource(R.drawable.ic_expand), null, Modifier.size(20.dp), tint = colors.primary)
        }
        Menu(open, { open = false }) {
            Format.Kind.entries.forEach { kind ->
                val some = formats.filter { it.kind == kind }
                if (some.isNotEmpty()) MenuTitle(if (kind == Format.Kind.Video) tr("Video") else tr("Only sound"))
                some.forEach { format -> MenuRow(format.label, if (format == chosen) colors.primary else colors.onSurface) { open = false; choose(format) } }
            }
            if (remove != null) {
                HorizontalDivider(color = colors.outlineVariant)
                MenuRow(tr("Leave out")) { open = false; remove() }
            }
        }
    }
}

@Composable
private fun ReadingRow(reading: Reading, modifier: Modifier, again: () -> Unit) = Row(modifier.fillMaxWidth().padding(horizontal = Look.edge, vertical = 8.dp), Arrangement.spacedBy(Look.gap), Alignment.CenterVertically) {
    val failure = reading.result as? Reading.Result.Failed
    Box(Modifier.size(Look.thumbnailWidth, Look.thumbnailHeight).background(colors.surfaceContainer, Look.thumbnailShape), Alignment.Center) {
        if (reading.result == null) CircularProgressIndicator(Modifier.size(24.dp), colors.primary, Look.ring)
        else Icon(painterResource(if (failure != null) R.drawable.ic_close else R.drawable.ic_done), null, tint = if (failure != null) colors.onSurfaceVariant else colors.primary)
    }
    Column(Modifier.weight(1f), Arrangement.spacedBy(2.dp)) {
        Text(reading.title ?: tr("Playlist"), style = Look.title, color = colors.onBackground, maxLines = 2, overflow = TextOverflow.Ellipsis)
        Text(failure?.why?.let { tr(it) } ?: if (reading.result == null) tr("Finding its videos") else tr("You already have all of it"), style = Look.detail, color = colors.onSurfaceVariant)
    }
    if (failure != null) Capsule(colors.surfaceContainer, again, height = Look.touch) { Text(tr("Try again"), Modifier.padding(horizontal = Look.edge), style = Look.action, color = colors.onSurface) }
}
