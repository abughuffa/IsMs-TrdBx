package com.example.smsgateway.service

import android.content.Context
import com.example.smsgateway.db.InboxDb
import com.example.smsgateway.log.Log
import com.example.smsgateway.model.SendEvent
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.io.OutputStreamWriter
import java.net.HttpURLConnection
import java.net.URL
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

/**
 * Pushes to the webhook the server registered (POST /webhook):
 *  • an inbound SMS (or one part of a long one):
 *      { id, from, body, ts, simSlot?, refNumber?, partNumber?, totalParts? }
 *  • a change of an outbound message's status:
 *      { type: "status", id, reference, status, error?, ts }
 * Each push is signed: X-Signature is the hex HMAC-SHA256 of the body with the webhook secret.
 * There is one try per push; the server reads /inbox and /outbox for anything missed.
 */
object WebhookDispatcher {

    private const val TAG = "Webhook"

    private val scope = CoroutineScope(Dispatchers.IO + SupervisorJob())

    fun dispatch(
        context: Context,
        id: Long,
        from: String,
        body: String,
        ts: Long,
        simSlot:    Int? = null,
        concatRef:  Int? = null,
        partNumber: Int? = null,
        totalParts: Int? = null,
    ) {
        val payload = buildJsonObject {
            put("id",   id)
            put("from", from)
            put("body", body)
            put("ts",   ts)
            if (simSlot != null && simSlot >= 0) put("simSlot",    simSlot)
            if (concatRef  != null) put("refNumber",  concatRef)
            if (partNumber != null) put("partNumber", partNumber)
            if (totalParts != null) put("totalParts", totalParts)
        }.toString()

        post(context, payload)
    }

    fun dispatchSendEvent(context: Context, event: SendEvent) {
        val payload = buildJsonObject {
            put("type", "status")
            put("id", event.id)
            put("reference", event.reference)
            put("status", event.status)
            if (event.error != null) put("error", event.error)
            put("ts", event.ts)
        }.toString()

        post(context, payload)
    }

    private fun post(context: Context, payload: String) {
        val db = InboxDb.get(context.applicationContext)
        val url = db.getMeta("webhook.url") ?: return
        val secret = db.getMeta("webhook.secret")

        scope.launch {
            try {
                val conn = (URL(url).openConnection() as HttpURLConnection).apply {
                    requestMethod = "POST"
                    doOutput = true
                    connectTimeout = 5000
                    readTimeout = 5000
                    setRequestProperty("Content-Type", "application/json; charset=utf-8")
                    if (!secret.isNullOrBlank()) {
                        setRequestProperty("X-Signature", hmacSha256(payload, secret))
                    }
                }
                OutputStreamWriter(conn.outputStream, Charsets.UTF_8).use { it.write(payload) }
                Log.i(TAG, "Webhook $url -> HTTP ${conn.responseCode}")
                conn.disconnect()
            } catch (t: Throwable) {
                Log.w(TAG, "Webhook failed: ${t.message}")
            }
        }
    }

    private fun hmacSha256(data: String, key: String): String {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key.toByteArray(Charsets.UTF_8), "HmacSHA256"))
        return mac.doFinal(data.toByteArray(Charsets.UTF_8)).joinToString("") {
            "%02x".format(it.toInt() and 0xFF)
        }
    }
}
