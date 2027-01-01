package com.bebekon.vpn

import android.app.Application
import android.content.Intent
import androidx.lifecycle.AndroidViewModel
import androidx.lifecycle.viewModelScope
import kotlinx.coroutines.*
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.sync.Semaphore
import kotlinx.coroutines.sync.withPermit

class MainViewModel(app: Application) : AndroidViewModel(app) {
    val repo = app.repo
    val saved = repo.state
    val session = VpnController.session
    val busy = MutableStateFlow(false)
    val message = MutableStateFlow(repo.storageError.value)
    val importText = MutableStateFlow("")
    val siteCheck = MutableStateFlow(SiteCheck())
    val origin = OriginLocation(app, viewModelScope)
    /** Exit countries for servers without one in their name; a live connected lookup wins. */
    val countries = combine(origin.countries, saved) { live, state -> state.detectedCountries + live }
        .stateIn(viewModelScope, SharingStarted.Eagerly, saved.value.detectedCountries)
    fun diagnoseSite(address: String) {
        if (siteCheck.value.running) return
        siteCheck.value = SiteCheck(running = true)
        viewModelScope.launch {
            siteCheck.value = try { checkSite(getApplication(), saved.value, address) }
            catch (_: Exception) { SiteCheck(direct = "Не удалось проверить адрес", vpn = "Не удалось проверить адрес") }
        }
    }
    private val tcpPingLimit = Semaphore(4)
    private val httpsPingLimit = Semaphore(2)
    private val pingJobs = mutableMapOf<String, Job>()
    init {
        viewModelScope.launch {
            var subscriptions: List<Subscription>? = null
            saved.collect { state ->
                origin.enabled(state.preferences.mapLocation)
                if (state.subscriptions !== subscriptions) {
                    subscriptions = state.subscriptions
                    val ids = state.nodes.mapTo(hashSetOf()) { it.id }
                    pingJobs.keys.filterNot { it in ids }.forEach { pingJobs.remove(it)?.cancel() }
                    repo.pings.value = repo.pings.value.filterKeys { it in ids }
                }
            }
        }
        viewModelScope.launch { combine(saved, session) { state, current -> state to current }.collect { (state, current) ->
            refreshMapDestination(state, current)
        } }
        viewModelScope.launch { while (isActive) { delay(30_000); origin.refresh(); refreshMapDestination(saved.value, session.value) } }
        viewModelScope.launch { origin.countries.collect { live -> rememberCountries(live) } }
        viewModelScope.launch(Dispatchers.IO) { AutoRefresh.runDue(getApplication()) }
        // Older Xray imports lost profile remarks. Refresh them once per launch; identity stays unchanged.
        saved.value.subscriptions.filter { sub -> sub.source.startsWith("https://") && sub.nodes.any { it.country.isBlank() && it.name.lowercase() in setOf("proxy", "vpn", "out", "outbound") } }.forEach(::refresh)
    }
    private fun refreshMapDestination(state: SavedState, current: Session) {
        val node = state.selectedNode
        val ip = if (current.phase == Phase.ON && node?.country.isNullOrBlank() && current.server == node?.name) current.publicIp else ""
        origin.serverIp(node?.id.orEmpty(), ip)
    }
    private var runningTasks = 0
    fun task(action: suspend () -> Unit) = viewModelScope.launch {
        runningTasks++
        busy.value = true
        try {
            withContext(Dispatchers.IO) { action() }
        } catch (e: CancellationException) {
            throw e
        } catch (e: Exception) {
            message.value = e.message?.takeIf { !it.contains("://") && it.length < 180 && !it.contains("Failed requirement") }
                ?: "Не удалось выполнить действие. Проверьте параметры"
        } finally {
            busy.value = --runningTasks > 0
        }
    }
    fun import(source: String, name: String) = task {
        var skipped = 0
        val subscription = repo.load(source, name) { skipped = it }
        repo.add(subscription)
        importText.value = ""
        message.value = "Добавлено серверов: ${subscription.nodes.size}" +
            if (skipped > 0) ". Пропущено записей Xray: $skipped" else ""
    }
    fun saveTrustTunnel(node: Node, previous: Node?) = task {
        TrustTunnelProfile.validate(node)
        repo.update { state ->
            val present = previous != null && state.nodes.any { it.id == previous.id }
            val subscriptions = if (present) state.subscriptions.map { sub ->
                val replacing = sub.nodes.any { it.id == previous!!.id }
                sub.copy(nodes = sub.nodes.map { if (it.id == previous!!.id) node else it },
                    name = if (replacing && sub.source.startsWith("manual:")) node.name else sub.name,
                    source = if (remoteSubscription(sub.source) || sub.source.startsWith("manual:")) sub.source else if (sub.nodes.size == 1 && replacing) node.config.toString() else sub.source)
            }
            else state.subscriptions + Subscription(name = node.name, source = "manual:" + java.util.UUID.randomUUID(), nodes = listOf(node))
            state.copy(subscriptions = subscriptions, selected = if (state.selected == previous?.id || state.selected == null) node.id else state.selected,
                favorites = if (previous?.id in state.favorites) state.favorites - previous!!.id + node.id else state.favorites)
        }
        if (saved.value.selected == node.id) VpnController.reload(getApplication())
        message.value = "Сервер TrustTunnel сохранён"
    }
    fun removeNode(node: Node) = task {
        repo.update { state -> state.copy(subscriptions = state.subscriptions.map { it.copy(nodes = it.nodes.filterNot { n -> n.id == node.id }) }.filter { it.nodes.isNotEmpty() }, selected = state.selected?.takeIf { it != node.id }, favorites = state.favorites - node.id) }
        if (saved.value.selectedNode == null && session.value.active) VpnController.stop(getApplication())
    }
    fun refresh(sub: Subscription) = task {
        val removed = AutoRefresh.refresh(getApplication(), sub)
        message.value = if (removed) "Подписка обновлена. Прежний сервер удалён провайдером — выберите сервер" else "Подписка обновлена"
    }
    fun exportBackup(uri: android.net.Uri) = task {
        getApplication<Application>().contentResolver.openOutputStream(uri, "wt")?.use { it.write(Backup.export(saved.value).toByteArray()) } ?: error("Не удалось записать файл")
        message.value = "Резервная копия сохранена. В ней ссылки подписок — храните файл в надёжном месте"
    }
    /** Re-downloads backed-up subscriptions and adds rules that are not present yet; nothing is removed. */
    fun importBackup(uri: android.net.Uri) = task {
        val text = getApplication<Application>().contentResolver.openInputStream(uri)?.use { it.readLimited(4 * 1024 * 1024).toString(Charsets.UTF_8) } ?: error("Не удалось прочитать файл")
        val data = Backup.parse(text)
        var added = 0; var failed = data.skipped
        for (s in data.subscriptions) runCatching {
            if (s.manualOutbound.isNotEmpty()) {
                val config = org.json.JSONObject(s.manualOutbound)
                val node = Node(digest(config.toString()).take(24), s.name, config.toString(), SubscriptionParser.country(s.name))
                TrustTunnelProfile.validate(node); require(ConnectionSafety.reason(config).isEmpty())
                if (saved.value.nodes.none { it.id == node.id }) repo.update { it.copy(subscriptions = it.subscriptions + Subscription(name = s.name, source = "manual:" + java.util.UUID.randomUUID(), nodes = listOf(node), hidden = s.hidden), selected = it.selected ?: node.id) }
            } else repo.add(repo.load(s.source, s.name).copy(hidden = s.hidden))
        }.onSuccess { added++ }.onFailure { if (it is CancellationException) throw it; failed++ }
        var rules = 0
        repo.update { state ->
            val signatures = state.rules.map { "${it.kind}|${it.vpn}|${it.values.joinToString()}" }.toSet()
            val additions = data.rules.filter { "${it.kind}|${it.vpn}|${it.values.joinToString()}" !in signatures }.also { rules = it.size }
            state.copy(rules = state.rules + additions, preferences = data.preferences ?: state.preferences)
        }
        VpnController.reload(getApplication())
        message.value = "Восстановлено подписок: $added, правил: $rules" + if (failed > 0) " · не удалось: $failed" else ""
    }
    fun removeSubscription(id: String) = task {
        repo.update { s -> val remaining = s.subscriptions.filterNot { it.id == id }; s.copy(subscriptions = remaining, selected = s.selected?.takeIf { key -> remaining.any { sub -> sub.nodes.any { it.id == key } } }) }
        if (saved.value.selectedNode == null && session.value.active) VpnController.stop(getApplication())
    }
    fun toggleSubscriptionVisibility(id: String) = task {
        val pool = CoreConfig.autoKey(saved.value)
        repo.update { state -> state.copy(subscriptions = state.subscriptions.map { if (it.id == id) it.copy(hidden = !it.hidden) else it }) }
        if (pool != CoreConfig.autoKey(saved.value)) VpnController.reload(getApplication())
    }
    fun select(node: Node) { if (node.unsupported.isNotEmpty()) { message.value = node.unsupported; return }; task { repo.update { it.copy(selected = node.id) }; VpnController.reload(getApplication()) } }
    fun favorite(node: Node) = task { repo.update { it.copy(favorites = if (node.id in it.favorites) it.favorites - node.id else it.favorites + node.id) } }
    fun preferences(value: Preferences) = task {
        require(value.mtu in 1280..1500)
        val old = saved.value.preferences; repo.update { it.copy(preferences = value) }
        if (old.ping != value.ping || old.pingTarget != value.pingTarget) withContext(Dispatchers.Main) { cancelPings(); repo.pings.value = emptyMap() }
        if (old.routing != value.routing || old.sitesInAllApps != value.sitesInAllApps || old.allowLan != value.allowLan || old.dnsResolver != value.dnsResolver || old.mtu != value.mtu || old.routingDiagnostics != value.routingDiagnostics || old.ipv6 != value.ipv6 || old.autoServer != value.autoServer || old.tlsFragment != value.tlsFragment) VpnController.reload(getApplication())
        if (value.autoServer && !old.autoServer && CoreConfig.autoNodes(saved.value).size < 2) message.value = "Для автовыбора нужно минимум два сервера (TrustTunnel не участвует)"
    }
    fun refreshAll() { saved.value.subscriptions.filter { remoteSubscription(it.source) }.forEach(::refresh) }
    override fun onCleared() { cancelPings(); origin.close(); super.onCleared() }
    fun saveAppRules(apps: List<InstalledApp>, actions: Map<String, Boolean>) = task {
        require(actions.size <= 256)
        repo.update { state ->
            val rules = replaceAppRules(state.rules, actions, apps.associate { it.packageName to it.label }, System.currentTimeMillis())
            rules.forEach(CoreConfig::validateRule)
            state.copy(rules = rules)
        }
        VpnController.reload(getApplication()); message.value = "Сохранено правил приложений: ${actions.size}"
    }
    fun saveRule(rule: Rule) = task { CoreConfig.validateRule(rule); if (rule.kind in listOf(RuleKind.GEOSITE, RuleKind.GEOIP)) rule.values.forEach { repo.geo((if (rule.kind == RuleKind.GEOSITE) "geosite-" else "geoip-") + it) }; repo.update { state ->
            val index = state.rules.indexOfFirst { it.id == rule.id }
            val rules = state.rules.toMutableList()
            if (index < 0) rules.add(rule) else rules[index] = rule.copy(created = rules[index].created)
            state.copy(rules = rules)
        }; VpnController.reload(getApplication()) }
    fun removeRule(id: String) = task { repo.update { it.copy(rules = it.rules.filterNot { r -> r.id == id }) }; VpnController.reload(getApplication()) }
    fun preset(rules: List<Rule>) = task { repo.update { state -> val signatures = state.rules.map { "${it.kind}|${it.vpn}|${it.values.joinToString()}" }.toSet(); val additions = rules.filter { "${it.kind}|${it.vpn}|${it.values.joinToString()}" !in signatures }; state.copy(rules = state.rules + additions.mapIndexed { i, r -> r.copy(created = System.currentTimeMillis() + i) }) }; VpnController.reload(getApplication()); message.value = "Готовые правила добавлены" }
    fun ping(node: Node) { if (pingJobs[node.id]?.isActive == true || node.unsupported.isNotEmpty()) return
        val preferences = saved.value.preferences
        val method = preferences.ping
        val target = preferences.pingTarget
        repo.pings.value = repo.pings.value + (node.id to (repo.pings.value[node.id] ?: PingResult(method = method)).copy(running = true, queued = true))
        val job = viewModelScope.launch(start = CoroutineStart.LAZY) {
            try {
                checkPing(node, preferences, method, target)
            } finally {
                if (pingJobs[node.id] === coroutineContext[Job]) pingJobs.remove(node.id)
            }
        }
        pingJobs[node.id] = job
        job.start()
    }
    fun cancelPings() {
        val jobs = pingJobs.values.toList()
        pingJobs.clear()
        jobs.forEach { it.cancel() }
        repo.pings.value = repo.pings.value.mapValues { (_, ping) -> ping.copy(running = false, queued = false) }
    }
    private suspend fun checkPing(node: Node, preferences: Preferences, method: PingMethod, target: PingTarget) {
            val limit = if (method == PingMethod.TCP) tcpPingLimit else httpsPingLimit
            limit.withPermit {
                repo.pings.value = repo.pings.value + (node.id to (repo.pings.value[node.id] ?: PingResult(method = method)).copy(running = true, queued = false))
                val result = withContext(Dispatchers.IO) { runCatching {
                    if (method == PingMethod.TCP) {
                        NativeCore.bounded(8000) { NativeCore.setup(getApplication()); val platform = AndroidPlatform(getApplication()); try { io.nekohasekai.libbox.Libbox.bebekonTCPProbe(node.host, node.port, platform) } finally { platform.close() } }
                    } else NativeCore.checkEndpoint(getApplication(), probeState(node, preferences), if (method == PingMethod.HTTPS_HEAD) "HEAD" else "GET")
                } }
                currentCoroutineContext().ensureActive()
                val state = saved.value
                if (state.preferences.ping != method || state.preferences.pingTarget != target ||
                    state.subscriptions.none { sub -> sub.nodes.any { it.id == node.id && it.outbound == node.outbound } }) {
                    repo.pings.value = repo.pings.value - node.id
                    return@withPermit
                }
                repo.pings.value = repo.pings.value + (node.id to result.fold({ PingResult(millis = it.coerceAtLeast(1), method = method, target = target) }, { PingResult(failed = true, method = method, target = target, failureLabel = probeFailureLabel(it)) }))
                if (result.isSuccess) detectCountry(node)
            }
    }
    fun pingAll() { saved.value.visibleNodes.forEach(::ping) }
    private val countryLimit = Semaphore(2)
    private val countryJobs = mutableSetOf<String>()
    private val exitGeo = GeoLookup()
    private suspend fun rememberCountries(found: Map<String, String>) {
        if (found.all { (id, code) -> saved.value.detectedCountries[id] == code }) return
        withContext(Dispatchers.IO) {
            runCatching {
                repo.update { s ->
                    val ids = s.nodes.mapTo(hashSetOf()) { it.id }
                    s.copy(detectedCountries = (s.detectedCountries + found).filterKeys { it in ids })
                }
            }
        }
    }
    /** Asks a location service through the server itself, so it sees the VPN exit rather than the user's IP. */
    private fun detectCountry(node: Node) {
        val state = saved.value
        if (!state.preferences.mapLocation || node.country.isNotBlank() || node.id in state.detectedCountries || !countryJobs.add(node.id)) return
        viewModelScope.launch {
            try {
                countryLimit.withPermit {
                    val code = withContext(Dispatchers.IO) { runCatching { exitGeo.lookup("") { url -> exitReply(node, url) } }.getOrNull() }?.country.orEmpty()
                    if (code.matches(Regex("[A-Z]{2}"))) rememberCountries(mapOf(node.id to code))
                }
            } finally { countryJobs.remove(node.id) }
        }
    }
    private fun exitReply(node: Node, url: String): GeoReply = try {
        NativeCore.probe(getApplication(), probeState(node, saved.value.preferences), "GET", url).let { GeoReply(it.statusCode, it.body) }
    } catch (e: Exception) { e.message?.removePrefix("probe HTTP ")?.toIntOrNull()?.let { GeoReply(it) } ?: throw e }
    private fun probeState(node: Node, preferences: Preferences) = SavedState(subscriptions = listOf(Subscription(name = "probe", source = "", nodes = listOf(node))), selected = node.id, preferences = preferences)
    fun receive(intent: Intent?) { val text = when (intent?.action) { Intent.ACTION_SEND -> intent.getStringExtra(Intent.EXTRA_TEXT); Intent.ACTION_VIEW -> intent.dataString; else -> null }
        if (text.isNullOrBlank()) return
        val link = ImportLink.decode(text)
        if (link == null) message.value = "Ссылка Bebekon повреждена или ведёт не на подписку" else importText.value = link
    }
}
