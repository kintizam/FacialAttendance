using System;

namespace FacialAttendance.Logic
{
    // ═══════════════════════════════════════════════════════════════════════
    //  BranchPolicy.cs  —  Pure branch-restriction rule (owner-confirmed).
    //  An employee may only be recognised at the kiosk for their home branch.
    //  Unknown values fail closed.
    // ═══════════════════════════════════════════════════════════════════════
    public static class BranchPolicy
    {
        public static bool Matches(string employeeBranch, string sessionBranch)
        {
            var employee = (employeeBranch ?? string.Empty).Trim();
            var session = (sessionBranch ?? string.Empty).Trim();
            if (employee.Length == 0 || session.Length == 0) return false;
            return string.Equals(employee, session, StringComparison.OrdinalIgnoreCase);
        }
    }
}
