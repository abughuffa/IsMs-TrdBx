package com.example.smsgateway.sms

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.provider.Telephony
import android.telephony.SmsMessage
import com.example.smsgateway.db.InboxDb
import com.example.smsgateway.log.Log
import com.example.smsgateway.service.WebhookDispatcher

class SmsReceiver : BroadcastReceiver() {

    companion object {
        private const val TAG = "SmsReceiver"
        // SubscriptionManager.EXTRA_SUBSCRIPTION_INDEX (API 30), and the older name still sent.
        private const val EXTRA_SUBSCRIPTION_INDEX = "android.telephony.extra.SUBSCRIPTION_INDEX"
        private const val EXTRA_SUBSCRIPTION_LEGACY = "subscription"
        private const val PRUNE_EVERY = 200L
    }

    override fun onReceive(context: Context, intent: Intent) {
        if (intent.action != Telephony.Sms.Intents.SMS_RECEIVED_ACTION) return

        val pdus = intent.extras?.get("pdus") as? Array<*>
            ?: run {
                Log.w(TAG, "SMS_RECEIVED with no pdus extra")
                return
            }

        val db = InboxDb.get(context.applicationContext)
        // The SIM it arrived on: the broadcast carries the subscription id (Telephony.Sms.SUBSCRIPTION_ID
        // is a column name, not this extra). Stored as the slot index (0, 1), as /send takes it.
        val subId = intent.getIntExtra(
            EXTRA_SUBSCRIPTION_INDEX,
            intent.getIntExtra(EXTRA_SUBSCRIPTION_LEGACY, -1)
        )
        val simSlot = SmsSender.slotOfSubscription(context, subId)

        for (obj in pdus) {
            val pdu = obj as? ByteArray ?: continue

            // Use SmsMessage only for from/body/timestamp — UDH comes from
            // the raw PDU (getUserDataHeader is blocked on Android 9+).
            val m = try {
                SmsMessage.createFromPdu(pdu)
            } catch (t: Throwable) {
                Log.w(TAG, "createFromPdu failed: ${t.message}")
                continue
            }

            val from = m.displayOriginatingAddress ?: "unknown"
            val body = m.displayMessageBody ?: ""
            val ts   = if (m.timestampMillis > 0L) m.timestampMillis
            else System.currentTimeMillis()

            val udh = UdhExtractor.extract(pdu)

            val id = db.insert(
                from       = from,
                body       = body,
                ts         = ts,
                simSlot    = simSlot,
                concatRef  = udh?.concatRef,
                partNumber = udh?.partNumber,
                totalParts = udh?.totalParts
            )
            if (db.incr("stat.received") % PRUNE_EVERY == 0L) {
                val removed = db.prune()
                if (removed > 0) Log.i(TAG, "Pruned $removed old row(s)")
            }

            Log.i(TAG, "Stored inbound #$id from $from" +
                    (udh?.let { " [part ${it.partNumber}/${it.totalParts} ref=${it.concatRef}]" } ?: ""))

            WebhookDispatcher.dispatch(
                context,
                id         = id,
                from       = from,
                body       = body,
                ts         = ts,
                simSlot    = simSlot,
                concatRef  = udh?.concatRef,
                partNumber = udh?.partNumber,
                totalParts = udh?.totalParts
            )
        }
    }
}