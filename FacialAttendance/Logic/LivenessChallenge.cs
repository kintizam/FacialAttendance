using System;
using System.Security.Cryptography;
using System.Web.SessionState;
using FacialAttendance.Security;

namespace FacialAttendance.Logic
{
    public sealed class LivenessChallengeState
    {
        public string Id { get; set; }
        public string Kind { get; set; }
        public int CueMs { get; set; }
        public int CaptureMs { get; set; }
        public int Fps { get; set; }
        public DateTime ExpiresUtc { get; set; }
        public bool Used { get; set; }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  LivenessChallenge.cs  —  Session-bound, single-use blink challenge.
    //  The random cue is revealed only when the attempt starts, so a
    //  pre-recorded blink video cannot be prepared in advance.
    // ═══════════════════════════════════════════════════════════════════════
    public static class LivenessChallenge
    {
        public const int FailuresBeforeLock = 3;
        public const int LockSeconds = 30;

        public static LivenessChallengeState Issue(HttpSessionState session, string kind)
        {
            if (session == null) return null;

            var min = Math.Max(100, AppConfig.LivenessCueMinMs);
            var max = Math.Max(min, AppConfig.LivenessCueMaxMs);
            var range = max - min + 1;

            var state = new LivenessChallengeState
            {
                Id = Guid.NewGuid().ToString("N"),
                Kind = string.IsNullOrEmpty(kind) ? "checkin" : kind,
                CueMs = min + (int)(RandomUInt32() % (uint)range),
                CaptureMs = Math.Max(1000, AppConfig.LivenessCaptureMs),
                Fps = Math.Max(1, AppConfig.LivenessFps),
                ExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(5, AppConfig.ChallengeTtlSeconds)),
                Used = false
            };

            session[SessionKeys.LivenessChallenge] = state;
            return state;
        }

        /// <summary>Consumes the challenge: pass or fail, it can never be
        /// reused. Returns false for unknown, expired, used or mismatched ids.</summary>
        public static bool TryConsume(HttpSessionState session, string id,
                                      out LivenessChallengeState state)
        {
            state = null;
            if (session == null || string.IsNullOrEmpty(id)) return false;

            var current = session[SessionKeys.LivenessChallenge] as LivenessChallengeState;
            if (current == null) return false;
            if (current.Used) return false;
            if (current.ExpiresUtc <= DateTime.UtcNow) return false;
            if (!string.Equals(current.Id, id, StringComparison.Ordinal)) return false;

            current.Used = true;
            session[SessionKeys.LivenessChallenge] = current;
            state = current;
            return true;
        }

        // ── Consecutive-failure throttle (3 failures → 30 s) ───────────────
        public static int GetLockRemainingSeconds(HttpSessionState session)
        {
            if (session == null) return 0;

            var until = session[SessionKeys.LivenessLockUntil];
            if (!(until is DateTime)) return 0;

            var remaining = ((DateTime)until - DateTime.UtcNow).TotalSeconds;
            return remaining > 0 ? (int)Math.Ceiling(remaining) : 0;
        }

        public static void RegisterFailure(HttpSessionState session)
        {
            if (session == null) return;

            var failures = session[SessionKeys.LivenessFailures];
            var count = (failures is int ? (int)failures : 0) + 1;

            if (count >= FailuresBeforeLock)
            {
                session[SessionKeys.LivenessFailures] = 0;
                session[SessionKeys.LivenessLockUntil] = DateTime.UtcNow.AddSeconds(LockSeconds);
                return;
            }

            session[SessionKeys.LivenessFailures] = count;
        }

        public static void ResetFailures(HttpSessionState session)
        {
            if (session == null) return;
            session[SessionKeys.LivenessFailures] = 0;
            session[SessionKeys.LivenessLockUntil] = null;
        }

        private static uint RandomUInt32()
        {
            var bytes = new byte[4];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(bytes);
            }
            return BitConverter.ToUInt32(bytes, 0);
        }
    }
}
