# SMS Gateway (Android)

The Android app that turns a phone into the SMS gateway used by the server's SMS feature
(see "SMS Gateway" in the repository README). It runs an HTTP server on the phone:

| Endpoint | Purpose |
|---|---|
| `GET /status` | Uptime, SIM state, sent and received counts |
| `POST /send` | Send an SMS: `{ "to", "body", "simSlot", "reference" }` |
| `GET /inbox?since=<id>&limit=<n>` | Received SMS after an id, in id order |
| `POST /webhook` / `DELETE /webhook` | Set or clear the URL and secret the phone pushes received SMS to |

Received SMS are also pushed to the webhook, signed with an `X-Signature` header (hex HMAC-SHA256 of the body).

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

The webhook URL must be `https`: the app does not allow plain-http requests.
