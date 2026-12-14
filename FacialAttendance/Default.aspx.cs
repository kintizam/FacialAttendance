using System;
using System.Web;
using System.Web.UI;
using FacialAttendance.Security;

namespace FacialAttendance
{
    public partial class Default : Page
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            // The login page must never be cached and is an implicit logout
            // when opened with a fresh GET.
            Response.Cache.SetCacheability(HttpCacheability.NoCache);
            Response.Cache.SetNoStore();

            if (!IsPostBack)
            {
                Session.Abandon();
            }
        }

        protected void btnLogin_Click(object sender, EventArgs e)
        {
            lblMessage.Visible = false;
            lblMessage.Text = string.Empty;

            var userId = (txtEmployeeID.Text ?? string.Empty).Trim();
            var password = txtPassword.Text ?? string.Empty;

            // Keep the user id filled in; never keep the password.
            txtEmployeeID.Text = userId;
            txtPassword.Text = string.Empty;

            if (userId.Length == 0 || password.Length == 0)
            {
                ShowMessage(Auth.MissingFieldsMessage);
                return;
            }

            try
            {
                string canonicalUserId;
                string branchCode;
                string error;

                if (!Auth.TryLogin(userId, password,
                                   out canonicalUserId, out branchCode, out error))
                {
                    ShowMessage(string.IsNullOrEmpty(error)
                        ? Auth.InvalidCredentialsMessage
                        : error);
                    return;
                }

                Auth.SignIn(canonicalUserId, branchCode);

                Response.Redirect("DashBoard.aspx", false);
                Context.ApplicationInstance.CompleteRequest();
            }
            catch (Exception ex)
            {
                Log.Error("Default.btnLogin_Click", ex);
                ShowMessage(Auth.ServiceUnavailableMessage);
            }
        }

        private void ShowMessage(string message)
        {
            lblMessage.Text = message;
            lblMessage.Visible = true;
        }
    }
}
