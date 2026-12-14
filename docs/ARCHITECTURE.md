# Architecture

FacialAttendance is a classic **ASP.NET Web Forms** application (.NET Framework
4.7.2). Server code-behinds render pages; all camera/recognition work is pushed
to one generic HTTP handler, `Handlers/FrameHandler.ashx`, which the browser
calls with `fetch()` and JSON/multipart bodies.

---

## 1. Component map

```mermaid
flowchart TB
    subgraph Client["Browser (kiosk / admin)"]
        L[Default.aspx<br/>login]
        D[DashBoard.aspx]
        R[Register.aspx<br/>ADMIN]
        CI[CheckIn.aspx]
        CO[CheckOut.aspx]
        JS["Inline JS<br/>getUserMedia + canvas + fetch"]
    end

    subgraph Server["ASP.NET / .NET Framework 4.7.2"]
        SP[SecurePage<br/>session + role guard]
        H[FrameHandler.ashx<br/>routing, auth, orchestration]
        FR[FaceRecognitionEngine<br/>cascade + LBPH + quality]
        FS[FaceSelector]
        RV[RecognitionVoting]
        BA[BlinkAnalyzer]
        LC[LivenessChallenge]
        AUTH[Auth / Roles]
        AR[AttendanceRepository]
        FTR[FaceTemplateRepository]
        SLR[ScanLogRepository]
        DH[DatabaseHelper<br/>connection factory]
        CFG[AppConfig]
        LOG[Log]
    end

    DB[(SQL Server<br/>Webpayroll / CommonDB)]

    R --> JS
    CI --> JS
    CO --> JS
    JS --> H
    L --> AUTH
    D --> SP
    R --> SP
    CI --> SP
    CO --> SP
    SP --> AUTH
    H --> AUTH
    H --> FR
    H --> LC
    H --> AR
    H --> SLR
    FR --> FS
    FR --> RV
    FR --> BA
    R --> FTR
    R --> FR
    AR --> DH
    FTR --> DH
    SLR --> DH
    AUTH --> DH
    DH --> DB
    FR --> CFG
    AR --> CFG
    LC --> CFG
```

---

## 2. Page guards and session model

`Security/SecurePage.cs` is the base class for every protected page
(`DashBoard`, `Register`, `CheckIn`, `CheckOut`). In `OnInit` it:

1. redirects to `Default.aspx` when `Auth.IsAuthenticated` is false;
2. redirects to `DashBoard.aspx?msg=forbidden` when `RequiresAdmin` is true and
   the session role is not `ADMIN`;
3. applies no-cache/no-store headers.

Session keys are centralised in `Security/Auth.cs`:

| Key | Meaning |
|-----|---------|
| `LoggedUser` | canonical user id read from `Users` |
| `LoginBranch` | operator branch from `Users.Branch_Code` |
| `Role` | `ADMIN` or `USER` |
| `LivenessChallenge` | pending single-use challenge |
| `LivenessFailures` | consecutive liveness failures |
| `LivenessLockUntil` | UTC end of the liveness lockout |

`Auth.SignIn` clears the session, then stores the three identity keys.
`Auth.SignOut` clears and abandons the session.

Roles are **hard-coded** in `Roles.ForUser`: `FayyazAB` and `Kashif` are
`ADMIN` (case-insensitive, trimmed); everyone else is `USER`.

---

## 3. Request paths

There are three distinct paths through the server.

### 3.1 Login and navigation

```
Default.aspx -> Auth.TryLogin -> Users table
              -> Auth.SignIn  -> session
              -> DashBoard.aspx (SecurePage)
```

Failures are shown inline. The throttle is keyed by user id **and** client IP
in `MemoryCache`, so the same user id from another IP is not blocked and one
IP cannot brute-force many users indefinitely.

### 3.2 Enrolment (ADMIN only)

```
Register.aspx (SecurePage, RequiresAdmin)
  -> getUserMedia -> canvas frames
  -> POST ?action=detect  (raw JPEG, X-FA-Request)
       -> FaceRecognitionEngine.DetectFaces
       -> FaceSelector.PickPrimary
       -> quality gate (sharpness, brightness)
       -> 100x100 grayscale JPEG crop (trusted server-side)
  -> repeat until 8 distinct samples
  -> btnSave -> server re-validates every sample
       -> duplicate-identity guard (LBPH vs existing templates)
       -> FaceTemplateRepository.InsertTemplates (one transaction)
```

The browser never supplies the employee code for recognition: the selected
`hfEmpCode` is validated server-side against the employee master list, and the
recogniser always reads templates from the database.

### 3.3 Check-in / check-out

```
CheckIn.aspx / CheckOut.aspx
  1. POST ?action=challenge&kind=checkin|checkout
       -> LivenessChallenge.Issue -> {id, cueMs, captureMs, fps}
  2. wait for cueMs, then capture a burst at fps for captureMs
  3. POST ?action=checkin|checkout (multipart)
       f0..fN, times, challengeId
       -> consume challenge (single use)
       -> AnalyzeFrames (detection + primary face + eye state)
       -> burst-level multiple-face / face-swap checks
       -> BlinkAnalyzer liveness gate
       -> RecognitionVoting on the 12 sharpest crops
       -> branch check (employee home branch == session branch)
       -> AttendanceRepository.TryCheckIn / TryCheckOut
       -> ScanLogRepository.TryLog (best effort)
  4. render success/business result; refresh list on success
```

The handler requires the `X-FA-Request: 1` header for every request, which a
cross-site form cannot set (CSRF defence), and `IRequiresSessionState` so the
ASP.NET session is available.

---

## 4. Data access

`DatabaseHelper` is the **only** place that constructs a `SqlConnection`; it
reads `connectionStrings/CommonDB`. Everything else goes through
`Data/Db.cs`, which provides:

* uniform 15-second command timeout via `Db.CreateCommand`;
* typed parameter helpers;
* `ColumnTypeProbe`, a cached read of `INFORMATION_SCHEMA.COLUMNS` so a column
  that is `int`, `varchar`, `time` or `datetime` is bound correctly.

Repositories:

| Repository | Responsibility |
|------------|----------------|
| `AttendanceRepository` | check-in/out rules and writes |
| `FaceTemplateRepository` | `Emp_Registation` read/insert/replace; employee home-branch lookup |
| `ScanLogRepository` | best-effort `Face_Scan_Log` audit |

`DatabaseSetup.sql` is the only DDL and is run by a human, never by the app.

---

## 5. Pure logic vs. framework code

`Logic/*` contains decision rules with no `System.Web` or Emgu dependency
(`System.Drawing.Rectangle` is the only drawing type), so it is unit-tested
directly by `FacialAttendance.Tests`:

| Class | Rule |
|-------|------|
| `FaceSelector` | primary face vs. bystander, minimum size |
| `RecognitionVoting` | multi-frame quorum, ambiguity, median distance |
| `CheckoutRules` | time parsing and the 30-minute rule |
| `BlinkAnalyzer` | blink-on-cue liveness over an eye-state series |
| `LivenessChallenge` | challenge issue/consume, failure lockout |

`FrameHandler` is deliberately thin: auth, parsing and orchestration only.

---

## 6. Logging and errors

`Log` writes to `App_Data/Logs/yyyyMMdd.log` (best effort, never throws). The
handler catches every exception, logs it, and returns a generic
`SERVER_ERROR`; exception text is never written to the response. Business
outcomes are HTTP 200 with a `code`, so the UI can show a specific message
without exposing internals.
