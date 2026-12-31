package io.github.luisfpal.otium

import android.content.Context
import android.util.Log
import java.io.File
import java.util.zip.ZipInputStream
import kotlinx.coroutines.CancellationException
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.async
import kotlinx.coroutines.coroutineScope
import kotlinx.coroutines.withContext

/**
 * Asks how a video can be watched, as fast as a phone can. The engine comes as one packed file, and Python would read and translate all of it
 * again for every video. So it is unpacked once, where Python keeps the translation, and one of it is always started already, waiting for a link.
 */
class Opener(private val context: Context, private val shared: Shared, private val unpackLibrary: () -> Unit) {
    private val home = File(context.noBackupFilesDir, "youtubedl-android")
    private val folder = File(context.noBackupFilesDir, "opener")
    private var waiting: Process? = null

    /** The answer as the engine prints it. */
    suspend fun ask(link: String, arguments: List<String>): String = coroutineScope {
        val process = withContext(Dispatchers.IO) { take(arguments) }
        val answer = async(Dispatchers.IO) {
            val errors = async(Dispatchers.IO) { process.errorStream.bufferedReader().use { it.readText() } }
            process.outputStream.use { it.write("$link\n".toByteArray()) }
            val text = process.inputStream.bufferedReader().use { it.readText() }
            val log = errors.await()
            val isDone = process.waitFor() == 0 && text.isNotBlank()
            wait(arguments)
            if (!isDone) {
                Log.w("Otium", "The opener failed on $link: $log")
                throw shared.explain(log)
            }
            text
        }
        try {
            answer.await()
        } catch (cancelled: CancellationException) {
            process.destroy()
            throw cancelled
        }
    }

    @Synchronized private fun take(arguments: List<String>): Process = (waiting?.takeIf { it.isAlive } ?: start(arguments)).also { waiting = null }

    @Synchronized fun wait(arguments: List<String>) { if (waiting?.isAlive != true) waiting = start(arguments) }

    /** The engine was replaced: the one that waits is of the old kind. */
    @Synchronized fun renew() { waiting?.destroy(); waiting = null }

    private fun start(arguments: List<String>): Process {
        unpackLibrary()
        unpack()
        val python = File(home, "packages/python/usr")
        val programs = context.applicationInfo.nativeLibraryDir
        val plugins = File(folder, "plugins").path
        // It reads the links from its input, and waits there until one comes.
        return ProcessBuilder(listOf("$programs/libpython.so", File(folder, "__main__.py").path) + arguments.map { it.replace("{plugins}", plugins) } + listOf("--batch-file", "-"))
            .apply {
                environment() += mapOf(
                    "LD_LIBRARY_PATH" to "$python/lib", "PYTHONHOME" to python.path, "SSL_CERT_FILE" to "$python/etc/tls/cert.pem",
                    "HOME" to context.cacheDir.path, "TMPDIR" to context.cacheDir.path, "PATH" to "${System.getenv("PATH")}:$programs",
                )
            }.start()
    }

    private fun unpack() {
        val packed = File(home, "yt-dlp/yt-dlp")
        val addition = context.assets.open(PLUGIN).use { it.readBytes() }
        val mark = "${packed.lastModified()} ${packed.length()} ${addition.contentHashCode()}"
        val marked = File(folder, "mark")
        if (marked.exists() && marked.readText() == mark) return
        folder.deleteRecursively()
        val packedFiles = packed.inputStream().buffered()
        // The archive stands behind one line that names Python.
        while (packedFiles.read().let { it != '\n'.code && it != -1 }) Unit
        ZipInputStream(packedFiles).use { zip ->
            for (entry in generateSequence { zip.nextEntry }) {
                val file = File(folder, entry.name)
                if (entry.isDirectory || !file.canonicalPath.startsWith(folder.canonicalPath)) continue
                file.parentFile?.mkdirs()
                file.outputStream().use { zip.copyTo(it) }
            }
        }
        File(folder, PLUGIN).apply { parentFile?.mkdirs(); writeBytes(addition) }
        // Last, so that an unpacking that was cut short is done again.
        marked.writeText(mark)
    }

    private companion object { const val PLUGIN = "plugins/otium/yt_dlp_plugins/extractor/otium.py" }
}
