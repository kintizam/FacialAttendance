using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;

namespace FacialAttendance.Data
{
    public sealed class FaceRecord
    {
        public int Sno { get; set; }
        public string EmployeeCode { get; set; }
        public string EmployeeName { get; set; }
        public byte[] ImageData { get; set; }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  FaceTemplateRepository.cs  —  Emp_Registation access.
    //  Supports one or many templates per employee; CapturedBy is written only
    //  when the (human-applied) schema migration has added the column.
    // ═══════════════════════════════════════════════════════════════════════
    public static class FaceTemplateRepository
    {
        public static List<FaceRecord> GetAllFaceRecords()
        {
            const string sql = @"
                SELECT sno, employee_code, employee_Name, ImageData
                FROM   Emp_Registation
                WHERE  ImageData IS NOT NULL
                ORDER  BY sno";

            var list = new List<FaceRecord>();
            using (var conn = Db.Open())
            using (var cmd = Db.CreateCommand(conn, sql))
            using (var rdr = cmd.ExecuteReader())
            {
                while (rdr.Read())
                {
                    list.Add(new FaceRecord
                    {
                        Sno = rdr.GetInt32(0),
                        EmployeeCode = rdr.IsDBNull(1) ? string.Empty : rdr.GetValue(1).ToString().Trim(),
                        EmployeeName = rdr.IsDBNull(2) ? string.Empty : rdr.GetValue(2).ToString().Trim(),
                        ImageData = rdr.IsDBNull(3) ? null : (byte[])rdr.GetValue(3)
                    });
                }
            }
            return list;
        }

        public static DataTable GetEmployeeList()
        {
            return DatabaseHelper.GetEmployeeList();
        }

        public static bool TryGetEmployeeName(string empCode, out string empName)
        {
            empName = null;
            var code = (empCode ?? string.Empty).Trim();
            if (code.Length == 0) return false;

            var dt = GetEmployeeList();
            if (dt == null) return false;

            foreach (DataRow row in dt.Rows)
            {
                var rowCode = row["employee_code"].ToString().Trim();
                if (!string.Equals(rowCode, code, StringComparison.Ordinal)) continue;

                empName = row["employee_Name"].ToString().Trim();
                if (empName.Length == 0) empName = code;
                return true;
            }
            return false;
        }

        /// <summary>Inserts one template. Used by the single-sample flow until
        /// the guided multi-sample enrolment lands.</summary>
        public static void InsertTemplate(string empCode, string empName,
                                          byte[] imageData, string capturedBy)
        {
            InsertTemplates(empCode, empName, new List<byte[]> { imageData }, capturedBy, false);
        }

        /// <summary>Inserts every template in one transaction. When
        /// replaceExisting is true the employee's old templates are deleted in
        /// the same transaction.</summary>
        public static void InsertTemplates(string empCode, string empName,
                                           IList<byte[]> images, string capturedBy,
                                           bool replaceExisting)
        {
            var code = (empCode ?? string.Empty).Trim();
            var name = string.IsNullOrWhiteSpace(empName) ? code : empName.Trim();
            if (code.Length == 0) throw new ArgumentException("Employee code is required.", "empCode");
            if (images == null || images.Count == 0) throw new ArgumentException("No templates supplied.", "images");

            var hasCapturedBy = Db.ColumnTypeProbe.Exists("Emp_Registation", "CapturedBy");

            using (var conn = Db.Open())
            using (var tx = conn.BeginTransaction())
            {
                try
                {
                    if (replaceExisting)
                    {
                        const string deleteSql =
                            "DELETE FROM Emp_Registation WHERE employee_code = @code";
                        using (var del = Db.CreateCommand(conn, deleteSql))
                        {
                            del.Transaction = tx;
                            Db.Add(del, "@code", SqlDbType.NVarChar, code, 50);
                            del.ExecuteNonQuery();
                        }
                    }

                    var insertSql = hasCapturedBy
                        ? @"INSERT INTO Emp_Registation
                              (employee_code, employee_Name, ImageData, CaptureDate, CapturedBy)
                            VALUES (@code, @name, @img, CAST(GETDATE() AS DATE), @by)"
                        : @"INSERT INTO Emp_Registation
                              (employee_code, employee_Name, ImageData, CaptureDate)
                            VALUES (@code, @name, @img, CAST(GETDATE() AS DATE))";

                    foreach (var image in images)
                    {
                        if (image == null || image.Length == 0) continue;

                        using (var cmd = Db.CreateCommand(conn, insertSql))
                        {
                            cmd.Transaction = tx;
                            Db.Add(cmd, "@code", SqlDbType.NVarChar, code, 50);
                            Db.Add(cmd, "@name", SqlDbType.NVarChar, name, 200);
                            Db.Add(cmd, "@img", SqlDbType.VarBinary, image, -1);
                            if (hasCapturedBy)
                            {
                                Db.Add(cmd, "@by", SqlDbType.NVarChar,
                                    string.IsNullOrWhiteSpace(capturedBy) ? (object)DBNull.Value : capturedBy.Trim(),
                                    50);
                            }
                            cmd.ExecuteNonQuery();
                        }
                    }

                    tx.Commit();
                }
                catch
                {
                    try { tx.Rollback(); } catch { }
                    throw;
                }
            }
        }

        /// <summary>
        /// Looks up the employee's home branch in Emp_Salary_Information. The
        /// legacy table may hold one row per salary revision, so the branch is
        /// taken as the stable maximum non-blank value. Returns false when the
        /// table/columns are missing or the employee has no branch row.
        /// </summary>
        public static bool TryGetEmployeeBranch(string empCode, out string branchCode)
        {
            branchCode = null;

            if (!Db.ColumnTypeProbe.Exists("Emp_Salary_Information", "emp_code") ||
                !Db.ColumnTypeProbe.Exists("Emp_Salary_Information", "emp_branch_code"))
            {
                return false;
            }

            const string sql = @"
                SELECT MAX(LTRIM(RTRIM(CONVERT(nvarchar(50), emp_branch_code))))
                FROM   Emp_Salary_Information
                WHERE  CONVERT(nvarchar(50), emp_code) = @code
                  AND  emp_branch_code IS NOT NULL
                  AND  LTRIM(RTRIM(CONVERT(nvarchar(50), emp_branch_code))) <> ''";

            using (var conn = Db.Open())
            using (var cmd = Db.CreateCommand(conn, sql))
            {
                Db.Add(cmd, "@code", SqlDbType.NVarChar, (empCode ?? string.Empty).Trim(), 50);
                var value = cmd.ExecuteScalar();
                if (value == null || value == DBNull.Value) return false;

                var text = Convert.ToString(value, CultureInfo.InvariantCulture);
                branchCode = text == null ? null : text.Trim();
                return !string.IsNullOrEmpty(branchCode);
            }
        }

        public static int CountTemplates(string empCode)
        {
            const string sql = "SELECT COUNT(*) FROM Emp_Registation WHERE employee_code = @code";
            using (var conn = Db.Open())
            using (var cmd = Db.CreateCommand(conn, sql))
            {
                Db.Add(cmd, "@code", SqlDbType.NVarChar, (empCode ?? string.Empty).Trim(), 50);
                var value = cmd.ExecuteScalar();
                return value == null || value == DBNull.Value
                    ? 0
                    : Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
        }
    }
}
