
using System;

using System.Data;

namespace FacialAttendance
{
    public partial class Default : System.Web.UI.Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            if (!IsPostBack)
            {
                // Clear any existing sessions
                Session.Abandon();
            }
        }

        protected void btnLogin_Click(object sender, EventArgs e)
        {
            string empID = txtEmployeeID.Text.Trim();
            string pass = txtPassword.Text;

            // Authentication logic here
            if (AuthenticateStaff(empID, pass))
            {
                
                // Redirect to dashboard
                Response.Redirect("DashBoard.aspx");
            }
            else
            {
                // Use a simple alert for invalid credentials
                string script = "alert('Invalid Employee ID or Password');";
                ClientScript.RegisterStartupScript(this.GetType(), "error", script, true);
            }
        }

        private bool AuthenticateStaff(string id, string password)
        {
            DataTable dt=null;
            try { dt=DatabaseHelper.LogIn(id,password); }
            catch { /* no registrations yet */ }
            if (dt.Rows.Count > 0)
            {
                // Store in session
                Session["LoggedUser"] = dt.Rows[0]["UserId"].ToString();
                Session["LoginBranch"] = dt.Rows[0]["Branch_Code"].ToString();
                if(dt.Rows[0]["UserId"].ToString() == "FAYYAZAB" || dt.Rows[0]["UserId"].ToString().ToUpper()=="KASHIF")
                    Session["isAdmin"] = "True";
                else
                    Session["isAdmin"] = "False";

                return true;
            }
            else
                return false;
        }
    }
}