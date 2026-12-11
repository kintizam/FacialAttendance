using System;
using System.Data;
using System.Web.UI.WebControls;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  Register.aspx.cs  —  Employee face registration
    // ═══════════════════════════════════════════════════════════════════════
    public partial class Register : System.Web.UI.Page
    {

        protected global::System.Web.UI.WebControls.DropDownList ddlEmployee;
        protected global::System.Web.UI.WebControls.HiddenField hfEmpCode;
        protected global::System.Web.UI.WebControls.HiddenField hfEmpName;
        protected global::System.Web.UI.WebControls.HiddenField hfFaceBase64;
        protected global::System.Web.UI.WebControls.Image imgFaceCrop;
        protected global::System.Web.UI.WebControls.Button btnSave;
       
        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                if (Session["LoginBranch"] == null)
                    Response.Redirect("Default.aspx");

                BindEmployeeDropDown();
            }
        }

        // ── Populate employee dropdown ───────────────────────────────────────
        // NOTE: If you have a separate Employee master table, modify
        //       DatabaseHelper.GetEmployeeList() to query it.
        private void BindEmployeeDropDown()
        {
            ddlEmployee.Items.Clear();
            ddlEmployee.Items.Add(new ListItem("-- Select Employee --", ""));

            // Try to get employees from existing registrations
            // or from a master employee table (adjust query in DatabaseHelper)
            try
            {
                var dt = DatabaseHelper.GetEmployeeList();
                foreach (DataRow row in dt.Rows)
                {
                    var code = row["employee_code"].ToString();
                    var name = row["employee_Name"].ToString();
                    if (!string.IsNullOrEmpty(code))
                    {
                        var item = new ListItem($"{name} ({code})", code);
                        item.Attributes["data-code"] = code;
                        ddlEmployee.Items.Add(item);
                    }
                }

                // If no employees in DB yet, add sample data so UI is usable
                if (ddlEmployee.Items.Count == 1)
                {
                    var samples = new[] {
                        ("EMP001","John Smith"),("EMP002","Jane Doe"),
                        ("EMP003","Ahmed Khan"),("EMP004","Sara Ali")
                    };
                    foreach (var (code, name) in samples)
                    {
                        var item = new ListItem($"{name} ({code})", code);
                        item.Attributes["data-code"] = code;
                        ddlEmployee.Items.Add(item);
                    }
                }
            }
            catch (Exception ex)
            {
                // Log; fallback to sample data
                System.Diagnostics.Trace.TraceError("BindDropDown error: " + ex.Message);
            }
        }

        // ── Save button ──────────────────────────────────────────────────────
        protected void btnSave_Click(object sender, EventArgs e)
        {
            try
            {
                string empCode   = hfEmpCode.Value?.Trim();
                string empName   = hfEmpName.Value?.Trim();
                string base64    = hfFaceBase64.Value?.Trim();

                if (string.IsNullOrEmpty(empCode))
                    throw new InvalidOperationException("No employee selected.");

                if (string.IsNullOrEmpty(base64))
                    throw new InvalidOperationException("No face detected. Please capture first.");

                // Decode base64 face JPEG
                byte[] imageData = Convert.FromBase64String(base64);

                // Resolve employee name from dropdown if not in hidden field
                if (string.IsNullOrEmpty(empName) && ddlEmployee.SelectedIndex > 0)
                    empName = ddlEmployee.SelectedItem.Text;

                // Insert into Emp_Registation
                DatabaseHelper.RegisterEmployee(empCode, empName ?? empCode, imageData);

                // Invalidate recognition cache so next check-in uses fresh data
                FaceRecognitionEngine.InvalidateCache();

                // Show the saved image in the server-side Image control
                imgFaceCrop.ImageUrl =
                    $"data:image/jpeg;base64,{base64}";
                imgFaceCrop.Visible = true;

                // Reset UI state
                btnSave.Enabled      = false;
                hfFaceBase64.Value   = "";

                // Feedback via JS (UpdatePanel-free approach)
                string script = "showStatus('✅ Employee registered successfully! Face template saved.','ok');";
                ClientScript.RegisterStartupScript(GetType(), "saved", script, true);
            }
            catch (Exception ex)
            {
                string msg = ex.Message.Replace("'", "\\'");
                ClientScript.RegisterStartupScript(GetType(), "errSave",
                    $"showStatus('❌ Error: {msg}','err');", true);
            }
        }
    }
}
