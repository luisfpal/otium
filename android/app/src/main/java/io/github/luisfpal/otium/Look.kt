package io.github.luisfpal.otium

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

/** Every measure and colour in the app. */
object Look {
    val gap = 12.dp
    val edge = 16.dp
    val thumbnailWidth = 112.dp
    val thumbnailHeight = 63.dp
    val thumbnailShape = RoundedCornerShape(10.dp)
    val badgeShape = RoundedCornerShape(4.dp)
    val overPicture = Color.Black.copy(alpha = 0.7f)
    val menuShape = RoundedCornerShape(20.dp)
    val bigShape = RoundedCornerShape(16.dp)
    val touch = 48.dp
    val button = 56.dp
    val ring = 3.dp
    val title = TextStyle(fontSize = 16.sp, lineHeight = 21.sp, fontWeight = FontWeight.Medium)
    val large = TextStyle(fontSize = 28.sp, lineHeight = 34.sp, fontWeight = FontWeight.Bold, letterSpacing = (-0.4).sp)
    val small = TextStyle(fontSize = 14.sp, lineHeight = 18.sp, fontWeight = FontWeight.Medium)
    val detail = TextStyle(fontSize = 13.sp, lineHeight = 18.sp, fontFeatureSettings = "tnum")
    val badge = TextStyle(fontSize = 11.sp, lineHeight = 15.sp, fontWeight = FontWeight.Medium, fontFeatureSettings = "tnum")
    val action = TextStyle(fontSize = 16.sp, lineHeight = 21.sp, fontWeight = FontWeight.SemiBold, fontFeatureSettings = "tnum")
    val headline = TextStyle(fontSize = 20.sp, lineHeight = 25.sp, fontWeight = FontWeight.SemiBold)

    // Warm paper, ink and clay.
    private val light = lightColorScheme(
        primary = Color(0xFF94441F), onPrimary = Color.White,
        background = Color(0xFFFAF8F4), onBackground = Color(0xFF171513), surface = Color(0xFFFAF8F4), onSurface = Color(0xFF171513),
        onSurfaceVariant = Color(0xFF615B52), surfaceContainer = Color(0xFFF0ECE4), surfaceContainerHigh = Color.White, outlineVariant = Color(0xFFE2DDD3), error = Color(0xFFB3261E),
    )
    /** Also the colours over a video, whatever the phone is set to. */
    val night = darkColorScheme(
        primary = Color(0xFFE5A076), onPrimary = Color(0xFF2A1408),
        background = Color(0xFF121110), onBackground = Color(0xFFEEE9DF), surface = Color(0xFF121110), onSurface = Color(0xFFEEE9DF),
        onSurfaceVariant = Color(0xFFA69F93), surfaceContainer = Color(0xFF272522), surfaceContainerHigh = Color(0xFF403C37), outlineVariant = Color(0xFF34312D), error = Color(0xFFFF8A80),
    )

    @Composable
    fun Theme(content: @Composable () -> Unit) = MaterialTheme(colorScheme = if (isSystemInDarkTheme()) night else light, content = content)
}
