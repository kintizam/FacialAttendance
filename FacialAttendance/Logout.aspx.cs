using System;
using System.Web.UI;
using FacialAttendance.Security;

namespace FacialAttendance
{
    public partial class Logout : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            Auth.SignOut();
            Response.Redirect("Default.aspx", false);
            Context.ApplicationInstance.CompleteRequest();
        }
    }
}
