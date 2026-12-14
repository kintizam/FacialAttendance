using System;
using FacialAttendance.Security;

namespace FacialAttendance
{
    public partial class CheckOut : SecurePage
    {
        protected void Page_Load(object sender, EventArgs e)
        {
            // Page lifecycle — recognition is fully async via FrameHandler.
        }
    }
}
