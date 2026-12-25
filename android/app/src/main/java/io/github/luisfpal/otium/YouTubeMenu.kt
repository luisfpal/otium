package io.github.luisfpal.otium

import androidx.annotation.DrawableRes
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
fun YouTubeMenu(youTube: YouTube, update: AppUpdate, close: () -> Unit) = LazyColumn(Modifier.fillMaxWidth(), contentPadding = PaddingValues(horizontal = Look.gap, vertical = Look.edge)) {
    item { Line("Home", R.drawable.ic_home) { close(); youTube.goHome() } }
    if (!youTube.isSignedIn) {
        item { Line("Sign in to YouTube", R.drawable.ic_person) { close(); youTube.signIn() } }
    } else {
        items(hisPlaces) { place -> Line(place.name, place.icon) { close(); youTube.show(place.link) } }
        if (youTube.channels.isNotEmpty()) item {
            Row(
                Modifier.padding(top = Look.gap).fillMaxWidth().height(Look.touch).clip(Look.thumbnailShape)
                    .clickable(onClickLabel = if (youTube.showsChannels) "Fold" else "Unfold", role = Role.Button) { youTube.showsChannels = !youTube.showsChannels }.padding(horizontal = Look.gap),
                Arrangement.spacedBy(4.dp), Alignment.CenterVertically,
            ) {
                Text("Channels", Modifier.semantics { heading() }, style = Look.small, color = colors.onSurfaceVariant)
                Icon(painterResource(R.drawable.ic_expand), null, Modifier.size(20.dp).rotate(if (youTube.showsChannels) 0f else -90f), tint = colors.onSurfaceVariant)
            }
        }
        if (youTube.showsChannels) items(youTube.channels) { channel ->
            Line(channel.title, { close(); youTube.show(channel.link) }) {
                AsyncImage(channel.picture, null, Modifier.size(28.dp).clip(CircleShape).background(colors.surfaceContainer), contentScale = ContentScale.Crop)
            }
        }
        item { Line("Sign out", R.drawable.ic_leave, Modifier.padding(top = Look.gap)) { close(); youTube.signOut() } }
    }
    item { VersionLine(update) }
}

/** Which Otium this is, and whether there is a newer one. A tap looks at once. */
@Composable
private fun VersionLine(update: AppUpdate) = Column(
    Modifier.padding(top = Look.gap).fillMaxWidth().clip(Look.thumbnailShape).clickable(onClickLabel = update.next, role = Role.Button, onClick = update::tapped).padding(Look.gap),
) {
    Text("Otium ${update.installed}", style = Look.small, color = colors.onSurface)
    Text(update.says, style = Look.detail, color = if (update.ready != null) colors.primary else colors.onSurfaceVariant)
}

@Composable
private fun Line(name: String, @DrawableRes icon: Int, modifier: Modifier = Modifier, go: () -> Unit) =
    Line(name, go, modifier) { Icon(painterResource(icon), null, tint = colors.primary) }

@Composable
private fun Line(name: String, go: () -> Unit, modifier: Modifier = Modifier, icon: @Composable () -> Unit) = Row(
    modifier.fillMaxWidth().height(Look.touch).clip(Look.thumbnailShape).clickable(role = Role.Button, onClick = go).padding(horizontal = Look.gap),
    Arrangement.spacedBy(14.dp), Alignment.CenterVertically,
) {
    Box(Modifier.size(28.dp), Alignment.Center) { icon() }
    Text(name, style = Look.title, color = colors.onSurface, maxLines = 1, overflow = TextOverflow.Ellipsis)
}
