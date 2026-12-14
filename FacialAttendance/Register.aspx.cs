using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;
using System.Web.UI.WebControls;
using FacialAttendance.Data;
using FacialAttendance.Security;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  Register.aspx.cs  —  Employee face registration (ADMIN only)
    //  Guided multi-sample enrolment with quality and duplicate guards.
    // ═══════════════════════════════════════════════════════════════════════
    public partial class Register : SecurePage
    {
        private const int MaxSamples = 20;
        private const double MinSampleDifference = 8.0;

        protected global::System.Web.UI.WebControls.DropDownList ddlEmployee;
        protected global::System.Web.UI.WebControls.HiddenField hfEmpCode;
        protected global::System.Web.UI.WebControls.HiddenField hfFaceBase64;
        protected global::System.Web.UI.WebControls.Image imgFaceCrop;
        protected global::System.Web.UI.WebControls.Button btnSave;
        protected global::System.Web.UI.WebControls.CheckBox chkReplace;
        protected global::System.Web.UI.WebControls.Label lblPageError;

        protected override bool RequiresAdmin
        {
            get { return true; }
        }

        protected void Page_Load(object sender, EventArgs e)
        {
            lblPageError.Visible = false;

            if (!IsPostBack)
            {
                BindEmployeeDropDown();
            }
        }

        // ── Populate employee dropdown ───────────────────────────────────────
        private void BindEmployeeDropDown()
        {
            ddlEmployee.Items.Clear();
            ddlEmployee.Items.Add(new ListItem("-- Select Employee --", ""));

            try
            {
                var dt = DatabaseHelper.GetEmployeeList();
                if (dt == null || dt.Rows.Count == 0)
                {
                    ShowPageError("No active employees were found. Please contact HR.");
                    btnSave.Enabled = false;
                    return;
                }

                foreach (DataRow row in dt.Rows)
                {
                    var code = row["employee_code"].ToString().Trim();
                    var name = row["employee_Name"].ToString().Trim();
                    if (code.Length == 0) continue;

                    var item = new ListItem($"{name} ({code})", code);
                    item.Attributes["data-code"] = code;
                    ddlEmployee.Items.Add(item);
                }

                if (ddlEmployee.Items.Count <= 1)
                {
                    ShowPageError("No active employees were found. Please contact HR.");
                    btnSave.Enabled = false;
                }
            }
            catch (Exception ex)
            {
                Log.Error("Register.BindEmployeeDropDown", ex);
                ShowPageError("The employee list could not be loaded. Please try again later.");
                btnSave.Enabled = false;
            }
        }

        // ── Save button ──────────────────────────────────────────────────────
        protected void btnSave_Click(object sender, EventArgs e)
        {
            if (!Auth.IsAdmin)
            {
                ShowPageError("Administrator access is required.");
                return;
            }

            try
            {
                var empCode = (hfEmpCode.Value ?? string.Empty).Trim();
                var serialized = (hfFaceBase64.Value ?? string.Empty).Trim();

                if (empCode.Length == 0)
                {
                    ShowPageError("No employee selected.");
                    return;
                }

                if (serialized.Length == 0)
                {
                    ShowPageError("No face samples were captured. Please run the guided capture first.");
                    return;
                }

                // Never trust the client: the code must exist in the employee
                // master and the name always comes from the database.
                string empName;
                if (!FaceTemplateRepository.TryGetEmployeeName(empCode, out empName))
                {
                    ShowPageError("The selected employee no longer exists. Please reload the page.");
                    return;
                }

                List<string> items;
                try
                {
                    items = new JavaScriptSerializer().Deserialize<List<string>>(serialized);
                }
                catch (Exception)
                {
                    ShowPageError("The captured samples are invalid. Please capture them again.");
                    return;
                }

                if (items == null || items.Count == 0)
                {
                    ShowPageError("No face samples were captured. Please run the guided capture first.");
                    return;
                }

                if (items.Count > MaxSamples)
                {
                    ShowPageError("Too many samples were submitted. Please capture again.");
                    return;
                }

                var required = Math.Max(1, AppConfig.RegisterSamplesRequired);
                if (items.Count < required)
                {
                    ShowPageError($"Please capture all {required} samples before saving.");
                    return;
                }

                var images = new List<byte[]>();
                var grays = new List<byte[]>();

                foreach (var item in items)
                {
                    byte[] bytes;
                    try
                    {
                        bytes = Convert.FromBase64String((item ?? string.Empty).Trim());
                    }
                    catch (FormatException)
                    {
                        ShowPageError("One of the captured samples is invalid. Please capture again.");
                        return;
                    }

                    var gray = TryReadGray100(bytes);
                    if (gray == null)
                    {
                        ShowPageError("Every sample must be a 100×100 face crop. Please capture again.");
                        return;
                    }

                    images.Add(bytes);
                    grays.Add(gray);
                }

                for (var i = 1; i < grays.Count; i++)
                {
                    if (MeanAbsoluteDifference(grays[i - 1], grays[i]) < MinSampleDifference)
                    {
                        ShowPageError("The captured samples are too similar. Please follow the pose prompts and capture again.");
                        return;
                    }
                }

                // Duplicate-identity guard: this face must not already belong
                // to a different employee.
                var existing = FaceRecognitionEngine.Identify(images);
                if (existing != null &&
                    string.Equals(existing.Code, MatchResult.CodeOk, StringComparison.Ordinal) &&
                    !string.Equals(existing.EmployeeCode, empCode, StringComparison.Ordinal) &&
                    existing.MedianDistance <= AppConfig.DuplicateFaceThreshold)
                {
                    ShowPageError($"This face is already registered as {existing.EmployeeCode}.");
                    return;
                }

                if (existing != null &&
                    string.Equals(existing.Code, MatchResult.CodeAmbiguous, StringComparison.Ordinal) &&
                    !string.IsNullOrEmpty(existing.EmployeeCode) &&
                    !string.Equals(existing.EmployeeCode, empCode, StringComparison.Ordinal))
                {
                    ShowPageError("This face is ambiguous with an existing registration. Please contact the administrator.");
                    return;
                }

                FaceTemplateRepository.InsertTemplates(
                    empCode, empName, images, Auth.UserId, chkReplace.Checked);

                FaceRecognitionEngine.InvalidateCache();

                imgFaceCrop.ImageUrl = "data:image/jpeg;base64," + items[0];
                imgFaceCrop.Visible = true;

                btnSave.Enabled = false;
                hfFaceBase64.Value = string.Empty;

                ShowStatus($"Employee registered successfully. {items.Count} face samples saved.", "ok");
            }
            catch (FormatException)
            {
                ShowPageError("The captured face image is invalid. Please capture again.");
            }
            catch (Exception ex)
            {
                Log.Error("Register.btnSave_Click", ex);
                ShowPageError("Saving the face template failed. Please try again or contact IT Support.");
            }
        }

        // ── Server-side sample validation ───────────────────────────────────
        private static byte[] TryReadGray100(byte[] jpeg)
        {
            try
            {
                using (var stream = new MemoryStream(jpeg))
                using (var bitmap = new Bitmap(stream))
                {
                    if (bitmap.Width != FaceRecognitionEngine.FaceWidth ||
                        bitmap.Height != FaceRecognitionEngine.FaceHeight)
                    {
                        return null;
                    }

                    var gray = new byte[bitmap.Width * bitmap.Height];
                    for (var y = 0; y < bitmap.Height; y++)
                    {
                        for (var x = 0; x < bitmap.Width; x++)
                        {
                            var color = bitmap.GetPixel(x, y);
                            gray[y * bitmap.Width + x] = (byte)((color.R * 299 + color.G * 587 + color.B * 114) / 1000);
                        }
                    }
                    return gray;
                }
            }
            catch
            {
                return null;
            }
        }

        private static double MeanAbsoluteDifference(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length)
                return double.MaxValue;

            long sum = 0;
            for (var i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return (double)sum / a.Length;
        }

        private void ShowPageError(string message)
        {
            lblPageError.Text = message;
            lblPageError.Visible = true;
        }

        private void ShowStatus(string message, string kind)
        {
            var safe = message.Replace("\\", "\\\\").Replace("'", "\\'");
            ClientScript.RegisterStartupScript(GetType(), "saved",
                $"showStatus('{safe}','{kind}');", true);
        }
    }
}
