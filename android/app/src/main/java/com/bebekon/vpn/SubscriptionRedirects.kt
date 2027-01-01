package com.bebekon.vpn

import java.net.URI

internal class SubscriptionRedirects(private val origin: URI) {
    companion object {
        val codes = setOf(301, 302, 303, 307, 308)
    }

    private val visited = mutableSetOf(origin)
    private fun URI.effectivePort() = if (port != -1) port else if (scheme.equals("https", true)) 443 else 80

    fun next(current: URI, location: String?): URI {
        require(visited.size <= 5) { "Слишком много перенаправлений подписки. Запросите прямую ссылку." }
        val invalid = "Провайдер вернул некорректное перенаправление подписки. Запросите прямую ссылку."
        require(!location.isNullOrBlank() && location.none(Char::isISOControl) && '\\' !in location) { invalid }
        val target = try {
            // URI.resolve drops the final path segment for a query-only reference.
            if (location.startsWith("?")) URI(current.toASCIIString().substringBefore('?') + location)
            else current.resolve(URI(location))
        } catch (_: java.net.URISyntaxException) {
            throw IllegalArgumentException(invalid)
        }
        require(target.host != null && target.host.equals(origin.host, true) &&
            target.scheme.equals(origin.scheme, true) && target.effectivePort() == origin.effectivePort() &&
            target.rawUserInfo == null && target.rawFragment == null) {
            "Перенаправление подписки на другой адрес заблокировано. Запросите прямую HTTPS-ссылку у провайдера."
        }
        require(visited.add(target)) { "Провайдер перенаправляет подписку по кругу. Запросите прямую ссылку." }
        return target
    }
}
