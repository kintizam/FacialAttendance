using System;
using System.Configuration;
using System.Data;
using System.Data.SqlClient;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  DatabaseHelper.cs  —  Connection factory and the employee master list.
    //  All other database work lives in the Data/* repositories.
    //  This is the only place that constructs a SqlConnection.
    // ═══════════════════════════════════════════════════════════════════════
    public static class DatabaseHelper
    {
        private static string ConnStr
        {
            get
            {
                var setting = ConfigurationManager.ConnectionStrings["CommonDB"];
                if (setting == null || string.IsNullOrWhiteSpace(setting.ConnectionString))
                    throw new ConfigurationErrorsException("The CommonDB connection string is missing.");
                return setting.ConnectionString;
            }
        }

        public static SqlConnection OpenConnection()
        {
            var conn = new SqlConnection(ConnStr);
            conn.Open();
            return conn;
        }

        /// <summary>Returns active employees (codes not resigned) for the
        /// registration pick list.</summary>
        public static DataTable GetEmployeeList()
        {
            const string sql = @"
                SELECT dbo.Emp_Information.Emp_Code AS employee_code,
                       dbo.Emp_Information.Emp_Name AS employee_Name
                FROM   dbo.[Emp_Information]
                WHERE  dbo.Emp_Information.Emp_Code NOT IN
                       (SELECT EMP_Code FROM Emp_Resign WHERE OPEN_YN = 'N')
                ORDER  BY dbo.Emp_Information.Emp_Name";

            var dt = new DataTable();
            using (var conn = OpenConnection())
            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.CommandTimeout = 15;
                using (var da = new SqlDataAdapter(cmd))
                {
                    da.Fill(dt);
                }
            }
            return dt;
        }
    }
}
