# ===========================================================================
#  FacialAttendance - verification script (no camera, no DDL, no attendance writes)
#
#  Checks:
#    1. the solution has been built (app DLL + cascade files)
#    2. Web.config exposes CommonDB and the documented appSettings
#    3. the SQL Server database is reachable and the expected tables/columns
#       exist (read-only INFORMATION_SCHEMA queries)
#    4. the xUnit project passes
#    5. optional HTTP checks against a running site:
#         login, unauthenticated handler -> 401, missing header -> 400,
#         authenticated challenge -> 200
#
#  Usage (from the repo root):
#      pwsh -NoProfile -ExecutionPolicy Bypass -File tests/Phase6-E2E.ps1
#
#  Optional HTTP checks:
#      pwsh ... -BaseUrl https://localhost:44300 -UserId alice -Password '...'
#
#  By default an unreachable database is a warning (the brief says the LAN DB
#  may not be reachable from the build machine). Pass -RequireDb to make it a
#  hard failure.
#
#  This script never prints the connection string or any password, never runs
#  DDL and never inserts/updates attendance.
# ===========================================================================

[CmdletBinding()]
param(
    [string]$BaseUrl,
    [string]$UserId,
    [string]$Password,
    [string]$AdminUserId,
    [string]$AdminPassword,
    [switch]$SkipDb,
    [switch]$SkipTests,
    [switch]$RequireDb
)

$ErrorActionPreference = 'Stop'

$root      = Split-Path -Parent $PSScriptRoot
$web       = Join-Path $root 'FacialAttendance'
$config    = Join-Path $web 'Web.config'
$dll       = Join-Path $web 'bin\FacialAttendance.dll'
$script:failures = 0

function Pass([string]$message) {
    Write-Host ("  PASS  " + $message) -ForegroundColor Green
}

function Fail([string]$message) {
    $script:failures++
    Write-Host ("  FAIL  " + $message) -ForegroundColor Red
}

function Warn([string]$message) {
    Write-Host ("  WARN  " + $message) -ForegroundColor Yellow
}

function Section([string]$title) {
    Write-Host ""
    Write-Host ("== " + $title + " ==") -ForegroundColor Cyan
}

# ---------------------------------------------------------------------------
#  1. Build output
# ---------------------------------------------------------------------------
Section "Build output"

if (Test-Path $dll) { Pass "FacialAttendance.dll exists" }
else { Fail "FacialAttendance.dll is missing - build the solution first" }

$cascades = @(
    'haarcascade_frontalface_default.xml',
    'haarcascade_eye.xml',
    'haarcascade_eye_tree_eyeglasses.xml'
)
foreach ($name in $cascades) {
    $inBin = Join-Path $web ("bin\App_Data\" + $name)
    $inSrc = Join-Path $web ("App_Data\" + $name)
    if ((Test-Path $inBin) -or (Test-Path $inSrc)) { Pass ("cascade present: " + $name) }
    else { Fail ("cascade missing: " + $name) }
}

# ---------------------------------------------------------------------------
#  2. Web.config
# ---------------------------------------------------------------------------
Section "Web.config"

$xml = $null
try {
    $xml = [xml](Get-Content $config -Raw)
    Pass "Web.config parses as XML"
} catch {
    Fail "Web.config is not valid XML"
}

$connectionString = $null
if ($xml -ne $null) {
    $csNode = $xml.configuration.connectionStrings.add |
              Where-Object { $_.name -eq 'CommonDB' } |
              Select-Object -First 1
    if ($csNode -and -not [string]::IsNullOrWhiteSpace($csNode.connectionString)) {
        $connectionString = $csNode.connectionString
        Pass "connectionStrings/CommonDB is configured"
    } else {
        Fail "connectionStrings/CommonDB is missing or empty"
    }

    $settings = @{}
    foreach ($add in $xml.configuration.appSettings.add) {
        if ($add.key) { $settings[$add.key] = $add.value }
    }

    $requiredKeys = @(
        'HaarCascadePath', 'EyeCascadePath', 'EyeGlassesCascadePath',
        'RecognitionThreshold', 'RecognitionMinAgreePercent',
        'DuplicateFaceThreshold', 'RegisterSamplesRequired',
        'MinFacePx', 'SecondFaceAreaRatio',
        'LivenessMode', 'LivenessFps', 'LivenessCaptureMs',
        'LivenessCueMinMs', 'LivenessCueMaxMs', 'LivenessBlinkWindowMs',
        'ChallengeTtlSeconds', 'AntiSpoofMinScore',
        'MinMinutesBeforeCheckout', 'LoginMaxFailures', 'LoginLockMinutes'
    )
    $missing = @($requiredKeys | Where-Object { -not $settings.ContainsKey($_) })
    if ($missing.Count -eq 0) { Pass "all documented appSettings are present" }
    else { Fail ("missing appSettings: " + ($missing -join ', ')) }

    if ($settings.ContainsKey('LivenessMode') -and $settings['LivenessMode'] -eq 'Strict') {
        Pass "LivenessMode is Strict"
    } elseif ($settings.ContainsKey('LivenessMode')) {
        Warn ("LivenessMode is " + $settings['LivenessMode'] + " - development only")
    }
}

# ---------------------------------------------------------------------------
#  3. Database (read-only)
# ---------------------------------------------------------------------------
Section "Database (read-only)"

if ($SkipDb) {
    Warn "database checks skipped (-SkipDb)"
} elseif ([string]::IsNullOrWhiteSpace($connectionString)) {
    Warn "database checks skipped - no connection string"
} else {
    Add-Type -AssemblyName System.Data | Out-Null
    $conn = New-Object System.Data.SqlClient.SqlConnection($connectionString)
    try {
        $conn.Open()
        Pass "database connection succeeded"

        function Invoke-Scalar([string]$sql) {
            $cmd = $conn.CreateCommand()
            $cmd.CommandText = $sql
            $cmd.CommandTimeout = 15
            return $cmd.ExecuteScalar()
        }

        $dbName = Invoke-Scalar "SELECT DB_NAME()"
        Write-Host ("        catalog: " + $dbName)

        $requiredTables = @(
            'Users', 'Emp_Information', 'Emp_Registation', 'Attendance',
            'Emp_Absent', 'Emp_Leaves', 'Recall_Leave', 'Branch_Information'
        )
        $existing = @{}
        $rows = Invoke-Scalar @"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_TYPE = 'BASE TABLE';
"@
        $tableNames = @()
        $cmd = $conn.CreateCommand()
        $cmd.CommandText = "SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_TYPE = 'BASE TABLE'"
        $reader = $cmd.ExecuteReader()
        while ($reader.Read()) { $tableNames += [string]$reader.GetValue(0) }
        $reader.Close()

        foreach ($t in $requiredTables) {
            if ($tableNames -contains $t) { Pass ("table present: " + $t) }
            else { Fail ("table missing: " + $t) }
        }

        if ($tableNames -contains 'Face_Scan_Log') {
            Pass "table present: Face_Scan_Log"
        } else {
            Warn "Face_Scan_Log is missing - run DatabaseSetup.sql (audit is skipped until then)"
        }

        $capturedBy = Invoke-Scalar @"
SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_NAME = 'Emp_Registation' AND COLUMN_NAME = 'CapturedBy';
"@
        if ([int]$capturedBy -gt 0) { Pass "Emp_Registation.CapturedBy exists" }
        else { Warn "Emp_Registation.CapturedBy is absent - optional audit column (DatabaseSetup.sql)" }

        $temps = Invoke-Scalar "SELECT COUNT(*) FROM dbo.Emp_Registation"
        Write-Host ("        Emp_Registation rows: " + $temps)
        $users = Invoke-Scalar "SELECT COUNT(*) FROM dbo.Users"
        Write-Host ("        Users rows: " + $users)
    }
    catch {
        if ($RequireDb) {
            Fail ("database check failed: " + $_.Exception.Message)
        } else {
            Warn "database unreachable or access denied - DB checks not verified"
            Warn "run with -RequireDb to make this a hard failure"
        }
    }
    finally {
        if ($conn.State -ne [System.Data.ConnectionState]::Closed) { $conn.Close() }
        $conn.Dispose()
    }
}

# ---------------------------------------------------------------------------
#  4. Unit tests
# ---------------------------------------------------------------------------
Section "Unit tests"

if ($SkipTests) {
    Warn "unit tests skipped (-SkipTests)"
} else {
    $vstest = 'C:\Program Files\Microsoft Visual Studio\2022\Community\Common7\IDE\Extensions\TestPlatform\vstest.console.exe'
    $testDll = Join-Path $root 'FacialAttendance.Tests\bin\Debug\FacialAttendance.Tests.dll'
    $adapter = Join-Path $env:USERPROFILE '.nuget\packages\xunit.runner.visualstudio\2.8.2\build\net462'

    if (-not (Test-Path $vstest)) {
        Warn "vstest.console.exe not found - skipping unit tests"
    } elseif (-not (Test-Path $testDll)) {
        Warn "test assembly not built - run: msbuild FacialAttendance.sln /p:Configuration=Debug"
    } else {
        $args = @($testDll, '/Logger:console')
        if (Test-Path $adapter) { $args += ('/TestAdapterPath:' + $adapter) }
        $output = & $vstest @args 2>&1 | Out-String
        if ($LASTEXITCODE -eq 0 -and $output -match 'Test Run Successful') {
            Pass "xUnit suite passed"
        } else {
            Write-Host $output
            Fail "xUnit suite failed"
        }
    }
}

# ---------------------------------------------------------------------------
#  5. Optional HTTP checks
# ---------------------------------------------------------------------------
Section "HTTP (optional)"

if ([string]::IsNullOrWhiteSpace($BaseUrl) -or
    [string]::IsNullOrWhiteSpace($UserId) -or
    [string]::IsNullOrWhiteSpace($Password)) {
    Warn "HTTP checks skipped - pass -BaseUrl, -UserId and -Password to enable"
} else {
    $BaseUrl = $BaseUrl.TrimEnd('/')

    function Invoke-Http {
        param(
            [string]$HttpMethod,
            [string]$Uri,
            [hashtable]$Headers,
            $Body,
            $Session
        )
        $params = @{ Method = $HttpMethod; Uri = $Uri; UseBasicParsing = $true }
        if ($Headers) { $params.Headers = $Headers }
        if ($null -ne $Body) { $params.Body = $Body }
        if ($null -ne $Session) { $params.WebSession = $Session }
        if ($PSVersionTable.PSVersion.Major -ge 6) { $params.SkipHttpErrorCheck = $true }

        try {
            $r = Invoke-WebRequest @params
            return [pscustomobject]@{ Status = [int]$r.StatusCode; Content = $r.Content }
        } catch {
            $resp = $_.Exception.Response
            if ($null -eq $resp) { throw }
            $status = [int]$resp.StatusCode
            $content = ''
            try {
                $stream = $resp.GetResponseStream()
                $reader = New-Object System.IO.StreamReader($stream)
                $content = $reader.ReadToEnd()
            } catch { }
            return [pscustomobject]@{ Status = $status; Content = $content }
        }
    }

    function Get-Hidden([string]$html, [string]$id) {
        $m = [regex]::Match($html,
            'id="' + [regex]::Escape($id) + '"[^>]*value="([^"]*)"')
        return $m.Groups[1].Value
    }

    $session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

    try {
        $loginPage = Invoke-Http -HttpMethod 'GET' -Uri ($BaseUrl + '/Default.aspx') -Session $session
        if ($loginPage.Status -ne 200) {
            Fail ("login page returned " + $loginPage.Status)
        } else {
            $body = @{
                '__VIEWSTATE'           = Get-Hidden $loginPage.Content '__VIEWSTATE'
                '__VIEWSTATEGENERATOR'  = Get-Hidden $loginPage.Content '__VIEWSTATEGENERATOR'
                '__EVENTVALIDATION'     = Get-Hidden $loginPage.Content '__EVENTVALIDATION'
                'txtEmployeeID'         = $UserId
                'txtPassword'           = $Password
                'btnLogin'              = 'LOGIN'
            }

            $afterLogin = Invoke-Http -HttpMethod 'POST' -Uri ($BaseUrl + '/Default.aspx') `
                                       -Body $body -Session $session

            if ($afterLogin.Status -eq 200 -and $afterLogin.Content -notmatch 'txtPassword') {
                Pass "login succeeded"
            } else {
                Fail "login failed (status " + $afterLogin.Status + ")"
            }

            # Unauthenticated handler call -> 401.
            $anonymous = New-Object Microsoft.PowerShell.Commands.WebRequestSession
            $anonResp = Invoke-Http -HttpMethod 'POST' `
                -Uri ($BaseUrl + '/Handlers/FrameHandler.ashx?action=challenge&kind=checkin') `
                -Headers @{ 'X-FA-Request' = '1' } -Body '' -Session $anonymous
            if ($anonResp.Status -eq 401 -and $anonResp.Content -match 'SESSION_EXPIRED') {
                Pass "unauthenticated handler returns 401 SESSION_EXPIRED"
            } else {
                Fail ("unauthenticated handler returned " + $anonResp.Status)
            }

            # Missing CSRF header -> 400.
            $noHeader = Invoke-Http -HttpMethod 'POST' `
                -Uri ($BaseUrl + '/Handlers/FrameHandler.ashx?action=challenge&kind=checkin') `
                -Body '' -Session $session
            if ($noHeader.Status -eq 400) {
                Pass "missing X-FA-Request returns 400"
            } else {
                Fail ("missing header returned " + $noHeader.Status)
            }

            # Authenticated challenge -> 200 OK.
            $challenge = Invoke-Http -HttpMethod 'POST' `
                -Uri ($BaseUrl + '/Handlers/FrameHandler.ashx?action=challenge&kind=checkin') `
                -Headers @{ 'X-FA-Request' = '1' } -Body '' -Session $session
            if ($challenge.Status -eq 200 -and $challenge.Content -match '"success":true') {
                Pass "authenticated challenge issued"
            } else {
                Fail ("challenge returned " + $challenge.Status + " " + $challenge.Content)
            }

            if (-not [string]::IsNullOrWhiteSpace($AdminUserId) -and
                -not [string]::IsNullOrWhiteSpace($AdminPassword)) {
                $adminSession = New-Object Microsoft.PowerShell.Commands.WebRequestSession
                $page = Invoke-Http -HttpMethod 'GET' -Uri ($BaseUrl + '/Default.aspx') -Session $adminSession
                $adminBody = @{
                    '__VIEWSTATE'          = Get-Hidden $page.Content '__VIEWSTATE'
                    '__VIEWSTATEGENERATOR' = Get-Hidden $page.Content '__VIEWSTATEGENERATOR'
                    '__EVENTVALIDATION'    = Get-Hidden $page.Content '__EVENTVALIDATION'
                    'txtEmployeeID'        = $AdminUserId
                    'txtPassword'          = $AdminPassword
                    'btnLogin'             = 'LOGIN'
                }
                $adminAfter = Invoke-Http -HttpMethod 'POST' -Uri ($BaseUrl + '/Default.aspx') `
                                          -Body $adminBody -Session $adminSession
                if ($adminAfter.Status -eq 200 -and $adminAfter.Content -notmatch 'txtPassword') {
                    $adminChallenge = Invoke-Http -HttpMethod 'POST' `
                        -Uri ($BaseUrl + '/Handlers/FrameHandler.ashx?action=challenge&kind=checkin') `
                        -Headers @{ 'X-FA-Request' = '1' } -Body '' -Session $adminSession
                    if ($adminChallenge.Status -eq 200) { Pass "admin login and challenge succeeded" }
                    else { Fail ("admin challenge returned " + $adminChallenge.Status) }
                } else {
                    Fail "admin login failed"
                }
            }
        }
    }
    catch {
        Fail ("HTTP checks failed: " + $_.Exception.Message)
    }
}

# ---------------------------------------------------------------------------
#  Summary
# ---------------------------------------------------------------------------
Section "Summary"

if ($script:failures -eq 0) {
    Write-Host "ALL CHECKS PASSED" -ForegroundColor Green
    exit 0
}

Write-Host ("" + $script:failures + " CHECK(S) FAILED") -ForegroundColor Red
exit 1
