package com.bebekon.vpn

import android.app.Application
import android.content.Context
import android.provider.Settings
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import android.util.AtomicFile
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.asStateFlow
import org.json.JSONObject
import java.io.File
import java.net.HttpURLConnection
import java.net.URI
import java.security.KeyStore
import javax.crypto.Cipher
import javax.crypto.KeyGenerator
import javax.crypto.SecretKey
import javax.crypto.spec.GCMParameterSpec

class BebekonApplication : Application() {
    lateinit var repository: Repository; private set
    lateinit var updates: AppUpdater; private set
    override fun onCreate() { super.onCreate(); repository = Repository(this); updates = AppUpdater(this) }
}
val Context.repo get() = (applicationContext as BebekonApplication).repository

class Repository(private val context: Context) {
    private val file = AtomicFile(File(context.filesDir, "settings.enc"))
    private val key: SecretKey by lazy {
        val store = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }
        (store.getKey("bebekon-settings", null) as? SecretKey) ?: KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore").apply { init(KeyGenParameterSpec.Builder("bebekon-settings", KeyProperties.PURPOSE_ENCRYPT or KeyProperties.PURPOSE_DECRYPT).setBlockModes(KeyProperties.BLOCK_MODE_GCM).setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE).setKeySize(256).build()) }.generateKey()
    }
    private var readFailure = ""
    private val mutable = MutableStateFlow(read())
    val state = mutable.asStateFlow()
    val pings = MutableStateFlow<Map<String, PingResult>>(emptyMap())
    val logs = MutableStateFlow<List<String>>(emptyList())
    val routingLogs = MutableStateFlow<List<String>>(emptyList())
    @Synchronized fun routingLog(message: String, saved: SavedState) {
        if (state.value.preferences.routingDiagnostics) routingLogs.value = (routingLogs.value + redactRoutingLog(message, saved)).takeLast(200)
    }
    val storageError = MutableStateFlow(readFailure)
    private fun read(): SavedState = try {
        if (!file.baseFile.exists()) SavedState() else {
            val data = file.readFully(); require(data.size > 28); val cipher = Cipher.getInstance("AES/GCM/NoPadding"); cipher.init(Cipher.DECRYPT_MODE, key, GCMParameterSpec(128, data.copyOfRange(0, 12)))
            SavedState.fromJson(JSONObject(cipher.doFinal(data.copyOfRange(12, data.size)).toString(Charsets.UTF_8)))
        }
    } catch (_: Exception) { readFailure = "Не удалось расшифровать настройки. Исходный файл сохранён"; SavedState() }
    @Synchronized fun update(change: (SavedState) -> SavedState) {
        check(readFailure.isEmpty()) { readFailure }
        val next = change(mutable.value); val cipher = Cipher.getInstance("AES/GCM/NoPadding"); cipher.init(Cipher.ENCRYPT_MODE, key)
        val stream = file.startWrite()
        try { stream.write(cipher.iv); stream.write(cipher.doFinal(next.toJson().toString().toByteArray())); file.finishWrite(stream); mutable.value = next } catch (e: Exception) { file.failWrite(stream); throw e }
    }
    @Synchronized fun log(message: String) { logs.value = (logs.value + "${java.text.SimpleDateFormat("HH:mm:ss", java.util.Locale.ROOT).format(java.util.Date())}  ${redactRoutingLog(message, mutable.value)}").takeLast(100) }
    fun geo(name: String): JSONObject = try { JSONObject(context.assets.open("geo/$name.json").bufferedReader().use { it.readText() }) } catch (_: Exception) { error("Набор $name не включён в приложение") }
    fun presets(): List<Pair<String, List<Rule>>> {
        fun rules(o: JSONObject): List<Rule> = o.optJSONArray("rules")?.objects()?.mapNotNull { r ->
            val kind = when (r.optString("kind")) { "site" -> RuleKind.DOMAIN; "contains" -> RuleKind.KEYWORD; "geoSite" -> RuleKind.GEOSITE; "geoIp" -> RuleKind.GEOIP; "cidr" -> RuleKind.CIDR; else -> null }
            kind?.let { Rule(name = r.getString("name"), kind = it, values = r.getJSONArray("values").strings(), vpn = r.optBoolean("useVpn", true)) }
        } ?: o.getJSONArray("domains").strings().let { listOf(Rule(name = o.getString("name"), kind = RuleKind.DOMAIN, values = it)) }
        val list = mutableListOf<Pair<String, List<Rule>>>()
        for (name in listOf("admin", "russia")) { val o = JSONObject(context.assets.open("presets/$name.json").bufferedReader().use { it.readText() }); list += o.getString("name") to rules(o) }
        org.json.JSONArray(context.assets.open("presets/services.json").bufferedReader().use { it.readText() }).objects().forEach { list += it.getString("name") to rules(it) }
        return list
    }
    fun load(source: String, name: String, onSkipped: (Int) -> Unit = {}): Subscription {
        val text = source.trim(); var content = text; var title = name.trim(); var info = ""; var interval = 0; var support = ""; var web = ""; var announce = ""
        val remote = if (text.startsWith("tt://", true)) TrustTunnelProfile.link(text).second ?: text else text
        if (remote.startsWith("https://") || remote.startsWith("http://")) {
            val original = URI(remote); require(original.scheme == "https" || original.host in listOf("localhost", "127.0.0.1", "[::1]")) { "Для ссылки подписки нужен HTTPS" }
            require(original.host != null && original.rawFragment == null) { "Повреждённый адрес подписки" }
            val auth = original.userInfo?.let {
                val username = it.substringBefore(':'); val password = it.substringAfter(':', "")
                require(username.isNotBlank() && username.length <= 1024 && password.length <= 4096 && it.none(Char::isISOControl)) { "Повреждённая авторизация подписки" }
                "Basic " + java.util.Base64.getEncoder().encodeToString("$username:$password".toByteArray(Charsets.UTF_8))
            }
            val u = URI(original.scheme + "://" + original.rawAuthority.substringAfterLast('@') + (original.rawPath ?: "") + (original.rawQuery?.let { "?$it" } ?: ""))
            val budget = NetworkBudget(20_000)
            val device = digest("bebekon-android:" + Settings.Secure.getString(context.contentResolver, Settings.Secure.ANDROID_ID))
            val redirects = SubscriptionRedirects(u)
            var current = u
            while (true) {
                val connection = directConnection(context, current.toURL())
                try {
                    connection.connectTimeout = budget.timeoutMillis(10_000)
                    connection.readTimeout = budget.timeoutMillis(10_000)
                    connection.instanceFollowRedirects = false
                    connection.setRequestProperty("User-Agent", "clash.meta BebekonAndroid/${BuildConfig.VERSION_NAME}")
                    connection.setRequestProperty("Accept", "text/yaml, application/json, text/plain, */*")
                    if (auth != null) connection.setRequestProperty("Authorization", auth)
                    connection.setRequestProperty("x-hwid", device)
                    connection.setRequestProperty("x-device-os", "Android"); connection.setRequestProperty("x-ver-os", android.os.Build.VERSION.RELEASE)
                    val status = connection.responseCode
                    budget.check()
                    if (status in SubscriptionRedirects.codes) {
                        current = redirects.next(current, connection.getHeaderField("Location"))
                        continue
                    }
                    require(status != 429) { "Провайдер временно ограничил частоту запросов (HTTP 429). Попробуйте позже" }
                    require(status !in 500..599) { "Сервис подписок временно недоступен (HTTP $status). Повторите попытку позже" }
                    require(status in 200..299) { "Провайдер вернул HTTP $status. Проверьте подписку и лимит устройств" }
                    connection.readTimeout = budget.timeoutMillis(10_000)
                    val data = connection.inputStream.use { it.readLimited(4 * 1024 * 1024, budget) }; content = data.toString(Charsets.UTF_8)
                    if (title.isEmpty()) { val h = connection.getHeaderField("profile-title") ?: ""; title = if (h.startsWith("base64:")) runCatching { SubscriptionParser.decode(h.substringAfter(':')) }.getOrDefault("") else h }
                    info = connection.getHeaderField("subscription-userinfo")?.take(512) ?: ""
                    interval = ProviderHeaders.updateInterval(connection.getHeaderField("profile-update-interval"))
                    support = ProviderHeaders.safeLink(connection.getHeaderField("support-url"))
                    web = ProviderHeaders.safeLink(connection.getHeaderField("profile-web-page-url"))
                    announce = ProviderHeaders.text(connection.getHeaderField("announce"), 300)
                    break
                } finally { connection.disconnect() }
            }
            if (title.isEmpty()) title = u.host
        }
        val nodes = SubscriptionParser.parse(content, onSkipped)
        if (title.isEmpty()) title = "Моя подписка"
        return Subscription(name = title.take(80), source = text, nodes = nodes, info = info, updateInterval = interval, supportUrl = support, webPageUrl = web, announce = announce)
    }
    fun add(subscription: Subscription) = update { it.withSubscription(subscription) }

    /** Decide and commit under the same lock as deletion and user edits. */
    @Synchronized fun applyRefresh(expected: Subscription, downloaded: Subscription, partial: Boolean): Pair<SavedState, SavedState>? {
        val before = mutable.value
        val next = before.refreshed(expected, downloaded, partial) ?: return null
        update { next }
        return before to next
    }
}

internal fun SavedState.refreshed(expected: Subscription, downloaded: Subscription, partial: Boolean = false): SavedState? {
    val current = subscriptions.firstOrNull { it.id == expected.id } ?: return null
    if (current.source != expected.source || current.updated != expected.updated || current.nodes != expected.nodes) return null
    val next = withSubscription(downloaded.copy(id = current.id, name = current.name, hidden = current.hidden))
    // A partial response cannot establish that the provider removed the selected server.
    if (partial && current.nodes.any { it.id == selected } && next.selectedNode == null)
        error("Не удалось прочитать выбранный сервер. Сохранена предыдущая версия подписки.")
    return next
}

internal fun SavedState.withSubscription(subscription: Subscription): SavedState {
    val old = subscriptions.firstOrNull { it.source == subscription.source }
    val sub = subscription.copy(id = old?.id ?: subscription.id, hidden = old?.hidden ?: subscription.hidden)
    val subs = if (old == null) subscriptions + sub else subscriptions.map { if (it.id == sub.id) sub else it }
    val all = subs.flatMap { it.nodes }
    val previous = selectedNode
    val current = when {
        previous == null && selected == null -> all.firstOrNull { it.unsupported.isEmpty() }?.id
        all.any { it.id == selected } -> selected
        previous != null -> all.singleOrNull { it.host == previous.host && it.port == previous.port &&
            it.protocol == previous.protocol && it.transport == previous.transport }?.id
        else -> null
    }
    val ids = all.mapTo(hashSetOf()) { it.id }
    return copy(subscriptions = subs, selected = current, favorites = favorites.intersect(ids),
        detectedCountries = detectedCountries.filterKeys { it in ids })
}

fun directConnection(context: Context, url: java.net.URL): HttpURLConnection {
    val network = PhysicalNetwork.current(context)
    return (network?.openConnection(url) ?: url.openConnection(java.net.Proxy.NO_PROXY)) as HttpURLConnection
}
/** InputStream.readNBytes is not available on all supported Android 10 devices. */
internal fun java.io.InputStream.readLimited(limit: Int, budget: NetworkBudget = NetworkBudget(20_000)): ByteArray {
    val output = java.io.ByteArrayOutputStream(); val buffer = ByteArray(8192)
    while (true) { budget.check(); val count = read(buffer); budget.check(); if (count < 0) break; require(output.size() + count <= limit) { "Файл или подписка слишком большие" }; output.write(buffer, 0, count) }
    return output.toByteArray()
}
