using System;
using System.Globalization;
using System.IO;
using System.Web.Hosting;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  Log.cs  —  Tiny thread-safe file logger.
    //  Writes to App_Data/Logs/yyyyMMdd.log. Never logs secrets, frames or
    //  passwords. Logging failures are swallowed so they can never break a
    //  request.
    // ═══════════════════════════════════════════════════════════════════════
    public static class Log
    {
        private static readonly object SyncRoot = new object();

        public static void Error(string where, Exception ex)
        {
            Write("ERROR", where, ex != null ? ex.Message : null, ex);
        }

        public static void Warn(string where, string message)
        {
            Write("WARN", where, message, null);
        }

        public static void Info(string where, string message)
        {
            Write("INFO", where, message, null);
        }

        private static void Write(string level, string where, string message, Exception ex)
        {
            try
            {
                var folder = HostingEnvironment.MapPath("~/App_Data/Logs");
                if (string.IsNullOrEmpty(folder)) return;

                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder,
                    DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");

                var line = string.Format(CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}: {3}{4}",
                    DateTime.Now,
                    level,
                    string.IsNullOrEmpty(where) ? "-" : where,
                    message ?? string.Empty,
                    ex == null ? string.Empty : Environment.NewLine + ex);

                lock (SyncRoot)
                {
                    File.AppendAllText(path, line + Environment.NewLine);
                }
            }
            catch
            {
                // Logging must never take the application down.
            }
        }
    }
}
