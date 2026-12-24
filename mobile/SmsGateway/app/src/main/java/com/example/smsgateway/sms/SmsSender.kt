package com.example.smsgateway.sms

import android.Manifest
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.os.Build
import android.telephony.SmsManager
import android.telephony.SubscriptionManager
import android.telephony.TelephonyManager
import androidx.core.content.ContextCompat
import com.example.smsgateway.db.InboxDb
import com.example.smsgateway.log.Log
import java.util.UUID

data class SendResult(
    val ok: Boolean,
    val error: String? = null,
    val reference: String = ""
)

object SmsSender {

    private const val TAG = "SmsSender"

    fun send(
        context: Context,
        phone: String,
        message: String,
        simSlot: Int = 0,
        reference: String = UUID.randomUUID().toString()
    ): SendResult {
        val db = InboxDb.get(context.applicationContext)
        return try {
            val sms = when (val pick = smsManagerForSlot(context, simSlot)) {
                is SimPick.Found -> pick.manager
                is SimPick.Unavailable -> return SendResult(false, pick.reason, reference)
            }

            val parts = sms.divideMessage(message)

            // Each PendingIntent needs its own request code: with FLAG_UPDATE_CURRENT, equal codes
            // make a later send overwrite the extras (reference, part) of an earlier one still pending.
            val last = db.incr("pi.seq", by = 2L * parts.size)
            val first = last - 2L * parts.size + 1

            val sentIntents = ArrayList<PendingIntent>(parts.size)
            val deliveredIntents = ArrayList<PendingIntent>(parts.size)

            parts.forEachIndexed { idx, _ ->
                sentIntents += statusIntent(
                    context, SmsStatusReceiver.ACTION_SENT, reference, idx, (first + 2 * idx).toInt()
                )
                deliveredIntents += statusIntent(
                    context, SmsStatusReceiver.ACTION_DELIVERED, reference, idx, (first + 2 * idx + 1).toInt()
                )
            }

            // Before handing it over, so no result can arrive for an unknown reference.
            db.recordQueued(reference, parts.size)

            if (parts.size == 1) {
                sms.sendTextMessage(phone, null, parts[0], sentIntents[0], deliveredIntents[0])
            } else {
                sms.sendMultipartTextMessage(
                    phone, null, parts, sentIntents, deliveredIntents
                )
            }
            Log.i(TAG, "SMS queued to $phone (${parts.size} part(s)) ref=$reference sim=$simSlot")
            SendResult(ok = true, reference = reference)
        } catch (t: Throwable) {
            Log.e(TAG, "send() failed", t)
            val error = t.message ?: t.javaClass.simpleName
            try { db.recordFailed(reference, error) } catch (_: Throwable) { }
            SendResult(ok = false, error = error, reference = reference)
        }
    }

    private fun statusIntent(
        context: Context,
        action: String,
        reference: String,
        partIndex: Int,
        requestCode: Int
    ): PendingIntent {
        val intent = Intent(action)
            .setPackage(context.packageName)
            .putExtra(SmsStatusReceiver.EXTRA_REFERENCE, reference)
            .putExtra(SmsStatusReceiver.EXTRA_PART_INDEX, partIndex)
        // Mutable: telephony adds the result extras (the delivery report's "pdu" and "format").
        val mutability = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S)
            PendingIntent.FLAG_MUTABLE else 0
        return PendingIntent.getBroadcast(
            context,
            requestCode,
            intent,
            PendingIntent.FLAG_UPDATE_CURRENT or mutability
        )
    }

    private sealed interface SimPick {
        data class Found(val manager: SmsManager) : SimPick
        data class Unavailable(val reason: String) : SimPick
    }

    /**
     * The SmsManager of the SIM in [slot] (0 = first SIM slot, 1 = second).
     * Slot 0 falls back to the default SIM when the SIMs cannot be listed (single-SIM phones,
     * READ_PHONE_STATE not granted). Any other slot must exist: another SIM is never used instead.
     */
    private fun smsManagerForSlot(context: Context, slot: Int): SimPick {
        fun fallback(reason: String): SimPick =
            if (slot == 0) defaultSmsManager(context)?.let { SimPick.Found(it) }
                ?: SimPick.Unavailable("SMS manager unavailable")
            else SimPick.Unavailable(reason)

        if (ContextCompat.checkSelfPermission(context, Manifest.permission.READ_PHONE_STATE)
            != PackageManager.PERMISSION_GRANTED
        ) {
            Log.w(TAG, "READ_PHONE_STATE not granted; cannot select SIM $slot")
            return fallback("Cannot choose SIM ${slot + 1}: the phone permission is not granted on the gateway")
        }

        return try {
            val subMgr = context.getSystemService(Context.TELEPHONY_SUBSCRIPTION_SERVICE)
                    as? SubscriptionManager
                ?: return fallback("Cannot list the SIMs on the gateway")

            val subs = subMgr.activeSubscriptionInfoList.orEmpty()
            val sub = subs.firstOrNull { it.simSlotIndex == slot }
                ?: return if (subs.isEmpty()) fallback("No active SIM on the gateway")
                else SimPick.Unavailable("SIM ${slot + 1} is not available on the gateway")

            val manager = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                context.getSystemService(SmsManager::class.java)
                    ?.createForSubscriptionId(sub.subscriptionId)
            } else {
                @Suppress("DEPRECATION")
                SmsManager.getSmsManagerForSubscriptionId(sub.subscriptionId)
            }
            manager?.let { SimPick.Found(it) } ?: SimPick.Unavailable("SMS manager unavailable for SIM ${slot + 1}")
        } catch (t: Throwable) {
            Log.e(TAG, "smsManagerForSlot() failed", t)
            fallback("Cannot choose SIM ${slot + 1}: ${t.message ?: t.javaClass.simpleName}")
        }
    }

    /**
     * The SIM slot index (0, 1) of a subscription id, as SMS_RECEIVED reports it, or null when
     * it cannot be told (unknown id, permission not granted).
     */
    fun slotOfSubscription(context: Context, subscriptionId: Int): Int? {
        if (subscriptionId < 0) return null
        if (ContextCompat.checkSelfPermission(context, Manifest.permission.READ_PHONE_STATE)
            != PackageManager.PERMISSION_GRANTED
        ) return null
        return try {
            val subMgr = context.getSystemService(Context.TELEPHONY_SUBSCRIPTION_SERVICE)
                    as? SubscriptionManager ?: return null
            subMgr.getActiveSubscriptionInfo(subscriptionId)?.simSlotIndex?.takeIf { it >= 0 }
        } catch (t: Throwable) {
            Log.w(TAG, "slotOfSubscription($subscriptionId) failed: ${t.message}")
            null
        }
    }

    /** Default SmsManager; uses the API 31+ system service when available. */
    private fun defaultSmsManager(context: Context): SmsManager? {
        return try {
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
                context.getSystemService(SmsManager::class.java)
            } else {
                @Suppress("DEPRECATION")
                SmsManager.getDefault()
            }
        } catch (t: Throwable) {
            Log.e(TAG, "defaultSmsManager() failed", t)
            null
        }
    }

    fun isSimReady(context: Context): Boolean {
        return try {
            context.getSystemService(TelephonyManager::class.java)
                ?.simState == TelephonyManager.SIM_STATE_READY
        } catch (_: Throwable) {
            false
        }
    }
}