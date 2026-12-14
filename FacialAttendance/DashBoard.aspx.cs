using System;
using FacialAttendance.Security;

namespace FacialAttendance
{
    public partial class DashBoard : SecurePage
    {
        protected global::System.Web.UI.WebControls.Label lblSvrDate;
        protected global::System.Web.UI.WebControls.Label lblNotice;
        protected global::System.Web.UI.HtmlControls.HtmlAnchor lnkRegister;

        protected void Page_Load(object sender, EventArgs e)
        {
            lblSvrDate.Text = $"Date: {DateTime.Now:ddd dd-MMM-yyyy}";

            lnkRegister.Visible = Auth.IsAdmin;

            if (string.Equals(Request.QueryString["msg"], "forbidden", StringComparison.OrdinalIgnoreCase))
            {
                lblNotice.Text = "You do not have permission to access that page.";
                lblNotice.Visible = true;
            }
        }
    }
}
