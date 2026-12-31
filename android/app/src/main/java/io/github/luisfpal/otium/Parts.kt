package io.github.luisfpal.otium

import androidx.annotation.DrawableRes
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.gestures.horizontalDrag
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.interaction.collectIsPressedAsState
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.RowScope
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.LocalContentColor
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.produceState
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import coil3.compose.AsyncImage
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext

val colors @Composable get() = MaterialTheme.colorScheme

fun clock(millis: Long): String {
    val seconds = millis.coerceAtLeast(0) / 1000
    return if (seconds >= 3600) "%d:%02d:%02d".format(seconds / 3600, seconds / 60 % 60, seconds % 60) else "%d:%02d".format(seconds / 60, seconds % 60)
}

/** An icon with a full touch area that gives under the finger, and a name for those who cannot see it. */
@Composable
fun RoundButton(@DrawableRes icon: Int, label: String, tint: Color = LocalContentColor.current, size: Dp = 24.dp, enabled: Boolean = true, action: () -> Unit) {
    val touch = remember { MutableInteractionSource() }
    val pressed by touch.collectIsPressedAsState()
    val scale by animateFloatAsState(if (pressed) 0.88f else 1f)
    Box(
        Modifier.size(Look.touch).clip(CircleShape).clickable(touch, null, enabled, role = Role.Button, onClick = action).graphicsLayer { scaleX = scale; scaleY = scale; alpha = if (enabled) 1f else 0.3f },
        contentAlignment = Alignment.Center,
    ) { Icon(painterResource(icon), label, Modifier.size(size), tint = tint) }
}

@Composable
fun Capsule(fill: Color, action: () -> Unit, modifier: Modifier = Modifier, height: Dp = Look.button, content: @Composable RowScope.() -> Unit) {
    val touch = remember { MutableInteractionSource() }
    val pressed by touch.collectIsPressedAsState()
    val scale by animateFloatAsState(if (pressed) 0.97f else 1f)
    Row(
        modifier.graphicsLayer { scaleX = scale; scaleY = scale }.height(height).clip(CircleShape).background(fill).clickable(touch, null, role = Role.Button, onClick = action),
        Arrangement.spacedBy(8.dp, Alignment.CenterHorizontally), Alignment.CenterVertically, content,
    )
}

/** A button and the menu that comes from it. */
@Composable
fun MenuButton(@DrawableRes icon: Int, label: String, tint: Color = LocalContentColor.current, onOpen: (Boolean) -> Unit = {}, content: @Composable (close: () -> Unit) -> Unit) {
    var open by remember { mutableStateOf(false) }
    LaunchedEffect(open) { onOpen(open) }
    Box {
        RoundButton(icon, label, tint) { open = true }
        Menu(open, { open = false }) { content { open = false } }
    }
}

@Composable
fun Menu(open: Boolean, close: () -> Unit, content: @Composable () -> Unit) =
    DropdownMenu(open, close, shape = Look.menuShape, containerColor = colors.surfaceContainer) { content() }

@Composable
fun MenuRow(text: String, color: Color = colors.onSurface, @DrawableRes icon: Int? = null, action: () -> Unit) = DropdownMenuItem(
    { Text(text, style = Look.action, color = color) }, action, Modifier.widthIn(min = 180.dp),
    leadingIcon = icon?.let { { Icon(painterResource(it), null, Modifier.size(20.dp), tint = color) } },
)

@Composable
fun MenuTitle(text: String) = DropdownMenuItem({ Text(text, style = Look.detail, color = colors.onSurfaceVariant) }, {}, enabled = false)

/** Asks for a name, with the old one selected. */
@Composable
fun NameDialog(title: String, old: String, done: String, close: () -> Unit, save: (String) -> Unit) {
    var text by remember { mutableStateOf(TextFieldValue(old, TextRange(0, old.length))) }
    val focus = remember { FocusRequester() }
    fun finish() { close(); save(text.text) }
    AlertDialog(
        close, { TextButton(::finish, enabled = text.text.isNotBlank()) { Text(done) } }, dismissButton = { TextButton(close) { Text(tr("Cancel")) } },
        title = { Text(title, style = Look.headline) },
        text = { OutlinedTextField(text, { text = it }, Modifier.focusRequester(focus), keyboardOptions = KeyboardOptions(imeAction = ImeAction.Done), keyboardActions = KeyboardActions { if (text.text.isNotBlank()) finish() }) },
        containerColor = colors.surfaceContainer,
    )
    LaunchedEffect(Unit) { focus.requestFocus() }
}

/** The picture of an item: YouTube's, or one from inside the file. */
@Composable
fun Cover(thumbnail: String?, uri: String?, kind: Format.Kind, modifier: Modifier) = Box(modifier.background(colors.surfaceContainer), contentAlignment = Alignment.Center) {
    val context = LocalContext.current
    val inside by produceState<ImageBitmap?>(null, uri) {
        if (thumbnail == null && uri != null) value = withContext(Dispatchers.IO) { Covers.of(context, uri) }
    }
    if (thumbnail == null && inside == null) Icon(painterResource(if (kind == Format.Kind.Video) R.drawable.ic_film else R.drawable.ic_song), null, tint = colors.onSurfaceVariant)
    if (thumbnail != null) AsyncImage(thumbnail, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop)
    inside?.let { Image(it, null, Modifier.fillMaxSize(), contentScale = ContentScale.Crop) }
}

/** Fills as the download advances; turns while the engine is still asking YouTube. */
@Composable
fun StopButton(progress: Float?, waiting: Boolean, stop: () -> Unit) = Box(
    Modifier.size(Look.touch).clip(CircleShape).clickable(role = Role.Button, onClick = stop).semantics { contentDescription = tr("Stop") }, contentAlignment = Alignment.Center,
) {
    Ring(progress, waiting)
    Box(Modifier.size(8.dp).background(colors.onSurfaceVariant, RoundedCornerShape(2.dp)))
}

@Composable
fun Ring(progress: Float?, waiting: Boolean = false, track: Color = colors.surfaceContainer) {
    val ring = Modifier.size(28.dp)
    if (progress == null && !waiting) return CircularProgressIndicator(ring, colors.primary, Look.ring, track)
    val shown by animateFloatAsState(progress ?: 0f)
    CircularProgressIndicator({ shown }, ring, colors.primary, Look.ring, track, gapSize = 0.dp)
}

/** A line that follows the finger, with a thumb that grows while held. */
@Composable
fun Slide(fraction: Float, name: String, value: String, modifier: Modifier, move: (Float, Boolean) -> Unit) {
    var held by remember { mutableStateOf(false) }
    val thick by animateFloatAsState(if (held) 1f else 0f)
    val act by rememberUpdatedState(move)
    Box(
        modifier.height(Look.touch)
            .semantics {
                contentDescription = name
                stateDescription = value
                progressBarRangeInfo = ProgressBarRangeInfo(fraction.coerceIn(0f, 1f), 0f..1f)
                setProgress { act(it, true); true }
            }
            .pointerInput(Unit) {
                awaitEachGesture {
                    val down = awaitFirstDown()
                    var at = (down.position.x / size.width).coerceIn(0f, 1f)
                    held = true
                    act(at, false)
                    horizontalDrag(down.id) { change ->
                        change.consume()
                        at = (change.position.x / size.width).coerceIn(0f, 1f)
                        act(at, false)
                    }
                    held = false
                    act(at, true)
                }
            }
            .drawBehind {
                val high = (4 + 4 * thick).dp.toPx()
                val top = (size.height - high) / 2
                val at = size.width * fraction.coerceIn(0f, 1f)
                drawRoundRect(Color.White.copy(alpha = 0.22f), Offset(0f, top), Size(size.width, high), CornerRadius(high))
                drawRoundRect(Color.White, Offset(0f, top), Size(at, high), CornerRadius(high))
                drawCircle(Color.White, (6 + 4 * thick).dp.toPx(), Offset(at, size.height / 2))
            },
    )
}
