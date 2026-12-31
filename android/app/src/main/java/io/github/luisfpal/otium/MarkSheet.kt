package io.github.luisfpal.otium

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.clickable
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.ExperimentalMaterial3Api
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
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp

/** Likes a video and puts it in his playlists on YouTube. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MarkSheet(youTube: YouTube) {
    val now = youTube.marking ?: return
    var naming by remember { mutableStateOf(false) }
    ModalBottomSheet(youTube::closeMarks, sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true), containerColor = colors.background) {
        Column(Modifier.fillMaxWidth().padding(horizontal = Look.edge).padding(bottom = Look.gap)) {
            Text(tr("Add to a playlist"), style = Look.headline, color = colors.onBackground)
            now.title?.let { Text(it, style = Look.detail, color = colors.onSurfaceVariant, maxLines = 1, overflow = TextOverflow.Ellipsis) }
        }
        val lists = now.lists
        now.problem?.let { Text(it, Modifier.fillMaxWidth().padding(horizontal = Look.edge, vertical = Look.gap), style = Look.small, color = colors.error) }
        when {
            !youTube.isSignedIn -> Column(Modifier.fillMaxWidth().navigationBarsPadding().padding(24.dp), Arrangement.spacedBy(Look.edge), Alignment.CenterHorizontally) {
                Text(tr("Sign in to like videos and fill your YouTube playlists."), style = Look.title, color = colors.onSurfaceVariant, textAlign = TextAlign.Center)
                Capsule(colors.primary, youTube::signIn) { Text(if (youTube.isAsking) tr("Waiting for Google…") else tr("Continue with Google"), Modifier.padding(horizontal = 24.dp), style = Look.action, color = colors.onPrimary) }
            }
            lists == null -> Box(Modifier.fillMaxWidth().navigationBarsPadding().height(160.dp), Alignment.Center) {
                if (now.problem == null) CircularProgressIndicator(Modifier.size(28.dp), colors.primary, Look.ring)
                else Capsule(colors.surfaceContainer, youTube::askLists, height = Look.touch) { Text(tr("Try again"), Modifier.padding(horizontal = 24.dp), style = Look.action, color = colors.onSurface) }
            }
            else -> Column(Modifier.navigationBarsPadding()) { LazyColumn(Modifier.weight(1f, fill = false)) {
                items(lists, key = { it.id }) { one ->
                    MarkRow(one.title, when (one.id) { "LL" -> R.drawable.ic_liked; "WL" -> R.drawable.ic_later; else -> R.drawable.ic_playlist }, Modifier.toggleable(one.on, role = Role.Checkbox) { youTube.put(one) }) {
                        if (one.on) Icon(painterResource(R.drawable.ic_done), null, tint = colors.primary)
                    }
                }
            }
                // Always in reach, however many lists he has.
                Capsule(colors.surfaceContainer, { if (!now.isMaking) naming = true }, Modifier.fillMaxWidth().padding(horizontal = Look.edge, vertical = Look.gap)) {
                    if (now.isMaking) CircularProgressIndicator(Modifier.size(22.dp), colors.primary, Look.ring) else Icon(painterResource(R.drawable.ic_add), null, tint = colors.onSurface)
                    Text(tr("New playlist"), style = Look.action, color = colors.onSurface)
                }
            }
        }
    }
    if (naming) NameDialog(tr("New playlist"), "", tr("Create"), { naming = false }, youTube::make)
}

@Composable
private fun MarkRow(name: String, icon: Int, modifier: Modifier, end: @Composable () -> Unit) = Row(
    modifier.fillMaxWidth().heightIn(min = 56.dp).padding(horizontal = Look.edge), Arrangement.spacedBy(Look.edge), Alignment.CenterVertically,
) {
    Icon(painterResource(icon), null, tint = colors.onSurfaceVariant)
    Text(name, Modifier.weight(1f), style = Look.title, color = colors.onBackground, maxLines = 1, overflow = TextOverflow.Ellipsis)
    end()
}
