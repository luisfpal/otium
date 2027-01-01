package io.github.luisfpal.otium

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.navigationBarsPadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp

/** The few things he may want otherwise, and which Otium this is. */
@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun Settings(player: Player, update: AppUpdate, onLanguage: () -> Unit, close: () -> Unit) =
    Sheet(close) {
        Column(Modifier.verticalScroll(rememberScrollState()).navigationBarsPadding().padding(bottom = Look.gap)) {
            Text(tr("Settings"), Modifier.padding(horizontal = Look.edge, vertical = 4.dp).semantics { heading() }, style = Look.headline, color = colors.onBackground)
            SettingSwitch(tr("Play the next video by itself"), null, player.goesOn, player::goOn)
            SettingSwitch(tr("Ask if I'm still there"), tr("After 2 hours of YouTube, or 4 hours of your own files, without a touch."), player.minds, player::mind)
            Seconds(tr("Skip back"), player.back, player::jumpBack)
            Seconds(tr("Skip forward"), player.ahead, player::jumpAhead)
            SettingSwitch(tr("Hide the clock and battery"), tr("Swipe down from the top edge to see them."), player.hidesClock, player::hideClock)
            var open by remember { mutableStateOf(false) }
            SettingRow(tr("Language"), null, Modifier.clickable(role = Role.DropdownList) { open = true }) {
                Box {
                    Text(Tongue.chosen?.let(Tongue.names::get) ?: tr("As on this device"), style = Look.small, color = colors.onSurfaceVariant)
                    Menu(open, { open = false }) {
                        fun choose(one: String?) { open = false; Tongue.choose(one); onLanguage() }
                        MenuRow(tr("As on this device"), if (Tongue.chosen == null) colors.primary else colors.onSurface) { choose(null) }
                        Tongue.names.forEach { (id, name) -> MenuRow(name, if (Tongue.chosen == id) colors.primary else colors.onSurface) { choose(id) } }
                    }
                }
            }
            SettingRow("Otium ${update.installed}", null, Modifier.clickable(onClickLabel = tr("Check for a newer version"), role = Role.Button, onClick = update::lookNow)) {
                Text(tr(update.says), style = Look.small, color = colors.onSurfaceVariant)
            }
            NewVersion(update)
        }
    }

/** How far one of the round buttons of the player jumps. */
@Composable
private fun Seconds(name: String, now: Int, choose: (Int) -> Unit) {
    var open by remember { mutableStateOf(false) }
    SettingRow(name, null, Modifier.clickable(role = Role.DropdownList) { open = true }) {
        Box {
            Text(tr("{} seconds", now), style = Look.small, color = colors.onSurfaceVariant)
            Menu(open, { open = false }) { JUMPS.forEach { MenuRow(tr("{} seconds", it), if (it == now) colors.primary else colors.onSurface) { open = false; choose(it) } } }
        }
    }
}

private val JUMPS = listOf(5, 10, 15, 30, 45, 60)

@Composable
fun SettingSwitch(name: String, says: String?, on: Boolean, turn: (Boolean) -> Unit) = SettingRow(name, says, Modifier.toggleable(on, role = Role.Switch, onValueChange = turn)) {
    Switch(on, null, colors = SwitchDefaults.colors(uncheckedBorderColor = colors.outlineVariant, uncheckedTrackColor = colors.surfaceContainer, uncheckedThumbColor = colors.onSurfaceVariant))
}

@Composable
private fun SettingRow(name: String, says: String?, modifier: Modifier, value: @Composable () -> Unit) = Row(
    modifier.fillMaxWidth().heightIn(min = 60.dp).padding(horizontal = Look.edge, vertical = 8.dp), Arrangement.spacedBy(Look.edge), Alignment.CenterVertically,
) {
    Column(Modifier.weight(1f)) {
        Text(name, style = Look.title, color = colors.onBackground)
        says?.let { Text(it, style = Look.detail, color = colors.onSurfaceVariant) }
    }
    value()
}
