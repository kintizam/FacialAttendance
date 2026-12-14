# Configuration reference

All tunables live in `FacialAttendance/Web.config`. Values are read **at
runtime** through `AppConfig` (with safe in-code fallbacks), so tuning does not
require a rebuild.

> A missing or malformed key never stops the application: `AppConfig` falls
> back to the documented default below.

---

## 1. Connection string

The application reads `connectionStrings/CommonDB`:

```xml
<add name="CommonDB"
     connectionString="Data Source=<server>;Initial Catalog=<catalog>;User ID=<user>;Password=<secret>;…"
     providerName="System.Data.SqlClient" />
```

`DatabaseHelper` is the only code that opens a connection.

> **Catalog mismatch (owner follow-up).** The implementation instructions name
> the catalog `Common`, but the deployed connection string points at
> **`Webpayroll`**. The app follows the deployed value; do not change it
> without the owner's confirmation.

The credentials in `Web.config` are committed to source control. Do not copy
them into any other file, log or document.

---

## 2. Cascades (face and eye detection)

| Key | Default | Meaning |
|-----|---------|---------|
| `HaarCascadePath` | `~/App_Data/haarcascade_frontalface_default.xml` | face cascade |
| `EyeCascadePath` | `~/App_Data/haarcascade_eye.xml` | eye cascade |
| `EyeGlassesCascadePath` | `~/App_Data/haarcascade_eye_tree_eyeglasses.xml` | fallback for glasses |

All three files ship as `<Content>` and are copied next to the app on build.
Missing files are logged; detection then fails gracefully with `NO_FACE`.

---

## 3. Recognition (R8)

LBPH distance: **lower is closer**. A distance above the threshold is not a
match.

| Key | Default | Meaning |
|-----|---------|---------|
| `RecognitionThreshold` | `70` | maximum accepted LBPH distance |
| `RecognitionMinAgreePercent` | `60` | share of evaluated frames that must vote for the winner |
| `DuplicateFaceThreshold` | `60` | enrolment rejects a face this close to another employee |
| `RegisterSamplesRequired` | `8` | samples captured per enrolment |

The old `3500` value was an Eigenface-era number and made every face match;
`70` is the corrected starting point.

### Calibration from `Face_Scan_Log`

1. Let genuine employees check in/out for a few days.
2. Query successful and failed distances, for example:

   ```sql
   SELECT result_code, COUNT(*) AS n,
          MIN(distance) AS dmin, AVG(distance) AS davg, MAX(distance) AS dmax
   FROM   Face_Scan_Log
   WHERE  distance IS NOT NULL
   GROUP  BY result_code;
   ```

3. Pick `RecognitionThreshold` above the genuine-distance spread but below the
   impostor cluster. Re-check `NOT_RECOGNISED` rows: if genuine users are being
   rejected, raise it in small steps (70 → 75 → 80).
4. If genuine users are matched to the wrong person, **lower** it.

---

## 4. Faces (R7)

| Key | Default | Meaning |
|-----|---------|---------|
| `MinFacePx` | `110` | minimum width/height of the primary face |
| `SecondFaceAreaRatio` | `0.5` | a second face at least this fraction of the largest is a bystander rejection |

Small background faces below this ratio are ignored.

---

## 5. Liveness (R9)

| Key | Default | Meaning |
|-----|---------|---------|
| `LivenessMode` | `Strict` | `Strict` or `Off` (development only) |
| `LivenessFps` | `10` | burst capture rate |
| `LivenessCaptureMs` | `3600` | burst duration |
| `LivenessCueMinMs` | `1000` | earliest cue after capture starts |
| `LivenessCueMaxMs` | `1800` | latest cue |
| `LivenessBlinkWindowMs` | `1500` | allowed blink window after the cue |
| `ChallengeTtlSeconds` | `20` | challenge lifetime |
| `AntiSpoofMinScore` | `0.80` | reserved for the optional ONNX layer (see below) |

`LivenessMode=Off` logs a startup warning and skips the blink gate. It is for
development only and must never be used in production.

### Layer B (optional ONNX anti-spoof)

If `App_Data/antispoof.onnx` exists, a MiniFASNet-style model can be loaded
with OpenCV DNN and required to score the faces with a mean "real"
probability ≥ `AntiSpoofMinScore`. **No model file is present in this
repository, so Layer B is skipped**; liveness uses Layer A (blink-on-cue plus
frozen/replay and multi-face checks) only.

---

## 6. Attendance (R10)

| Key | Default | Meaning |
|-----|---------|---------|
| `MinMinutesBeforeCheckout` | `30` | earliest check-out after `Time_In` |

Exactly 30:00 minutes is allowed; 29:59 is `TOO_EARLY`.

---

## 7. Login (R2)

| Key | Default | Meaning |
|-----|---------|---------|
| `LoginMaxFailures` | `5` | failures before lockout |
| `LoginLockMinutes` | `10` | lockout duration |

The throttle key is the user id plus the client IP, held in `MemoryCache`.

---

## 8. Web.config hardening (section 6)

| Setting | Value |
|---------|-------|
| `compilation debug` | `false` |
| `customErrors mode` | `RemoteOnly`, redirect to `Default.aspx` |
| `sessionState` | `InProc`, 20-minute timeout, cookies |
| `httpCookies` | `httpOnlyCookies=true`, `sameSite=Lax` |
| `defaultDocument` | `Default.aspx` first |
| Removed header | `X-Powered-By` |
| Added headers | `X-Content-Type-Options: nosniff`, `X-Frame-Options: SAMEORIGIN`, `Permissions-Policy: camera=(self)` |
