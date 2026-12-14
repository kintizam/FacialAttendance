using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web;
using System.Web.Script.Serialization;
using System.Web.SessionState;
using FacialAttendance.Data;
using FacialAttendance.Logic;
using FacialAttendance.Security;

namespace FacialAttendance.Handlers
{
    // ═══════════════════════════════════════════════════════════════════════
    //  FrameHandler.ashx
    //
    //  Routes (all POST, header X-FA-Request: 1):
    //    ?action=challenge          — logged-in: issue a single-use blink challenge
    //    ?action=detect             — ADMIN: detect one face for enrolment
    //    ?action=checkin            — logged-in: liveness + recognise + mark attendance
    //    ?action=checkout           — logged-in: liveness + recognise + mark check-out
    //
    //  Every business outcome is HTTP 200 with a JSON {success, code, message}.
    //  Transport/security failures use 400 / 401 / 403 / 500. Exception text is
    //  never returned to the browser.
    // ═══════════════════════════════════════════════════════════════════════
    public class FrameHandler : IHttpHandler, IRequiresSessionState
    {
        private const int MaxFrames = 60;
        private const int MaxFrameBytes = 300 * 1024;
        private const long MaxTotalBytes = 12L * 1024 * 1024;
        private const double MultipleFaceBurstShare = 0.20;
        private const double FaceSwapJumpRatio = 0.35;

        static FrameHandler()
        {
            if (!AppConfig.LivenessStrict)
            {
                Log.Warn("Startup",
                    "LivenessMode is Off — liveness is DISABLED. Development use only.");
            }
        }

        public bool IsReusable
        {
            get { return false; }
        }

        public void ProcessRequest(HttpContext ctx)
        {
            ctx.Response.ContentType = "application/json";
            ctx.Response.Cache.SetNoStore();
            ctx.Response.TrySkipIisCustomErrors = true;

            var action = (ctx.Request.QueryString["action"] ?? string.Empty).Trim().ToLowerInvariant();

            try
            {
                if (!string.Equals(ctx.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase))
                {
                    WriteJson(ctx, 400, false, "BAD_REQUEST", "POST is required.");
                    return;
                }

                // CSRF defence: a cross-site form cannot set this header.
                if (!string.Equals(ctx.Request.Headers["X-FA-Request"], "1", StringComparison.Ordinal))
                {
                    WriteJson(ctx, 400, false, "BAD_REQUEST", "Missing request header.");
                    return;
                }

                if (!Auth.IsAuthenticated)
                {
                    WriteJson(ctx, 401, false, "SESSION_EXPIRED",
                        "Your session has expired. Please sign in again.");
                    return;
                }

                switch (action)
                {
                    case "challenge":
                        HandleChallenge(ctx);
                        break;

                    case "detect":
                        if (!Auth.IsAdmin)
                        {
                            WriteJson(ctx, 403, false, "FORBIDDEN",
                                "Administrator access is required.");
                            return;
                        }
                        HandleDetect(ctx);
                        break;

                    case "checkin":
                        HandleAttendance(ctx, true);
                        break;

                    case "checkout":
                        HandleAttendance(ctx, false);
                        break;

                    default:
                        WriteJson(ctx, 400, false, "BAD_REQUEST", "Unknown action.");
                        break;
                }
            }
            catch (Exception ex)
            {
                Log.Error("FrameHandler." + (action.Length == 0 ? "unknown" : action), ex);
                WriteJson(ctx, 500, false, "SERVER_ERROR", "Server error. Please try again.");
            }
        }

        // ── challenge (R9.1) ─────────────────────────────────────────────────
        private static void HandleChallenge(HttpContext ctx)
        {
            var lockSeconds = LivenessChallenge.GetLockRemainingSeconds(ctx.Session);
            if (lockSeconds > 0)
            {
                WriteJson(ctx, 200, false, "LIVENESS_FAILED",
                    "Too many failed liveness checks. Please wait " + lockSeconds +
                    " seconds and try again. Please contact an administrator if the problem continues.",
                    new { retryAfter = lockSeconds });
                return;
            }

            var kind = (ctx.Request.QueryString["kind"] ?? string.Empty).Trim().ToLowerInvariant();
            if (kind.Length == 0) kind = "checkin";
            if (kind != "checkin" && kind != "checkout")
            {
                WriteJson(ctx, 400, false, "BAD_REQUEST", "Unknown challenge kind.");
                return;
            }

            var state = LivenessChallenge.Issue(ctx.Session, kind);
            if (state == null)
            {
                WriteJson(ctx, 400, false, "BAD_REQUEST", "A session is required.");
                return;
            }

            WriteJson(ctx, 200, true, "OK", "Challenge issued.", new
            {
                id = state.Id,
                cueMs = state.CueMs,
                captureMs = state.CaptureMs,
                fps = state.Fps
            });
        }

        // ── detect (enrolment) ───────────────────────────────────────────────
        private static void HandleDetect(HttpContext ctx)
        {
            var frame = ReadBody(ctx);
            if (frame == null)
            {
                WriteJson(ctx, 400, false, "BAD_REQUEST", "Empty request body.");
                return;
            }

            var faces = FaceRecognitionEngine.DetectFaces(frame, ctx);
            if (faces == null || faces.Count == 0)
            {
                WriteJson(ctx, 200, false, "NO_FACE",
                    "No face detected. Please adjust lighting or position.");
                return;
            }

            var rects = faces.Select(f => f.Rect).ToList();
            Rectangle primary;
            var selection = FaceSelector.PickPrimary(
                rects, AppConfig.MinFacePx, AppConfig.SecondFaceAreaRatio, out primary);

            switch (selection)
            {
                case FaceSelectionStatus.NoFace:
                    WriteJson(ctx, 200, false, "NO_FACE",
                        "No face detected. Please adjust lighting or position.");
                    return;

                case FaceSelectionStatus.TooSmall:
                    WriteJson(ctx, 200, false, "FACE_TOO_SMALL",
                        "Move closer to the camera.");
                    return;

                case FaceSelectionStatus.MultipleFaces:
                    WriteJson(ctx, 200, false, "MULTIPLE_FACES",
                        "More than one person detected. Only one person may face the camera.");
                    return;
            }

            // DetectFaces returns rectangles ordered largest-first, so the
            // unreachable fallback is still the primary face, never a stray one.
            var face = faces.FirstOrDefault(f => f.Rect.Equals(primary)) ?? faces.First();

            if (face.Sharpness < 60)
            {
                WriteJson(ctx, 200, false, "LOW_QUALITY",
                    "Image is too blurry. Hold still and try again.",
                    new { quality = QualityOf(face), hint = "blurry" });
                return;
            }

            if (face.Brightness < 60)
            {
                WriteJson(ctx, 200, false, "LOW_QUALITY",
                    "The image is too dark. Improve the lighting.",
                    new { quality = QualityOf(face), hint = "dark" });
                return;
            }

            if (face.Brightness > 200)
            {
                WriteJson(ctx, 200, false, "LOW_QUALITY",
                    "The image is too bright. Reduce glare or backlight.",
                    new { quality = QualityOf(face), hint = "bright" });
                return;
            }

            WriteJson(ctx, 200, true, "OK", "Face detected.",
                new
                {
                    faceBase64 = Convert.ToBase64String(face.GrayFaceJpeg),
                    rect = new
                    {
                        x = face.Rect.X,
                        y = face.Rect.Y,
                        width = face.Rect.Width,
                        height = face.Rect.Height
                    },
                    quality = QualityOf(face)
                });
        }

        private static object QualityOf(FaceDetection quality)
        {
            return new
            {
                faceWidth = quality.Rect.Width,
                sharpness = Math.Round(quality.Sharpness, 1),
                brightness = Math.Round(quality.Brightness, 1)
            };
        }

        // ── checkin / checkout (R9 / R10) ────────────────────────────────────
        private static void HandleAttendance(HttpContext ctx, bool isCheckIn)
        {
            var action = isCheckIn ? "checkin" : "checkout";
            var ip = ctx.Request.UserHostAddress;

            // 1. Single-use challenge.
            LivenessChallengeState challenge;
            if (!LivenessChallenge.TryConsume(ctx.Session, ctx.Request.Form["challengeId"], out challenge))
            {
                Audit(ctx, action, null, "CHALLENGE_INVALID", null, null, null, 0, ip);
                WriteJson(ctx, 200, false, "CHALLENGE_INVALID",
                    "The liveness challenge has expired or was already used. Please scan again.");
                return;
            }

            // 2. Parse the multipart burst.
            List<byte[]> frames;
            List<int> times;
            string parseError;
            if (!ReadBurst(ctx, out frames, out times, out parseError))
            {
                WriteJson(ctx, 400, false, "BAD_REQUEST", parseError);
                return;
            }

            // 3. Per-frame detection and primary-face selection.
            var analyses = FaceRecognitionEngine.AnalyzeFrames(frames, times);
            var maxFaces = analyses.Count == 0 ? 0 : analyses.Max(a => a.FaceCount);

            var multiple = analyses.Count(a => a.Selection == FaceSelectionStatus.MultipleFaces);
            var multipleThreshold = Math.Max(1,
                (int)Math.Ceiling(analyses.Count * MultipleFaceBurstShare));
            if (analyses.Count > 0 && multiple >= multipleThreshold)
            {
                Audit(ctx, action, null, "MULTIPLE_FACES", null, null, null,
                    maxFaces, ip);
                WriteJson(ctx, 200, false, "MULTIPLE_FACES",
                    "More than one person detected. Only one person may face the camera.");
                return;
            }

            var okFrames = analyses
                .Where(a => a.Selection == FaceSelectionStatus.Ok)
                .ToList();

            if (okFrames.Count == 0)
            {
                Audit(ctx, action, null, "NO_FACE", null, null, null, maxFaces, ip);
                WriteJson(ctx, 200, false, "NO_FACE",
                    "No face detected. Face the camera and try again.");
                return;
            }

            // Someone stepping in/out makes the primary rectangle jump.
            if (HasFaceSwap(okFrames))
            {
                Audit(ctx, action, null, "FACE_SWAPPED", null, null, null,
                    maxFaces, ip);
                WriteJson(ctx, 200, false, "FACE_SWAPPED",
                    "Please keep still and ensure only one person is in front of the camera.");
                return;
            }

            // 4. Liveness (skipped only in the development Off mode).
            var livenessOk = true;
            if (AppConfig.LivenessStrict)
            {
                var liveness = FaceRecognitionEngine.EvaluateLiveness(
                    analyses, challenge.CueMs, challenge.CaptureMs, AppConfig.LivenessBlinkWindowMs);
                livenessOk = liveness.Passed;

                if (!livenessOk)
                {
                    LivenessChallenge.RegisterFailure(ctx.Session);
                    var lockSeconds = LivenessChallenge.GetLockRemainingSeconds(ctx.Session);

                    Audit(ctx, action, null, "LIVENESS_FAILED", null, null, false,
                        maxFaces, ip);

                    var message = "Liveness check failed. Face the camera, keep still, " +
                                  "and blink once when the circle turns green.";
                    if (lockSeconds > 0)
                        message += " Too many failed attempts — please wait " + lockSeconds +
                                   " seconds. Please contact an administrator if the problem continues.";

                    WriteJson(ctx, 200, false, "LIVENESS_FAILED", message,
                        lockSeconds > 0 ? new { retryAfter = lockSeconds } : null);
                    return;
                }
            }

            // 5. Multi-frame recognition voting on the sharpest frames.
            var bestCrops = okFrames
                .OrderByDescending(a => a.Sharpness)
                .Take(12)
                .Select(a => a.CropJpeg)
                .ToList();

            var match = FaceRecognitionEngine.Identify(bestCrops);
            if (match == null || !match.Accepted)
            {
                var code = match == null ? "NOT_RECOGNISED" : match.Code;
                var message = MessageFor(code);

                Audit(ctx, action, match == null ? null : match.EmployeeCode, code,
                    match == null ? (double?)null : match.MedianDistance,
                    match == null ? (int?)null : match.VotePercent, livenessOk,
                    maxFaces, ip);

                WriteJson(ctx, 200, false, code, message);
                return;
            }

            // 6. Branch policy (owner-confirmed): an employee may only be
            //    recognised at a kiosk whose session branch matches the
            //    employee's home branch. Unknown branch assignments are denied.
            string homeBranch;
            if (!FaceTemplateRepository.TryGetEmployeeBranch(match.EmployeeCode, out homeBranch) ||
                !BranchPolicy.Matches(homeBranch, Auth.BranchCode))
            {
                Audit(ctx, action, match.EmployeeCode, "WRONG_BRANCH",
                    match.MedianDistance, match.VotePercent, livenessOk, maxFaces, ip);
                WriteJson(ctx, 200, false, "WRONG_BRANCH",
                    "This employee is not assigned to this branch. Please contact HR.");
                return;
            }

            // 7. Business rules and the write.
            var now = DateTime.Now;
            var result = isCheckIn
                ? AttendanceRepository.TryCheckIn(match.EmployeeCode, Auth.BranchCode, now)
                : AttendanceRepository.TryCheckOut(match.EmployeeCode, Auth.BranchCode, now);

            Audit(ctx, action, match.EmployeeCode, result.Code, match.MedianDistance,
                match.VotePercent, livenessOk, maxFaces, ip);

            if (result.Success)
                LivenessChallenge.ResetFailures(ctx.Session);

            var sharpest = okFrames.OrderByDescending(a => a.Sharpness).FirstOrDefault();

            WriteJson(ctx, 200, result.Success, result.Code, result.Message, new
            {
                acted = result.Success,
                employeeCode = result.EmployeeCode,
                employeeName = result.EmployeeName,
                timeIn = result.TimeIn,
                timeOut = result.TimeOut,
                confidence = Math.Round(match.MedianDistance, 1),
                rect = sharpest == null ? null : new
                {
                    x = sharpest.Rect.X,
                    y = sharpest.Rect.Y,
                    width = sharpest.Rect.Width,
                    height = sharpest.Rect.Height
                }
            });
        }

        private static string MessageFor(string code)
        {
            switch (code)
            {
                case "NO_TEMPLATES":
                    return "No face templates are registered yet. Please contact HR.";
                case "AMBIGUOUS_IDENTITY":
                    return "The match was ambiguous. Please look straight at the camera and try again.";
                default:
                    return "Face not recognised. Please register first or contact HR.";
            }
        }

        private static bool HasFaceSwap(IList<FrameAnalysis> frames)
        {
            FrameAnalysis previous = null;
            foreach (var frame in frames)
            {
                if (previous != null)
                {
                    var dx = (frame.Rect.X + frame.Rect.Width / 2.0) -
                             (previous.Rect.X + previous.Rect.Width / 2.0);
                    var dy = (frame.Rect.Y + frame.Rect.Height / 2.0) -
                             (previous.Rect.Y + previous.Rect.Height / 2.0);
                    var distance = Math.Sqrt(dx * dx + dy * dy);
                    var width = Math.Max(1, previous.Rect.Width);
                    if (distance > FaceSwapJumpRatio * width) return true;
                }
                previous = frame;
            }
            return false;
        }

        // ── helpers ──────────────────────────────────────────────────────────
        private static byte[] ReadBody(HttpContext ctx)
        {
            using (var ms = new MemoryStream())
            {
                ctx.Request.InputStream.CopyTo(ms);
                var bytes = ms.ToArray();
                return bytes.Length < 100 ? null : bytes;
            }
        }

        private static bool ReadBurst(HttpContext ctx, out List<byte[]> frames,
                                      out List<int> times, out string error)
        {
            frames = new List<byte[]>();
            times = new List<int>();
            error = null;

            var files = ctx.Request.Files;
            if (files == null || files.Count == 0)
            {
                error = "No frames were uploaded.";
                return false;
            }

            if (files.Count > MaxFrames)
            {
                error = "Too many frames were uploaded.";
                return false;
            }

            var byIndex = new SortedDictionary<int, HttpPostedFile>();
            long total = 0;

            foreach (var key in files.AllKeys)
            {
                if (key == null || !key.StartsWith("f", StringComparison.Ordinal)) continue;

                int index;
                if (!int.TryParse(key.Substring(1), out index) || index < 0 || index >= MaxFrames)
                    continue;

                var file = files[key];
                if (file == null || file.ContentLength <= 0) continue;

                if (file.ContentLength > MaxFrameBytes)
                {
                    error = "One or more frames are too large.";
                    return false;
                }

                total += file.ContentLength;
                byIndex[index] = file;
            }

            if (byIndex.Count == 0)
            {
                error = "No frames were uploaded.";
                return false;
            }

            if (total > MaxTotalBytes)
            {
                error = "The uploaded burst is too large.";
                return false;
            }

            foreach (var pair in byIndex)
            {
                using (var input = pair.Value.InputStream)
                using (var ms = new MemoryStream())
                {
                    input.CopyTo(ms);
                    var bytes = ms.ToArray();
                    if (bytes.Length == 0) continue;
                    frames.Add(bytes);
                }
            }

            if (frames.Count == 0)
            {
                error = "No frames were uploaded.";
                return false;
            }

            var timesJson = (ctx.Request.Form["times"] ?? string.Empty).Trim();
            List<int> parsed = null;
            if (timesJson.Length > 0)
            {
                try
                {
                    parsed = new JavaScriptSerializer { MaxJsonLength = 1_000_000 }
                        .Deserialize<List<int>>(timesJson);
                }
                catch (Exception)
                {
                    parsed = null;
                }
            }

            if (parsed == null || parsed.Count != frames.Count)
            {
                error = "The capture timing is invalid.";
                return false;
            }

            times = parsed;
            return true;
        }

        private static void Audit(HttpContext ctx, string action, string empCode,
                                  string resultCode, double? distance, int? votePercent,
                                  bool? livenessOk, int? faces, string ip)
        {
            ScanLogRepository.TryLog(action, Auth.UserId, Auth.BranchCode, empCode,
                resultCode, distance, votePercent, livenessOk, faces, ip);
        }

        private static void WriteJson(HttpContext ctx, int status, bool success,
                                      string code, string message, object extra = null)
        {
            ctx.Response.StatusCode = status;
            ctx.Response.ContentType = "application/json";
            ctx.Response.Cache.SetNoStore();

            var payload = new Dictionary<string, object>
            {
                { "success", success },
                { "code", code },
                { "message", message }
            };

            if (extra != null)
            {
                var props = extra.GetType().GetProperties();
                foreach (var prop in props)
                {
                    payload[prop.Name] = prop.GetValue(extra, null);
                }
            }

            var jss = new JavaScriptSerializer { MaxJsonLength = 10_000_000 };
            ctx.Response.Write(jss.Serialize(payload));
        }
    }
}
