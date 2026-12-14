-- ═══════════════════════════════════════════════════════════════════════
--  FacialAttendance — SQL Server setup / migration script
--
--  Run this script ONCE against the database that Web.config points at
--  (connection string "CommonDB"; the deployed catalog is currently
--  "Webpayroll"). It is idempotent: running it again is safe.
--
--  This script only CREATES the small number of objects the application
--  needs. It never drops or truncates existing payroll data.
--
--  The application itself never executes DDL.
-- ═══════════════════════════════════════════════════════════════════════

SET NOCOUNT ON;
GO

-- ───────────────────────────────────────────────────────────────────────
--  1. Face template store
--     The legacy database already contains dbo.Emp_Registation. When it is
--     missing (fresh install) create it with the same shape.
-- ───────────────────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.Emp_Registation', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Emp_Registation
    (
        sno           INT            IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_Emp_Registation PRIMARY KEY,
        employee_code NVARCHAR(50)   NOT NULL,
        employee_Name NVARCHAR(200)  NOT NULL,
        ImageData     VARBINARY(MAX) NULL,       -- 100x100 grayscale JPEG crop
        CaptureDate   DATE           NOT NULL
            CONSTRAINT DF_Emp_Registation_CaptureDate DEFAULT CAST(GETDATE() AS DATE)
    );
    PRINT 'Created dbo.Emp_Registation.';
END
ELSE
    PRINT 'dbo.Emp_Registation already exists.';
GO

-- Optional audit column (only added when missing; repositories detect it).
IF COL_LENGTH(N'dbo.Emp_Registation', N'CapturedBy') IS NULL
BEGIN
    ALTER TABLE dbo.Emp_Registation
        ADD CapturedBy NVARCHAR(50) NULL;
    PRINT 'Added dbo.Emp_Registation.CapturedBy.';
END
GO

IF NOT EXISTS
(
    SELECT 1
    FROM   sys.indexes
    WHERE  name = N'IX_Emp_Registation_Code'
      AND  object_id = OBJECT_ID(N'dbo.Emp_Registation')
)
BEGIN
    CREATE NONCLUSTERED INDEX IX_Emp_Registation_Code
        ON dbo.Emp_Registation (employee_code);
    PRINT 'Created index IX_Emp_Registation_Code.';
END
GO

-- ───────────────────────────────────────────────────────────────────────
--  2. Attendance lookup index
--     The legacy Attendance table is used as-is; only a covering index is
--     added to keep the per-scan "is this employee already marked today?"
--     check fast.
-- ───────────────────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.Attendance', N'U') IS NOT NULL
   AND NOT EXISTS
   (
       SELECT 1
       FROM   sys.indexes
       WHERE  name = N'IX_Attendance_Emp_Date'
         AND  object_id = OBJECT_ID(N'dbo.Attendance')
   )
BEGIN
    CREATE NONCLUSTERED INDEX IX_Attendance_Emp_Date
        ON dbo.Attendance (Emp_Code, Attendance_Date)
        INCLUDE (Time_In, Time_Out, Branch_Code, Status);
    PRINT 'Created index IX_Attendance_Emp_Date.';
END
ELSE
    PRINT 'IX_Attendance_Emp_Date already exists (or Attendance is absent).';
GO

-- ───────────────────────────────────────────────────────────────────────
--  3. Scan audit log
--     Best-effort: the application silently skips audit writes until this
--     table exists.
-- ───────────────────────────────────────────────────────────────────────
IF OBJECT_ID(N'dbo.Face_Scan_Log', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Face_Scan_Log
    (
        sno            BIGINT       IDENTITY(1,1) NOT NULL
            CONSTRAINT PK_Face_Scan_Log PRIMARY KEY,
        created_at     DATETIME2(3) NOT NULL
            CONSTRAINT DF_Face_Scan_Log_Created DEFAULT SYSUTCDATETIME(),
        action         VARCHAR(12)  NOT NULL,     -- detect | checkin | checkout
        user_id        NVARCHAR(50) NULL,
        branch_code    NVARCHAR(20) NULL,
        emp_code       NVARCHAR(50) NULL,
        result_code    VARCHAR(30)  NOT NULL,     -- OK | NO_FACE | ...
        distance       FLOAT        NULL,         -- LBPH distance (lower = closer)
        vote_percent   INT          NULL,         -- % of frames agreeing (R8)
        liveness_ok    BIT          NULL,         -- blink challenge passed (R9)
        faces_detected INT          NULL,
        client_ip      VARCHAR(45)  NULL
    );

    CREATE NONCLUSTERED INDEX IX_Face_Scan_Log_Created
        ON dbo.Face_Scan_Log (created_at DESC);
    CREATE NONCLUSTERED INDEX IX_Face_Scan_Log_Emp
        ON dbo.Face_Scan_Log (emp_code, created_at DESC);

    PRINT 'Created dbo.Face_Scan_Log.';
END
ELSE
    PRINT 'dbo.Face_Scan_Log already exists.';
GO

-- ───────────────────────────────────────────────────────────────────────
--  4. Verification
-- ───────────────────────────────────────────────────────────────────────
SELECT DB_NAME() AS [Database],
       OBJECT_ID(N'dbo.Emp_Registation', N'U') AS [Emp_Registation],
       OBJECT_ID(N'dbo.Attendance',      N'U') AS [Attendance],
       OBJECT_ID(N'dbo.Face_Scan_Log',   N'U') AS [Face_Scan_Log];
GO

-- ───────────────────────────────────────────────────────────────────────
--  Useful read-only administration queries
-- ───────────────────────────────────────────────────────────────────────

-- Today's check-ins:
-- SELECT a.Emp_Code, e.emp_name, a.Time_In, a.Time_Out, a.Status
-- FROM   dbo.Attendance a
-- LEFT   JOIN dbo.Emp_Information e ON e.emp_code = a.Emp_Code
-- WHERE  a.Attendance_Date >= CAST(GETDATE() AS DATE)
--   AND  a.Attendance_Date <  CAST(GETDATE() + 1 AS DATE)
-- ORDER  BY a.Sno DESC;

-- Recognition calibration (how close are successful matches?):
-- SELECT result_code, COUNT(*) AS scans,
--        MIN(distance) AS best, AVG(distance) AS avg_distance, MAX(distance) AS worst
-- FROM   dbo.Face_Scan_Log
-- GROUP  BY result_code;

-- Templates per employee:
-- SELECT employee_code, COUNT(*) AS samples
-- FROM   dbo.Emp_Registation
-- GROUP  BY employee_code
-- ORDER  BY samples DESC;
