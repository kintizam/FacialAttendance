using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using FacialAttendance.Logic;

namespace FacialAttendance.Data
{
    public sealed class AttendanceResult
    {
        public string Code { get; set; }
        public string Message { get; set; }
        public string EmployeeCode { get; set; }
        public string EmployeeName { get; set; }
        public string TimeIn { get; set; }
        public string TimeOut { get; set; }

        public bool Success
        {
            get { return string.Equals(Code, "OK", StringComparison.Ordinal); }
        }
    }

    public sealed class AttendanceRecord
    {
        public string EmployeeCode { get; set; }
        public string EmployeeName { get; set; }
        public string BranchName { get; set; }
        public string TimeIn { get; set; }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  AttendanceRepository.cs  —  Check-in / check-out rules and writes.
    //  All attendance work runs on one connection and uses the runtime
    //  column-type probe so it works with the legacy schema.
    // ═══════════════════════════════════════════════════════════════════════
    public static class AttendanceRepository
    {
        public const string CodeOk = "OK";
        public const string CodeNotRecognised = "NOT_RECOGNISED";
        public const string CodeAlreadyMarked = "ALREADY_MARKED";
        public const string CodeAbsent = "ABSENT";
        public const string CodeOnLeave = "ON_LEAVE";
        public const string CodeNoCheckIn = "NO_CHECKIN";
        public const string CodeAlreadyCheckedOut = "ALREADY_CHECKED_OUT";
        public const string CodeTooEarly = "TOO_EARLY";
        public const string CodeDataError = "DATA_ERROR";

        // ── Check-in (R5 / R6) ──────────────────────────────────────────────
        public static AttendanceResult TryCheckIn(string empCode, string branchCode, DateTime now)
        {
            var code = (empCode ?? string.Empty).Trim();
            var today = now.Date;

            using (var conn = Db.Open())
            {
                if (!CanBindAttendanceEmpCode(code))
                {
                    return new AttendanceResult
                    {
                        Code = CodeNotRecognised,
                        EmployeeCode = code,
                        Message = "Face not recognised. Please register first or contact HR."
                    };
                }

                var name = GetEmployeeName(conn, code) ?? code;

                string existingTimeIn;
                string existingTimeOut;
                if (TryGetTodayRecord(conn, code, today, out existingTimeIn, out existingTimeOut))
                {
                    return new AttendanceResult
                    {
                        Code = CodeAlreadyMarked,
                        EmployeeCode = code,
                        EmployeeName = name,
                        TimeIn = existingTimeIn,
                        TimeOut = existingTimeOut,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0}, your attendance is already marked for today (in at {1}).",
                            name, existingTimeIn ?? "--")
                    };
                }

                if (IsAbsentToday(conn, code, today))
                {
                    return new AttendanceResult
                    {
                        Code = CodeAbsent,
                        EmployeeCode = code,
                        EmployeeName = name,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0} is marked ABSENT for today. Attendance cannot be marked — please contact HR.",
                            name)
                    };
                }

                if (IsOnLeaveToday(conn, code, today))
                {
                    return new AttendanceResult
                    {
                        Code = CodeOnLeave,
                        EmployeeCode = code,
                        EmployeeName = name,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0} is on approved leave today. Attendance cannot be marked.", name)
                    };
                }

                var inserted = InsertCheckIn(conn, code, branchCode, now);
                if (inserted == 0)
                {
                    // Another request won the race.
                    string racedTimeIn;
                    string racedTimeOut;
                    TryGetTodayRecord(conn, code, today, out racedTimeIn, out racedTimeOut);
                    return new AttendanceResult
                    {
                        Code = CodeAlreadyMarked,
                        EmployeeCode = code,
                        EmployeeName = name,
                        TimeIn = racedTimeIn,
                        TimeOut = racedTimeOut,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0}, your attendance is already marked for today (in at {1}).",
                            name, racedTimeIn ?? "--")
                    };
                }

                var timeIn = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                return new AttendanceResult
                {
                    Code = CodeOk,
                    EmployeeCode = code,
                    EmployeeName = name,
                    TimeIn = timeIn,
                    Message = string.Format(CultureInfo.InvariantCulture,
                        "Checked IN: {0} at {1}", name, timeIn)
                };
            }
        }

        private static bool CanBindAttendanceEmpCode(string empCode)
        {
            // Probe the type without opening a second connection for the actual
            // command: the probe result is cached after the first call.
            var type = Db.ColumnTypeProbe.Get("Attendance", "Emp_Code");
            if (Db.IsIntegerType(type))
            {
                int ignored;
                return int.TryParse(empCode, NumberStyles.Integer, CultureInfo.InvariantCulture, out ignored);
            }
            return true;
        }

        private static int InsertCheckIn(SqlConnection conn, string empCode,
                                         string branchCode, DateTime now)
        {
            const string sql = @"
                INSERT INTO Attendance (Emp_Code, Branch_Code, Attendance_Date, Time_In, Time_Out, Status)
                SELECT @emp, @branch, @date, @tin, @tout, 'P'
                WHERE NOT EXISTS (
                    SELECT 1
                    FROM   Attendance WITH (UPDLOCK, HOLDLOCK)
                    WHERE  Emp_Code = @emp
                      AND  Attendance_Date >= @date
                      AND  Attendance_Date <  @tomorrow);";

            using (var cmd = Db.CreateCommand(conn, sql))
            {
                if (!Db.TryBindEmpCode(cmd, "@emp", "Attendance", "Emp_Code", empCode))
                    return 0;

                Db.Add(cmd, "@branch", SqlDbType.NVarChar, (branchCode ?? string.Empty).Trim(), 50);
                Db.Add(cmd, "@date", SqlDbType.Date, now.Date);
                Db.Add(cmd, "@tomorrow", SqlDbType.Date, now.Date.AddDays(1));
                Db.BindMoment(cmd, "@tin", "Attendance", "Time_In", now);
                Db.BindBlankMoment(cmd, "@tout", "Attendance", "Time_Out");

                return cmd.ExecuteNonQuery();
            }
        }

        // ── Check-out (R10) ─────────────────────────────────────────────────
        public static AttendanceResult TryCheckOut(string empCode, string branchCode, DateTime now)
        {
            var code = (empCode ?? string.Empty).Trim();
            var today = now.Date;

            if (!CanBindAttendanceEmpCode(code))
            {
                return new AttendanceResult
                {
                    Code = CodeNotRecognised,
                    EmployeeCode = code,
                    Message = "Face not recognised. Please register first or contact HR."
                };
            }

            using (var conn = Db.Open())
            {
                var name = GetEmployeeName(conn, code) ?? code;

                string timeIn;
                string timeOut;
                if (!TryGetTodayRecord(conn, code, today, out timeIn, out timeOut))
                {
                    return new AttendanceResult
                    {
                        Code = CodeNoCheckIn,
                        EmployeeCode = code,
                        EmployeeName = name,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0}, no check-in found for today. Please check in first.", name)
                    };
                }

                if (!Db.IsBlankMoment(timeOut))
                {
                    return new AttendanceResult
                    {
                        Code = CodeAlreadyCheckedOut,
                        EmployeeCode = code,
                        EmployeeName = name,
                        TimeIn = timeIn,
                        TimeOut = timeOut,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0} already checked out today at {1}.", name, timeOut)
                    };
                }

                DateTime checkIn;
                if (!CheckoutRules.TryGetCheckIn(today, timeIn, out checkIn))
                {
                    Log.Warn("AttendanceRepository.TryCheckOut",
                        "Unreadable Time_In for employee " + code + ".");
                    return new AttendanceResult
                    {
                        Code = CodeDataError,
                        EmployeeCode = code,
                        EmployeeName = name,
                        TimeIn = timeIn,
                        Message = "Attendance record is unreadable. Contact HR."
                    };
                }

                var minMinutes = AppConfig.MinMinutesBeforeCheckout;
                if (CheckoutRules.IsTooEarly(checkIn, now, minMinutes))
                {
                    var earliest = checkIn.AddMinutes(minMinutes);
                    return new AttendanceResult
                    {
                        Code = CodeTooEarly,
                        EmployeeCode = code,
                        EmployeeName = name,
                        TimeIn = timeIn,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "Check-out not allowed yet. You checked in at {0}; earliest check-out is {1}.",
                            checkIn.ToString("HH:mm", CultureInfo.InvariantCulture),
                            earliest.ToString("HH:mm", CultureInfo.InvariantCulture))
                    };
                }

                var updated = UpdateCheckOut(conn, code, today, now);
                if (updated == 0)
                {
                    return new AttendanceResult
                    {
                        Code = CodeAlreadyCheckedOut,
                        EmployeeCode = code,
                        EmployeeName = name,
                        TimeIn = timeIn,
                        TimeOut = timeOut,
                        Message = string.Format(CultureInfo.InvariantCulture,
                            "{0} already checked out today.", name)
                    };
                }

                var timeOutText = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                return new AttendanceResult
                {
                    Code = CodeOk,
                    EmployeeCode = code,
                    EmployeeName = name,
                    TimeIn = timeIn,
                    TimeOut = timeOutText,
                    Message = string.Format(CultureInfo.InvariantCulture,
                        "Checked OUT: {0} at {1}", name, timeOutText)
                };
            }
        }

        private static int UpdateCheckOut(SqlConnection conn, string empCode,
                                          DateTime today, DateTime now)
        {
            const string sql = @"
                UPDATE Attendance
                SET    Time_Out = @tout
                WHERE  Emp_Code = @emp
                  AND  Attendance_Date >= @date
                  AND  Attendance_Date <  @tomorrow
                  AND  (Time_Out IS NULL
                        OR LTRIM(RTRIM(CONVERT(varchar(20), Time_Out))) = '');";

            using (var cmd = Db.CreateCommand(conn, sql))
            {
                if (!Db.TryBindEmpCode(cmd, "@emp", "Attendance", "Emp_Code", empCode))
                    return 0;

                Db.Add(cmd, "@date", SqlDbType.Date, today);
                Db.Add(cmd, "@tomorrow", SqlDbType.Date, today.AddDays(1));
                Db.BindMoment(cmd, "@tout", "Attendance", "Time_Out", now);
                return cmd.ExecuteNonQuery();
            }
        }

        // ── Shared reads ────────────────────────────────────────────────────
        private static bool TryGetTodayRecord(SqlConnection conn, string empCode, DateTime today,
                                              out string timeIn, out string timeOut)
        {
            timeIn = null;
            timeOut = null;

            const string sql = @"
                SELECT TOP 1 Time_In, Time_Out
                FROM   Attendance
                WHERE  Emp_Code = @emp
                  AND  Attendance_Date >= @date
                  AND  Attendance_Date <  @tomorrow
                ORDER  BY Sno DESC";

            using (var cmd = Db.CreateCommand(conn, sql))
            {
                if (!Db.TryBindEmpCode(cmd, "@emp", "Attendance", "Emp_Code", empCode))
                    return false;

                Db.Add(cmd, "@date", SqlDbType.Date, today);
                Db.Add(cmd, "@tomorrow", SqlDbType.Date, today.AddDays(1));

                using (var rdr = cmd.ExecuteReader())
                {
                    if (!rdr.Read()) return false;
                    timeIn = Db.ReadMoment(rdr.GetValue(0));
                    timeOut = Db.ReadMoment(rdr.GetValue(1));
                    return true;
                }
            }
        }

        private static bool IsAbsentToday(SqlConnection conn, string empCode, DateTime today)
        {
            const string sql = @"
                SELECT TOP 1 1
                FROM   Emp_Absent
                WHERE  Emp_Code = @emp
                  AND  Attendance_Date >= @date
                  AND  Attendance_Date <  @tomorrow";

            using (var cmd = Db.CreateCommand(conn, sql))
            {
                if (!Db.TryBindEmpCode(cmd, "@emp", "Emp_Absent", "Emp_Code", empCode))
                    return false;

                Db.Add(cmd, "@date", SqlDbType.Date, today);
                Db.Add(cmd, "@tomorrow", SqlDbType.Date, today.AddDays(1));
                return cmd.ExecuteScalar() != null;
            }
        }

        private static bool IsOnLeaveToday(SqlConnection conn, string empCode, DateTime today)
        {
            var sql = @"
                SELECT TOP 1 1
                FROM   Emp_Leaves l
                WHERE  l.Emp_Code = @emp
                  AND  l.Emp_L_Start_Date <= @today
                  AND  l.Emp_L_End_Date   >= @today
                  AND  l.Leave_Status = 'Avail'";

            using (var cmd = Db.CreateCommand(conn, string.Empty))
            {
                if (!Db.TryBindEmpCode(cmd, "@emp", "Emp_Leaves", "Emp_Code", empCode))
                    return false;

                // If the recall table uses a non-numeric code we cannot match
                // it; in that case there can be no recall row either.
                if (Db.TryBindEmpCode(cmd, "@remp", "Recall_Leave", "Emp_Code", empCode))
                {
                    sql += @"
                  AND NOT EXISTS (
                        SELECT 1
                        FROM   Recall_Leave r
                        WHERE  r.Emp_Code = @remp
                          AND  MONTH(r.Recall_Date) = MONTH(@today)
                          AND  YEAR(r.Recall_Date)  = YEAR(@today))";
                }

                cmd.CommandText = sql;
                Db.Add(cmd, "@today", SqlDbType.Date, today);
                return cmd.ExecuteScalar() != null;
            }
        }

        private static string GetEmployeeName(SqlConnection conn, string empCode)
        {
            const string sql = @"
                SELECT TOP 1 emp_name
                FROM   Emp_Information
                WHERE  CONVERT(nvarchar(50), emp_code) = @code";

            using (var cmd = Db.CreateCommand(conn, sql))
            {
                Db.Add(cmd, "@code", SqlDbType.NVarChar, (empCode ?? string.Empty).Trim(), 50);
                var value = cmd.ExecuteScalar();
                if (value == null || value == DBNull.Value) return null;
                var name = Convert.ToString(value, CultureInfo.InvariantCulture);
                return name == null ? null : name.Trim();
            }
        }

        // ── Today's check-in list (CheckIn.aspx?getlist=1) ──────────────────
        /// <summary>Today's check-ins for one branch (the operator's session
        /// branch). An empty branch returns no rows.</summary>
        public static List<AttendanceRecord> GetTodayCheckIns(string branchCode)
        {
            const string sql = @"
                SELECT   e.emp_code,
                         MAX(e.emp_name)  AS employee_Name,
                         MAX(b.Branch_Name) AS branch_Name,
                         MAX(a.Time_In)   AS time_in,
                         MAX(a.Sno)       AS last_sno
                FROM     Attendance a
                JOIN     Emp_Information e
                         ON CONVERT(nvarchar(50), e.emp_code) = CONVERT(nvarchar(50), a.Emp_Code)
                JOIN     Branch_Information b
                         ON b.Branch_Code = a.Branch_Code
                WHERE    a.Attendance_Date >= @today
                  AND    a.Attendance_Date <  @tomorrow
                  AND    a.Time_In IS NOT NULL
                  AND    LTRIM(RTRIM(CONVERT(varchar(20), a.Time_In))) <> ''
                  AND    a.Branch_Code = @branch
                GROUP BY e.emp_code
                ORDER BY MAX(a.Sno) DESC";

            var list = new List<AttendanceRecord>();
            using (var conn = Db.Open())
            using (var cmd = Db.CreateCommand(conn, sql))
            {
                Db.Add(cmd, "@today", SqlDbType.Date, DateTime.Today);
                Db.Add(cmd, "@tomorrow", SqlDbType.Date, DateTime.Today.AddDays(1));
                Db.Add(cmd, "@branch", SqlDbType.NVarChar, (branchCode ?? string.Empty).Trim(), 50);

                using (var rdr = cmd.ExecuteReader())
                {
                    while (rdr.Read())
                    {
                        list.Add(new AttendanceRecord
                        {
                            EmployeeCode = rdr.IsDBNull(0) ? string.Empty : rdr.GetValue(0).ToString().Trim(),
                            EmployeeName = rdr.IsDBNull(1) ? string.Empty : rdr.GetString(1).Trim(),
                            BranchName = rdr.IsDBNull(2) ? string.Empty : rdr.GetString(2).Trim(),
                            TimeIn = Db.ReadMoment(rdr.GetValue(3)) ?? string.Empty
                        });
                    }
                }
            }
            return list;
        }
    }
}
