# Database — SQL Server schema and access

- **Engine:** Microsoft SQL Server (`System.Data.SqlClient`, ADO.NET).
- **Connection:** `connectionStrings/CommonDB` in `Web.config`.
  The deployed catalog is **`Webpayroll`** (the brief says `Common`; see
  [CONFIGURATION.md](CONFIGURATION.md#1-connection-string)).
- **No SQLite.** The previous `App_Data/FacialAttendance.db` and
  `App_Data/schema.sql` have been removed.
- **No runtime DDL.** The application only reads and writes data. The one setup
  script, [`DatabaseSetup.sql`](../FacialAttendance/DatabaseSetup.sql), is run
  by a human administrator and is idempotent.

---

## 1. Tables used

| Table | Access | Purpose |
|-------|--------|---------|
| `Users` | SELECT | login (`UserId`, `Password`, `Branch_Code`) |
| `Emp_Information` | SELECT | employee names (`emp_code`, `emp_name`) |
| `Emp_Registation` | SELECT / INSERT / DELETE | face templates |
| `Emp_Salary_Information` | SELECT | employee home branch (`emp_code`, `emp_branch_code`) |
| `Attendance` | SELECT / INSERT / UPDATE | check-in/out |
| `Emp_Absent` | SELECT | "marked absent today" rule |
| `Emp_Leaves` | SELECT | approved leave today |
| `Recall_Leave` | SELECT | leave recalled in the same month |
| `Branch_Information` | SELECT | dashboard labels |
| `Face_Scan_Log` | INSERT | best-effort audit trail |

The misspelt `Emp_Registation` name is intentional and must not be renamed.

### `Emp_Registation`

| Column | Type | Notes |
|--------|------|-------|
| `sno` | `int IDENTITY` | primary key |
| `employee_code` | `nvarchar(50)` | employee code |
| `employee_Name` | `nvarchar(200)` | display name |
| `ImageData` | `varbinary(max)` | 100×100 grayscale JPEG crop (one row per sample) |
| `CaptureDate` | `date` | capture date |
| `CapturedBy` | `nvarchar(50)` | optional; written only when the migration added it |

An employee may have many template rows. Enrolment inserts all samples in one
transaction; "replace" deletes the old rows in the same transaction.

### `Attendance` (legacy, used as-is)

Columns used by the app: `Sno`, `Emp_Code`, `Branch_Code`, `Attendance_Date`,
`Time_In`, `Time_Out`, `Status`. `Status` is written as `'P'`. The app never
adds late/early statuses. A check-in row also stores the operator's session
branch in `Branch_Code`, as specified.

### `Face_Scan_Log` (created by the setup script)

| Column | Type | Meaning |
|--------|------|---------|
| `sno` | `bigint IDENTITY` | primary key |
| `created_at` | `datetime2(3)` | UTC timestamp |
| `action` | `varchar(12)` | `detect` / `checkin` / `checkout` |
| `user_id` | `nvarchar(50)` | operator |
| `branch_code` | `nvarchar(20)` | operator branch |
| `emp_code` | `nvarchar(50)` | matched employee, when known |
| `result_code` | `varchar(30)` | `OK`, `NO_FACE`, `LIVENESS_FAILED`, … |
| `distance` | `float` | LBPH distance (lower = closer) |
| `vote_percent` | `int` | share of frames agreeing |
| `liveness_ok` | `bit` | blink gate result |
| `faces_detected` | `int` | maximum faces seen in the burst |
| `client_ip` | `varchar(45)` | caller IP |

Writes are best effort: if the table is absent or the insert fails, the failure
is logged and attendance still succeeds.

### Branch policy

The owner has confirmed that recognition is **restricted to the employee's own
branch**:

* the handler reads the employee's home branch from
  `Emp_Salary_Information.emp_branch_code` (stable maximum when salary history
  rows exist);
* the scan is rejected with `WRONG_BRANCH` unless it equals the operator's
  session branch from `Users.Branch_Code`; an unknown/missing assignment is
  denied (fail closed);
* `CheckIn.aspx?getlist=1` filters today's list by
  `Attendance.Branch_Code = session branch`.

`Attendance.Branch_Code` therefore stays the **operator's** branch, while the
employee's home branch is used only for the policy check. Branch comparison is
trimmed and case-insensitive.

---

## 2. Setup script

Run once, as an administrator, against the catalog named in `Web.config`:

```powershell
sqlcmd -S <server> -d <catalog> -i FacialAttendance\DatabaseSetup.sql
```

The script:

1. creates `Emp_Registation` only when missing;
2. adds `CapturedBy` only when missing;
3. adds `IX_Emp_Registation_Code`;
4. adds `IX_Attendance_Emp_Date` when `Attendance` exists;
5. creates `Face_Scan_Log` and its indexes only when missing;
6. prints a verification result.

It never drops or truncates data. `GO` batches make it safe to re-run.

> The setup script is **not** executed by the web application. Do not wire it
> into startup: the application account is not expected to hold DDL rights.

---

## 3. Column-type probe

Legacy columns differ between installations: `Emp_Code` may be `int` or
`varchar`, and `Time_In`/`Time_Out` may be `varchar`, `time` or `datetime`.
`Db.ColumnTypeProbe` reads `INFORMATION_SCHEMA.COLUMNS` once per
table.column (cached for the process) and the repositories bind parameters
accordingly:

| Helper | Behaviour |
|--------|-----------|
| `TryBindEmpCode` | numeric column + non-numeric code → `false` (treated as not recognised) |
| `BindMoment` | `time` → `TimeSpan`; `datetime*` → `DateTime`; otherwise `HH:mm:ss` text |
| `BindBlankMoment` | character column → empty string; otherwise `NULL` |
| `ReadMoment` | normalises `TimeSpan`/`DateTime`/text to `HH:mm:ss`, blank → `null` |
| `IsBlankMoment` | `NULL`, empty and whitespace all mean "not checked out" |

This keeps the SQL parameterised and identical in meaning across schemas.

---

## 4. Concurrency

Check-in uses a single guarded insert:

```sql
INSERT INTO Attendance (…)
SELECT @emp, @branch, @date, @tin, @tout, 'P'
WHERE NOT EXISTS (
    SELECT 1 FROM Attendance WITH (UPDLOCK, HOLDLOCK)
    WHERE  Emp_Code = @emp
      AND  Attendance_Date >= @date
      AND  Attendance_Date <  @tomorrow);
```

Two simultaneous requests for the same employee therefore produce exactly one
row; the loser receives `ALREADY_MARKED`.

Check-out updates only a still-blank `Time_Out`, so a second check-out is
`ALREADY_CHECKED_OUT`.

---

## 5. Useful read-only queries

Today's rows:

```sql
SELECT a.Emp_Code, e.emp_name, a.Time_In, a.Time_Out, a.Status
FROM   dbo.Attendance a
LEFT   JOIN dbo.Emp_Information e ON e.emp_code = a.Emp_Code
WHERE  a.Attendance_Date >= CAST(GETDATE() AS DATE)
  AND  a.Attendance_Date <  CAST(GETDATE() + 1 AS DATE)
ORDER  BY a.Sno DESC;
```

Calibration:

```sql
SELECT result_code, COUNT(*) AS scans,
       MIN(distance) AS best, AVG(distance) AS avg_distance, MAX(distance) AS worst
FROM   dbo.Face_Scan_Log
GROUP  BY result_code;
```

Templates per employee:

```sql
SELECT employee_code, COUNT(*) AS samples
FROM   dbo.Emp_Registation
GROUP  BY employee_code
ORDER  BY samples DESC;
```

---

## 6. Retention and privacy

`Face_Scan_Log` contains biometric-adjacent match metadata. Agree a retention
period with the owner (for example, 90 days) and delete old rows on a schedule.
`Emp_Registation.ImageData` holds biometric templates and must be removed when
an employee leaves, subject to the policy in
[COMPLIANCE.md](COMPLIANCE.md).
