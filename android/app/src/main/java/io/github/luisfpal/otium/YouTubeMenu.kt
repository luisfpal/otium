package io.github.luisfpal.otium

import androidx.annotation.DrawableRes
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.combinedClickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import coil3.compose.AsyncImage

private class HisPlace(val name: String, @param:DrawableRes val icon: Int, address: String) { val link = "https://www.youtube.com/$address" }

private val hisPlaces = listOf(
    HisPlace("Subscriptions", R.drawable.ic_subscriptions, "feed/subscriptions"), HisPlace("Playlists", R.drawable.ic_playlist, "feed/playlists"),
    HisPlace("Watch later", R.drawable.ic_later, "playlist?list=WL"), HisPlace("Liked videos", R.drawable.ic_liked, "playlist?list=LL"), HisPlace("History", R.drawable.ic_history, "feed/history"),
)

/** His places on YouTube and the channels he follows, behind the button at the left. */
@Composable
fun YouTubeMenu(youTube: YouTube, store: Store, close: () -> Unit) = LazyColumn(Modifier.fillMaxWidth(), contentPadding = PaddingValues(horizontal = Look.gap, vertical = Look.edge)) {
    item { Line(tr("Home"), R.drawable.ic_home) { close(); youTube.goHome() } }
    if (!youTube.isSignedIn) {
        item { Line(tr("Sign in to YouTube"), R.drawable.ic_person) { close(); youTube.signIn() } }
    } else {
        items(hisPlaces) { place -> Line(tr(place.name), place.icon) { close(); youTube.show(place.link) } }
        if (youTube.channels.isNotEmpty()) item {
            Row(
                Modifier.padding(top = Look.gap).fillMaxWidth().height(Look.touch).clip(Look.thumbnailShape)
                    .clickable(onClickLabel = if (youTube.showsChannels) tr("Fold") else tr("Unfold"), role = Role.Button) { youTube.showsChannels = !youTube.showsChannels }.padding(horizontal = Look.gap),
                Arrangement.spacedBy(4.dp), Alignment.CenterVertically,
            ) {
                Text(tr("Channels"), Modifier.semantics { heading() }, style = Look.small, color = colors.onSurfaceVariant)
                Icon(painterResource(R.drawable.ic_expand), null, Modifier.size(20.dp).rotate(if (youTube.showsChannels) 0f else -90f), tint = colors.onSurfaceVariant)
            }
        }
        if (youTube.showsChannels) items(youTube.channels, key = { it.link }) { channel ->
            // Held, it offers to leave the channel.
            var open by remember(channel.link) { mutableStateOf(false) }
            Box(Modifier.animateItem()) {
                Line(channel.title, { close(); youTube.show(channel.link + "/videos") }, onHold = { open = true }) {
                    AsyncImage(channel.picture, null, Modifier.size(28.dp).clip(CircleShape).background(colors.surfaceContainer), contentScale = ContentScale.Crop)
                }
                Menu(open, { open = false }) {
                    MenuRow(tr("Unsubscribe"), colors.error) { open = false; youTube.follow(channel, false); store.say(tr("Unsubscribed from {}", channel.title)) { youTube.follow(channel, true) } }
                }
            }
        }
        item { Line(tr("Sign out"), R.drawable.ic_leave, Modifier.padding(top = Look.gap)) { close(); youTube.signOut() } }
    }
}

@Composable
private fun Line(name: String, @DrawableRes icon: Int, modifier: Modifier = Modifier, go: () -> Unit) =
    Line(name, go, modifier) { Icon(painterResource(icon), null, tint = colors.primary) }

@Composable
private fun Line(name: String, go: () -> Unit, modifier: Modifier = Modifier, onHold: (() -> Unit)? = null, icon: @Composable () -> Unit) = Row(
    modifier.fillMaxWidth().height(Look.touch).clip(Look.thumbnailShape).combinedClickable(role = Role.Button, onLongClickLabel = onHold?.let { tr("Unsubscribe") }, onLongClick = onHold, onClick = go).padding(horizontal = Look.gap),
    Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
) {
    Box(Modifier.size(28.dp), Alignment.Center) { icon() }
    Text(name, style = Look.title, color = colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
}
