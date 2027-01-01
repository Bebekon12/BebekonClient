package com.bebekon.vpn

import org.junit.Assert.*
import org.junit.Test

class SubscriptionVisibilityTest {
    @Test fun delayedRefreshCannotResurrectDeletedSubscriptionOrReplaceANewerOne() {
        val old = Subscription(name = "First", source = "manual:1", nodes = listOf(Node("one", "One", "{}")), updated = 1)
        val fresh = old.copy(updated = 2)
        assertNull(SavedState().refreshed(old, fresh))
        assertNull(SavedState(subscriptions = listOf(fresh)).refreshed(old, fresh))
        assertNull(SavedState(subscriptions = listOf(old.copy(nodes = emptyList()))).refreshed(old, fresh))
        val hidden = old.copy(hidden = true, name = "Renamed")
        val state = SavedState(subscriptions = listOf(hidden), selected = "one")
        val result = state.refreshed(old, fresh)!!
        assertEquals("Renamed", result.subscriptions.single().name)
        assertTrue(result.visibleNodes.isEmpty())
        assertEquals("one", result.selectedNode?.id)
        assertEquals(2L, result.subscriptions.single().updated)
    }

    @Test fun hiddenSubscriptionKeepsSelectionAndRoutingNodes() {
        val node = Node("fixture", "Sweden", "{\"type\":\"vless\",\"server\":\"example.com\",\"server_port\":443}")
        val subscription = Subscription(name = "Fixture", source = "manual:fixture", nodes = listOf(node), hidden = true)
        val saved = SavedState(subscriptions = listOf(subscription), selected = node.id)
        assertTrue(saved.visibleNodes.isEmpty())
        assertEquals(node, saved.selectedNode)
        assertEquals(listOf(node), saved.nodes)
        assertTrue(Subscription.fromJson(subscription.toJson()).hidden)
        assertEquals(listOf(node), saved.copy(subscriptions = listOf(subscription.copy(hidden = false))).visibleNodes)
        val old = subscription.toJson().apply { remove("hidden") }
        assertFalse(Subscription.fromJson(old).hidden)
    }
}
