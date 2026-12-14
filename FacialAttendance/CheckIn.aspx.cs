using System;
using System.Collections.Generic;
using System.Web;
using System.Web.Script.Serialization;
using FacialAttendance.Data;
using FacialAttendance.Security;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  CheckIn.aspx.cs
    //  Most logic lives in FrameHandler.ashx (AJAX). This page handles the
    //  lifecycle and the today's-check-ins JSON endpoint.
    // ═══════════════════════════════════════════════════════════════════════
    public partial class CheckIn : SecurePage
    {
        protected override void OnUnauthenticated()
        {
            if (string.Equals(Request.QueryString["getlist"], "1", StringComparison.Ordinal))
            {
                WriteSessionExpiredJson();
                return;
            }
            base.OnUnauthenticated();
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            if (SkipPageRender) return;

            // ── AJAX endpoint: ?getlist=1 returns today's check-ins as JSON ──
            if (string.Equals(Request.QueryString["getlist"], "1", StringComparison.Ordinal))
            {
                WriteCheckinList();
                return;
            }

            if (!IsPostBack)
            {
                // Build the recognizer up front; Warmup swallows "no templates".
                FaceRecognitionEngine.Warmup();
            }
        }

        private void WriteCheckinList()
        {
            SkipPageRender = true;
            Response.ContentType = "application/json";
            Response.Cache.SetNoStore();

            var jss = new JavaScriptSerializer { MaxJsonLength = 10_000_000 };
            var items = new List<object>();

            try
            {
                var records = AttendanceRepository.GetTodayCheckIns(Auth.BranchCode);
                foreach (var r in records)
                {
                    items.Add(new
                    {
                        name = string.IsNullOrEmpty(r.EmployeeName) ? r.EmployeeCode : r.EmployeeName,
                        code = r.EmployeeCode,
                        timeIn = r.TimeIn
                    });
                }
                Response.Write(jss.Serialize(items));
            }
            catch (Exception ex)
            {
                Log.Error("CheckIn.WriteCheckinList", ex);
                Response.StatusCode = 500;
                Response.Write(jss.Serialize(new
                {
                    success = false,
                    code = "SERVER_ERROR",
                    message = "Server error. Please try again."
                }));
            }
        }

        private void WriteSessionExpiredJson()
        {
            SkipPageRender = true;
            Response.StatusCode = 401;
            Response.ContentType = "application/json";
            Response.Cache.SetNoStore();
            Response.Write(new JavaScriptSerializer().Serialize(new
            {
                success = false,
                code = "SESSION_EXPIRED",
                message = "Your session has expired. Please sign in again."
            }));
        }
    }
}
