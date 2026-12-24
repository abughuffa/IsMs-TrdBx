package com.example.smsgateway.sms

import android.app.Activity
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.telephony.SmsManager
import android.telephony.SmsMessage
import com.example.smsgateway.db.InboxDb
import com.example.smsgateway.log.Log
import com.example.smsgateway.service.WebhookDispatcher

/**
 * Receives SMS_SENT / SMS_DELIVERED result broadcasts fired by the
 * telephony stack in response to the PendingIntents we attach in SmsSender.
 *
 * Each result is stored per part (InboxDb.recordPartResult). When the message's overall status
 * changes, the change becomes a send event: GET /outbox serves it and the webhook pushes it.
 *
 * The PendingIntents are addressed to our own package, so this receiver is
 * not exported and only sees intents we created.
 */
class SmsStatusReceiver : BroadcastReceiver() {

    companion object {
        const val TAG = "SmsStatus"
        const val ACTION_SENT = "com.example.smsgateway.SMS_SENT"
        const val ACTION_DELIVERED = "com.example.smsgateway.SMS_DELIVERED"
        const val EXTRA_REFERENCE = "reference"
        const val EXTRA_PART_INDEX = "part_index"
    }

    override fun onReceive(context: Context, intent: Intent) {
        val reference = intent.getStringExtra(EXTRA_REFERENCE) ?: return
        val partIndex = intent.getIntExtra(EXTRA_PART_INDEX, 0)
        val db = InboxDb.get(context.applicationContext)

        val event = when (intent.action) {
            ACTION_SENT -> {
                val ok = resultCode == Activity.RESULT_OK
                val reason = if (ok) null else sentFailureReason(resultCode, intent)
                Log.i(TAG, "SMS_SENT ref=$reference part=$partIndex ok=$ok err=$reason")
                if (!ok) db.incr("stat.sent_failed")
                db.recordPartResult(reference, partIndex, delivery = false, ok = ok, error = reason)
            }
            ACTION_DELIVERED -> {
                val outcome = deliveryOutcome(intent)
                Log.i(TAG, "SMS_DELIVERED ref=$reference part=$partIndex outcome=$outcome")
                when (outcome) {
                    Delivery.PENDING -> null // a final report follows
                    Delivery.DELIVERED ->
                        db.recordPartResult(reference, partIndex, delivery = true, ok = true, error = null)
                    Delivery.FAILED ->
                        db.recordPartResult(reference, partIndex, delivery = true, ok = false,
                            error = "The network reported the message as not delivered")
                }
            }
            else -> null
        }

        if (event != null) WebhookDispatcher.dispatchSendEvent(context, event)
    }

    private enum class Delivery { DELIVERED, PENDING, FAILED }

    /**
     * Reads the status report PDU the network sent back. GSM (3GPP TS 23.040, TP-Status):
     * 0x00–0x1F completed, 0x20–0x3F still trying, 0x40 and up failed. CDMA: 0 is delivered.
     * Without a PDU only the broadcast's result code is left.
     */
    private fun deliveryOutcome(intent: Intent): Delivery {
        val pdu = intent.getByteArrayExtra("pdu")
            ?: return if (resultCode == Activity.RESULT_OK) Delivery.DELIVERED else Delivery.FAILED
        val format = intent.getStringExtra("format") ?: "3gpp"
        val status = try {
            SmsMessage.createFromPdu(pdu, format)?.status
        } catch (t: Throwable) {
            Log.w(TAG, "Could not read the delivery report: ${t.message}")
            null
        } ?: return if (resultCode == Activity.RESULT_OK) Delivery.DELIVERED else Delivery.FAILED

        if (format == "3gpp2") return if (status == 0) Delivery.DELIVERED else Delivery.FAILED
        return when {
            status < 0x20 -> Delivery.DELIVERED
            status < 0x40 -> Delivery.PENDING
            else -> Delivery.FAILED
        }
    }

    private fun sentFailureReason(code: Int, intent: Intent): String {
        val text = when (code) {
            SmsManager.RESULT_ERROR_GENERIC_FAILURE -> "Generic failure"
            SmsManager.RESULT_ERROR_RADIO_OFF -> "Radio off (airplane mode?)"
            SmsManager.RESULT_ERROR_NULL_PDU -> "No PDU"
            SmsManager.RESULT_ERROR_NO_SERVICE -> "No service"
            // Literal values: these constants are newer than minSdk 26.
            5 -> "Sending limit exceeded"     // RESULT_ERROR_LIMIT_EXCEEDED
            7 -> "Short code not allowed"     // RESULT_ERROR_SHORT_CODE_NOT_ALLOWED
            8 -> "Short code never allowed"   // RESULT_ERROR_SHORT_CODE_NEVER_ALLOWED
            else -> "Send failed (code $code)"
        }
        // Some radios add a network error code.
        val errorCode = intent.getIntExtra("errorCode", -1)
        return if (errorCode >= 0) "$text, network error $errorCode" else text
    }
}
