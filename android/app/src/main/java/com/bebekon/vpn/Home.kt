@file:OptIn(androidx.compose.material3.ExperimentalMaterial3Api::class)
package com.bebekon.vpn

import androidx.compose.animation.core.*
import androidx.compose.animation.animateColorAsState
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import kotlinx.coroutines.delay
import java.util.Locale

private val SignalGreen = Color(0xFF20D884)
private val SignalRed = Color(0xFFFF687A)

@Composable fun HomeScreen(saved: SavedState, session: Session, model: MainViewModel, toggle: () -> Unit, servers: () -> Unit, routing: () -> Unit, subscriptions: () -> Unit) {
    val origin by model.origin.point.collectAsState()
    val destination by model.origin.destination.collectAsState()
    val resolvedCountries by model.countries.collectAsState()
    val history by VpnController.trafficHistory.collectAsState()
    val pings by model.repo.pings.collectAsState()
    val visible = remember(saved.subscriptions) { saved.visibleNodes }
    val sortedServers = remember(visible, pings) { nodesByPing(visible, pings) }
    var now by remember { mutableLongStateOf(System.currentTimeMillis()) }
    LaunchedEffect(session.active, session.started) { while (session.active) { now = System.currentTimeMillis(); delay(1000) } }
    BoxWithConstraints(Modifier.fillMaxSize()) {
        val rowHeight = (maxHeight * .103f).coerceIn(64.dp, 74.dp)
        val peek = rowHeight * 4 + 44.dp
        val node = saved.selectedNode
        // Parses every server's config; recompute only when the state changes, not every second.
        val auto = remember(saved) { node != null && CoreConfig.autoNodes(saved).size >= 2 }
        BottomSheetScaffold(sheetPeekHeight = peek, sheetContainerColor = MaterialTheme.colorScheme.surface,
            sheetTonalElevation = 0.dp, sheetShadowElevation = 4.dp,
            sheetShape = RoundedCornerShape(topStart = 28.dp, topEnd = 28.dp),
            sheetDragHandle = { Box(Modifier.padding(top = 8.dp, bottom = 8.dp).size(44.dp, 4.dp).clip(CircleShape).background(MaterialTheme.colorScheme.onSurfaceVariant.copy(alpha = .65f))) },
            containerColor = MaterialTheme.colorScheme.background, sheetContent = {
                LazyColumn(Modifier.fillMaxWidth(), contentPadding = PaddingValues(start = 12.dp, end = 12.dp, bottom = 16.dp), verticalArrangement = Arrangement.spacedBy(8.dp)) {
                    // Warn before the provider cuts the connection (expiry or traffic limit).
                    val warning = saved.subscriptions.firstOrNull { sub -> sub.nodes.any { it.id == node?.id } }?.usage?.warning().orEmpty()
                    if (warning.isNotEmpty()) item {
                        DashboardCard(Modifier.fillMaxWidth().clickable(onClick = subscriptions)) {
                            Icon(Icons.Outlined.WarningAmber, null, tint = MaterialTheme.colorScheme.error)
                            Text(warning, Modifier.weight(1f).padding(horizontal = 12.dp, vertical = 12.dp), fontSize = 13.sp, fontWeight = FontWeight.SemiBold, color = MaterialTheme.colorScheme.error)
                            Icon(Icons.Outlined.ChevronRight, null, tint = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                    }
                    item {
                        DashboardCard(Modifier.fillMaxWidth().height(rowHeight).clickable(onClick = servers)) {
                            Flag(node?.displayCountry(resolvedCountries).orEmpty(), Modifier.size(42.dp, 30.dp))
                            Column(Modifier.weight(1f).fillMaxHeight().padding(horizontal = 12.dp), verticalArrangement = Arrangement.Center) {
                                Text(if (auto) "Авто" + session.autoServer.takeIf { session.phase == Phase.ON && it.isNotEmpty() }?.let { " · " + displayName(it) }.orEmpty() else node?.name?.let(::displayName) ?: "Выбрать сервер", fontSize = 17.sp, lineHeight = 20.sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                                if (auto) Text("Самый быстрый работающий сервер", fontSize = 11.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                                else if (node != null) PingText(pings[node.id] ?: PingResult(), { model.ping(node) })
                                else Text("Добавьте вашу подписку", fontSize = 11.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                            Icon(Icons.Outlined.ChevronRight, null, tint = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                    }
                    item {
                        DashboardCard(Modifier.fillMaxWidth().height(rowHeight).clickable(onClick = routing)) {
                            DashboardIcon(Icons.Outlined.SwapHoriz)
                            Column(Modifier.weight(1f).fillMaxHeight().padding(horizontal = 12.dp), verticalArrangement = Arrangement.Center) {
                                Text("Маршрутизация", fontSize = 11.sp, lineHeight = 14.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                                Text(saved.preferences.routing.label, fontSize = 15.sp, lineHeight = 19.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(top = 3.dp))
                            }
                            Icon(Icons.Outlined.ChevronRight, null, tint = MaterialTheme.colorScheme.onSurfaceVariant)
                        }
                    }
                    item {
                        DashboardCard(Modifier.fillMaxWidth().height(rowHeight).testTag("home-traffic")) {
                            TrafficValue(Modifier.weight(1f), Icons.Outlined.South, "Загрузка", session.down, history.totalDown, history.down, session.phase == Phase.ON)
                            DashboardDivider()
                            TrafficValue(Modifier.weight(1f), Icons.Outlined.North, "Отправка", session.up, history.totalUp, history.up, session.phase == Phase.ON)
                        }
                    }
                    item {
                        DashboardCard(Modifier.fillMaxWidth().height(rowHeight)) {
                            DashboardValue(Modifier.weight(1f), Icons.Outlined.Schedule, "Сессия", if (session.started > 0 && session.active) "%02d:%02d".format((now - session.started) / 60000, (now - session.started) / 1000 % 60) else "—")
                            DashboardDivider()
                            var showIp by remember(session.started, session.publicIp) { mutableStateOf(false) }
                            DashboardValue(Modifier.weight(1f).clickable(enabled = session.publicIp.isNotEmpty(), role = Role.Button, onClickLabel = if (showIp) "Скрыть IP" else "Показать IP") { showIp = !showIp },
                                if (showIp) Icons.Outlined.Visibility else Icons.Outlined.VisibilityOff, "Публичный IP",
                                if (session.publicIp.isEmpty()) "—" else if (showIp) session.publicIp else "••••", 12.sp)
                        }
                    }
                    item {
                        Surface(shape = RoundedCornerShape(17.dp), color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = .68f), border = BorderStroke(1.dp, MaterialTheme.colorScheme.outline.copy(alpha = .5f))) {
                            Column(Modifier.fillMaxWidth().padding(14.dp)) {
                                Text("Трафик · последние 2 минуты", fontSize = 13.sp, lineHeight = 17.sp, fontWeight = FontWeight.SemiBold)
                                Row(Modifier.padding(top = 12.dp), horizontalArrangement = Arrangement.spacedBy(14.dp)) {
                                    HistoryGraph("Загрузка", history.down, history.totalDown, Modifier.weight(1f))
                                    HistoryGraph("Отправка", history.up, history.totalUp, Modifier.weight(1f))
                                }
                                Text("Без запросов скорость падает до 0. График сохраняет активность в фоне, объём — за сессию.", Modifier.padding(top = 8.dp), fontSize = 10.sp, lineHeight = 14.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
                            }
                        }
                    }
                    item { Row(Modifier.fillMaxWidth().padding(top = 10.dp), verticalAlignment = Alignment.CenterVertically) { Text("Все серверы", fontSize = 18.sp, fontWeight = FontWeight.Bold, modifier = Modifier.weight(1f)); if (saved.visibleNodes.size >= 2) AutoChip(saved, model); TextButton({ model.pingAll() }) { Icon(Icons.Outlined.Speed, null, Modifier.size(17.dp)); Text("Пинг", Modifier.padding(start = 5.dp)) } } }
                    if (saved.nodes.isEmpty()) item { Button(subscriptions, Modifier.fillMaxWidth(), shape = RoundedCornerShape(14.dp)) { Text("Добавить подписку") } }
                    items(sortedServers, key = { "home-" + it.id }) { server -> ServerRow(server, server.id == saved.selected, server.id in saved.favorites, pings[server.id] ?: PingResult(), { model.select(server) }, { model.favorite(server) }, { model.ping(server) }, server.displayCountry(resolvedCountries)) }
                }
            }) { contentPadding ->
            Box(Modifier.fillMaxSize().padding(contentPadding).clip(RoundedCornerShape(0.dp))) {
                val country = node?.displayCountry(resolvedCountries)?.ifBlank { destination?.country.orEmpty() }.orEmpty()
                WorldMap(country, saved.preferences.animations, session.active, origin, destination, markerContent = {
                    if (node != null) Surface(shape = RoundedCornerShape(14.dp), color = MaterialTheme.colorScheme.background.copy(alpha = .94f), border = BorderStroke(1.dp, MaterialTheme.colorScheme.secondary.copy(alpha = .7f))) {
                        Row(Modifier.padding(horizontal = 10.dp, vertical = 2.dp), verticalAlignment = Alignment.CenterVertically) {
                            Text(if (node.country.isBlank() && country.isNotBlank()) Locale.forLanguageTag("und-$country").getDisplayCountry(Locale.forLanguageTag("ru")) else displayName(node.name), fontSize = 11.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.weight(1f, fill = false).padding(end = 6.dp))
                            PingText(pings[node.id] ?: PingResult(), { model.ping(node) })
                        }
                    }
                })
                Column(Modifier.testTag("connection-status").align(Alignment.TopCenter).padding(top = 8.dp, start = 16.dp, end = 16.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                    Surface(shape = RoundedCornerShape(22.dp), color = MaterialTheme.colorScheme.background.copy(alpha = .88f), border = BorderStroke(1.dp, MaterialTheme.colorScheme.secondary.copy(alpha = .28f))) {
                        Column(Modifier.padding(horizontal = 18.dp, vertical = 9.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                            Row(verticalAlignment = Alignment.CenterVertically) {
                                val statusColor = if (session.phase == Phase.ON) SignalGreen else if (session.phase == Phase.ERROR) SignalRed else MaterialTheme.colorScheme.secondary
                                Box(Modifier.size(9.dp).clip(CircleShape).background(statusColor))
                                Text(when (session.phase) { Phase.ON -> "Подключено"; Phase.STARTING -> "Подключение…"; Phase.RECONNECTING -> "Обновляем маршрут…"; Phase.STOPPING -> "Отключение…"; Phase.ERROR -> "Ошибка подключения"; else -> "Готов к подключению" }, Modifier.padding(start = 8.dp), fontSize = 17.sp, fontWeight = FontWeight.Bold)
                            }
                            Text(when (session.phase) { Phase.ON -> if (saved.preferences.routing == RoutingMode.ALL) "Трафик через VPN" else "VPN для выбранных приложений и сайтов"; Phase.ERROR, Phase.RECONNECTING -> session.message; else -> "Ваш маршрут. Ваш интернет." }, fontSize = 11.sp, lineHeight = 15.sp, maxLines = 2, color = MaterialTheme.colorScheme.onSurfaceVariant, modifier = Modifier.padding(top = 3.dp))
                        }
                    }
                }
                ConnectButton(session, saved.preferences.animations, toggle, Modifier.align(Alignment.BottomCenter).padding(bottom = 7.dp))
            }
        }
    }
}

@Composable private fun ConnectButton(session: Session, animations: Boolean, onClick: () -> Unit, modifier: Modifier) {
    val connected = session.phase == Phase.ON
    var pulse = 1f
    var turn = -90f
    if (animations && connected) {
        val transition = rememberInfiniteTransition(label = "connection-halo")
        val animated by transition.animateFloat(.92f, 1.05f, infiniteRepeatable(tween(1800), RepeatMode.Reverse), label = "halo")
        val rotation by transition.animateFloat(0f, 360f, infiniteRepeatable(tween(6500, easing = LinearEasing)), label = "active-rim")
        pulse = animated
        turn = rotation
    }
    val top by animateColorAsState(if (connected) Color(0xFF3BBFFF) else Color(0xFF24496D), tween(if (animations) 450 else 0), label = "power-top")
    val bottom by animateColorAsState(if (connected) Color(0xFF1255CB) else Color(0xFF102D4C), tween(if (animations) 450 else 0), label = "power-bottom")
    val rim by animateColorAsState(if (connected) Color(0xFF72C7F5) else Color(0xFF6296BE), tween(if (animations) 450 else 0), label = "power-rim")
    Box(modifier.size(168.dp), contentAlignment = Alignment.Center) {
        Canvas(Modifier.fillMaxSize()) {
            val center = Offset(size.width / 2, size.height / 2)
            drawCircle(Brush.radialGradient(listOf(rim.copy(alpha = if (connected) .4f else .12f), Color.Transparent), center = center, radius = size.minDimension / 2), size.minDimension / 2 * pulse)
            drawCircle(rim.copy(alpha = .24f), size.minDimension * .438f, style = Stroke(1.dp.toPx()))
            if (connected) drawArc(rim.copy(alpha = .7f), if (animations) turn else -90f, 80f, false, topLeft = Offset(size.width * .062f, size.height * .062f), size = androidx.compose.ui.geometry.Size(size.width * .876f, size.height * .876f), style = Stroke(1.5.dp.toPx(), cap = StrokeCap.Round))
        }
        Box(Modifier.size(134.dp).clip(CircleShape).background(Brush.radialGradient(listOf(top, bottom), center = Offset(40f * androidx.compose.ui.platform.LocalDensity.current.density, 24f * androidx.compose.ui.platform.LocalDensity.current.density), radius = 140f * androidx.compose.ui.platform.LocalDensity.current.density))
            .border(1.dp, rim, CircleShape)
            .clickable(enabled = session.phase != Phase.STOPPING, role = Role.Button, onClick = onClick)
            .semantics { contentDescription = if (session.active) "Отключить VPN" else "Подключить VPN" }, contentAlignment = Alignment.Center) {
            Column(horizontalAlignment = Alignment.CenterHorizontally) {
                if (session.busy) CircularProgressIndicator(Modifier.size(43.dp), color = Color.White, strokeWidth = 2.5.dp)
                else Icon(Icons.Outlined.PowerSettingsNew, null, Modifier.size(49.dp), tint = Color.White)
                Text(when (session.phase) { Phase.STARTING, Phase.RECONNECTING -> "Отменить"; Phase.STOPPING -> "Отключение…"; Phase.ON -> "Отключить"; else -> "Подключить" }, fontSize = 14.sp, fontWeight = FontWeight.SemiBold, color = Color.White, modifier = Modifier.padding(top = 7.dp))
            }
        }
    }
}

@Composable private fun DashboardCard(modifier: Modifier, content: @Composable RowScope.() -> Unit) {
    Surface(modifier, shape = RoundedCornerShape(17.dp), color = MaterialTheme.colorScheme.surfaceVariant.copy(alpha = .68f), border = BorderStroke(1.dp, MaterialTheme.colorScheme.secondary.copy(alpha = .12f))) {
        Row(Modifier.fillMaxSize().padding(horizontal = 12.dp, vertical = 6.dp), verticalAlignment = Alignment.CenterVertically, content = content)
    }
}
@Composable private fun DashboardIcon(icon: ImageVector) {
    Box(Modifier.size(34.dp).clip(CircleShape).background(MaterialTheme.colorScheme.secondary.copy(alpha = .10f)), contentAlignment = Alignment.Center) { Icon(icon, null, Modifier.size(23.dp), tint = MaterialTheme.colorScheme.secondary) }
}
@Composable private fun DashboardDivider() { Box(Modifier.padding(horizontal = 8.dp).width(1.dp).height(32.dp).background(MaterialTheme.colorScheme.secondary.copy(alpha = .22f))) }
@Composable private fun DashboardValue(modifier: Modifier, icon: ImageVector, label: String, value: String, fontSize: TextUnit = 16.sp) {
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        DashboardIcon(icon)
        Column(Modifier.weight(1f).fillMaxHeight().padding(start = 8.dp), verticalArrangement = Arrangement.Center) {
            Text(label, fontSize = 10.sp, lineHeight = 13.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Text(value, fontSize = fontSize, lineHeight = (fontSize.value + 4).sp, fontWeight = FontWeight.Bold, maxLines = 1, overflow = TextOverflow.Ellipsis, modifier = Modifier.padding(top = 3.dp))
        }
    }
}
@Composable private fun TrafficValue(modifier: Modifier, icon: ImageVector, label: String, bytes: Long, total: Long, samples: List<Long>, online: Boolean) {
    Row(modifier, verticalAlignment = Alignment.CenterVertically) {
        DashboardIcon(icon)
        Column(Modifier.weight(1f).fillMaxHeight().padding(start = 8.dp), verticalArrangement = Arrangement.Center) {
            Text(label, fontSize = 10.sp, lineHeight = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Row(verticalAlignment = Alignment.Bottom) {
                Text(if (online) String.format(Locale.ROOT, "%.1f", bytes * 8.0 / 1_000_000) else "—", fontSize = 16.sp, lineHeight = 19.sp, fontWeight = FontWeight.Bold)
                if (online) Text(" Мбит/с", fontSize = 9.sp, lineHeight = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant, modifier = Modifier.padding(bottom = 2.dp))
            }
            Text(trafficGb(total), fontSize = 9.sp, lineHeight = 12.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
            Sparkline(samples, Modifier.fillMaxWidth().height(8.dp))
        }
    }
}
@Composable private fun HistoryGraph(label: String, samples: List<Long>, total: Long, modifier: Modifier) {
    Column(modifier) {
        Text(label, fontSize = 11.sp, lineHeight = 14.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
        Text(trafficGb(total), fontSize = 15.sp, lineHeight = 19.sp, fontWeight = FontWeight.SemiBold)
        Text(String.format(Locale.ROOT, "%.1f МБ за сессию", total / 1_000_000.0), fontSize = 10.sp, lineHeight = 13.sp, color = MaterialTheme.colorScheme.onSurfaceVariant)
        Sparkline(samples, Modifier.fillMaxWidth().height(64.dp).padding(top = 8.dp))
    }
}
@Composable private fun Sparkline(samples: List<Long>, modifier: Modifier) {
    val color = MaterialTheme.colorScheme.secondary
    Canvas(modifier) {
        if (samples.size < 2) { drawLine(color.copy(alpha = .3f), Offset(0f, size.height - 1), Offset(size.width, size.height - 1), 1f); return@Canvas }
        val max = samples.max().coerceAtLeast(1024).toFloat()
        val path = Path(); samples.forEachIndexed { i, v -> val x = i * size.width / (samples.size - 1); val y = size.height - (v / max * (size.height - 1)); if (i == 0) path.moveTo(x, y) else path.lineTo(x, y) }
        drawPath(path, color, style = Stroke(1.5.dp.toPx(), cap = StrokeCap.Round, join = StrokeJoin.Round))
    }
}
private fun displayName(value: String) = value.replace(Regex("[\\x{1F1E6}-\\x{1F1FF}]"), "").trim()
