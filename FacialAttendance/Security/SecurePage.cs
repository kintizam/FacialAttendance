using System;
using System.Web;
using System.Web.UI;

namespace FacialAttendance.Security
{
    // ═══════════════════════════════════════════════════════════════════════
    //  SecurePage.cs  —  Session + role guard and no-cache headers.
    //  Every protected page inherits this; Register additionally requires
    //  the ADMIN role.
    // ═══════════════════════════════════════════════════════════════════════
    public abstract class SecurePage : Page
    {
        /// <summary>Set to true when a derived page has written its own response
        /// (for example a JSON 401) and normal page rendering must be skipped.</summary>
        protected bool SkipPageRender { get; set; }

        protected virtual bool RequiresAdmin
        {
            get { return false; }
        }

        protected override void OnInit(EventArgs e)
        {
            base.OnInit(e);

            if (!Auth.IsAuthenticated)
            {
                OnUnauthenticated();
                return;
            }

            if (RequiresAdmin && !Auth.IsAdmin)
            {
                Response.Redirect("DashBoard.aspx?msg=forbidden", true);
                return;
            }

            ApplyNoCache();
        }

        /// <summary>Called when there is no authenticated session. Pages that
        /// expose a JSON endpoint can override this and set SkipPageRender.</summary>
        protected virtual void OnUnauthenticated()
        {
            Response.Redirect("Default.aspx", true);
        }

        protected override void OnPreRender(EventArgs e)
        {
            ApplyNoCache();
            base.OnPreRender(e);
        }

        protected override void Render(HtmlTextWriter writer)
        {
            if (SkipPageRender) return;
            base.Render(writer);
        }

        protected void ApplyNoCache()
        {
            Response.Cache.SetCacheability(HttpCacheability.NoCache);
            Response.Cache.SetNoStore();
            Response.Cache.SetExpires(DateTime.UtcNow.AddMinutes(-1));
            Response.Cache.SetRevalidation(HttpCacheRevalidation.AllCaches);
        }
    }
}
