# Deployment

ASP.NET Web Forms (.NET Framework 4.7.2) with native OpenCV binaries (Emgu.CV).
This covers build, publish, IIS layout, and production hardening.

---

## 1. Prerequisites

| Requirement | Notes |
|-------------|-------|
| Windows Server / Windows 10+ | Emgu.CV/OpenCV runtime is Windows-only |
| .NET Framework 4.7.2 (or later 4.x) | target framework; runtime on the server |
| Visual Studio 2022 or Build Tools | builds the solution |
| NuGet (classic, for `packages.config`) | restores packages |
| IIS 10 or IIS Express | app pool must run CLR 4.x |
| SQL Server reachable | `CommonDB` connection string |
| Browser with `getUserMedia` | Chrome/Edge recommended; camera permission required |

---

## 2. Build

```powershell
nuget restore FacialAttendance.sln
msbuild FacialAttendance.sln /p:Configuration=Release /m
```

Fully qualified MSBuild (Visual Studio 2022 Community):

```powershell
& "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" `
    FacialAttendance.sln /p:Configuration=Release /m
```

Build the tests once (they use `PackageReference`):

```powershell
msbuild FacialAttendance.Tests\FacialAttendance.Tests.csproj /t:Restore
msbuild FacialAttendance.Tests\FacialAttendance.Tests.csproj /p:Configuration=Release
```

Expected result: **0 errors**. The solution also builds with `Debug`.

---

## 3. Publish

Publish the web project from Visual Studio (**Build → Publish**) or use
`msbuild /p:DeployOnBuild=true /p:PublishProfile=<profile>`. Copy at least:

```
bin\                         FacialAttendance.dll + dependencies
App_Data\haarcascade_frontalface_default.xml
App_Data\haarcascade_eye.xml
App_Data\haarcascade_eye_tree_eyeglasses.xml
x64\                         OpenCV native DLLs (Emgu runtime)
x86\                         OpenCV native DLLs (Emgu runtime)
*.aspx, *.ashx, Web.config
```

The three cascade XMLs are `<Content>` items with `CopyToOutputDirectory`, so
they are produced by a normal build. **Do not** deploy `App_Data/Logs` contents
from a developer machine.

### Native DLL layout

The `Emgu.CV.runtime.windows` package deploys both `x64\` and `x86\`. Keep the
folder that matches the **app pool bitness**:

| App pool | Required folder |
|----------|-----------------|
| Enable 32-bit Applications = **False** (recommended) | `x64\` |
| Enable 32-bit Applications = **True** | `x86\` |

If the bitness is wrong, face detection throws a `DllNotFoundException` /
`BadImageFormatException` at first use; the handler returns a generic
`SERVER_ERROR` and the detail is written to `App_Data/Logs`.

---

## 4. IIS configuration

1. Create an application pool with **.NET CLR Version = v4.0** and
   **Managed pipeline = Integrated**.
2. Point the site/application at the published folder.
3. Grant the app-pool identity **Modify** on `App_Data` (for `Logs`) and
   **Read** on the rest of the folder.
4. Ensure `Default.aspx` is the default document (the web.config lists it).
5. The application account needs only:
   - `SELECT` on `Users`, `Emp_Information`, `Emp_Registation`,
     `Attendance`, `Emp_Absent`, `Emp_Leaves`, `Recall_Leave`,
     `Branch_Information`;
   - `INSERT`/`UPDATE` on `Attendance`;
   - `INSERT`/`DELETE` on `Emp_Registation`;
   - `INSERT` on `Face_Scan_Log`.
   It does **not** need DDL rights.
6. Run [`DatabaseSetup.sql`](../FacialAttendance/DatabaseSetup.sql) once with an
   administrator login before the first use.

---

## 5. HTTPS and camera access

`getUserMedia` requires a **secure context**: HTTPS, or `localhost` for
development. A kiosk served over plain HTTP on a LAN IP will not be allowed to
open the camera by modern browsers.

* Install a certificate and add an HTTPS binding.
* Redirect HTTP to HTTPS (IIS URL Rewrite) or disable the HTTP binding.
* Keep `Permissions-Policy: camera=(self)` (already set in `Web.config`).
* Do not put the site behind an authenticating reverse proxy that strips the
  `X-FA-Request` header or the session cookie.

---

## 6. First-run checklist

- [ ] `DatabaseSetup.sql` executed; `Face_Scan_Log` and `CapturedBy` exist.
- [ ] Login works with a real `Users` row; the dashboard shows the session bar.
- [ ] `ADMIN` login (`FayyazAB` / `Kashif`) shows the Register card.
- [ ] Enrol one employee with 8 samples; check `Emp_Registation` row count.
- [ ] Check-in works and writes today's `Attendance` row with `Status='P'`.
- [ ] Check-out before 30 minutes returns `TOO_EARLY`; after 30 minutes `OK`.
- [ ] No `SERVER_ERROR` in the browser; `App_Data/Logs` has no unexpected
      errors.
- [ ] `Face_Scan_Log` receives rows for both successes and rejections.

---

## 7. Calibration

Recognition quality depends on the install (camera, lighting, distance).
After a few days of use, calibrate `RecognitionThreshold` from
`Face_Scan_Log` as described in
[CONFIGURATION.md](CONFIGURATION.md#calibration-from-face_scan_log). Change it
in `Web.config` and recycle the app pool; no rebuild is needed.

---

## 8. Operational notes

* Session state is `InProc`. A single kiosk or a load-balanced farm with
  sticky sessions is required; otherwise use a shared session provider.
* Liveness is per-session. Keep the kiosk tab open across scans.
* The app never persists camera frames; only enrolment crops are stored.
* Back up the database on the normal payroll schedule; no local files are
  needed beyond configuration and cascades.
