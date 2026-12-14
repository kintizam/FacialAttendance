using System;
using System.Configuration;
using System.Globalization;
using System.Web.Hosting;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  AppConfig.cs  —  Typed, crash-safe access to appSettings.
    //  A missing or malformed key always falls back to the documented default,
    //  so the application can never fail to start because of configuration.
    // ═══════════════════════════════════════════════════════════════════════
    public static class AppConfig
    {
        public static string GetString(string key, string fallback)
        {
            var value = ConfigurationManager.AppSettings[key];
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        public static int GetInt(string key, int fallback)
        {
            int value;
            return int.TryParse(ConfigurationManager.AppSettings[key],
                                NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : fallback;
        }

        public static double GetDouble(string key, double fallback)
        {
            double value;
            return double.TryParse(ConfigurationManager.AppSettings[key],
                                   NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value
                : fallback;
        }

        public static bool GetBool(string key, bool fallback)
        {
            bool value;
            return bool.TryParse(ConfigurationManager.AppSettings[key], out value) ? value : fallback;
        }

        /// <summary>Maps a virtual path ("~/App_Data/...") to a physical path.</summary>
        public static string MapPath(string virtualPath)
        {
            if (string.IsNullOrWhiteSpace(virtualPath)) return null;
            try
            {
                var mapped = HostingEnvironment.MapPath(virtualPath);
                if (!string.IsNullOrEmpty(mapped)) return mapped;
            }
            catch
            {
                // Not running inside a hosted ASP.NET request (tests/tools).
            }

            // Fallback for non-hosted callers: resolve relative to the
            // application base directory.
            if (virtualPath.StartsWith("~/", StringComparison.Ordinal))
            {
                var relative = virtualPath.Substring(2)
                    .Replace('/', System.IO.Path.DirectorySeparatorChar);
                return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, relative);
            }

            return null;
        }

        // ── Cascades (R7 / R9) ──────────────────────────────────────────────
        public static string HaarCascadePath =>
            GetString("HaarCascadePath", "~/App_Data/haarcascade_frontalface_default.xml");
        public static string EyeCascadePath =>
            GetString("EyeCascadePath", "~/App_Data/haarcascade_eye.xml");
        public static string EyeGlassesCascadePath =>
            GetString("EyeGlassesCascadePath", "~/App_Data/haarcascade_eye_tree_eyeglasses.xml");

        // ── Recognition (R8): LBPH distance, lower = closer ─────────────────
        public static double RecognitionThreshold => GetDouble("RecognitionThreshold", 70d);
        public static int RecognitionMinAgreePercent => GetInt("RecognitionMinAgreePercent", 60);
        public static double DuplicateFaceThreshold => GetDouble("DuplicateFaceThreshold", 60d);
        public static int RegisterSamplesRequired => GetInt("RegisterSamplesRequired", 8);

        // ── Faces (R7) ──────────────────────────────────────────────────────
        public static int MinFacePx => GetInt("MinFacePx", 110);
        public static double SecondFaceAreaRatio => GetDouble("SecondFaceAreaRatio", 0.5d);

        // ── Liveness (R9) ───────────────────────────────────────────────────
        public static string LivenessMode => GetString("LivenessMode", "Strict");
        public static bool LivenessStrict =>
            string.Equals(LivenessMode, "Strict", StringComparison.OrdinalIgnoreCase);
        public static int LivenessFps => GetInt("LivenessFps", 10);
        public static int LivenessCaptureMs => GetInt("LivenessCaptureMs", 3600);
        public static int LivenessCueMinMs => GetInt("LivenessCueMinMs", 1000);
        public static int LivenessCueMaxMs => GetInt("LivenessCueMaxMs", 1800);
        public static int LivenessBlinkWindowMs => GetInt("LivenessBlinkWindowMs", 1500);
        public static int ChallengeTtlSeconds => GetInt("ChallengeTtlSeconds", 20);
        public static double AntiSpoofMinScore => GetDouble("AntiSpoofMinScore", 0.80d);

        // ── Attendance (R10) ────────────────────────────────────────────────
        public static int MinMinutesBeforeCheckout => GetInt("MinMinutesBeforeCheckout", 30);

        // ── Login (R2) ──────────────────────────────────────────────────────
        public static int LoginMaxFailures => GetInt("LoginMaxFailures", 5);
        public static int LoginLockMinutes => GetInt("LoginLockMinutes", 10);
    }
}
