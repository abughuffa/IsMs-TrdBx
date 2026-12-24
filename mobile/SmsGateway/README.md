# SMS Gateway (Android)

The Android app that turns a phone into the SMS gateway used by the server's SMS feature
(see "SMS Gateway" in the repository README). It runs an HTTP server on the phone:

| Endpoint | Purpose |
|---|---|
| `GET /status` | Uptime, SIM state, sent and received counts |
| `POST /send` | Send an SMS: `{ "to", "body", "simSlot", "reference" }` |
| `GET /inbox?since=<id>&limit=<n>` | Received SMS after an id, in id order (`simSlot` is the SIM slot, 0 or 1, when known) |
| `GET /outbox?since=<id>&limit=<n>` | Status changes of sent SMS after an id: `{ "events": [{ "id", "reference", "status", "error", "ts" }] }`, status `queued`, `sent`, `failed`, `delivered` or `undelivered` |
| `POST /webhook` / `DELETE /webhook` | Set or clear the URL and secret the phone pushes to |

`limit` is capped at 1000. With an API key set in the app, every endpoint needs it in an `X-Api-Key` header and answers
`401` without it. `simSlot` on `/send` is the SIM slot (0 = first); a slot the phone does not have fails the send.

Received SMS and send status changes are also pushed to the webhook (status changes carry `"type": "status"`),
signed with an `X-Signature` header (hex HMAC-SHA256 of the body). Each push is tried once.

Inbox rows and send results older than 30 days are deleted. Ids are never reused, so the server's cursors stay valid.

Source: copied on 2026-12-24 from <https://github.com/abughuffa/SMS-Gateway> (commit `2ced1ca`), without build output,
Gradle caches or IDE files. Its earlier history is in that repository.

## Build

Requires JDK 17+ and the Android SDK (minSdk 26, targetSdk 35). Open this folder in Android Studio, or:

```bash
cd mobile/SmsGateway
./gradlew assembleDebug        # APK in app/build/outputs/apk/debug/
```

Gradle needs the SDK location: Android Studio writes it to `local.properties` (not committed), or set `ANDROID_HOME`.

## Connecting the server

- USB: enable USB mode in the app, then on the server machine run `adb forward tcp:8081 tcp:8081` and use base URL `http://127.0.0.1:8081`.
- Wi-Fi: enable Wi-Fi mode with "bind all", and use `http://<phone-ip>:8080`.
- Set the same API key in the app and on the server's SMS Gateway Settings page.
- The app needs the SMS and phone permissions. Without the phone permission it can only send from the first SIM and
  cannot tell which SIM a message arrived on.

The webhook URL must be `https`: the app does not allow plain-http requests.
