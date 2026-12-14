# FacialAttendance — Implementation Instructions (for OpenCode)

> **Audience:** an AI coding agent working in the repo root (the folder that contains `FacialAttendance.sln`).
> **Goal:** implement the 10 requirements in §4 on top of the existing ASP.NET Web Forms / Emgu.CV project.
> **Read this whole file before editing anything.** Work through the phases in §9 in order and build after every phase.

---

## 0. Ground rules (non-negotiable)

1. **Language level.** Target is .NET Framework 4.7.2 → **C# 7.3 maximum**. Do **not** use `using var`, switch expressions, nullable reference annotations, `??=`, ranges/indices, `static` local functions, or any C# 8+ feature. (Tuples, `out var`, `?.`, `$""`, expression-bodied members are fine — already used in the project.)
2. **Old-style `.csproj`.** Every new `.cs` file needs a `<Compile Include="..."/>` entry and every new non-code file (xml, sql, aspx) needs `<Content Include="..."/>` in `FacialAttendance/FacialAttendance.csproj`. A file that is not listed will silently not be compiled/deployed. Verify by building.
3. **Parameterised SQL only.** Never concatenate user input, session values or DB values into SQL text. The reference queries in the requirements (§4 R6) are concatenated strings — implement their **parameterised equivalents** with identical semantics.
4. **Secrets.** Never print, log, copy into docs, or change the credentials inside the `CommonDB` connection string. Do not add the password to any new file.
5. **Do not rename existing DB tables/columns** (including the misspelt `Emp_Registation`). Do not run DDL against the real database. Put every schema change into `DatabaseSetup.sql` for a human to run.
6. **Do not store camera frames** on disk or in the DB. Only the existing 100×100 grayscale enrolment crops are persisted (table `Emp_Registation`).
7. **Keep the existing look & feel** (Bootstrap/dark themes, layouts, copy). Change markup only where a requirement needs it.
8. **Database may be unreachable from your machine** (`192.168.2.5,2433` is a private LAN). Do not block on that: use the runtime column-type probe described in §5.3 and list anything you could not verify in your final report (§12).
9. **Build command** (Windows with Visual Studio Build Tools):
   ```
   nuget restore FacialAttendance.sln
   msbuild FacialAttendance.sln /p:Configuration=Debug /m
   ```
   If the toolchain is unavailable, say so explicitly in the final report and self-review every changed file for compile errors instead.
10. **Never return `ex.Message`/stack traces to the browser.** Log server-side, return a generic message + result code.

---

## 1. Project snapshot

| Item | Value |
|---|---|
| Stack | ASP.NET Web Forms (.NET Framework 4.7.2), ADO.NET (no ORM), Emgu.CV 4.4 (OpenCV wrapper), SQL Server |
| Pages | `Default.aspx` (login), `DashBoard.aspx`, `Register.aspx` (face enrolment), `CheckIn.aspx`, `CheckOut.aspx` |
| API | `Handlers/FrameHandler.ashx` (+`.cs`) — actions `detect`, `checkin`, `checkout`; browser posts raw JPEG |
| Recognition | `FaceRecognitionEngine.cs` — Haar cascade detection + `LBPHFaceRecognizer`, 100×100 gray crops, static cached recognizer |
| Data layer | `DatabaseHelper.cs` (static ADO.NET helpers) |
| DB | SQL Server, catalog `Common`. Tables used: `Users`, `Emp_Registation`, `Attendance`, `Emp_Information`, `Branch_Information`, `Emp_Resign`, `Emp_Salary_Information`, plus (new usage) `Emp_Absent`, `Emp_Leaves`, `Recall_Leave` |
| Client JS | Inline `<script>` blocks in `Register.aspx`, `CheckIn.aspx`, `CheckOut.aspx` (WebRTC `getUserMedia` → canvas → `fetch`) |
| Key config | `Web.config` → `connectionStrings/CommonDB`, `appSettings` (`HaarCascadePath`, `RecognitionThreshold`, `CaptureIntervalMs`) |

---

## 2. Audit of the current code (what is already there, what is broken)

The login page, session keys and admin flag **already exist but are buggy/incomplete**. Fix and extend them; do not rebuild from scratch.

| # | Location | Problem | Req |
|---|---|---|---|
| A1 | `Web.config` `RecognitionThreshold=3500` | An Eigenface-era number. LBPH distances are roughly 0–150, so 3500 makes the "nearest" registered employee **always** a match. Anyone is recognised as someone. | R8 |
| A2 | `FaceRecognitionEngine.DetectFaces` | Returns faces in cascade order, but `FrameHandler` takes `faces[0]` and comments call it "largest" — it is not sorted. Loads a 930 KB cascade XML from disk on **every** call. | R7, R8 |
| A3 | `FaceRecognitionEngine.Recognize` | `_recognizer.Predict` runs outside the lock while `InvalidateCache()` can `Dispose()` it → race / crash. | R8 |
| A4 | `EnsureTrained` | Recognizer is built with `threshold: Threshold`, so rejected faces report distance == threshold; real distances are hidden and calibration is impossible. | R8 |
| A5 | `Register.aspx(.cs)` | Only **one** template per employee. Weak recognition. Falls back to fake employees `EMP001…EMP004` when the list is empty. Trusts client-set hidden fields (`hfEmpCode`). No admin check. | R4, R8 |
| A6 | `DatabaseHelper.GetAllFaceRecords` | `SELECT 1 as sno` — fake id. | R8 |
| A7 | `FrameHandler` | Does **not** implement `IRequiresSessionState` → `ctx.Session` is `null` inside the handler. No authentication/authorisation on any action. Returns `ex.Message`. Ignores multiple faces. | R3, R4, R7 |
| A8 | `DatabaseHelper.CheckIn` | Looks up branch from `Emp_Salary_Information` by string concatenation (SQL injection), binds a parameter that does not exist, ignores session branch, uses column names `employee_code`/`attendance_time_in` that do not match the required `Attendance` schema, has none of the absent/leave checks. | R5, R6 |
| A9 | `DatabaseHelper.GetTodayAttendance` | Selects `emp_code` but filters on `employee_code`; `TimeOut` is read via `rdr[5].ToString()` (never `null`, empty string when blank). | R5, R10 |
| A10 | `DatabaseHelper.CheckOut` | `if (existing.TimeOut == null)` is never true (see A9) so the "already checked out" guard is dead; no 30-minute rule. | R10 |
| A11 | `Default.aspx.cs` | `catch { }` then `dt.Rows` → `NullReferenceException` when DB is down. Wrong-password feedback is a JS `alert()` instead of an inline message. Admin test mixes `"FAYYAZAB"` (case-sensitive) and `ToUpper()=="KASHIF"`. Stores `isAdmin` as the string `"True"/"False"`. | R2, R3 |
| A12 | `DashBoard.aspx.cs` | `Session["isAdmin"].ToString()` throws if null. Only hides the Register link; `Register.aspx` and the handler are not protected. | R4 |
| A13 | `DatabaseSetup.sql` | Describes obsolete column names (`employee_code`, `attendance_time_in`) and omits `Branch_Code`, `Status`, audit table. | §7 |
| A14 | `Web.config` | `debug="true"`, no `sessionState`, no default document, no cookie hardening, stale Integrated-Security comment in `connectionStrings`. | R1, §6 |
| A15 | Source control | `sa` credentials are committed in `Web.config`. | R1 (report only) |

---

## 3. Target architecture

### 3.1 New / changed files

| File | Status | Responsibility |
|---|---|---|
| `Security/Auth.cs` | **new** | `SessionKeys`, `Roles`, `Auth` (current user/branch/role helpers), login throttling |
| `Security/SecurePage.cs` | **new** | `abstract class SecurePage : System.Web.UI.Page` — session + role guard, no-cache headers |
| `Data/Db.cs` | **new** | Connection factory (wraps `DatabaseHelper.OpenConnection`), `ColumnTypeProbe`, command timeout |
| `Data/AttendanceRepository.cs` | **new** | Check-in rules + insert, check-out rules + update, today's list |
| `Data/FaceTemplateRepository.cs` | **new** | Load/insert/delete face templates, employee list/name lookup |
| `Data/ScanLogRepository.cs` | **new** | Best-effort audit log (never throws) |
| `Logic/FaceSelector.cs` | **new** | Pure: pick the primary face / detect multiple faces (R7) |
| `Logic/RecognitionVoting.cs` | **new** | Pure: multi-frame vote → employee or reject (R8) |
| `Logic/CheckoutRules.cs` | **new** | Pure: parse `Time_In`, enforce minimum minutes (R10) |
| `Logic/BlinkAnalyzer.cs` | **new** | Pure: blink-on-cue detection over a per-frame eye-state series (R9) |
| `Logic/LivenessChallenge.cs` | **new** | Challenge issue/validate/consume (session-bound, single use) |
| `FaceRecognitionEngine.cs` | **rewrite** | Cascade pool, preprocessing, LBPH engine, burst analysis, identify (R7–R9) |
| `Handlers/FrameHandler.ashx.cs` | **rewrite** | Auth, new actions, new response contract (§5.1) |
| `DatabaseHelper.cs` | **trim** | Keep `OpenConnection`, `GetEmployeeList`; move the rest to repositories; fix `LogIn` |
| `Default.aspx(.cs/.designer.cs)` | **modify** | Inline error label, new auth flow |
| `DashBoard.aspx(.cs)` | **modify** | Role-aware, user/role/branch banner, Logout |
| `Register.aspx(.cs)` | **modify** | Admin-only, multi-sample enrolment, duplicate guard |
| `CheckIn.aspx`, `CheckOut.aspx` (+`.cs`) | **modify** | Inherit `SecurePage`; challenge → burst-capture → result UI |
| `Logout.aspx(.cs)` | **new** | `Session.Abandon()` + redirect |
| `Web.config` | **modify** | Settings in §6, hardening |
| `DatabaseSetup.sql` | **rewrite** | Idempotent script in §7 |
| `App_Data/haarcascade_eye.xml`, `haarcascade_eye_tree_eyeglasses.xml` | **new content** | Download from the official OpenCV repo (`opencv/data/haarcascades`). Add as `<Content>` |

Create folders `Security/`, `Data/`, `Logic/`. Namespace stays `FacialAttendance` (sub-namespaces optional but be consistent). Add every new file to the `.csproj`.

### 3.2 Session & role model

```csharp
public static class SessionKeys {
    public const string UserId     = "LoggedUser";   // keep existing key names
    public const string BranchCode = "LoginBranch";
    public const string Role       = "Role";         // "ADMIN" | "USER"  (replaces the old "isAdmin" string)
}
```
Remove every use of `Session["isAdmin"]`. All code reads identity through `Auth` helpers, never through raw session strings.

---

## 4. Requirements

### R1 — Database connection string

`Web.config` already contains the required connection (name **`CommonDB`**, SQL authentication, catalog `Common`, server `192.168.2.5,2433`, `Max Pool Size=200`; password intentionally omitted here — leave the value in the file **exactly as it is**).

Tasks:
1. Confirm `connectionStrings/CommonDB` is present, unchanged, and `providerName="System.Data.SqlClient"`.
2. Make **all** DB access go through one factory (`Db.Open()` → `DatabaseHelper.OpenConnection()` → `ConfigurationManager.ConnectionStrings["CommonDB"]`). `grep -rn "new SqlConnection" .` must return only the factory.
3. Set `SqlCommand.CommandTimeout = 15` on every command (centralise in `Db.CreateCommand`). Do **not** edit the connection string to add timeouts.
4. Remove the stale "replace Integrated Security…" XML comment from `connectionStrings`.
5. Do not copy the string to any other file. Do not touch `Web.Release.config` credentials.

*Acceptance:* app starts, login works against `Users`, no other file contains the connection string.

---

### R2 — Login page (authenticate against table `Users`)

`Default.aspx` is the login page and must be the site start page (`<defaultDocument>` in `Web.config`, §6).

Table `Users`: `USERID` (user name), `Password`, `Branch_Code`.

**Behaviour**
1. Inputs: `txtEmployeeID` (User ID), `txtPassword`. Trim the User ID. Reject empty fields client-side and server-side.
2. Authenticate:
   ```csharp
   // Auth.TryLogin(string userId, string password, out string branchCode, out string error)
   const string sql = "SELECT UserId, [Password], Branch_Code FROM Users WHERE UserId = @u";
   // @u : SqlDbType.NVarChar(50). Expect exactly one row.
   // Compare passwords in C#:  string.Equals(dbPassword.Trim(), password, StringComparison.Ordinal)
   ```
   (Ordinal compare = case-sensitive passwords even if the column collation is case-insensitive. This is intentional; it can be relaxed to `OrdinalIgnoreCase` in one line if the business needs it.)
3. On success:
   * `Session.Clear()` then set `SessionKeys.UserId` = DB `UserId` (trimmed), `SessionKeys.BranchCode` = DB `Branch_Code` (trimmed), `SessionKeys.Role` = `Roles.ForUser(userId)` (R3).
   * `Response.Redirect("DashBoard.aspx", false); Context.ApplicationInstance.CompleteRequest();`
4. On failure: **stay on the login page** and show an **inline** message in a new `<asp:Label ID="lblMessage" runat="server" CssClass="alert alert-danger" Visible="false" />` placed above the button (add the field declaration to `Default.aspx.designer.cs` too):
   * Wrong credentials: `Invalid User ID or Password.` (same text for unknown user and wrong password — never reveal which).
   * DB/SQL exception: `The service is temporarily unavailable. Please try again or contact IT Support.` (log the real exception).
   * Locked out: `Too many failed attempts. Try again in N minutes.`
   * Keep the User ID textbox filled; clear the password box.
   * Remove the JS `alert()` approach.
5. **Brute-force throttle:** `MemoryCache.Default` keyed `loginfail:{userId.ToLowerInvariant()}|{ip}`; after `LoginMaxFailures` (5) failures lock that key for `LoginLockMinutes` (10). Successful login clears the key.
6. Fix the `catch { }` / `dt == null` `NullReferenceException` (A11). `Default.aspx.cs` must never throw to the user.
7. Keep the existing `Session.Abandon()` on first GET of the login page (acts as implicit logout).
8. Add `Logout.aspx` (+`.cs`): `Session.Clear(); Session.Abandon();` redirect to `Default.aspx`. Add a visible **Logout** link and a "Signed in as **{UserId}** · {ROLE} · Branch {BranchCode}" banner to `DashBoard.aspx`, `CheckIn.aspx`, `CheckOut.aspx`, `Register.aspx` (reuse the existing header styles).

*Acceptance:* valid user → Dashboard with session keys set; invalid → same page with red inline message; DB down → friendly message, no yellow screen; 6th bad attempt → lockout message.

---

### R3 — Roles (hard-coded): `USER` and `ADMIN`

```csharp
public static class Roles {
    public const string Admin = "ADMIN";
    public const string User  = "USER";
    private static readonly HashSet<string> AdminIds =
        new HashSet<string>(new[] { "FayyazAB", "Kashif" }, StringComparer.OrdinalIgnoreCase);
    public static string ForUser(string userId) =>
        AdminIds.Contains((userId ?? string.Empty).Trim()) ? Admin : User;
}
```
* `USERID` equal to **`FayyazAB`** or **`Kashif`** (not-case-insensitive) → `ADMIN`; everyone else → `USER`.
* `Auth.IsAdmin` ⇒ `Session[SessionKeys.Role] as string == Roles.Admin`.
* Delete the old `"FAYYAZAB"`/`"KASHIF"` comparisons and the `isAdmin` string.

---

### R4 — Authorisation rules

| Resource | Anonymous | USER | ADMIN |
|---|---|---|---|
| `Default.aspx` | ✔ | ✔ | ✔ |
| `DashBoard.aspx` | → login | ✔ (Register card hidden) | ✔ (Register card shown) |
| `CheckIn.aspx`, `CheckOut.aspx` | → login | ✔ | ✔ |
| `Register.aspx` | → login | → `DashBoard.aspx` + message | ✔ |
| Handler `challenge` / `checkin` / `checkout` | HTTP 401 JSON | ✔ | ✔ |
| Handler `detect` (enrolment) | HTTP 401 JSON | HTTP 403 JSON | ✔ |
| `CheckIn.aspx?getlist=1` | HTTP 401 JSON | ✔ | ✔ |

**Implementation**
1. `SecurePage : System.Web.UI.Page` overrides `OnInit`:
   * not authenticated → `Response.Redirect("Default.aspx", true)`
   * `protected virtual bool RequiresAdmin => false;` — when `true` and not admin → redirect to `DashBoard.aspx?msg=forbidden` (show a banner on the dashboard).
   * sets `Response.Cache.SetCacheability(HttpCacheability.NoCache)` + `SetNoStore()` so Back-after-logout does not show protected pages.
   * Change `CheckIn`, `CheckOut`, `DashBoard`, `Register` to inherit `SecurePage`; `Register` overrides `RequiresAdmin => true`.
2. **Server-side only enforcement.** Hiding the Register card is cosmetic. `Register.aspx` (including postbacks), the handler's `detect` action, and `btnSave_Click` must each enforce `Auth.IsAdmin`.
3. `FrameHandler` must implement `System.Web.SessionState.IRequiresSessionState`, otherwise `ctx.Session` is `null` (A7).
4. **CSRF defence for the handler:** every handler POST must carry header `X-FA-Request: 1`; the handler rejects requests without it (HTTP 400). A cross-site form cannot set custom headers without a CORS pre-flight, which the handler does not allow. Add the header in every `fetch` call.
5. In `Register.aspx.cs`: **remove the fake-employee fallback** (`EMP001…EMP004`). If the employee list is empty or fails, show an error. On save, ignore `hfEmpName`; re-validate that `hfEmpCode` exists in `FaceTemplateRepository.GetEmployeeList()` and take the name from the DB.
6. `DashBoard.aspx.cs`: `lnkRegister.Visible = Auth.IsAdmin;` (no raw session access, no `ToString()` on null).
7. Session cookie hardening and `sessionState timeout` in §6.

*Acceptance:* logged in as a normal USER, manually browsing to `/Register.aspx` or posting `action=detect` is refused; as `FayyazAB`/`Kashif` both work.

---
### R5 — Marking attendance (check-in insert)

Insert into `Attendance` with exactly these fields:

| Column | Value |
|---|---|
| `Emp_Code` | employee code of the **matched** face record (never from the client) |
| `Branch_Code` | `Auth.BranchCode` — from the session set at login (never from the client, never looked up from `Emp_Salary_Information`) |
| `Attendance_Date` | today (`DateTime.Today`, bound as `SqlDbType.Date`) |
| `Time_In` | current system time (`DateTime.Now`) |
| `Time_Out` | **blank** (see type rule below) |
| `Status` | `'P'` |

**Column-type probe (do this instead of guessing the schema).** Create `Db.ColumnTypeProbe.Get(table, column)` that runs once per column and caches the result in a static dictionary:
```sql
SELECT DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_NAME = @t AND COLUMN_NAME = @c;
```
Use it for:
* `Time_In`: if `time` → parameter `SqlDbType.Time` = `now.TimeOfDay`; otherwise (varchar/char/nvarchar) → string `now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)`.
* `Time_Out` "blank": if the column is a character type → empty string `""`; if `time` (or anything else) → `DBNull.Value`. **Everywhere** treat `NULL`, `""` and whitespace as "not checked out".
* `Emp_Code`: if an integer type → `int.TryParse(empCode)` and bind `SqlDbType.Int` (if parse fails, return result `NOT_RECOGNISED`); otherwise bind `SqlDbType.NVarChar(50)`. This matters: the supplied reference queries compare `emp_code` unquoted, which implies a numeric column, while `Emp_Registation.employee_code` is `NVARCHAR(50)`.
* `Branch_Code`, `Status`: bind as strings.

**Race-safe insert** (the kiosk can fire two requests at once):
```sql
INSERT INTO Attendance (Emp_Code, Branch_Code, Attendance_Date, Time_In, Time_Out, Status)
SELECT @emp, @branch, @date, @tin, @tout, 'P'
WHERE NOT EXISTS (SELECT 1 FROM Attendance WITH (UPDLOCK, HOLDLOCK)
                  WHERE Emp_Code = @emp AND Attendance_Date = @date);
```
`ExecuteNonQuery() == 0` ⇒ result `ALREADY_MARKED`.

Use the web server clock (`DateTime.Now`) for **both** writing and the 30-minute comparison (R10) so they are consistent.

---

### R6 — Checks during **check-in** (run in this order, stop at the first hit)

Run all of them on one open connection, **after** the person has been identified (R8) and liveness passed (R9). Today's date is bound as a `Date` parameter (`@today = DateTime.Today`) — do **not** build `MM/dd/yyyy` strings.

| Step | Result code | Query (parameterised equivalent of the supplied SQL) | User message |
|---|---|---|---|
| 6.1 | `ALREADY_MARKED` | `SELECT 1 FROM Attendance WHERE Emp_Code=@emp AND Attendance_Date=@today` | `{Name}, your attendance is already marked for today (in at {Time_In}).` |
| 6.2 | `ABSENT` | `SELECT 1 FROM Emp_Absent WHERE Emp_Code=@emp AND Attendance_Date=@today` | `{Name} is marked ABSENT for today. Attendance cannot be marked — please contact HR.` |
| 6.3 | `ON_LEAVE` | see below | `{Name} is on approved leave today. Attendance cannot be marked.` |

6.3 — **preserve the original semantics exactly** (a recall in the *same calendar month* cancels the leave for that month, as written in the original query); only the NOT IN is rewritten as NOT EXISTS because `NOT IN` returns no rows if the subquery contains a NULL:
```sql
SELECT 1
FROM   Emp_Leaves l
WHERE  l.Emp_Code = @emp
  AND  l.Emp_L_Start_Date <= @today
  AND  l.Emp_L_End_Date   >= @today
  AND  l.Leave_Status = 'Avail'
  AND  NOT EXISTS (SELECT 1 FROM Recall_Leave r
                   WHERE r.Emp_Code = l.Emp_Code
                     AND MONTH(r.Recall_Date) = MONTH(@today)
                     AND YEAR(r.Recall_Date)  = YEAR(@today));
```
Use `Emp_Code` bound with the same type logic as R5. If a column name differs in the real DB (SQL Server is case-insensitive, but spelling matters), keep the names used in the supplied queries.

Only when 6.1–6.3 pass → R5 insert → result `OK`, message `Checked IN: {Name} at {HH:mm:ss}`.

Messages must include the employee name (lookup `Emp_Information.Emp_Name` by `Emp_Code`; fall back to the code). Every rejection is **final for that attempt** — the UI must stop and show it (no automatic retry loop, §5.2).

Implement as `AttendanceRepository.TryCheckIn(string empCode, string branchCode, DateTime now)` returning a small result object `{ Code, Message, EmpName, TimeIn }`.

---

### R7 — Multiple faces in the camera

Never pick "whatever face came first" and never let a bystander be recognised instead of the person at the kiosk.

**Per-frame rule** — pure function in `Logic/FaceSelector.cs` (unit-testable, no OpenCV/HttpContext dependency):
```csharp
public enum FaceSelectionStatus { Ok, NoFace, TooSmall, MultipleFaces }

public static FaceSelectionStatus PickPrimary(
    IList<Rectangle> faces, int minFacePx, double secondFaceAreaRatio, out Rectangle primary)
{
    primary = Rectangle.Empty;
    if (faces == null || faces.Count == 0) return FaceSelectionStatus.NoFace;
    var ordered = faces.OrderByDescending(f => f.Width * f.Height).ToList();
    var largest = ordered[0];
    if (Math.Min(largest.Width, largest.Height) < minFacePx) return FaceSelectionStatus.TooSmall;
    if (ordered.Count > 1 &&
        (double)(ordered[1].Width * ordered[1].Height) >= secondFaceAreaRatio * (largest.Width * largest.Height))
        return FaceSelectionStatus.MultipleFaces;      // a second, comparably large face
    primary = largest;                                  // far/small faces are ignored as background
    return FaceSelectionStatus.Ok;
}
```
Defaults (config, §6): `MinFacePx=110` (on a 640×480 frame), `SecondFaceAreaRatio=0.5`. Use `minNeighbors=5` for attendance detection (fewer false-positive "faces"; tune if needed).

**Burst rule** (applies to the check-in/out burst, R9): if `MultipleFaces` is reported in **≥ 20 %** of analysed frames → reject the whole attempt, code `MULTIPLE_FACES`, message `More than one person detected. Only one person may face the camera.` Also reject (`FACE_SWAPPED`) if the primary face's rectangle jumps between consecutive frames by more than 35 % of its width (someone stepping in/out), or if the vote (R8) is split between identities.

**Registration (`detect`)**: exactly one face required; `MultipleFaces`/`NoFace`/`TooSmall` → `success:false` with a specific message. Never save with more than one face present.

Also fix A2: sort detections by area descending everywhere; stop using `faces[0]`.

---

### R8 — Best-practice face matching

Keep the **existing preprocessing** (grayscale → `EqualizeHist` on the whole frame → crop → resize 100×100) so already-registered templates remain valid. Put it in one method `Preprocess` used by both enrolment and recognition. Improve everything around it:

1. **Fix the threshold (A1).** `RecognitionThreshold` default **70** (LBPH distance, lower = closer). Treat it as a starting value to calibrate (see step 8). Remove the "EigenFace distance" comment.
2. **Expose real distances (A4).** Construct `LBPHFaceRecognizer(radius:1, neighbors:8, gridX:8, gridY:8, threshold: double.MaxValue)` and apply `RecognitionThreshold` in your own code.
3. **Multiple templates per employee.** Enrolment captures `RegisterSamplesRequired` (default **8**) samples per person with guided prompts (look straight ×3, slightly left, slightly right, slightly up, slightly down, neutral), ≥ 400 ms apart. Each accepted sample is a row in `Emp_Registation` (the schema and `EnsureTrained` grouping already support many rows per `employee_code`). Per-sample quality gate (starting values, tune on a real webcam):
   * exactly one face, width ≥ `MinFacePx`
   * sharpness: variance of Laplacian of the crop ≥ 60
   * mean brightness 60–200 (0–255)
   * not a near-duplicate of the previous accepted sample (mean abs pixel difference ≥ ~8)
   Return these metrics from `detect` so the UI can say *"too dark / too blurry / move closer"*.
4. **Multi-frame voting** (pure function `Logic/RecognitionVoting.cs`): from the burst take up to **12** best frames (sharpest, exactly one dominant face), `Predict` each, and decide:
   * a frame votes for label L only if `distance <= RecognitionThreshold`
   * winner = label with most votes; accept only if `votes(winner) >= max(3, ceil(RecognitionMinAgreePercent/100 × evaluatedFrames))` (default 60 %) **and** the median distance of the winner's votes ≤ threshold
   * if the runner-up has ≥ 30 % of the winner's votes → reject as ambiguous (`AMBIGUOUS_IDENTITY`)
   * otherwise `NOT_RECOGNISED`
   Return `{ empCode, medianDistance, votePercent }`.
5. **Thread-safety & performance (A2, A3).**
   * Cascade classifiers are not thread-safe: use a small **pool** (`ConcurrentBag<CascadeClassifier>`, `Rent()/Return()`), loaded once from `HaarCascadePath`; never construct a cascade per call.
   * Build the new `LBPHFaceRecognizer` off to the side and swap the reference in under the lock; run `Predict` under the same lock (or a `ReaderWriterLockSlim`); dispose the old recognizer only after the swap. Fixes the dispose race.
   * If total server time per attempt exceeds ~2.5 s, detect on a 0.5× downscaled gray image and map rectangles back.
6. **Duplicate-identity guard at enrolment.** Before saving, run the new samples through `Identify`. If they match a **different** `employee_code` with distance ≤ `DuplicateFaceThreshold` (default `0.85 × RecognitionThreshold`) → block with `This face is already registered as {code}.` Same code ⇒ re-enrolment, allowed. Add a checkbox **"Replace existing templates for this employee"** which deletes the old rows for that code and inserts the new ones in **one SQL transaction**.
7. **Fix A6:** `GetAllFaceRecords` returns the real `sno`. After enrolment call `FaceRecognitionEngine.InvalidateCache()`.
8. **Calibration & audit.** Log every scan to `Face_Scan_Log` (§7): result code, matched code, median distance, vote %, liveness flag, face count, operator, IP. Document in the final report how to calibrate: genuine-match distances should sit well below the threshold; the threshold should be above the ~95th percentile of genuine distances and below the smallest impostor distance (test with two colleagues who look alike). Logging must be best-effort (`try/catch`, never breaks attendance).
9. **Seam for a future upgrade.** Hide matching behind `interface IFaceMatcher { void Invalidate(); MatchResult Identify(IList<byte[]> faceCrops); }` with the LBPH implementation. *Optional later phase (do not start unless asked):* if LBPH error rates stay unacceptable, a deep-embedding matcher (e.g. OpenCV `FaceDetectorYN` + `FaceRecognizerSF`) requires a newer Emgu.CV than the pinned 4.4 — verify availability on NuGet before attempting.

*Existing registrations keep working but have 1 template each; recommend re-enrolment (≥ 8 samples) in the final report.*

---

### R9 — Liveness check (reject photos / screens)

**Be honest about limits** (put this paragraph in the final report): Haar-based challenge–response stops printed photos, photos on a phone/tablet held up to the camera, and frozen/looping frames. It does **not** stop a determined attacker with a live deepfake, an injected virtual camera, or a 3-D mask. A hardware (IR/depth) camera or a passive anti-spoof neural model is the next step (Layer B below).

#### Layer A — mandatory: "blink on cue" challenge–response

1. **Challenge** (`action=challenge`): server creates `{ id (GUID), cueMs (random int in [LivenessCueMinMs, LivenessCueMaxMs], default 1000–1800), expiresUtc (now + ChallengeTtlSeconds, default 20), kind (checkin|checkout), used=false }`, stores it in `Session["LivenessChallenge"]`, returns `{id, cueMs, captureMs, fps}`. It is **single use**: consumed (marked used) the moment the burst arrives, pass or fail; expired/unknown/used → `CHALLENGE_INVALID`.
2. **Client** (`CheckIn.aspx`, `CheckOut.aspx`): on **Scan** → request challenge → show the live camera with the text *"Look at the camera. Blink ONCE when the circle turns GREEN."* → capture frames at `LivenessFps` (default 10) for `LivenessCaptureMs` (default 3600) → at `cueMs` flip the circle to green → record each frame's timestamp (ms since start). Upload everything in **one** request as `multipart/form-data`: files `f0…fN` (JPEG, quality 0.75, native ≤ 640×480), field `times` (JSON array of ms), field `challengeId`. Header `X-FA-Request: 1`.
3. **Server per-frame analysis** (reuse the cascade pool): detect faces → `FaceSelector.PickPrimary` → for the primary face run the **eye cascade** on its upper 60 % band (`minNeighbors≈6`, `minSize≈12 % of face width`; fall back to the eyeglasses cascade when the plain one finds nothing across the burst). Per-frame eye state: **Open** = eyes found in both the left and right halves, **Closed** = none found while the face itself is clearly frontal-detected, otherwise **Unknown**.
4. **`BlinkAnalyzer`** (pure, input = ordered list of `(tMs, state, faceRect)`):
   * Blink event = a run of ≥ 1 `Closed` frames (≤ 1 `Unknown` allowed at the edges) bounded by `Open` frames on both sides, run duration 60–700 ms; onset = first Closed frame.
   * **PASS** only if all hold: (a) ≥ 3 `Open` frames **before** `cueMs`; (b) at least one blink event with onset in `[cueMs, cueMs + LivenessBlinkWindowMs]` (default 1500); (c) no `Closed` run longer than 700 ms anywhere (eyes simply shut / photo with closed eyes); (d) the face rect stays stable during the blink (IoU with neighbouring frames ≥ 0.7 — a hand-held photo jitters); (e) ≥ 70 % of frames contained exactly one primary face; (f) timestamps are strictly increasing and the span is within ±30 % of `captureMs`.
   * **Frozen/duplicate-frame check:** if the mean absolute difference between consecutive face crops is below a tiny epsilon for ≥ 90 % of frame pairs, or many frames are byte-identical, fail (`LIVENESS_FAILED`).
   * Because `cueMs` is random per attempt and revealed only at attempt start, a pre-recorded blinking video cannot be prepared in advance.
5. **Order of work on the server:** validate challenge → face/multi-face analysis → liveness → recognition voting (R8) on the best frames → business rules (R6/R10) → write → audit log. Identity from a burst that failed liveness is **never** used.
6. **Config:** `LivenessMode = Strict | Off`. `Off` is for development only; log a warning at start-up when `Off`. Default `Strict`.
7. **UX:** failure text is generic — `Liveness check failed. Face the camera, keep still, and blink once when the circle turns green.` Allow retry; after 3 consecutive liveness failures from the same session, disable Scan for 30 s and show *"Please contact an administrator if the problem continues."* (There is no bypass mode in scope.)
8. Do not log or persist the frames.

*Tuning note:* Haar eye detection is noisy under glasses/low light. Expose every numeric threshold above as a config key (§6) and test on the real kiosk webcam; report the values you ended up with.

#### Layer B — optional, only if the file exists (passive anti-spoof model)
If `App_Data/antispoof.onnx` is present (e.g. an ONNX export of a MiniFASNet-style model), load it with OpenCV DNN (`DnnInvoke.ReadNetFromONNX`) and score the face crop of the 3 sharpest frames; require the mean "real" probability ≥ `AntiSpoofMinScore`. **Verify the model's input size, normalisation and output class order from its documentation before coding.** If the file is absent, skip silently. Do not download models automatically and do not make Layer B a hard dependency.

---

### R10 — Checks during **check-out**

Same pipeline as check-in up to and including identification (single-face, liveness, voting), then:

| Step | Result code | Rule | User message |
|---|---|---|---|
| 10.1 | `NO_CHECKIN` | Look up `SELECT TOP 1 Time_In, Time_Out FROM Attendance WHERE Emp_Code=@emp AND Attendance_Date=@today`. No row → reject. | `{Name}, no check-in found for today. Please check in first.` |
| (existing behaviour) | `ALREADY_CHECKED_OUT` | `Time_Out` is not NULL/blank | `{Name} already checked out today at {Time_Out}.` |
| 10.2 | `TOO_EARLY` | `now − checkInDateTime < MinMinutesBeforeCheckout` (config, default **30**) | `Check-out not allowed yet. You checked in at {HH:mm}; earliest check-out is {HH:mm}.` |

Pure function in `Logic/CheckoutRules.cs`:
```csharp
public static bool TryGetCheckIn(DateTime attendanceDate, string timeIn, out DateTime checkIn);
//  parse with TimeSpan.TryParse(CultureInfo.InvariantCulture) first ("09:15:32", "09:15:32.1234567" from a SQL time),
//  then DateTime.TryParseExact with "HH:mm:ss","HH:mm","h:mm tt","hh:mm tt"; return attendanceDate.Date + time.
public static bool IsTooEarly(DateTime checkIn, DateTime now, int minMinutes) => (now - checkIn).TotalMinutes < minMinutes;
//  exactly 30:00 minutes is allowed; a check-in time in the future counts as too early.
```
If `Time_In` cannot be parsed → code `DATA_ERROR`, message `Attendance record is unreadable. Contact HR.` (log it; do not allow check-out).

Update (race-safe, works for `time` or `varchar` columns):
```sql
UPDATE Attendance
SET    Time_Out = @tout
WHERE  Emp_Code = @emp AND Attendance_Date = @today
  AND  (Time_Out IS NULL OR LTRIM(RTRIM(CONVERT(varchar(20), Time_Out))) = '');
```
`@tout` uses the same type logic as `Time_In` in R5. `ExecuteNonQuery()==0` ⇒ `ALREADY_CHECKED_OUT`. Success message: `Checked OUT: {Name} at {HH:mm:ss}`. `Status` stays `'P'`.

*Assumption:* a shift does not cross midnight (check-out is matched to "today").

---
## 5. Cross-cutting contracts

### 5.1 `FrameHandler.ashx` contract

All requests: `POST Handlers/FrameHandler.ashx?action=<name>` with header `X-FA-Request: 1`. Handler implements `IHttpHandler, IRequiresSessionState`, sets `Content-Type: application/json`, `Cache.SetNoStore()`, `TrySkipIisCustomErrors = true`.

| `action` | Body | Who | Success payload (in addition to `success`, `code`, `message`) |
|---|---|---|---|
| `challenge` | empty | any logged-in | `id`, `cueMs`, `captureMs`, `fps` |
| `checkin` / `checkout` | `multipart/form-data`: files `f0…fN`, field `times` (JSON int array), field `challengeId` | any logged-in | `acted`, `employeeCode`, `employeeName`, `timeIn`/`timeOut`, `confidence` (median distance), `rect` (primary face of the sharpest frame) |
| `detect` (enrolment) | raw JPEG (single frame, as today) | **ADMIN only** | `faceBase64` (100×100 gray JPEG), `rect`, `quality {faceWidth, sharpness, brightness}` |

Limits: ≤ 60 frames, each ≤ 300 KB, total ≤ 12 MB; otherwise `BAD_REQUEST`.
HTTP status: `200` for all business outcomes (including rejections), `400` bad request/missing header, `401` no session (`SESSION_EXPIRED`), `403` wrong role (`FORBIDDEN`), `500` generic (`SERVER_ERROR`, message `Server error. Please try again.`).

`success` is `true` **only** when the operation was performed (`code = "OK"`).

**Result codes** (keep the strings exactly; the UI switches on them):
`OK`, `NO_FACE`, `FACE_TOO_SMALL`, `MULTIPLE_FACES`, `FACE_SWAPPED`, `LIVENESS_FAILED`, `CHALLENGE_INVALID`, `NOT_RECOGNISED`, `AMBIGUOUS_IDENTITY`, `NO_TEMPLATES`, `ALREADY_MARKED`, `ABSENT`, `ON_LEAVE`, `NO_CHECKIN`, `ALREADY_CHECKED_OUT`, `TOO_EARLY`, `DATA_ERROR`, `LOW_QUALITY`, `BAD_REQUEST`, `SESSION_EXPIRED`, `FORBIDDEN`, `SERVER_ERROR`.

Processing order inside `checkin`/`checkout` (see R9 step 5): header/role → challenge → frames parse → per-frame detection + `FaceSelector` → liveness → recognition voting → business rules/DB → audit log → response. `NO_TEMPLATES` replaces the old `InvalidOperationException` text when nobody is registered.

### 5.2 Client behaviour (`CheckIn.aspx`, `CheckOut.aspx`)

* Delete the 800 ms auto-scan loop (`scanFrame`, `COOLDOWN_MS`, `CaptureIntervalMs` usage). Replace with a **Scan** button state machine: `idle → challenge → capturing → uploading → result → idle`. Button disabled while busy.
* Result banner colour by code: `OK` green; business rejections (`ALREADY_MARKED`, `ABSENT`, `ON_LEAVE`, `NO_CHECKIN`, `ALREADY_CHECKED_OUT`, `TOO_EARLY`) amber; everything else red. Banner stays ~4 s, then back to idle. **No automatic retries** after a business rejection.
* HTTP `401` → `location.href = 'Default.aspx'`.
* After `OK` on check-in refresh the "today" list (`loadCheckinList`). Keep the existing counters/log panels working (map them to the new codes).
* Render server text with `textContent`/`escHtml` only (no `innerHTML` with server strings).
* `CheckIn.aspx?getlist=1` returns `401` JSON when not logged in (not an HTML redirect).
* Remove the background "pre-warm" thread in `CheckIn.aspx.cs` that calls `GetAllFaceRecords` and discards the result; instead call `FaceRecognitionEngine.Warmup()` (build the recognizer, swallow "no templates").
* **Register.aspx**: guided capture loop that calls `detect` once per sample until `RegisterSamplesRequired` accepted samples are collected (progress bar `n/8`, prompt text per sample, quality hint from `quality`/`code`). Store the accepted crops as a JSON array of base64 strings in `hfFaceBase64`. Server side: parse with `JavaScriptSerializer`, accept ≤ 20 items, each must decode to a 100×100 image, then run the duplicate guard (R8.6) and insert all rows in one transaction with `CapturedBy = Auth.UserId`.

### 5.3 Column-type probe
Implement exactly as in **R5** (`Db.ColumnTypeProbe`). Every repository that touches `Attendance.Emp_Code`, `Time_In`, `Time_Out` or the `Emp_Absent/Emp_Leaves/Recall_Leave` `Emp_Code` columns uses it, so the code works whether those columns are `int`, `varchar`, `time` or `datetime`.

### 5.4 Logging
Add a tiny thread-safe file logger `Log.Error(string where, Exception ex)` writing to `App_Data/Logs/yyyyMMdd.log` (create the folder on demand; no secrets, no frames, no passwords). Used for DB errors, handler exceptions and data errors. UI never sees exception text.

---

## 6. `Web.config` changes

Keep the existing `connectionStrings` block (R1). Replace/add:

```xml
<appSettings>
  <!-- cascades -->
  <add key="HaarCascadePath"            value="~/App_Data/haarcascade_frontalface_default.xml" />
  <add key="EyeCascadePath"             value="~/App_Data/haarcascade_eye.xml" />
  <add key="EyeGlassesCascadePath"      value="~/App_Data/haarcascade_eye_tree_eyeglasses.xml" />
  <!-- recognition (R8) : LBPH distance, lower = closer. CALIBRATE from Face_Scan_Log -->
  <add key="RecognitionThreshold"       value="70" />
  <add key="RecognitionMinAgreePercent" value="60" />
  <add key="DuplicateFaceThreshold"     value="60" />
  <add key="RegisterSamplesRequired"    value="8" />
  <!-- faces (R7) -->
  <add key="MinFacePx"                  value="110" />
  <add key="SecondFaceAreaRatio"        value="0.5" />
  <!-- liveness (R9) -->
  <add key="LivenessMode"               value="Strict" />   <!-- Strict | Off (dev only) -->
  <add key="LivenessFps"                value="10" />
  <add key="LivenessCaptureMs"          value="3600" />
  <add key="LivenessCueMinMs"           value="1000" />
  <add key="LivenessCueMaxMs"           value="1800" />
  <add key="LivenessBlinkWindowMs"      value="1500" />
  <add key="ChallengeTtlSeconds"        value="20" />
  <add key="AntiSpoofMinScore"          value="0.80" />      <!-- only used if App_Data/antispoof.onnx exists -->
  <!-- attendance (R10) -->
  <add key="MinMinutesBeforeCheckout"   value="30" />
  <!-- login (R2) -->
  <add key="LoginMaxFailures"           value="5" />
  <add key="LoginLockMinutes"           value="10" />
</appSettings>
```
Remove `CaptureIntervalMs`. Read every value through one `AppConfig` static class with safe parsing and the defaults above (a missing/invalid key must never crash the app).

`system.web` additions/changes:
```xml
<compilation debug="false" targetFramework="4.7.2" />   <!-- keep debug="true" only in Web.Debug.config transform -->
<customErrors mode="RemoteOnly" defaultRedirect="~/Default.aspx" />
<sessionState mode="InProc" timeout="20" cookieless="false" />
<httpCookies httpOnlyCookies="true" sameSite="Lax" />   <!-- add requireSSL="true" only if the site is served over HTTPS -->
<httpRuntime targetFramework="4.7.2" maxRequestLength="51200" executionTimeout="300" enableVersionHeader="false" />
```
`system.webServer` additions:
```xml
<defaultDocument><files><clear /><add value="Default.aspx" /></files></defaultDocument>
<httpProtocol><customHeaders>
  <remove name="X-Powered-By" />
  <add name="X-Content-Type-Options" value="nosniff" />
  <add name="X-Frame-Options" value="SAMEORIGIN" />
  <add name="Permissions-Policy" value="camera=(self)" />
</customHeaders></httpProtocol>
```
Keep the existing `FrameHandler` registration (POST only) and `requestLimits`. Keep the Emgu `bindingRedirect`. Make sure `Web.Debug.config`/`Web.Release.config` still transform cleanly.

**Deployment note (put in the final report):** browsers only allow `getUserMedia` on **HTTPS or `localhost`**. If the kiosks open the site over plain `http://<lan-ip>/…` the camera will be blocked — serve the site over HTTPS (IIS binding + certificate) or use `localhost` kiosks.

---

## 7. `DatabaseSetup.sql` (rewrite; idempotent; **for a human to run**)

Replace the obsolete script with:

```sql
USE Common;
GO
-- 1) Audit log used for calibration and traceability (no images stored)
IF OBJECT_ID('dbo.Face_Scan_Log') IS NULL
BEGIN
    CREATE TABLE dbo.Face_Scan_Log (
        sno            INT IDENTITY(1,1) PRIMARY KEY,
        scan_time      DATETIME     NOT NULL DEFAULT GETDATE(),
        action         VARCHAR(12)  NOT NULL,      -- CHECKIN | CHECKOUT | ENROLL
        user_id        NVARCHAR(50) NULL,          -- logged-in operator
        branch_code    NVARCHAR(20) NULL,
        emp_code       NVARCHAR(50) NULL,          -- recognised employee, NULL if none
        result_code    VARCHAR(30)  NOT NULL,
        distance       FLOAT        NULL,          -- median LBPH distance of winning votes
        vote_percent   INT          NULL,
        liveness_ok    BIT          NULL,
        faces_detected INT          NULL,
        client_ip      VARCHAR(45)  NULL
    );
    CREATE INDEX IX_FaceScanLog_Time ON dbo.Face_Scan_Log (scan_time DESC);
END
GO
-- 2) Who captured the template
IF COL_LENGTH('dbo.Emp_Registation', 'CapturedBy') IS NULL
    ALTER TABLE dbo.Emp_Registation ADD CapturedBy NVARCHAR(50) NULL;
GO
-- 3) Speed up the per-employee/day look-ups (non-unique, safe on existing data)
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Attendance_Emp_Date'
               AND object_id = OBJECT_ID('dbo.Attendance'))
    CREATE INDEX IX_Attendance_Emp_Date ON dbo.Attendance (Emp_Code, Attendance_Date);
GO
-- 4) OPTIONAL (DBA decision): make "one row per employee per day" a hard rule.
--    First check for existing duplicates; create the unique index only if this returns no rows.
-- SELECT Emp_Code, Attendance_Date, COUNT(*) c FROM dbo.Attendance
--  GROUP BY Emp_Code, Attendance_Date HAVING COUNT(*) > 1;
-- CREATE UNIQUE INDEX UX_Attendance_Emp_Date ON dbo.Attendance (Emp_Code, Attendance_Date);
GO
-- 5) Diagnostics: confirm the real column types the app will probe
SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE, CHARACTER_MAXIMUM_LENGTH
FROM   INFORMATION_SCHEMA.COLUMNS
WHERE  TABLE_NAME IN ('Attendance','Emp_Absent','Emp_Leaves','Recall_Leave','Users','Emp_Registation')
ORDER  BY TABLE_NAME, ORDINAL_POSITION;
GO
```
Add a comment block documenting the expected `Attendance` columns (`Emp_Code, Branch_Code, Attendance_Date, Time_In, Time_Out, Status`). The old `CREATE TABLE Attendance` block may be kept **only** inside a clearly labelled "DEV/TEST DATABASES ONLY — production already has this table" section, with the new column names. Remove the stale admin sample query that uses the old column names (or update it).

---

## 8. Implementation notes per file (quick reference)

* **`DatabaseHelper.cs`** — keep `OpenConnection`, `GetEmployeeList`; replace `LogIn` with `Auth.TryLogin`; delete `CheckIn/CheckOut/GetTodayAttendance` (moved to `AttendanceRepository`); keep `GetTodayCheckIns` but fix column casing/types via the probe and move it to the repository. Real `sno` in `GetAllFaceRecords`.
* **`FaceRecognitionEngine.cs`** — public surface after rewrite: `Preprocess(byte[] jpeg)`, `DetectFaceRects(Mat gray)`, `AnalyzeFrames(IList<byte[]> jpegs, IList<int> timesMs)` → per-frame results, `Identify(IList<byte[]> crops)`, `Warmup()`, `InvalidateCache()`. Keep `BitmapToMat`/`MatToJpeg` helpers (dispose every `Mat`/`Bitmap`).
* **`FrameHandler.ashx.cs`** — thin: auth + parsing + orchestration only; all logic in `Logic/*` and repositories.
* **Pure `Logic/*` classes** must not reference `System.Web` or Emgu types except `System.Drawing.Rectangle`, so they are unit-testable.
* Every `SqlCommand` created through `Db.CreateCommand(conn, sql)` (timeout 15 s). Every `SqlConnection`/`Mat`/`Bitmap` in a `using`.

---

## 9. Implementation phases (build + commit after each)

| Phase | Scope | Done when |
|---|---|---|
| **P0** | Baseline: restore + build untouched repo; note warnings | Build result recorded |
| **P1** | Security foundation: `Auth`, `Roles`, `SecurePage`, login fix + inline errors + throttle, `Logout`, `DashBoard`, `Register` admin-only, `Web.config` hardening, handler gets `IRequiresSessionState` + role/header checks (R1–R4) | T1–T9 pass |
| **P2** | Data layer: `Db`, `ColumnTypeProbe`, `AttendanceRepository` (R5, R6, R10), `FaceTemplateRepository`, `ScanLogRepository`, new SQL script, pure `CheckoutRules` | T10–T14, T21–T25 pass using the existing single-frame flow |
| **P3** | Recognition & multi-face: engine rewrite (pool, locking, real distances, threshold 70), `FaceSelector`, `RecognitionVoting`, multi-sample enrolment + quality gate + duplicate guard + replace-templates transaction (R7, R8) | T15, T16, T19, T20, T28, T29 pass |
| **P4** | Liveness: `LivenessChallenge`, burst upload, per-frame eye analysis, `BlinkAnalyzer`, client UI state machine on CheckIn/CheckOut (R9) | T17, T18, T26, T27 pass |
| **P5** | Hardening & docs: logging, config class, remove dead code (`faces[0]`, `isAdmin`, fake employees, `CaptureIntervalMs`), final grep checks (§10.3), short `README`/notes for kiosks (HTTPS, calibration) | §10.3 clean |

Between phases the app must stay runnable. If a phase cannot be finished, stop and report rather than leaving half-wired code.

---

## 10. Verification

### 10.1 Unit tests (strongly recommended)
Add a test project `FacialAttendance.Tests` (NUnit or xUnit, .NET Framework 4.7.2) that references the pure `Logic/*` classes (link the source files if referencing the web project is awkward). Minimum cases:
* `Roles.ForUser`: `"FayyazAB"`, `"fayyazab"`, `"KASHIF"`, `"kashif "` → ADMIN; `"alice"`, `""`, `null` → USER.
* `FaceSelector.PickPrimary`: none → NoFace; one big → Ok; one small → TooSmall; two similar → MultipleFaces; big + tiny → Ok and picks the big one; unsorted input still picks the largest.
* `RecognitionVoting`: unanimous; 7/12 votes (accept at 60 %); 5/12 (reject); split 6/6 (ambiguous); all above threshold (not recognised); fewer than 3 votes (reject).
* `CheckoutRules`: parse `"09:15:32"`, `"09:15:32.1234567"`, `"9:05 AM"`; exactly 30:00 min allowed; 29:59 too early; future check-in too early; garbage → parse failure.
* `BlinkAnalyzer` on synthetic series: genuine blink inside the window → pass; blink before the cue → fail; never closes → fail; eyes closed > 700 ms → fail; jittering rects → fail; too few frames → fail; non-monotonic timestamps → fail.

### 10.2 Manual test matrix (record result for each in the final report)

| ID | Scenario | Expected |
|---|---|---|
| T1 | Valid normal user logs in | Dashboard; session has user, branch, role `USER`; no Register card |
| T2 | `FayyazAB` and `kashif` (any case) log in | Role `ADMIN`; Register card visible |
| T3 | Wrong password | Stay on login, inline red message, User ID kept |
| T4 | Unknown user | Identical message to T3 |
| T5 | DB unreachable | Friendly "temporarily unavailable" message, no error page |
| T6 | 6 failed attempts | Lockout message for 10 min |
| T7 | USER opens `/Register.aspx` directly | Redirect to Dashboard with notice |
| T8 | USER posts `action=detect` | HTTP 403 `FORBIDDEN` |
| T9 | No session posts to handler / calls `?getlist=1` | HTTP 401 `SESSION_EXPIRED` |
| T10 | Registered employee checks in | One `Attendance` row: `Emp_Code`=match, `Branch_Code`=session branch, today, `Time_In`=now, `Time_Out` blank, `Status`='P' |
| T11 | Same employee scans again | `ALREADY_MARKED`, no new row |
| T12 | Employee present in `Emp_Absent` today | `ABSENT`, no row |
| T13 | Employee on leave today (`Leave_Status='Avail'`) | `ON_LEAVE`, no row |
| T14 | Same but with a `Recall_Leave` row in the same month | Leave ignored → check-in succeeds |
| T15 | Two people comparably close to the camera | `MULTIPLE_FACES`, no row |
| T16 | One person + small distant bystander | Works for the near person |
| T17 | Printed photo / phone photo of a registered employee | `LIVENESS_FAILED`, no row |
| T18 | Replaying a recorded video of a previous successful scan | `LIVENESS_FAILED` (random cue) |
| T19 | Unregistered person | `NOT_RECOGNISED` |
| T20 | Two look-alike colleagues, each alone | Each recognised as themselves, never swapped |
| T21 | Check-out with no check-in today | `NO_CHECKIN` |
| T22 | Check-out 10 min after check-in | `TOO_EARLY` with earliest time |
| T23 | Check-out ≥ 30 min after check-in | `OK`, `Time_Out` set |
| T24 | Second check-out | `ALREADY_CHECKED_OUT` |
| T25 | Two simultaneous check-in requests | Exactly one row |
| T26 | Reuse / expired challenge id | `CHALLENGE_INVALID` |
| T27 | Session expires mid-scan | Redirected to login |
| T28 | Enrol a new employee, scan immediately (no app restart) | Recognised |
| T29 | Enrolment with 2 faces / blurry / dark / duplicate of another employee | Each blocked with a specific message; "Replace templates" is atomic |

### 10.3 Final grep checks (must be clean)
* `grep -rn "new SqlConnection"` → only the factory.
* No SQL text built with `+` from variables (`grep -n '"\s*+' ` near `SELECT|INSERT|UPDATE|DELETE`).
* No `Session["isAdmin"]`, no `"FAYYAZAB"`, no `faces[0]`, no `EMP001`, no `ex.Message` written to a response, no `CaptureIntervalMs`.
* No C# 8+ syntax; project builds with 0 errors; new files all listed in the `.csproj`.

---

## 11. Assumptions & open questions (do not silently change; list in the final report)

1. **Cross-branch recognition:** any registered employee can be recognised at any kiosk; `Attendance.Branch_Code` is the *operator's* branch from the session (as specified). Ask the owner if employees should be restricted to their own branch.
2. The "today's check-ins" list on `CheckIn.aspx` keeps its current behaviour (all branches). Consider filtering by session branch.
3. Status is always `'P'`; no late/early logic.
4. Shifts do not cross midnight.
5. `Users.Password` is stored in plain text (existing system). It is only read, never written. Recommend hashing in a separate project.
6. Passwords are compared case-sensitively (R2).
7. Liveness limits as stated in R9.
8. Existing single-template registrations remain valid; re-enrolment with 8 samples is recommended.

---

## 12. Final report (reply to the user when done)

Provide, concisely:
1. Status per requirement R1–R10 (Done / Partial / Not done + why).
2. List of files added/changed/deleted.
3. Build result and unit-test result; manual tests T1–T29 you could run vs. could not (e.g. no DB/camera access).
4. Values you chose for every tunable (threshold, `MinFacePx`, blink window, etc.) and how they were derived.
5. Any deviation from this document and the reason.
6. Open questions from §11.
7. Security follow-ups for the owner: the application connects as **`sa`** with the password stored in source control — create a least-privilege SQL login (needs `SELECT` on `Users`, `Emp_*`, `Recall_Leave`, `Branch_Information`; `INSERT/UPDATE` on `Attendance`, `Emp_Registation`, `Face_Scan_Log`), rotate the `sa` password, and remove it from the repository history; serve the site over HTTPS; re-enrol employees with multiple samples; calibrate `RecognitionThreshold` from `Face_Scan_Log`.
