using System;
using System.Web.UI;

namespace FacialAttendance
{
    public partial class DashBoard : Page
    {
        protected global::System.Web.UI.WebControls.Label lblSvrDate;
        protected global::System.Web.UI.HtmlControls.HtmlAnchor lnkRegister;

        protected void Page_Load(object sender, EventArgs e)
        {
            lblSvrDate.Text = $"Date: {DateTime.Now:ddd dd-MMM-yyyy}";

            if (!IsPostBack)
            {
                if (Session["LoginBranch"] == null)
                    Response.Redirect("Default.aspx");

                if (Session["isAdmin"].ToString() == "True")
                    lnkRegister.Visible = true;
                else
                    lnkRegister.Visible = false;
            }
        }
    }
}
