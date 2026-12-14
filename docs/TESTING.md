# Testing

Three layers:

1. **Unit tests** (`FacialAttendance.Tests`, xUnit) — pure `Logic/*` rules and
   the role mapping. No database, camera or IIS.
2. **HTTP smoke script** (`tests/Phase6-E2E.ps1`) — build output, database
   connectivity/layout, and optional authenticated handler calls.
3. **Manual camera matrix** (T1–T29) — the recognition/liveness/business paths
   need a real face and a reachable database.

---

## 1. Unit tests

### Project

| Item | Value |
|------|-------|
| Project | `FacialAttendance.Tests\FacialAttendance.Tests.csproj` |
| Framework | .NET Framework 4.7.2 |
| Runner | xUnit 2.9.2 + `Microsoft.NET.Test.Sdk` 17.11.1 |
| Reference | the web project `FacialAttendance.csproj` |

The test project uses `PackageReference`; restore it once:

```powershell
msbuild FacialAttendance.Tests\FacialAttendance.Tests.csproj /t:Restore
```

### Run

```powershell
msbuild FacialAttendance.sln /p:Configuration=Debug /m

$vstest  = 'C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\Extensions\TestPlatform\vstest.console.exe'
$adapter = "$env:USERPROFILE\.nuget\packages\xunit.runner.visualstudio\2.8.2\build\net462"

& $vstest FacialAttendance.Tests\bin\Debug\FacialAttendance.Tests.dll `
    /TestAdapterPath:"$adapter" /Logger:console
```

Expected: **49 passed, 0 failed**.

### Coverage

| Class | Cases |
|-------|-------|
| `Roles.ForUser` | `FayyazAB`, `fayyazab`, `KASHIF`, `kashif ` → ADMIN; `alice`, `""`, `null` → USER |
| `FaceSelector.PickPrimary` | none, one big, one small, two similar, big+tiny, unsorted |
| `RecognitionVoting.Decide` | unanimous, 7/12 at 60 %, 5/12, 6/6 split, all above threshold, <3 votes, strong runner-up, median |
| `CheckoutRules` | `09:15:32`, fractional seconds, `9:05 AM`, exactly 30:00, 29:59, future, garbage |
| `BlinkAnalyzer.Analyze` | genuine, before cue, never closes, >700 ms closed, jitter, too few frames, non-monotonic, frozen, face <70 %, unknown-at-edge, open-before-cue, IoU |
| `BranchPolicy.Matches` | same branch (case/whitespace), different branch, missing or blank values |

---

## 2. HTTP smoke script

`tests/Phase6-E2E.ps1` is safe by default: it **does not write attendance** or
run DDL.

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File tests/Phase6-E2E.ps1
```

It checks:

1. the solution has been built (`bin\FacialAttendance.dll` and cascade files);
2. `Web.config` exposes `CommonDB` and the expected `appSettings`;
3. the database is reachable and the expected tables/columns exist (read-only),
   including `Face_Scan_Log` and `Emp_Registation.CapturedBy`;
4. the unit tests pass;
5. **optionally**, with `-BaseUrl`, `-UserId`, `-Password`: login, an
   unauthenticated handler call returns `401`, a missing `X-FA-Request` returns
   `400`, and a `challenge` succeeds.

It never prints the connection string or password.

### Optional parameters

| Parameter | Meaning |
|-----------|---------|
| `-BaseUrl` | e.g. `https://localhost:44300` (omit to skip HTTP checks) |
| `-UserId` / `-Password` | a valid non-admin login for the HTTP checks |
| `-AdminUserId` / `-AdminPassword` | optional admin login to check `detect` role behaviour |
| `-SkipDb` | skip the database checks when the LAN is unreachable |

Attendance writes are deliberately **not** automated against the production
catalog. Use the manual matrix with a disposable test employee.

### Optional probe harnesses

The development probes used while building the engine live outside the
repository (temporary console harnesses). They are not needed to run the app or
the unit tests.

---

## 3. Manual matrix (record the result per row)

Run against a test employee who has 8 templates, with the kiosk camera
available. Use a disposable employee for the attendance writes.

| ID | Scenario | Expected | Result |
|---|---|---|---|
| T1 | Valid normal user logs in | Dashboard; session user/branch; role USER; no Register card | |
| T2 | `FayyazAB` / `kashif` (any case) log in | Role ADMIN; Register card visible | |
| T3 | Wrong password | Stay on login, inline red message, User ID kept | |
| T4 | Unknown user | Identical message to T3 | |
| T5 | DB unreachable | Friendly "temporarily unavailable", no error page | |
| T6 | 6 failed attempts | Lockout message for 10 min | |
| T7 | USER opens `/Register.aspx` | Redirect to Dashboard with notice | |
| T8 | USER posts `action=detect` | HTTP 403 `FORBIDDEN` | |
| T9 | No session posts to handler / `?getlist=1` | HTTP 401 `SESSION_EXPIRED` | |
| T10 | Registered employee checks in | One `Attendance` row: `Emp_Code`=match, session branch, today, `Time_In`=now, blank `Time_Out`, `Status='P'` | |
| T11 | Same employee scans again | `ALREADY_MARKED`, no new row | |
| T12 | Employee in `Emp_Absent` today | `ABSENT`, no row | |
| T13 | Employee on leave today | `ON_LEAVE`, no row | |
| T14 | Same + `Recall_Leave` in month | Leave ignored; check-in succeeds | |
| T15 | Two people comparably close | `MULTIPLE_FACES`, no row | |
| T16 | One person + small bystander | Works for the near person | |
| T17 | Printed/phone photo | `LIVENESS_FAILED`, no row | |
| T18 | Replayed recorded video | `LIVENESS_FAILED` (random cue) | |
| T19 | Unregistered person | `NOT_RECOGNISED` | |
| T20 | Two look-alikes, each alone | Each recognised as themselves | |
| T21 | Check-out with no check-in | `NO_CHECKIN` | |
| T22 | Check-out after 10 min | `TOO_EARLY` with earliest time | |
| T23 | Check-out after ≥30 min | `OK`, `Time_Out` set | |
| T24 | Second check-out | `ALREADY_CHECKED_OUT` | |
| T25 | Two simultaneous check-ins | Exactly one row | |
| T26 | Reuse/expired challenge id | `CHALLENGE_INVALID` | |
| T27 | Session expires mid-scan | Redirected to login | |
| T28 | Enrol, then scan immediately | Recognised without restart | |
| T29 | Enrol 2 faces / blurry / dark / duplicate | Each blocked with a specific message; replace is atomic | |

---

## 4. What can be verified without a camera

* unit tests (all logic rules);
* build with 0 errors;
* login, roles, page guards and the `401`/`403`/`400` handler responses via the
  smoke script with valid credentials;
* database connectivity, table/column layout and read-only queries;
* absence of `ex.Message` in JSON responses.

Recognition accuracy, liveness and the attendance matrix require a camera and a
reachable database.
