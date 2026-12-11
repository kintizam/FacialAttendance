using System;
using System.Web.UI;

namespace FacialAttendance
{
    public partial class CheckOut : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            // Page lifecycle — recognition is fully async via FrameHandler

            if (!IsPostBack)
            {
                if (Session["LoginBranch"] == null)
                    Response.Redirect("Default.aspx");


            }
        }
    }
}
