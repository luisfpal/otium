package io.github.luisfpal.otium

import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp

/** What YouTube's place shows until he signs in or says that he does not want to. */
@Composable
fun Welcome(youTube: YouTube) = Column(
    // Takes the touches, so that none reaches the page underneath.
    Modifier.fillMaxSize().background(colors.background).pointerInput(Unit) {}.padding(24.dp), horizontalAlignment = Alignment.CenterHorizontally,
) {
    Column(Modifier.weight(1f).widthIn(max = 360.dp), Arrangement.spacedBy(Look.edge, Alignment.CenterVertically), Alignment.CenterHorizontally) {
        Icon(painterResource(R.drawable.ic_mark), null, Modifier.size(72.dp), tint = colors.primary)
        Text(tr("Your YouTube, in Otium"), Modifier.semantics { heading() }, style = Look.large, color = colors.onBackground, textAlign = TextAlign.Center)
        Text(tr("Your subscriptions and playlists are here once you sign in. Watching and saving also work without an account."), style = Look.title, color = colors.onSurfaceVariant, textAlign = TextAlign.Center)
    }
    Column(Modifier.widthIn(max = 420.dp), Arrangement.spacedBy(4.dp)) {
        Capsule(colors.primary, youTube::signIn, Modifier.fillMaxWidth()) {
            Text(if (youTube.isAsking) tr("Waiting for Google…") else tr("Continue with Google"), style = Look.action, color = colors.onPrimary)
        }
        Box(Modifier.fillMaxWidth().height(Look.touch).clip(CircleShape).clickable(role = Role.Button, onClick = youTube::skipSignIn), Alignment.Center) {
            Text(tr("Not now"), style = Look.action, color = colors.onBackground)
        }
    }
}
