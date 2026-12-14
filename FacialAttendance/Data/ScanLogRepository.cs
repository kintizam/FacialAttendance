using System;
using System.Data;
using FacialAttendance;

namespace FacialAttendance.Data
{
    // ═══════════════════════════════════════════════════════════════════════
    //  ScanLogRepository.cs  —  Best-effort Face_Scan_Log audit.
    //  Never throws: attendance must succeed even if the audit table has not
    //  been created yet or the insert fails.
    // ═══════════════════════════════════════════════════════════════════════
    public static class ScanLogRepository
    {
        public static void TryLog(string action, string userId, string branchCode,
                                  string empCode, string resultCode, double? distance,
                                  int? votePercent, bool? livenessOk, int? facesDetected,
                                  string clientIp)
        {
            try
            {
                const string sql = @"
                    INSERT INTO Face_Scan_Log
                        (action, user_id, branch_code, emp_code, result_code,
                         distance, vote_percent, liveness_ok, faces_detected, client_ip)
                    VALUES
                        (@action, @user, @branch, @emp, @result,
                         @distance, @vote, @liveness, @faces, @ip)";

                using (var conn = Db.Open())
                using (var cmd = Db.CreateCommand(conn, sql))
                {
                    Db.Add(cmd, "@action", SqlDbType.VarChar, Truncate(action, 12), 12);
                    Db.Add(cmd, "@user", SqlDbType.NVarChar, NullIfBlank(userId), 50);
                    Db.Add(cmd, "@branch", SqlDbType.NVarChar, NullIfBlank(branchCode), 20);
                    Db.Add(cmd, "@emp", SqlDbType.NVarChar, NullIfBlank(empCode), 50);
                    Db.Add(cmd, "@result", SqlDbType.VarChar, Truncate(resultCode, 30), 30);
                    Db.Add(cmd, "@distance", SqlDbType.Float, distance.HasValue ? (object)distance.Value : DBNull.Value);
                    Db.Add(cmd, "@vote", SqlDbType.Int, votePercent.HasValue ? (object)votePercent.Value : DBNull.Value);
                    Db.Add(cmd, "@liveness", SqlDbType.Bit, livenessOk.HasValue ? (object)livenessOk.Value : DBNull.Value);
                    Db.Add(cmd, "@faces", SqlDbType.Int, facesDetected.HasValue ? (object)facesDetected.Value : DBNull.Value);
                    Db.Add(cmd, "@ip", SqlDbType.VarChar, NullIfBlank(Truncate(clientIp, 45)), 45);

                    cmd.ExecuteNonQuery();
                }
            }
            catch (Exception ex)
            {
                Log.Warn("ScanLogRepository.TryLog",
                    "Audit write skipped (" + resultCode + "): " + ex.Message);
            }
        }

        private static object NullIfBlank(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? (object)DBNull.Value : value.Trim();
        }

        private static string Truncate(string value, int max)
        {
            if (string.IsNullOrEmpty(value)) return value;
            return value.Length <= max ? value : value.Substring(0, max);
        }
    }
}
