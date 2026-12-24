

package com.example.smsgateway.db

import android.content.ContentValues
import android.content.Context
import android.database.sqlite.SQLiteDatabase
import android.database.sqlite.SQLiteOpenHelper
import com.example.smsgateway.model.InboxMessage
import com.example.smsgateway.model.SendEvent

class InboxDb private constructor(ctx: Context) :
    SQLiteOpenHelper(ctx.applicationContext, "gateway.db", null, DB_VERSION) {

    companion object {
        private const val DB_VERSION = 3          // 2: multipart columns, 3: outbox

        /** Inbox rows, send results and their events older than this are deleted. */
        const val RETENTION_DAYS = 30L

        // Send status values, as /outbox and the webhook report them.
        const val STATUS_QUEUED = "queued"
        const val STATUS_SENT = "sent"
        const val STATUS_FAILED = "failed"
        const val STATUS_DELIVERED = "delivered"
        const val STATUS_UNDELIVERED = "undelivered"

        @Volatile private var INSTANCE: InboxDb? = null

        fun get(ctx: Context): InboxDb =
            INSTANCE ?: synchronized(this) {
                INSTANCE ?: InboxDb(ctx.applicationContext).also { INSTANCE = it }
            }
    }

    override fun onCreate(db: SQLiteDatabase) {
        db.execSQL(
            """
            CREATE TABLE inbox (
                id          INTEGER PRIMARY KEY AUTOINCREMENT,
                sender      TEXT NOT NULL,
                body        TEXT NOT NULL,
                ts          INTEGER NOT NULL,
                sim_slot    INTEGER,
                concat_ref  INTEGER,
                part_number INTEGER,
                total_parts INTEGER
            )
            """.trimIndent()
        )
        db.execSQL("CREATE INDEX idx_ts ON inbox(ts)")

        // Helps the C# side assemble faster when it isn't polled.
        db.execSQL(
            "CREATE INDEX idx_concat ON inbox(sender, concat_ref, part_number)"
        )

        db.execSQL(
            """
            CREATE TABLE meta (
                k TEXT PRIMARY KEY,
                v TEXT NOT NULL
            )
            """.trimIndent()
        )
        createOutbox(db)
    }

    /**
     * outbox:        one row per message sent, with its overall status.
     * outbox_parts:  the sent / delivered result of each part (1 = ok, 0 = failed, NULL = not yet).
     * send_events:   one row each time a message's status changes; GET /outbox reads these by id.
     */
    private fun createOutbox(db: SQLiteDatabase) {
        db.execSQL(
            """
            CREATE TABLE outbox (
                reference  TEXT PRIMARY KEY,
                parts      INTEGER NOT NULL,
                status     TEXT NOT NULL,
                error      TEXT,
                created_at INTEGER NOT NULL,
                updated_at INTEGER NOT NULL
            )
            """.trimIndent()
        )
        db.execSQL(
            """
            CREATE TABLE outbox_parts (
                reference TEXT NOT NULL,
                part      INTEGER NOT NULL,
                sent      INTEGER,
                delivered INTEGER,
                PRIMARY KEY (reference, part)
            )
            """.trimIndent()
        )
        db.execSQL(
            """
            CREATE TABLE send_events (
                id        INTEGER PRIMARY KEY AUTOINCREMENT,
                reference TEXT NOT NULL,
                status    TEXT NOT NULL,
                error     TEXT,
                ts        INTEGER NOT NULL
            )
            """.trimIndent()
        )
        db.execSQL("CREATE INDEX idx_outbox_created ON outbox(created_at)")
        db.execSQL("CREATE INDEX idx_events_ts ON send_events(ts)")
    }

    override fun onUpgrade(db: SQLiteDatabase, oldV: Int, newV: Int) {
        // Non-destructive: only the schema migrates. Existing rows keep
        // their data; the four new columns become NULL, which the C# side
        // treats as "single-part, fast path".
        if (oldV < 2) {
            db.execSQL("ALTER TABLE inbox ADD COLUMN sim_slot    INTEGER")
            db.execSQL("ALTER TABLE inbox ADD COLUMN concat_ref  INTEGER")
            db.execSQL("ALTER TABLE inbox ADD COLUMN part_number INTEGER")
            db.execSQL("ALTER TABLE inbox ADD COLUMN total_parts INTEGER")
            db.execSQL(
                "CREATE INDEX IF NOT EXISTS idx_concat " +
                        "ON inbox(sender, concat_ref, part_number)"
            )
        }
        if (oldV < 3) {
            createOutbox(db)
        }
        // If you ever truly need a destructive reset, gate it behind an
        // explicit user action — not a version bump.
    }

    fun insert(
        from: String,
        body: String,
        ts: Long,
        simSlot:    Int? = null,
        concatRef:  Int? = null,
        partNumber: Int? = null,
        totalParts: Int? = null,
    ): Long {
        val v = ContentValues().apply {
            put("sender", from)
            put("body",   body)
            put("ts",     ts)
            // ContentValues.put(String, Int?) accepts null and writes SQL NULL.
            put("sim_slot",    simSlot)
            put("concat_ref",  concatRef)
            put("part_number", partNumber)
            put("total_parts", totalParts)
        }
        return writableDatabase.insert("inbox", null, v)
    }

    fun since(lastId: Long, limit: Int = 200): List<InboxMessage> {
        val out = mutableListOf<InboxMessage>()
        readableDatabase.rawQuery(
            """
            SELECT id, sender, body, ts,
                   sim_slot, concat_ref, part_number, total_parts
            FROM inbox
            WHERE id > ?
            ORDER BY id ASC
            LIMIT ?
            """.trimIndent(),
            arrayOf(lastId.toString(), limit.toString())
        ).use { c ->
            while (c.moveToNext()) {
                out += InboxMessage(
                    id         = c.getLong(0),
                    from       = c.getString(1),
                    body       = c.getString(2),
                    ts         = c.getLong(3),
                    simSlot    = if (c.isNull(4)) null else c.getInt(4),
                    concatRef  = if (c.isNull(5)) null else c.getInt(5),
                    partNumber = if (c.isNull(6)) null else c.getInt(6),
                    totalParts = if (c.isNull(7)) null else c.getInt(7),
                )
            }
        }
        return out
    }

    fun count(): Int {
        readableDatabase.rawQuery("SELECT COUNT(*) FROM inbox", null).use { c ->
            return if (c.moveToFirst()) c.getInt(0) else 0
        }
    }

    fun getMeta(key: String): String? {
        readableDatabase.rawQuery(
            "SELECT v FROM meta WHERE k = ?", arrayOf(key)
        ).use { c ->
            return if (c.moveToFirst()) c.getString(0) else null
        }
    }

    fun setMeta(key: String, value: String?) {
        if (value == null) {
            writableDatabase.delete("meta", "k = ?", arrayOf(key))
        } else {
            val v = ContentValues().apply { put("k", key); put("v", value) }
            writableDatabase.insertWithOnConflict(
                "meta", null, v, SQLiteDatabase.CONFLICT_REPLACE
            )
        }
    }

    @Synchronized
    fun incr(key: String, by: Long = 1): Long {
        val cur = getMeta(key)?.toLongOrNull() ?: 0L
        val nv = cur + by
        setMeta(key, nv.toString())
        return nv
    }

    // ─────────────────────────────────────────────────────────────────
    // Outbox: send and delivery results
    // ─────────────────────────────────────────────────────────────────

    /** Records a message handed to the radio, and its first event ("queued"). */
    @Synchronized
    fun recordQueued(reference: String, parts: Int): SendEvent {
        val now = System.currentTimeMillis()
        val db = writableDatabase
        db.beginTransaction()
        try {
            db.delete("outbox_parts", "reference = ?", arrayOf(reference))
            db.insertWithOnConflict("outbox", null, ContentValues().apply {
                put("reference", reference)
                put("parts", parts)
                put("status", STATUS_QUEUED)
                putNull("error")
                put("created_at", now)
                put("updated_at", now)
            }, SQLiteDatabase.CONFLICT_REPLACE)
            val event = insertEvent(db, reference, STATUS_QUEUED, null, now)
            db.setTransactionSuccessful()
            return event
        } finally {
            db.endTransaction()
        }
    }

    /**
     * Stores one part's sent (delivery = false) or delivered (delivery = true) result.
     * Returns the new event when the message's overall status changed, or null.
     */
    @Synchronized
    fun recordPartResult(reference: String, part: Int, delivery: Boolean, ok: Boolean, error: String?): SendEvent? {
        val db = writableDatabase
        db.beginTransaction()
        try {
            val row = db.rawQuery(
                "SELECT parts, status FROM outbox WHERE reference = ?", arrayOf(reference)
            ).use { c -> if (c.moveToFirst()) c.getInt(0) to c.getString(1) else null }
                ?: return null // unknown or pruned reference

            val (parts, current) = row
            val column = if (delivery) "delivered" else "sent"
            // No UPSERT: SQLite before Android 11 does not have it.
            db.insertWithOnConflict("outbox_parts", null, ContentValues().apply {
                put("reference", reference)
                put("part", part)
            }, SQLiteDatabase.CONFLICT_IGNORE)
            db.update("outbox_parts", ContentValues().apply { put(column, if (ok) 1 else 0) },
                "reference = ? AND part = ?", arrayOf(reference, part.toString()))

            val (okCount, failed) = db.rawQuery(
                "SELECT COALESCE(SUM($column = 1), 0), COALESCE(SUM($column = 0), 0) " +
                    "FROM outbox_parts WHERE reference = ?",
                arrayOf(reference)
            ).use { c -> c.moveToFirst(); c.getInt(0) to c.getInt(1) }

            val next = when {
                !delivery && failed > 0 -> STATUS_FAILED
                !delivery && okCount >= parts -> STATUS_SENT
                delivery && failed > 0 -> STATUS_UNDELIVERED
                delivery && okCount >= parts -> STATUS_DELIVERED
                else -> null
            }

            val event = if (next != null && isForward(current, next)) {
                val now = System.currentTimeMillis()
                db.update("outbox", ContentValues().apply {
                    put("status", next)
                    put("error", error)
                    put("updated_at", now)
                }, "reference = ?", arrayOf(reference))
                insertEvent(db, reference, next, error, now)
            } else null

            db.setTransactionSuccessful()
            return event
        } finally {
            db.endTransaction()
        }
    }

    /** A send that failed before reaching the radio. Returns the event, or null when nothing changed. */
    @Synchronized
    fun recordFailed(reference: String, error: String): SendEvent? {
        val db = writableDatabase
        val current = db.rawQuery("SELECT status FROM outbox WHERE reference = ?", arrayOf(reference))
            .use { c -> if (c.moveToFirst()) c.getString(0) else null } ?: return null
        if (!isForward(current, STATUS_FAILED)) return null
        val now = System.currentTimeMillis()
        db.beginTransaction()
        try {
            db.update("outbox", ContentValues().apply {
                put("status", STATUS_FAILED)
                put("error", error)
                put("updated_at", now)
            }, "reference = ?", arrayOf(reference))
            val event = insertEvent(db, reference, STATUS_FAILED, error, now)
            db.setTransactionSuccessful()
            return event
        } finally {
            db.endTransaction()
        }
    }

    /** Statuses only move forward: queued → sent|failed → delivered|undelivered. */
    private fun isForward(current: String, next: String): Boolean {
        fun rank(s: String) = when (s) {
            STATUS_QUEUED -> 0
            STATUS_SENT, STATUS_FAILED -> 1
            STATUS_DELIVERED, STATUS_UNDELIVERED -> 2
            else -> -1
        }
        if (current == STATUS_FAILED) return false // nothing to deliver after a send failure
        return rank(next) > rank(current)
    }

    private fun insertEvent(db: SQLiteDatabase, reference: String, status: String, error: String?, ts: Long): SendEvent {
        val id = db.insert("send_events", null, ContentValues().apply {
            put("reference", reference)
            put("status", status)
            put("error", error)
            put("ts", ts)
        })
        return SendEvent(id, reference, status, error, ts)
    }

    fun sendEventsSince(lastId: Long, limit: Int): List<SendEvent> {
        val out = mutableListOf<SendEvent>()
        readableDatabase.rawQuery(
            "SELECT id, reference, status, error, ts FROM send_events WHERE id > ? ORDER BY id ASC LIMIT ?",
            arrayOf(lastId.toString(), limit.toString())
        ).use { c ->
            while (c.moveToNext()) {
                out += SendEvent(
                    id = c.getLong(0),
                    reference = c.getString(1),
                    status = c.getString(2),
                    error = if (c.isNull(3)) null else c.getString(3),
                    ts = c.getLong(4)
                )
            }
        }
        return out
    }

    // ─────────────────────────────────────────────────────────────────
    // Housekeeping
    // ─────────────────────────────────────────────────────────────────

    /**
     * Deletes inbox rows, send results and events older than [RETENTION_DAYS].
     * Ids are AUTOINCREMENT, so they are never reused and the server's cursors stay valid.
     */
    @Synchronized
    fun prune(now: Long = System.currentTimeMillis()): Int {
        val cutoff = (now - RETENTION_DAYS * 24 * 60 * 60 * 1000).toString()
        val db = writableDatabase
        db.beginTransaction()
        try {
            var n = db.delete("inbox", "ts < ?", arrayOf(cutoff))
            n += db.delete("send_events", "ts < ?", arrayOf(cutoff))
            db.execSQL(
                "DELETE FROM outbox_parts WHERE reference IN (SELECT reference FROM outbox WHERE created_at < ?)",
                arrayOf(cutoff)
            )
            n += db.delete("outbox", "created_at < ?", arrayOf(cutoff))
            db.setTransactionSuccessful()
            return n
        } finally {
            db.endTransaction()
        }
    }
}
