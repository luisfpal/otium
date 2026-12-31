package io.github.luisfpal.otium

import android.content.Context
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.core.content.edit
import java.util.Locale
import kotlinx.serialization.Serializable

/** The app's words in his language, from `shared/words.json`. The English ones are the keys. */
object Tongue {
    @Serializable private class File(val names: Map<String, String>, val words: Map<String, Map<String, String>>)
    private var file = File(emptyMap(), emptyMap())
    private lateinit var context: Context

    /** What each language calls itself. */
    val names get() = file.names
    /** The one he chose, or nothing to follow the phone. */
    var chosen by mutableStateOf<String?>(null)
        private set
    val language get() = chosen ?: Locale.getDefault().language.takeIf(names::containsKey) ?: "en"
    /** For YouTube's page, which speaks it too. */
    val all get() = file.words[language].orEmpty()

    fun open(context: Context) {
        this.context = context
        file = Shared.json.decodeFromString(context.assets.open("words.json").bufferedReader().use { it.readText() })
        chosen = context.getSharedPreferences("settings", Context.MODE_PRIVATE).getString("language", null)
    }

    fun choose(language: String?) {
        chosen = language
        context.getSharedPreferences("settings", Context.MODE_PRIVATE).edit { putString("language", language) }
    }

    fun say(text: String, vararg parts: Any) = parts.fold(all[text.lowercase(Locale.ROOT)] ?: text) { done, part -> done.replaceFirst("{}", "$part") }
}

/** This text in his language. Each {} takes one part, in order. */
fun tr(text: String, vararg parts: Any) = Tongue.say(text, *parts)
