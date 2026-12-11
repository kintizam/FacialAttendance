using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;
using System.Web;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  DatabaseHelper.cs  —  ADO.NET wrapper for the Common database
    //  All methods are static; no ORM dependency.
    // ═══════════════════════════════════════════════════════════════════════
    public static class DatabaseHelper
    {
        private static string ConnStr =>
            ConfigurationManager.ConnectionStrings["CommonDB"].ConnectionString;

        // ── helpers ─────────────────────────────────────────────────────────

        public static SqlConnection OpenConnection()
        {
            var conn = new SqlConnection(ConnStr);
            conn.Open();
            return conn;
        }

        // ── Employee Registration ────────────────────────────────────────────

        /// <summary>Returns all employees from whatever existing employee master table
        /// is in the Common DB.  Adjust table/column names to match your schema.</summary>
        public static DataTable GetEmployeeList()
        {
            const string sql = @"
                SELECT     dbo.Emp_Information.Emp_Code AS employee_code , dbo.Emp_Information.Emp_Name AS employee_Name
		        FROM         dbo.[Emp_Information] 
		        WHERE 	dbo.Emp_Information.Emp_Code NOT IN(Select EMP_Code FROM Emp_Resign WHERE OPEN_YN='N') 
		        
               
                UNION all
                -- If you have a separate Employee master table uncomment and adapt:
                -- SELECT emp_code AS employee_code, emp_name AS employee_Name FROM Employees
                SELECT '' AS employee_code, '' AS employee_Name WHERE 1=0
                ORDER  BY employee_Name";

            // Simpler fallback: just distinct codes already registered
            const string sqlFallback = @"
                 SELECT     dbo.Emp_Information.Emp_Code AS employee_code , dbo.Emp_Information.Emp_Name AS employee_Name
		        FROM         dbo.[Emp_Information] 
		        WHERE 	dbo.Emp_Information.Emp_Code NOT IN(Select EMP_Code FROM Emp_Resign WHERE OPEN_YN='N') 
		        ORDER by 	dbo.Emp_Information.Emp_Name";

            var dt = new DataTable();
            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sqlFallback, conn))
            using (var da = new SqlDataAdapter(cmd))
                da.Fill(dt);
            return dt;
        }

        /// <summary>Inserts a face registration record.</summary>
        public static void RegisterEmployee(string empCode, string empName, byte[] imageData)
        {
           
         //   const string sql = @" update Emp_Information set [face_data] = @img where emp_code=@code";

            const string sql = @" insert into Emp_Registation (employee_code,employee_Name,ImageData,CaptureDate) values (@code,@name,@img,GETDATE())";
            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@code", empCode);
                cmd.Parameters.AddWithValue("@name", empName);
                cmd.Parameters.Add("@img", SqlDbType.VarBinary, -1).Value = imageData;
              
                cmd.ExecuteNonQuery();
            }
        }

        // ── Face Recognition Data ────────────────────────────────────────────

        public class FaceRecord
        {
            public int    Sno          { get; set; }
            public string EmployeeCode { get; set; }
            public string EmployeeName { get; set; }
            public byte[] ImageData    { get; set; }
        }

        /// <summary>Loads ALL registered face templates for recognition training.</summary>
        public static List<FaceRecord> GetAllFaceRecords()
        {
            const string sql = @"
                SELECT 1 as sno, employee_code as employee_code, employee_Name as employee_Name, ImageData as face_data
                FROM   Emp_Registation
                WHERE  ImageData IS NOT NULL";

            var list = new List<FaceRecord>();
            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            using (var rdr = cmd.ExecuteReader())
            {
                while (rdr.Read())
                {
                    list.Add(new FaceRecord
                    {
                        Sno          = rdr.GetInt32(0),
                        EmployeeCode = rdr[1].ToString(),
                        EmployeeName = rdr[2].ToString(),
                        ImageData    = (byte[])rdr["face_data"]
                    });
                }
            }
            return list;
        }

        // ── Attendance ───────────────────────────────────────────────────────

        public class AttendanceRecord
        {
            public int? Sno { get; set; }
            public string EmployeeCode { get; set; }

            public string BranchCode { get; set; }
            public string EmployeeName { get; set; }

            public string BranchName { get; set; }

            
            public DateTime AttendanceDate { get; set; }
            public string TimeIn { get; set; }
            public string TimeOut { get; set; }

            public string Status { get; set; }

            // public TimeSpan? TimeIn { get; set; }
            // public TimeSpan? TimeOut { get; set; }
        }

        /// <summary>Gets today's attendance record for a given employee (or null).</summary>
        public static AttendanceRecord GetTodayAttendance(string empCode)
        {
            const string sql = @"
                SELECT TOP 1 sno, emp_code  as employee_code,Branch_Code, attendance_date,
                             Time_In as attendance_time_in, Time_Out as attendance_time_out,Status
                FROM   Attendance
                WHERE  employee_code   = @code
                  AND  attendance_date = CAST(GETDATE() AS DATE)";

            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@code", empCode);
                using (var rdr = cmd.ExecuteReader())
                {
                    if (!rdr.Read()) return null;
                    return new AttendanceRecord
                    {
                        Sno            = rdr.GetInt32(0),
                        EmployeeCode   = rdr[1].ToString(),
                        BranchCode    = rdr[2].ToString(),
                        AttendanceDate = rdr.GetDateTime(3),
                        // TimeIn         = rdr.IsDBNull(3) ? (TimeSpan?)null : (TimeSpan)rdr[3],
                        // TimeOut        = rdr.IsDBNull(4) ? (TimeSpan?)null : (TimeSpan)rdr[4]
                        TimeIn = rdr[4].ToString(),
                        TimeOut = rdr[5].ToString(),
                        Status =   rdr[6].ToString()
                    };
                }
            }
        }

        /// <summary>
        /// Returns all employees who have checked in today, ordered by check-in time.
        /// Joins Attendance with Emp_Registation to get the employee name.
        /// </summary>
        public static List<AttendanceRecord> GetTodayCheckIns()
        {
            const string sql = @"
                SELECT DISTINCT
                       e.emp_code as employee_code,
                       MAX(e.emp_Name)        AS employee_Name,
                       MAX(b.Branch_Name)        AS branch_Name,
                       MAX(a.time_in)   AS attendance_time_in
                FROM   Attendance        a
                JOIN   [Emp_Information]   e ON e.emp_code = a.emp_code
                JOIN   [Branch_Information]   b ON b.Branch_Code = a.Branch_Code
                WHERE  a.attendance_date = CAST(GETDATE() AS DATE)
                  AND  a.time_in IS NOT NULL
                GROUP  BY e.emp_code
                ORDER  BY MAX(a.time_in) DESC";

            var list = new List<AttendanceRecord>();
            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            using (var rdr = cmd.ExecuteReader())
            {
                while (rdr.Read())
                {
                    list.Add(new AttendanceRecord
                    {
                        EmployeeCode = rdr[0].ToString(),
                        EmployeeName = rdr[1].ToString(),
                        BranchName = rdr[2].ToString(),
                        TimeIn = rdr[3].ToString()
                        // TimeIn = rdr.IsDBNull(2) ? (TimeSpan?)null : (TimeSpan)rdr[2]
                    });
                }
            }
            return list;
        }

        /// <summary>
        /// Check-In: inserts attendance_time_in only if no record exists today.
        /// Returns true if inserted, false if duplicate.
        /// </summary>
        public static bool CheckIn(string empCode)
        {
            var existing = GetTodayAttendance(empCode);
            if (existing != null) return false;          // duplicate — ignore

             string sql2 = @"
                select emp_branch_code from Emp_Salary_Information where emp_code=" + empCode;
            string branchCode;

            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql2, conn))
            {
                cmd.Parameters.Add("@empCode", SqlDbType.Int).Value = empCode; 

                if (conn.State != ConnectionState.Open)
                {
                    conn.Open();
                }

                object result = cmd.ExecuteScalar();
                branchCode = (result == null || result == DBNull.Value)
                    ? string.Empty
                    : result.ToString().Trim();
            }

            const string sql = @"
                INSERT INTO Attendance (employee_code,branch_code, attendance_date,attendance_time_in,Status)
                VALUES (@code, @branch, CAST(GETDATE() AS DATE), CONVERT(VARCHAR(20), GETDATE(), 108),@Status )";

            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@code", empCode);
                cmd.Parameters.AddWithValue("@branch", branchCode);
                cmd.Parameters.AddWithValue("@Status", 'P');
                cmd.ExecuteNonQuery();
            }
            return true;
        }

        /// <summary>
        /// Check-Out: updates attendance_time_out only if record exists with NULL time-out.
        /// Returns true if updated, false if already checked out or no check-in found.
        /// </summary>
        public static bool CheckOut(string empCode)
        {
            var existing = GetTodayAttendance(empCode);
            if (existing == null)    return false;       // no check-in — ignore
            if (existing.TimeOut == null) return false; // already checked out — ignore

            const string sql = @"
                UPDATE Attendance
                SET    attendance_time_out = CAST(GETDATE() AS TIME)
                WHERE  employee_code   = @code
                  AND  attendance_date = CAST(GETDATE() AS DATE)
                  AND  attendance_time_out IS NULL";

            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@code", empCode);
                cmd.ExecuteNonQuery();
            }
            return true;
        }


        public static DataTable LogIn(string empCode, string empPassword)
        {

            const string sql = @"
                select * from Users where UserId = @userid and Password = @password ";
                

            var dt = new DataTable();
            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@userid", empCode.Trim());
                cmd.Parameters.AddWithValue("@password", empPassword.Trim()); 

                using (var da = new SqlDataAdapter(cmd))
                {
                    da.Fill(dt);
                }
            }

            return dt;

        }
    }
}
