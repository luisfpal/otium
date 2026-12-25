package io.github.luisfpal.otium

import android.view.ViewGroup
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import kotlinx.coroutines.delay
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeoutOrNull
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

/** YouTube's pages in the phone's own browser view. */
@RunWith(AndroidJUnit4::class)
class PageTest {
    private val app = InstrumentationRegistry.getInstrumentation().targetContext.applicationContext as OtiumApp

    /** YouTube sends a sign-in it did not see to a page of old televisions. He goes back to Google's door instead. */
    @Test fun aLostSignInNeverShowsTheTelevisions() = ActivityScenario.launch(MainActivity::class.java).use { screen ->
        screen.onActivity { it.addContentView(app.youTube.view(it), ViewGroup.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT)) }
        onMain { app.youTube.openForTests("https://m.youtube.com/signin?action_handle_signin=true&app=m&next=https%3A%2F%2Fm.youtube.com%2F") }
        var seen = emptyList<String>()
        runBlocking { withTimeoutOrNull(20_000) { while (seen.none { "accounts.google.com" in it }) { delay(100); onMain { seen = app.youTube.historyForTests } } } }
        assertTrue("$seen ${app.youTube.failure}", seen.isNotEmpty() && seen.all { "accounts.google.com" in it })
    }

    private fun onMain(action: () -> Unit) = InstrumentationRegistry.getInstrumentation().runOnMainSync(action)
}
