using System;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Runtime.Caching;
using System.Web;
using System.Web.SessionState;

namespace FacialAttendance.Security
{
    /// <summary>Session keys. The first two keep their historic names.</summary>
    public static class SessionKeys
    {
        public const string UserId = "LoggedUser";
        public const string BranchCode = "LoginBranch";
        public const string Role = "Role";
        public const string LivenessChallenge = "LivenessChallenge";
        public const string LivenessFailures = "LivenessFailures";
        public const string LivenessLockUntil = "LivenessLockUntil";
    }

    /// <summary>Hard-coded roles (R3).</summary>
    public static class Roles
    {
        public const string Admin = "ADMIN";
        public const string User = "USER";

        private static readonly System.Collections.Generic.HashSet<string> AdminIds =
            new System.Collections.Generic.HashSet<string>(
                new[] { "FayyazAB", "Kashif" }, StringComparer.OrdinalIgnoreCase);

        public static string ForUser(string userId)
        {
            return AdminIds.Contains((userId ?? string.Empty).Trim()) ? Admin : User;
        }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  Auth.cs  —  Identity, role and login helpers.
    //  Nothing outside this class reads identity session keys directly.
    // ═══════════════════════════════════════════════════════════════════════
    public static class Auth
    {
        public const string InvalidCredentialsMessage = "Invalid User ID or Password.";
        public const string ServiceUnavailableMessage =
            "The service is temporarily unavailable. Please try again or contact IT Support.";
        public const string MissingFieldsMessage = "Please enter your User ID and password.";

        private const string CachePrefix = "loginfail:";
        private static readonly object ThrottleLock = new object();

        private sealed class LoginAttempt
        {
            public int Failures;
            public DateTime LockedUntilUtc = DateTime.MinValue;
        }

        // ── Current identity ────────────────────────────────────────────────
        public static string UserId
        {
            get
            {
                var session = CurrentSession;
                if (session == null) return null;
                var value = session[SessionKeys.UserId] as string;
                return value == null ? null : value.Trim();
            }
        }

        public static string BranchCode
        {
            get
            {
                var session = CurrentSession;
                if (session == null) return null;
                var value = session[SessionKeys.BranchCode] as string;
                return value == null ? null : value.Trim();
            }
        }

        public static string Role
        {
            get
            {
                var session = CurrentSession;
                if (session == null) return null;
                return session[SessionKeys.Role] as string;
            }
        }

        public static bool IsAuthenticated
        {
            get { return !string.IsNullOrEmpty(UserId); }
        }

        public static bool IsAdmin
        {
            get { return string.Equals(Role, Roles.Admin, StringComparison.Ordinal); }
        }

        // ── Session lifecycle ───────────────────────────────────────────────
        public static void SignIn(string userId, string branchCode)
        {
            var session = CurrentSession;
            if (session == null) return;

            session.Clear();
            session[SessionKeys.UserId] = (userId ?? string.Empty).Trim();
            session[SessionKeys.BranchCode] = (branchCode ?? string.Empty).Trim();
            session[SessionKeys.Role] = Roles.ForUser(userId);
        }

        public static void SignOut()
        {
            var session = CurrentSession;
            if (session == null) return;
            try
            {
                session.Clear();
                session.Abandon();
            }
            catch
            {
                // Session may already be gone.
            }
        }

        // ── Login (R2) ──────────────────────────────────────────────────────
        /// <summary>
        /// Authenticates against Users. Passwords are compared in C# with an
        /// ordinal (case-sensitive) comparison so the column collation cannot
        /// change the result. Never reveals whether the user exists.
        /// </summary>
        public static bool TryLogin(string userId, string password,
                                    out string branchCode, out string error)
        {
            string canonicalUserId;
            return TryLogin(userId, password, out canonicalUserId, out branchCode, out error);
        }

        public static bool TryLogin(string userId, string password,
                                    out string canonicalUserId,
                                    out string branchCode,
                                    out string error)
        {
            canonicalUserId = null;
            branchCode = null;
            error = null;

            var user = (userId ?? string.Empty).Trim();
            if (user.Length == 0 || string.IsNullOrEmpty(password))
            {
                error = InvalidCredentialsMessage;
                return false;
            }

            var key = ThrottleKey(user);
            DateTime lockedUntil;
            if (IsLockedOut(key, out lockedUntil))
            {
                var minutes = Math.Max(1, (int)Math.Ceiling((lockedUntil - DateTime.UtcNow).TotalMinutes));
                error = string.Format(CultureInfo.InvariantCulture,
                    "Too many failed attempts. Try again in {0} minute{1}.", minutes, minutes == 1 ? "" : "s");
                return false;
            }

            try
            {
                const string sql =
                    "SELECT UserId, [Password], Branch_Code FROM Users WHERE UserId = @u";

                using (var conn = DatabaseHelper.OpenConnection())
                using (var cmd = new SqlCommand(sql, conn))
                {
                    cmd.CommandTimeout = 15;
                    var p = cmd.Parameters.Add("@u", SqlDbType.NVarChar, 50);
                    p.Value = user;

                    using (var rdr = cmd.ExecuteReader())
                    {
                        if (!rdr.Read())
                        {
                            RegisterFailure(key);
                            error = InvalidCredentialsMessage;
                            return false;
                        }

                        var dbUserId = rdr.IsDBNull(0) ? string.Empty : rdr.GetString(0).Trim();
                        var dbPassword = rdr.IsDBNull(1) ? string.Empty : rdr.GetString(1);
                        var dbBranch = rdr.IsDBNull(2) ? string.Empty : rdr.GetString(2).Trim();

                        // Exactly one row is expected; more than one is treated as a failure.
                        if (rdr.Read() || dbUserId.Length == 0)
                        {
                            Log.Warn("Auth.TryLogin", "Users lookup returned multiple rows for a user id.");
                            RegisterFailure(key);
                            error = InvalidCredentialsMessage;
                            return false;
                        }

                        if (!string.Equals(dbPassword.Trim(), password, StringComparison.Ordinal))
                        {
                            RegisterFailure(key);
                            error = InvalidCredentialsMessage;
                            return false;
                        }

                        ClearFailures(key);
                        canonicalUserId = dbUserId;
                        branchCode = dbBranch;
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Auth.TryLogin", ex);
                error = ServiceUnavailableMessage;
                return false;
            }
        }

        // ── Throttle (R2.5) ─────────────────────────────────────────────────
        private static string ThrottleKey(string userId)
        {
            var context = HttpContext.Current;
            var ip = context == null || context.Request == null
                ? "unknown"
                : (context.Request.UserHostAddress ?? "unknown");
            return CachePrefix + userId.ToLowerInvariant() + "|" + ip;
        }

        private static bool IsLockedOut(string key, out DateTime lockedUntilUtc)
        {
            lockedUntilUtc = DateTime.MinValue;
            lock (ThrottleLock)
            {
                var attempt = MemoryCache.Default.Get(key) as LoginAttempt;
                if (attempt == null) return false;

                if (attempt.LockedUntilUtc > DateTime.UtcNow)
                {
                    lockedUntilUtc = attempt.LockedUntilUtc;
                    return true;
                }

                // An expired lock starts a fresh window.
                if (attempt.LockedUntilUtc != DateTime.MinValue)
                {
                    MemoryCache.Default.Remove(key);
                }
                return false;
            }
        }

        private static void RegisterFailure(string key)
        {
            var max = Math.Max(1, AppConfig.LoginMaxFailures);
            var lockMinutes = Math.Max(1, AppConfig.LoginLockMinutes);

            lock (ThrottleLock)
            {
                var attempt = MemoryCache.Default.Get(key) as LoginAttempt;
                if (attempt == null) attempt = new LoginAttempt();

                attempt.Failures++;
                if (attempt.Failures >= max)
                {
                    attempt.LockedUntilUtc = DateTime.UtcNow.AddMinutes(lockMinutes);
                }

                var policy = new CacheItemPolicy
                {
                    AbsoluteExpiration = DateTimeOffset.UtcNow.AddMinutes(Math.Max(30, lockMinutes * 3))
                };
                MemoryCache.Default.Set(key, attempt, policy);
            }
        }

        private static void ClearFailures(string key)
        {
            lock (ThrottleLock)
            {
                MemoryCache.Default.Remove(key);
            }
        }

        private static HttpSessionState CurrentSession
        {
            get
            {
                var context = HttpContext.Current;
                return context == null ? null : context.Session;
            }
        }
    }
}
