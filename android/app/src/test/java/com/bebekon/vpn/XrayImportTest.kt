package com.bebekon.vpn

import org.json.JSONObject
import org.junit.Assert.*
import org.junit.Test
import java.util.Base64

class XrayImportTest {
    private val id = "11111111-1111-4111-8111-111111111111"
    private fun flat(host: String = "node.example") = json("address" to host, "port" to 443, "id" to id)
    private fun outbound(settings: JSONObject, protocol: String = "vless") =
        json("protocol" to protocol, "settings" to settings, "tag" to "proxy")
    private fun profile(vararg nodes: JSONObject) =
        json("remarks" to "Sweden", "outbounds" to array(nodes.toList()))

    @Test fun flatAndNestedVlessHaveTheSameIdentity() {
        val peer = json("address" to "node.example", "port" to 443, "users" to array(listOf(json("id" to id))))
        val nested = profile(outbound(json("vnext" to array(listOf(peer)))))
        val direct = profile(outbound(flat()).put("streamSettings", json("network" to "raw")))
        val encoded = Base64.getEncoder().encodeToString(direct.toString().toByteArray())
        val parsed = SubscriptionParser.parse(encoded).single()
        assertEquals(SubscriptionParser.parse(nested.toString()).single().id, parsed.id)
        assertEquals("Sweden", parsed.name)
        assertEquals("TCP", parsed.transport)
        assertTrue(parsed.unsupported.isEmpty())
    }

    @Test fun bothFormsOfPasswordProfilesAndVmessAreRead() {
        for (protocol in listOf("trojan", "shadowsocks", "vmess")) {
            val settings = flat().put("password", "example").put("method", "aes-128-gcm")
            val single = SubscriptionParser.parse(outbound(settings, protocol).toString()).single()
            val nested = outbound(json("servers" to array(listOf(settings))), protocol)
            assertEquals(single.id, SubscriptionParser.parse(profile(nested).toString()).single().id)
        }
    }

    @Test fun invalidXrayEntriesDoNotDiscardTheOtherPeersOrUsers() {
        val users = array(listOf(json("id" to "broken"), json("id" to id),
            json("id" to "22222222-2222-4222-8222-222222222222")))
        val peers = array(listOf(flat("first.example").put("users", users), flat("second.example")))
        val mixed = array(listOf(profile(outbound(JSONObject())), profile(outbound(json("vnext" to peers))),
            profile(outbound(flat("third.example")), json("protocol" to "freedom"))))
        var skipped = 0
        val nodes = SubscriptionParser.parse(mixed.toString()) { skipped = it }
        assertEquals(2, skipped)
        assertEquals(listOf("first.example", "first.example", "second.example", "third.example"), nodes.map { it.host })
    }

    @Test fun partialRefreshCannotClearAnActiveSelection() {
        val current = SubscriptionParser.parse(outbound(flat()).toString()).single()
        val other = SubscriptionParser.parse(outbound(flat("another.example")).toString()).single()
        val sub = Subscription(name = "Test", source = "manual:fixture", nodes = listOf(current))
        val state = SavedState(subscriptions = listOf(sub), selected = current.id)
        val changed = sub.copy(nodes = listOf(other))
        assertThrows(IllegalStateException::class.java) { state.refreshed(sub, changed, partial = true) }
        assertEquals(current, state.selectedNode)
        assertNull(state.refreshed(sub, changed)?.selectedNode)
    }

    @Test fun whollyInvalidProfileFailsWithoutExposingProviderData() {
        val bad = profile(outbound(flat().put("id", "invalid-private-entry")), outbound(flat().put("port", 0)))
        val error = assertThrows(IllegalStateException::class.java) { SubscriptionParser.parse(bad.toString()) }
        assertFalse(error.message.orEmpty().contains("invalid-private-entry"))
        assertTrue(error.message.orEmpty().contains("Xray"))
    }

    @Test fun flatRealityRetainsTheServerVerificationField() {
        val stream = json("network" to "raw", "security" to "reality",
            "realitySettings" to json("password" to "fixture", "shortId" to "ab", "serverName" to "edge.example"))
        val config = profile(outbound(flat()).put("streamSettings", stream))
        val tls = SubscriptionParser.parse(config.toString()).single().config.getJSONObject("tls")
        assertEquals("fixture", tls.getJSONObject("reality").getString("public_key"))
        assertEquals("edge.example", tls.getString("server_name"))
    }

    @Test fun flatProfilesDoNotSilentlyDowngradeSecurity() {
        val stream = json("security" to "tls", "tlsSettings" to json("allowInsecure" to true))
        val insecure = outbound(flat()).put("streamSettings", stream)
        assertTrue(SubscriptionParser.parse(profile(insecure).toString()).single().unsupported.isNotBlank())
        val encrypted = outbound(flat().put("encryption", "unsupported-mode"))
        assertTrue(SubscriptionParser.parse(profile(encrypted).toString()).single().unsupported.isNotBlank())
    }
}
