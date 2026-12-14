# HTTP API — `Handlers/FrameHandler.ashx`

There is **one** endpoint. Responses are `application/json; charset=utf-8`
with `Cache-Control: no-store`.

```
POST /Handlers/FrameHandler.ashx?action=<challenge|detect|checkin|checkout>
```

## 1. Transport rules

| Rule | Value |
|------|-------|
| Method | `POST` only |
| CSRF header | `X-FA-Request: 1` required on every request |
| Session | Required; the handler implements `IRequiresSessionState` |
| Request body cap | `maxRequestLength` = 51,200 KB; IIS `maxAllowedContentLength` = 52,428,800 bytes |
| Response JSON cap | `JavaScriptSerializer.MaxJsonLength` = 10,000,000 |
| Burst frames | at most 60 files, 300 KB each, 12 MB total |
| `times` JSON array | at most 1,000,000 chars |

Missing method/header → **400**; missing session → **401**; non-admin on
`detect` → **403**.

## 2. Actions

### `challenge` — issue a liveness challenge

Query: `?action=challenge&kind=checkin` (or `kind=checkout`; default
`checkin`). Any authenticated role.

Response `extra`:

```json
{
  "success": true,
  "code": "OK",
  "message": "Challenge issued.",
  "id": "…",
  "cueMs": 1500,
  "captureMs": 3600,
  "fps": 10
}
```

The challenge is **single use** and expires after `ChallengeTtlSeconds`. If the
session is currently locked after repeated liveness failures, the response is
`LIVENESS_FAILED` with `retryAfter` seconds.

### `detect` — enrolment frame (**ADMIN only**)

Body: raw JPEG (`application/octet-stream`, at least 100 bytes).

Response on success includes a server-generated grayscale 100×100 JPEG crop:

```json
{
  "success": true,
  "code": "OK",
  "message": "Face detected.",
  "faceBase64": "/9j/4AAQ…",
  "rect": { "x": 120, "y": 80, "width": 190, "height": 190 },
  "quality": { "faceWidth": 190, "sharpness": 82.4, "brightness": 131.2 }
}
```

Rejections: `NO_FACE`, `FACE_TOO_SMALL`, `MULTIPLE_FACES`, `LOW_QUALITY`
(with `quality` and a `hint` of `blurry` / `dark` / `bright`).

### `checkin` / `checkout` — burst scan

Body: `multipart/form-data` with:

| Field | Meaning |
|-------|---------|
| `f0` … `fN` | JPEG frames (`f<index>`), ordered |
| `times` | JSON array of per-frame timestamps in milliseconds |
| `challengeId` | id returned by `challenge` |

Processing order:

1. consume the challenge (`CHALLENGE_INVALID` if missing/expired/reused);
2. parse the burst (`BAD_REQUEST` on size/shape problems);
3. detect faces per frame; ≥20 % frames with multiple faces → `MULTIPLE_FACES`;
4. no usable frame → `NO_FACE`; large centre jump → `FACE_SWAPPED`;
5. blink-on-cue liveness → `LIVENESS_FAILED` (with `retryAfter` when locked);
6. recognition voting over the 12 sharpest crops;
7. branch policy: the employee's home branch must match the session branch,
   otherwise `WRONG_BRANCH`;
8. attendance rules and write.

Success response:

```json
{
  "success": true,
  "code": "OK",
  "message": "Checked IN: Jane Doe at 08:12:44",
  "acted": true,
  "employeeCode": "1266",
  "employeeName": "Jane Doe",
  "timeIn": "08:12:44",
  "timeOut": null,
  "confidence": 41.3,
  "rect": { "x": 120, "y": 80, "width": 190, "height": 190 }
}
```

---

## 3. Result codes

Every business outcome is **HTTP 200** with `success=false` (except `OK`), so
the browser can render the message without treating it as a transport error.

| Code | Meaning | UI colour |
|------|---------|-----------|
| `OK` | accepted | green |
| `NOT_RECOGNISED` | no confident match | red |
| `NO_TEMPLATES` | no enrolled faces | red |
| `AMBIGUOUS_IDENTITY` | match not clear enough | amber |
| `CHALLENGE_INVALID` | challenge expired/used | amber |
| `LIVENESS_FAILED` | blink/anti-spoof failed or locked | red |
| `MULTIPLE_FACES` | more than one person | red |
| `NO_FACE` | no face in the burst | red |
| `FACE_SWAPPED` | subject changed mid-burst | red |
| `FACE_TOO_SMALL` | move closer | amber |
| `LOW_QUALITY` | blurry/dark/bright | amber |
| `ALREADY_MARKED` | check-in already recorded today | amber |
| `WRONG_BRANCH` | employee's home branch differs from the session branch (or is unknown) | amber |
| `ABSENT` | employee marked absent today | amber |
| `ON_LEAVE` | approved leave today | amber |
| `NO_CHECKIN` | check-out without check-in | amber |
| `TOO_EARLY` | check-out before 30 minutes | amber |
| `ALREADY_CHECKED_OUT` | `Time_Out` already set | amber |
| `DATA_ERROR` | stored `Time_In` unreadable | red |

Transport codes:

| HTTP | Code | Meaning |
|------|------|---------|
| 400 | `BAD_REQUEST` | method, header, body or burst invalid |
| 401 | `SESSION_EXPIRED` | no authenticated session |
| 403 | `FORBIDDEN` | `detect` by a non-admin |
| 500 | `SERVER_ERROR` | unexpected failure (details logged only) |

---

## 4. Audit

Every recognition outcome (including rejections) attempts one best-effort
`Face_Scan_Log` row: action, user, branch, employee code, result code,
LBPH distance, vote percent, liveness flag, faces detected and client IP.
Audit failures are logged and never block attendance.
