package io.github.luisfpal.otium

/** One line printed by the engine, in the shapes set in `shared/formats.json`. */
sealed interface OutputLine {
    data class Info(val title: String, val channel: String?, val seconds: Int?) : OutputLine
    data class Step(val stream: String, val done: Double, val total: Double?) : OutputLine
    data class Finished(val path: String) : OutputLine

    companion object {
        fun parse(line: String): OutputLine? {
            val parts = line.split("|", limit = 4)
            return when (parts[0]) {
                "OGI" -> parts.getOrNull(3)?.let { Info(it, parts[2].takeIf { name -> name != "NA" }, parts[1].toDoubleOrNull()?.toInt()) }
                "OG" -> parts.getOrNull(2)?.toDoubleOrNull()?.let { Step(parts[1], it, parts.getOrNull(3)?.toDoubleOrNull()) }
                "OGF" -> Finished(line.removePrefix("OGF|"))
                else -> null
            }
        }
    }
}

/** Turns the separate picture and sound downloads into one line that only moves forward. */
class ProgressLine(private val kind: Format.Kind) {
    private val streams = LinkedHashSet<String>()
    private var fraction = 0.0

    fun update(step: OutputLine.Step): Float {
        streams += step.stream
        if (step.total != null && step.total > 0) {
            val part = (step.done / step.total).coerceAtMost(1.0)
            val now = when {
                kind == Format.Kind.Audio -> part
                streams.size == 1 -> part * PICTURE_SHARE
                else -> PICTURE_SHARE + part * (1 - PICTURE_SHARE)
            }
            fraction = maxOf(fraction, now)
        }
        return fraction.toFloat()
    }

    private companion object { const val PICTURE_SHARE = 0.92 }
}
