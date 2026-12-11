using System;

using System.Web.Script.Serialization;
using System.Web.UI;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  CheckIn.aspx.cs
    //  Most logic is in FrameHandler.ashx (async AJAX path).
    //  This code-behind handles page lifecycle + check-in list data endpoint.
    // ═══════════════════════════════════════════════════════════════════════
    public partial class CheckIn : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {

            if (!IsPostBack)
            {
                if (Session["LoginBranch"] == null)
                    Response.Redirect("Default.aspx");

                
            }


            // ── AJAX endpoint: ?getlist=1 returns today's check-ins as JSON ──
            if (Request.QueryString["getlist"] == "1")
            {
                Response.ContentType = "application/json";
                Response.Cache.SetNoStore();

                var jss = new JavaScriptSerializer();
                var records = DatabaseHelper.GetTodayCheckIns();

                // Build a simple anonymous list for JSON serialisation
                var items = new System.Collections.Generic.List<object>();
                foreach (var r in records)
                {
                    items.Add(new
                    {
                        name = r.EmployeeName,
                        timeIn = r.TimeIn
                        // timeIn = r.TimeIn.HasValue
                        //             ? DateTime.Today.Add(r.TimeIn.Value).ToString("hh:mm tt")
                        //             : "--"
                    });
                }

                Response.Write(jss.Serialize(items));
                Response.End();
                return;
            }

            // ── Normal page load ─────────────────────────────────────────────
            if (!IsPostBack)
            {
                // Pre-warm the recognizer on a background thread to reduce first-scan latency
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    try { DatabaseHelper.GetAllFaceRecords(); }
                    catch { /* no registrations yet */ }
                });
            }
        }
    }
}
