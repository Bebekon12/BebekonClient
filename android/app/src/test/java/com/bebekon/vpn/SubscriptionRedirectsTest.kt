package com.bebekon.vpn

import java.net.URI
import org.junit.Assert.*
import org.junit.Test

class SubscriptionRedirectsTest {
    private val start = URI("https://provider.example/sub/node")

    @Test fun followsCanonicalSlashAndPreservesEscaping() {
        val redirects = SubscriptionRedirects(start)
        assertEquals(URI("https://provider.example/sub/node/"), redirects.next(start, "node/"))
        assertEquals("/sub/node", redirects.next(start, "?format=links").rawPath)
        assertEquals("/sub/a%2Fb/", redirects.next(start, "https://PROVIDER.example:443/sub/a%2Fb/").rawPath)
    }

    @Test fun rejectsUnsafeRedirectsWithoutDisplayingLocations() {
        for (next in listOf(null, "", "/private%zz", "http://provider.example/private", "//other.example/private",
            "https://provider.example:444/private", "https://user@provider.example/private", "file:///private", "/bad\\private")) {
            val error = assertThrows(IllegalArgumentException::class.java) { SubscriptionRedirects(start).next(start, next) }
            assertFalse(error.message.orEmpty().contains("private"))
        }
    }

    @Test fun stopsLoopsAndExcessiveRedirects() {
        val redirects = SubscriptionRedirects(start)
        assertThrows(IllegalArgumentException::class.java) { redirects.next(start, "/sub/node") }
        repeat(5) { redirects.next(start, "/sub/$it") }
        assertThrows(IllegalArgumentException::class.java) { redirects.next(start, "/sub/6") }
    }

    @Test fun repeatedHopsShareTheOriginalTimeout() {
        var now = 0L
        val budget = NetworkBudget(20_000) { now }
        assertEquals(10_000, budget.timeoutMillis(10_000))
        now = 19_500_000_000L
        assertEquals(500, budget.timeoutMillis(10_000))
        now = 20_000_000_000L
        assertThrows(IllegalArgumentException::class.java) { budget.timeoutMillis(10_000) }
    }
}
