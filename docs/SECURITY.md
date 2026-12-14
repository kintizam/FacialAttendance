# Security notes

Engineering safeguards **implemented in code**, plus the **known gaps** that
must be closed by the owner before production. See
[COMPLIANCE.md](COMPLIANCE.md) for the legal/data-protection obligations.

This is an engineering note, not legal advice.

---

## 1. Authentication and authorization

### Login (`Auth.TryLogin`)

* Reads `Users` with a parameterised query on `UserId`.
* Passwords are compared in C# with `StringComparison.Ordinal`
  (case-sensitive), so the database collation cannot change the result.
* A failed login always returns the **same** message, whether the user exists
  or the password is wrong.
* Database errors return a generic "temporarily unavailable" message; the
  detail is logged server-side only.
* Exactly one matching row is expected; multiple rows are treated as failure.
* **Password storage is plain text by owner decision**, to match the existing
  payroll system. This is an accepted risk; compensate with least-privilege DB
  access, network isolation and credential rotation.

### Throttle

* Key = user id + client IP.
* After `LoginMaxFailures` (default 5), the key is locked for
  `LoginLockMinutes` (default 10).
* State is in `MemoryCache` (per process) with a sliding-enough absolute
  expiration.
* Limit: the counter resets on app-pool recycle and is not shared across a
  web farm.

### Session

| Key | Value |
|-----|-------|
| `LoggedUser` | canonical `Users.UserId` |
| `LoginBranch` | `Users.Branch_Code` |
| `Role` | `ADMIN` / `USER` |

* `Auth.SignIn` calls `session.Clear()` before writing identity, so a
  pre-login session cannot carry state across the boundary.
* `Auth.SignOut` clears and abandons the session.
* `sessionState` is `InProc` with a 20-minute timeout.
* Cookies are `HttpOnly` and `SameSite=Lax`.

### Roles

Hard-coded: `FayyazAB` and `Kashif` (trimmed, case-insensitive) are `ADMIN`; all
others are `USER`. There is no `Session["isAdmin"]` boolean.

### Page guards

`SecurePage` redirects unauthenticated users to `Default.aspx`. `Register.aspx`
sets `RequiresAdmin`, so a `USER` is redirected to
`DashBoard.aspx?msg=forbidden`. Protected pages send no-cache headers.

### Branch restriction

An employee is recognised only when their home branch
(`Emp_Salary_Information.emp_branch_code`) matches the operator's session
branch; otherwise the handler returns `WRONG_BRANCH`. Unknown branch
assignments fail closed. The CheckIn list is filtered to the session branch.

---

## 2. HTTP handler

`Handlers/FrameHandler.ashx`:

* implements `IRequiresSessionState`, so `ctx.Session` is available and a live
  session is required;
* rejects anything except `POST`;
* requires `X-FA-Request: 1` on every request — a cross-site form cannot set
  a custom header, which blocks classic CSRF form posts;
* returns `401 SESSION_EXPIRED` without a session and `403 FORBIDDEN` for a
  non-admin on `detect`;
* returns a generic `SERVER_ERROR` on unexpected exceptions;
* never writes exception text, SQL, stack traces or connection details to the
  response.

Business rejections are HTTP 200 with a controlled `code` and a fixed message.
The client renders `message` with `textContent` (not `innerHTML`), so a server
message cannot inject markup.

### Upload limits

| Limit | Value |
|-------|-------|
| max request | 51,200 KB (`maxRequestLength`) |
| IIS body cap | 52,428,800 bytes (`maxAllowedContentLength`) |
| frames | 60 |
| frame size | 300 KB |
| burst size | 12 MB |
| `times` JSON | 1,000,000 chars |

Oversized or malformed bursts are rejected before any computer-vision work.

---

## 3. Data access

* Every `SqlConnection` is created by `DatabaseHelper`; every `SqlCommand` is
  created by `Db.CreateCommand` with a 15-second timeout.
* All SQL is parameterised. There is no concatenation of user, session or
  database values into SQL text. Table/column names are fixed literals, never
  input.
* The column-type probe reads `INFORMATION_SCHEMA.COLUMNS` and caches the
  result; it never changes the schema.
* The application does **not** execute DDL. Schema changes are in
  `DatabaseSetup.sql` for an administrator.

---

## 4. Logging

`Log` writes to `App_Data/Logs/yyyyMMdd.log`, guarded by a lock, and swallows
its own failures. It never logs passwords, connection strings, frames or
biometric templates. The audit log (`Face_Scan_Log`) stores only match metadata
(distance, vote percentage, result code), not images.

---

## 5. Liveness

See [ENGINES.md](ENGINES.md#3-liveness-layer-a). Layer A rejects photos,
frozen/replayed video and subjects that change mid-burst. It is a deterrent, not
a guarantee: a determined attacker with a custom video of the right person can
still pass. Treat it as one control among several (supervision, kiosk
placement, audit review).

---

## 6. Known gaps (owner action)

| Gap | Risk | Recommendation |
|-----|------|----------------|
| Connection string uses **`sa`** with the password in `Web.config` (source control) | Full database compromise if the repo leaks | Create a least-privilege SQL login (see below), rotate `sa`, purge the secret from history |
| Credentials may be in Git history | Same | Rotate and rewrite history; do not rely on deletion of the current file |
| `Users.Password` is **plain text** | Any DB reader learns passwords | **Owner decision:** keep plain text for payroll compatibility. Restrict DB access, rotate accounts and treat the database as sensitive |
| Site may run over **HTTP** | Camera blocked by browsers; credentials in clear text on the LAN | Enforce HTTPS; HSTS at IIS |
| Session is `InProc` | Lost on recycle; no farm support | Sticky sessions or a shared session store |
| Login throttle is per process and per IP+user | Distributed brute force | Add an account-level throttle or WAF |
| No encryption of biometric templates at rest | DB/backup exposure | Disk/backup encryption (TDE) and restricted access |
| No automatic retention job for `Face_Scan_Log` | Data accumulates | Scheduled delete; agree a retention period |
| Liveness is heuristic | Sophisticated spoofs | Optional Layer B model plus supervision |

### Least-privilege SQL login

Grant only what the app uses:

```sql
-- run as an administrator, once
CREATE LOGIN FacialAttendanceApp WITH PASSWORD = '<strong secret>';
USE Webpayroll;          -- the catalog named in Web.config
CREATE USER FacialAttendanceApp FOR LOGIN FacialAttendanceApp;

GRANT SELECT ON dbo.Users, dbo.Emp_Information, dbo.Emp_Registation,
                dbo.Attendance, dbo.Emp_Absent, dbo.Emp_Leaves,
                dbo.Recall_Leave, dbo.Branch_Information
      TO FacialAttendanceApp;
GRANT INSERT, UPDATE ON dbo.Attendance        TO FacialAttendanceApp;
GRANT INSERT, DELETE ON dbo.Emp_Registation   TO FacialAttendanceApp;
GRANT INSERT         ON dbo.Face_Scan_Log     TO FacialAttendanceApp;
```

Then update `Web.config` to use this login, rotate `sa`, and serve the site over
HTTPS.
