# FacialAttendance

ASP.NET Web Forms attendance system backed by **SQL Server** and **Emgu.CV**
(Haar cascade detection + LBPH recognition), with a **blink-on-cue liveness
check** and multi-sample face enrolment.

> Target framework: **.NET Framework 4.7.2** (C# 7.3) · Emgu.CV **4.4.0** ·
> SQL Server via `System.Data.SqlClient`.

The application connects to the payroll database configured in
`Web.config` under `connectionStrings/CommonDB`. The deployed catalog is
currently **`Webpayroll`** (the original instructions refer to a catalog named
`Common`); see [docs/CONFIGURATION.md](docs/CONFIGURATION.md).

---

## Feature overview

| Area | What it does |
|------|--------------|
| Login | Authenticates against `Users`, inline errors, per-user/IP lockout after 5 failures |
| Roles | Hard-coded `ADMIN` (`FayyazAB`, `Kashif`, case-insensitive) and `USER` |
| Dashboard | Session bar, role-aware navigation, today's attendance KPIs |
| Enrolment | Admin-only `Register.aspx`; guided 8-sample capture, quality gate, duplicate-face guard, atomic template replace |
| Check-in | Burst capture → liveness → multi-frame recognition → branch check → `Attendance` insert with absent/leave/duplicate checks |
| Check-out | Same capture path, branch check, then the 30-minute rule and `Time_Out` update |
| Liveness | Random blink cue; per-frame eye state; rejects photos, frozen video and pre-recorded replays (Layer A) |
| Audit | Best-effort `Face_Scan_Log` row for every recognition outcome |
| Hardening | CSRF header, session/role checks, parameterised SQL, generic browser errors, server-side logging |

---

## Pages

| Page | Purpose |
|------|---------|
| `Default.aspx` | Login |
| `DashBoard.aspx` | Home / KPIs |
| `Register.aspx` | Face enrolment (ADMIN) |
| `CheckIn.aspx` | Kiosk check-in |
| `CheckOut.aspx` | Kiosk check-out |
| `Logout.aspx` | Ends the session |

All recognition traffic goes through `Handlers/FrameHandler.ashx`
(`action=challenge|detect|checkin|checkout`). The browser uses
`getUserMedia` + canvas and uploads JPEG bursts as `multipart/form-data`.

---

## Build

This solution uses `packages.config`; restore once with NuGet, then build with
MSBuild:

```powershell
nuget restore FacialAttendance.sln
msbuild FacialAttendance.sln /p:Configuration=Debug /m
```

With Visual Studio 2022 the fully qualified MSBuild is:

```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" `
    FacialAttendance.sln /p:Configuration=Debug /m
```

The test project (`FacialAttendance.Tests`) uses `PackageReference`; restore it
once with `msbuild FacialAttendance.Tests\FacialAttendance.Tests.csproj /t:Restore`.

---

## Database setup

The application **never executes DDL**. Run
[`FacialAttendance/DatabaseSetup.sql`](FacialAttendance/DatabaseSetup.sql)
once against the target catalog as an administrator. It is idempotent and only
creates what is missing (`Emp_Registation` fallback, `CapturedBy` column,
`Face_Scan_Log`, and supporting indexes). Existing payroll data is never
dropped or truncated.

At runtime the data layer uses a **column-type probe** so the same code works
whether legacy columns are `int`, `varchar`, `time` or `datetime`. See
[docs/DATABASE.md](docs/DATABASE.md).

---

## Configuration

All tunables live in `Web.config` → `<appSettings>` and are read at runtime
through `AppConfig`, with safe in-code fallbacks. Key values:

| Key | Default | Meaning |
|-----|---------|---------|
| `RecognitionThreshold` | `70` | LBPH distance; lower is closer. Calibrate from `Face_Scan_Log` |
| `RecognitionMinAgreePercent` | `60` | Share of frames that must agree |
| `MinFacePx` | `110` | Minimum face side length |
| `SecondFaceAreaRatio` | `0.5` | Second face this large is a bystander rejection |
| `LivenessMode` | `Strict` | `Off` only for development |
| `LivenessFps` / `LivenessCaptureMs` | `10` / `3600` | Burst capture |
| `LivenessBlinkWindowMs` | `1500` | Allowed blink window after the cue |
| `MinMinutesBeforeCheckout` | `30` | Check-out rule |

See [docs/CONFIGURATION.md](docs/CONFIGURATION.md) for the full list and
calibration guidance.

---

## Security notes

* Login errors never reveal whether a user exists; passwords are compared
  case-sensitively in C#.
* An employee is only recognised at a kiosk whose session branch matches the
  employee's home branch (`Emp_Salary_Information.emp_branch_code`); unknown
  assignments are denied with `WRONG_BRANCH`. The CheckIn list is filtered to
  the session branch.
* `Users.Password` remains **plain text** by owner decision, to match the
  existing payroll system. Treat the database as sensitive and restrict access.
* All pages except the login and logout require a session; `Register.aspx` and
  the `detect` action additionally require `ADMIN`.
* The handler requires the `X-FA-Request: 1` header (CSRF defence) and a live
  ASP.NET session.
* Exception text is logged server-side and never sent to the browser.
* **Owner follow-ups:** the connection string still uses `sa`; move to a
  least-privilege SQL login, rotate the password, remove it from source history,
  and serve the site over HTTPS. See [docs/SECURITY.md](docs/SECURITY.md).

---

## Tests

Pure business logic is covered by xUnit in `FacialAttendance.Tests`
(`Roles`, `FaceSelector`, `RecognitionVoting`, `CheckoutRules`,
`BlinkAnalyzer`):

```powershell
msbuild FacialAttendance.sln /p:Configuration=Debug /m
vstest.console.exe FacialAttendance.Tests\bin\Debug\FacialAttendance.Tests.dll `
    /TestAdapterPath:"%USERPROFILE%\.nuget\packages\xunit.runner.visualstudio\2.8.2\build\net462"
```

The camera/DB acceptance matrix T1–T29 and the optional HTTP smoke script are
described in [docs/TESTING.md](docs/TESTING.md).

---

## Documentation

| Document | Contents |
|----------|----------|
| [ARCHITECTURE.md](docs/ARCHITECTURE.md) | Components, request flows, session model |
| [API.md](docs/API.md) | `FrameHandler.ashx` contract and result codes |
| [CONFIGURATION.md](docs/CONFIGURATION.md) | Every `appSettings` key and calibration |
| [DATABASE.md](docs/DATABASE.md) | Tables, probes, setup script, audit log |
| [DEPLOYMENT.md](docs/DEPLOYMENT.md) | Build, publish, IIS, native DLLs, HTTPS |
| [ENGINES.md](docs/ENGINES.md) | Detection, recognition, voting, liveness |
| [SECURITY.md](docs/SECURITY.md) | Controls and known gaps |
| [COMPLIANCE.md](docs/COMPLIANCE.md) | Biometric data obligations |
| [TESTING.md](docs/TESTING.md) | Unit tests, smoke script, manual matrix |
