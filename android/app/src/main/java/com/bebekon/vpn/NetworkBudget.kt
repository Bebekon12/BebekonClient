package com.bebekon.vpn

/** A slow peer must not reset the entire operation budget on every byte received. */
internal class NetworkBudget(milliseconds: Long, private val clock: () -> Long = System::nanoTime) {
    private val started = clock()
    private val maximum = milliseconds * 1_000_000
    init { require(milliseconds in 1..600_000) }
    private fun remaining(): Long {
        val left = maximum - (clock() - started)
        require(left > 0) { "Превышено время загрузки. Повторите попытку" }
        return left
    }
    fun check() { remaining() }
    fun timeoutMillis(limit: Int): Int = (remaining() / 1_000_000).coerceIn(1, limit.toLong()).toInt()
}
