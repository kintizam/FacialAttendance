using System;
using System.IO;
using System.Web;
using System.Web.Script.Serialization;

namespace FacialAttendance.Handlers
{
    // ═══════════════════════════════════════════════════════════════════════
    //  FrameHandler.ashx
    //
    //  Routes:
    //    POST ?action=detect    — Registration: detect face, return crop JPEG
    //    POST ?action=checkin   — Attendance: recognise + check-in
    //    POST ?action=checkout  — Attendance: recognise + check-out
    //
    //  Body: raw JPEG bytes (sent from JS canvas.toBlob / fetch)
    // ═══════════════════════════════════════════════════════════════════════
    public class FrameHandler : IHttpHandler
    {
        public bool IsReusable => false;

        public void ProcessRequest(HttpContext ctx)
        {
            ctx.Response.ContentType = "application/json";
            ctx.Response.Cache.SetNoStore();

            var jss    = new JavaScriptSerializer { MaxJsonLength = 10_000_000 };
            var action = ctx.Request.QueryString["action"] ?? "";

            try
            {
                // Read raw JPEG frame from POST body
                byte[] frameBytes;
                using (var ms = new MemoryStream())
                {
                    ctx.Request.InputStream.CopyTo(ms);
                    frameBytes = ms.ToArray();
                }

                if (frameBytes.Length < 100)
                {
                    WriteError(ctx, "Empty frame received.");
                    return;
                }

                switch (action.ToLower())
                {
                    case "detect":
                        HandleDetect(ctx, frameBytes, jss);
                        break;

                    case "checkin":
                        HandleAttendance(ctx, frameBytes, jss, isCheckIn: true);
                        break;

                    case "checkout":
                        HandleAttendance(ctx, frameBytes, jss, isCheckIn: false);
                        break;

                    default:
                        WriteError(ctx, $"Unknown action: '{action}'");
                        break;
                }
            }
            catch (Exception ex)
            {
                WriteError(ctx, "Server error: " + ex.Message);
            }
        }

        // ── detect ───────────────────────────────────────────────────────────
        // Used by Register.aspx — detect face crop and return it as base64 JPEG.
        private static void HandleDetect(HttpContext ctx, byte[] frame,
                                         JavaScriptSerializer jss)
        {
            var faces = FaceRecognitionEngine.DetectFaces(frame, ctx);

            if (faces.Count == 0)
            {
                ctx.Response.Write(jss.Serialize(new
                {
                    success = false,
                    message = "No face detected. Please adjust lighting or position."
                }));
                return;
            }

            // Return the first (largest) detected face
            var (grayJpeg, rect) = faces[0];
            ctx.Response.Write(jss.Serialize(new
            {
                success      = true,
                message      = $"Face detected at ({rect.X},{rect.Y}) size {rect.Width}×{rect.Height}",
                faceBase64   = Convert.ToBase64String(grayJpeg),
                rect         = new { rect.X, rect.Y, rect.Width, rect.Height }
            }));
        }

        // ── checkin / checkout ───────────────────────────────────────────────
        private static void HandleAttendance(HttpContext ctx, byte[] frame,
                                              JavaScriptSerializer jss, bool isCheckIn)
        {
            var faces = FaceRecognitionEngine.DetectFaces(frame, ctx);

            if (faces.Count == 0)
            {
                ctx.Response.Write(jss.Serialize(new
                {
                    success = false,
                    message = "No face detected in frame."
                }));
                return;
            }

            var (grayJpeg, _) = faces[0];
            var (empCode, confidence) = FaceRecognitionEngine.Recognize(grayJpeg, ctx);

            if (empCode == null)
            {
                ctx.Response.Write(jss.Serialize(new
                {
                    success    = false,
                    message    = $"Face not recognised (confidence {confidence:F1}). Not in database.",
                    confidence
                }));
                return;
            }

            bool acted;
            string verb;

            if (isCheckIn)
            {
                acted = DatabaseHelper.CheckIn(empCode);
                verb  = acted ? "Checked IN" : "Already checked in today — skipped";
            }
            else
            {
                acted = DatabaseHelper.CheckOut(empCode);
                verb  = acted ? "Checked OUT" : "Already checked out or no check-in found — skipped";
            }

            ctx.Response.Write(jss.Serialize(new
            {
                success      = true,
                acted,
                employeeCode = empCode,
                message      = $"[{DateTime.Now:HH:mm:ss}] {verb}: {empCode} (conf {confidence:F1})",
                confidence,
                timestamp    = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            }));
        }

        private static void WriteError(HttpContext ctx, string msg) =>
            ctx.Response.Write(
                new JavaScriptSerializer().Serialize(new { success = false, message = msg }));
    }
}
