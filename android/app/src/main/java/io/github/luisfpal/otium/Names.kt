package io.github.luisfpal.otium

import java.text.Normalizer

object Names {
    private const val LONGEST = 180
    /** A letter as a person sees it, so a family of emoji is never cut in half. */
    private val letters = Regex("""\X""")

    /** A file name for a title that every one of his devices accepts, without the extension. */
    fun file(title: String): String {
        val clean = buildString {
            for (letter in Normalizer.normalize(title, Normalizer.Form.NFC)) when {
                letter in "/\\:|" -> append('-')
                letter in "?*\"<>" -> Unit
                letter.code < 32 || letter.code == 127 -> append(' ')
                else -> append(letter)
            }
        }.split(' ').filter { it.isNotEmpty() }.joinToString(" ")
        val name = StringBuilder()
        for (letter in letters.findAll(clean)) {
            if ((name.toString() + letter.value).toByteArray().size > LONGEST) break
            name.append(letter.value)
        }
        return name.trim('.', ' ').toString().ifEmpty { "Untitled" }
    }

    /** [name], or `name 2`, `name 3` when it is taken. */
    fun free(name: String, taken: (String) -> Boolean): String =
        if (!taken(name)) name else generateSequence(2) { it + 1 }.map { "$name $it" }.first { !taken(it) }
}
