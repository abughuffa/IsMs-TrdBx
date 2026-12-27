package com.example.smsgateway.service

import com.example.smsgateway.R
import androidx.annotation.StringRes
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.hardware.usb.UsbAccessory
import android.hardware.usb.UsbManager
import android.os.Build
import androidx.core.content.ContextCompat
import com.example.smsgateway.db.InboxDb
import com.example.smsgateway.log.Log
import com.example.smsgateway.model.ErrorResponse
import com.example.smsgateway.model.InboxResponse
import com.example.smsgateway.model.OutboxResponse
import com.example.smsgateway.model.SendRequest
import com.example.smsgateway.model.SendResponse
import com.example.smsgateway.model.StatusResponse
import com.example.smsgateway.model.WebhookRequest
import com.example.smsgateway.sms.SmsSender
import io.ktor.http.HttpStatusCode
import io.ktor.serialization.kotlinx.json.json
import io.ktor.server.application.Application
import io.ktor.server.application.ApplicationCallPipeline
import io.ktor.server.application.call
import io.ktor.server.application.install
import io.ktor.server.cio.CIO
import io.ktor.server.engine.EmbeddedServer
import io.ktor.server.engine.embeddedServer
import io.ktor.server.plugins.calllogging.CallLogging
import io.ktor.server.plugins.contentnegotiation.ContentNegotiation
import io.ktor.server.plugins.statuspages.StatusPages
import io.ktor.server.request.receive
import io.ktor.server.response.respond
import io.ktor.server.routing.delete
import io.ktor.server.routing.get
import io.ktor.server.routing.post
import io.ktor.server.routing.routing
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.Json
import java.security.MessageDigest
import java.util.UUID

object GatewayServer {

    private const val TAG = "GatewayServer"
    private const val ACTION_USB_PERMISSION = "com.example.smsgateway.USB_PERMISSION"
    private const val API_KEY_HEADER = "X-Api-Key"
    private const val MAX_LIMIT = 1000
    // Lives as long as the process: this object outlives each GatewayService, so it is never cancelled.
    private val scope = CoroutineScope(Dispatchers.IO + SupervisorJob())
    @Volatile private var appContext: Context? = null
    @Volatile private var db: InboxDb? = null
    @Volatile private var statusListener: ((String) -> Unit)? = null
    @Volatile private var lastStatus: String = "Disconnected"
    @Volatile private var running = false
    @Volatile private var modeLabel: String = "Gateway"
    @Volatile private var apiKey: String? = null
    @Volatile private var httpServer: EmbeddedServer<*, *>? = null
    @Volatile private var serverStartedAt: Long = 0L
    @Volatile private var currentMode: ConnectionMode? = null
    @Volatile private var usbIoJob: Job? = null
    @Volatile private var permissionReceiver: BroadcastReceiver? = null


    enum class ConnectionMode {
        WIFI,
        USB
    }

    fun configure(context: Context, onStatus: (String) -> Unit) {
        val ctx = context.applicationContext
        appContext = ctx
        db = InboxDb.get(ctx)
        statusListener = onStatus
        registerPermissionReceiver(ctx)
        scope.launch {
            try {
                val removed = InboxDb.get(ctx).prune()
                if (removed > 0) Log.i(TAG, "Pruned $removed row(s) older than ${InboxDb.RETENTION_DAYS} days")
            } catch (t: Throwable) {
                Log.w(TAG, "Prune failed: ${t.message}")
            }
        }
        Log.i(TAG, "Configured")
    }
    fun status(): String = lastStatus

    // start / stop / shutdown are synchronized and stop waits for the server to release its port,
    // so a start right after a stop (a restart, a settings change) can bind the same port again.
    // Callers run them off the main thread (GatewayService uses its IO scope).

    @Synchronized
    fun start(mode: ConnectionMode, port: Int, apiToken: String? = null, bindAll: Boolean = false) {
        if (running) {
            Log.w(TAG, "start() ignored — already running")
            return
        }

        val ctx = appContext ?: run {
            setStatus("Error: not configured")
            return
        }

        val key = apiToken?.takeIf { it.isNotBlank() }
        if (bindAll && key == null) {
            // Listening on every interface with no key would let anyone on the network send SMS,
            // read the inbox and redirect incoming SMS to their own webhook.
            Log.w(TAG, "Refused to listen on all interfaces without an API token")
            setStatus(ctx.getString(R.string.status_needs_token))
            return
        }

        running = true
        apiKey = key

        when (mode) {
            ConnectionMode.WIFI -> startWifi(port, bindAll)
            ConnectionMode.USB -> startUsbAdb(port)
        }
    }

    @Synchronized
    fun stop() {
        val wasRunning = running
        running = false

        stopHttpServer()
        //stopUsbAccessory()
        usbIoJob?.cancel()
        usbIoJob = null

        currentMode = null
        setStatus(text(R.string.disconnected))

        if (wasRunning) {
            Log.i(TAG, "Gateway stopped")
        }
    }

    @Synchronized
    fun shutdown() {
        stop()
        permissionReceiver?.let {
            try {
                appContext?.unregisterReceiver(it)
            } catch (_: Throwable) {
            }
        }
        permissionReceiver = null
        statusListener = null
        Log.i(TAG, "Gateway shut down")
    }

    private fun startWifi(port: Int, bindAll: Boolean) {
        modeLabel = "WIFI"
        val host = if (bindAll) "0.0.0.0" else "127.0.0.1"

        try {
            val s = embeddedServer(
                factory = CIO,
                port = port,
                host = host,
                module = { httpModule() }
            ).start(wait = false)

            httpServer = s
            serverStartedAt = System.currentTimeMillis()
            setStatus(text(R.string.status_listening, "$host:$port"))
            Log.i(TAG, "HTTP server started on $host:$port")
        } catch (t: Throwable) {
            Log.e(TAG, "Failed to start HTTP server", t)
            setStatus(text(R.string.status_error, t.message))
            running = false
        }
    }

    private fun startUsbAdb(port: Int) {
        try {
            modeLabel = "USB"
            val host = "127.0.0.1"
            val s = embeddedServer(
                factory = CIO,
                port = port,
                host = host,
                module = { httpModule() }
            ).start(wait = false)

            httpServer = s
            serverStartedAt = System.currentTimeMillis()
            setStatus(text(R.string.status_usb_ready, "adb forward tcp:$port tcp:$port"))
            Log.i(TAG, "USB ADB active on $host:$port")
        } catch (t: Throwable) {
            Log.e(TAG, "USB ADB start failed", t)
            setStatus(text(R.string.status_error, t.message))
            running = false
        }
    }

    /** Stops the server and returns only once it has let go of its port. Blocks for up to ~1.5 s. */
    private fun stopHttpServer() {
        val s = httpServer ?: return
        httpServer = null
        serverStartedAt = 0L

        try {
            s.stop(500, 1000)
        } catch (t: Throwable) {
            Log.w(TAG, "Stop error", t)
        }
    }

    private fun Application.httpModule() {
        install(ContentNegotiation) {
            json(Json {
                ignoreUnknownKeys = true
                prettyPrint = false
            })
        }
        install(CallLogging)

        // With an API key set, every call must carry it in X-Api-Key.
        intercept(ApplicationCallPipeline.Plugins) {
            val expected = apiKey ?: return@intercept
            val given = call.request.headers[API_KEY_HEADER]
            if (given == null || !MessageDigest.isEqual(
                    given.toByteArray(Charsets.UTF_8), expected.toByteArray(Charsets.UTF_8))
            ) {
                Log.w(TAG, "Refused ${call.request.local.uri}: missing or wrong $API_KEY_HEADER")
                call.respond(
                    HttpStatusCode.Unauthorized,
                    ErrorResponse("unauthorized", "Missing or wrong $API_KEY_HEADER")
                )
                finish()
            }
        }
        install(StatusPages) {
            exception<Throwable> { call, cause ->
                Log.e(TAG, "Unhandled error", cause)
                call.respond(
                    HttpStatusCode.InternalServerError,
                    ErrorResponse("internal_error", cause.message)
                )
            }
        }

        routing {
            get("/status") {
                call.respond(buildHttpStatus())
            }

            post("/send") {
                val req = call.receive<SendRequest>()
                if (req.to.isBlank() || req.body.isBlank()) {
                    call.respond(
                        HttpStatusCode.BadRequest,
                        ErrorResponse("bad_request", "'to' and 'body' are required")
                    )
                    return@post
                }

                val ref = req.reference ?: UUID.randomUUID().toString()
                val result = withContext(Dispatchers.IO) {
                    SmsSender.send(
                        context = appContext!!,
                        phone = req.to,
                        message = req.body,
                        simSlot = req.simSlot ?: 0,
                        reference = ref
                    )
                }

                if (result.ok) db?.incr("stat.sent")
                call.respond(
                    if (result.ok) HttpStatusCode.Accepted else HttpStatusCode.BadGateway,
                    SendResponse(
                        id = ref,
                        status = if (result.ok) "queued" else "failed",
                        reference = req.reference,
                        error = result.error
                    )
                )
            }

            get("/inbox") {
                val since = call.request.queryParameters["since"]?.toLongOrNull() ?: 0L
                val limit = (call.request.queryParameters["limit"]?.toIntOrNull() ?: 200).coerceIn(1, MAX_LIMIT)
                val list = withContext(Dispatchers.IO) { db?.since(since, limit) ?: emptyList() }
                call.respond(InboxResponse(list))
            }

            // Status changes of sent messages, oldest first: { events: [{ id, reference, status, error?, ts }] }
            get("/outbox") {
                val since = call.request.queryParameters["since"]?.toLongOrNull() ?: 0L
                val limit = (call.request.queryParameters["limit"]?.toIntOrNull() ?: 200).coerceIn(1, MAX_LIMIT)
                val list = withContext(Dispatchers.IO) { db?.sendEventsSince(since, limit) ?: emptyList() }
                call.respond(OutboxResponse(list))
            }

            post("/webhook") {
                val req = call.receive<WebhookRequest>()
                if (req.url.isBlank()) {
                    call.respond(
                        HttpStatusCode.BadRequest,
                        ErrorResponse("bad_request", "'url' is required")
                    )
                    return@post
                }

                db?.setMeta("webhook.url", req.url)
                db?.setMeta("webhook.secret", req.secret)
                call.respond(HttpStatusCode.OK, mapOf("ok" to true))
            }

            delete("/webhook") {
                db?.setMeta("webhook.url", null)
                db?.setMeta("webhook.secret", null)
                call.respond(HttpStatusCode.OK, mapOf("ok" to true))
            }
        }
    }

    private fun buildHttpStatus(): StatusResponse {
        val uptimeSec = if (serverStartedAt == 0L) 0L
        else (System.currentTimeMillis() - serverStartedAt) / 1000

        return StatusResponse(
            mode = modeLabel,
            uptimeSec = uptimeSec,
            simReady = SmsSender.isSimReady(appContext!!),
            sentCount = db?.getMeta("stat.sent")?.toIntOrNull() ?: 0,
            receivedCount = db?.count() ?: 0
        )
    }

    private fun registerPermissionReceiver(ctx: Context) {
        if (permissionReceiver != null) return

        val receiver = object : BroadcastReceiver() {
            override fun onReceive(c: Context, intent: Intent) {
                if (intent.action != ACTION_USB_PERMISSION) return

//                val granted = intent.getBooleanExtra(UsbManager.EXTRA_PERMISSION_GRANTED, false)
//                val accessory: UsbAccessory? =
//                    if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU)
//                        intent.getParcelableExtra(UsbManager.EXTRA_ACCESSORY, UsbAccessory::class.java)
//                    else
//                        @Suppress("DEPRECATION")
//                        intent.getParcelableExtra(UsbManager.EXTRA_ACCESSORY)
//
//                if (!granted || accessory == null) {
//                    setStatus("USB permission denied")
//                    running = false
//                    return
//                }


            }
        }

        ContextCompat.registerReceiver(
            ctx,
            receiver,
            IntentFilter(ACTION_USB_PERMISSION),
            ContextCompat.RECEIVER_NOT_EXPORTED
        )
        permissionReceiver = receiver
    }

    /** The status is shown in the service notification, so it is in the phone's language. */
    private fun text(@StringRes id: Int, vararg args: Any?): String = appContext?.getString(id, *args).orEmpty()

    private fun setStatus(s: String) {
        lastStatus = s
        statusListener?.invoke(s)
        Log.i(TAG, s)
    }
}