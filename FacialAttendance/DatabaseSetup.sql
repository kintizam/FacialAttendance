-- ═══════════════════════════════════════════════════════════════════════
--  FaceTrack — SQL Server Setup Script
--  Database: Common
--  Run this script in SSMS or sqlcmd against your SQL Server instance.
-- ═══════════════════════════════════════════════════════════════════════

USE Common;
GO

-- ── Employee Registration Table ──────────────────────────────────────────
IF NOT EXISTS (
    SELECT 1 FROM sys.tables WHERE name = 'Emp_Registation'
)
BEGIN
    CREATE TABLE dbo.Emp_Registation (
        sno            INT            IDENTITY(1,1) PRIMARY KEY,
        employee_code  NVARCHAR(50)   NOT NULL,
        employee_Name  NVARCHAR(200)  NOT NULL,
        ImageData      VARBINARY(MAX) NULL,          -- grayscale 100×100 JPEG face crop
        CaptureDate    DATE           NOT NULL DEFAULT CAST(GETDATE() AS DATE)
    );

    -- Index to speed up recognition data loads
    CREATE NONCLUSTERED INDEX IX_EmpReg_Code
        ON dbo.Emp_Registation (employee_code);

    PRINT 'Table Emp_Registation created.';
END
ELSE
    PRINT 'Table Emp_Registation already exists.';
GO

-- ── Attendance Table ─────────────────────────────────────────────────────
IF NOT EXISTS (
    SELECT 1 FROM sys.tables WHERE name = 'Attendance'
)
BEGIN
    CREATE TABLE dbo.Attendance (
        sno                  INT          IDENTITY(1,1) PRIMARY KEY,
        employee_code        NVARCHAR(50) NOT NULL,
        attendance_date      DATE         NOT NULL DEFAULT CAST(GETDATE() AS DATE),
        attendance_time_in   TIME         NULL,
        attendance_time_out  TIME         NULL,

        -- Enforce one check-in record per employee per day
        CONSTRAINT UQ_Attendance_EmpDate
            UNIQUE (employee_code, attendance_date)
    );

    CREATE NONCLUSTERED INDEX IX_Att_CodeDate
        ON dbo.Attendance (employee_code, attendance_date);

    PRINT 'Table Attendance created.';
END
ELSE
    PRINT 'Table Attendance already exists.';
GO

-- ── Sample verification query ────────────────────────────────────────────
SELECT 'Emp_Registation' AS [Table], COUNT(*) AS [Rows] FROM dbo.Emp_Registation
UNION ALL
SELECT 'Attendance',                  COUNT(*)             FROM dbo.Attendance;
GO

-- ═══════════════════════════════════════════════════════════════════════
--  Useful ad-hoc queries for administration
-- ═══════════════════════════════════════════════════════════════════════

-- View today's attendance report:
-- SELECT a.employee_code, r.employee_Name,
--        a.attendance_date,
--        CONVERT(VARCHAR, a.attendance_time_in,  108) AS time_in,
--        CONVERT(VARCHAR, a.attendance_time_out, 108) AS time_out,
--        DATEDIFF(MINUTE, a.attendance_time_in, a.attendance_time_out) AS minutes_worked
-- FROM   Attendance a
-- JOIN   (SELECT employee_code, MAX(employee_Name) AS employee_Name
--         FROM   Emp_Registation GROUP BY employee_code) r
--   ON   r.employee_code = a.employee_code
-- WHERE  a.attendance_date = CAST(GETDATE() AS DATE)
-- ORDER  BY time_in;
