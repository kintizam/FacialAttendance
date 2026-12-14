using System;
using System.Globalization;

namespace FacialAttendance.Logic
{
    // ═══════════════════════════════════════════════════════════════════════
    //  CheckoutRules.cs  —  Pure helpers for the 30-minute check-out rule.
    //  No System.Web / Emgu dependency so it is unit-testable.
    // ═══════════════════════════════════════════════════════════════════════
    public static class CheckoutRules
    {
        // The existing data uses "10:26AM"; new writes use "HH:mm:ss" or a
        // SQL time value. Accept both styles.
        private static readonly string[] ExactFormats =
        {
            "HH:mm:ss",
            "H:mm:ss",
            "HH:mm",
            "H:mm",
            "h:mm tt",
            "hh:mm tt",
            "h:mmtt",
            "hh:mmtt",
            "h:mm:ss tt",
            "hh:mm:ss tt",
            "h:mm:sstt",
            "hh:mm:sstt"
        };

        /// <summary>Parses a stored Time_In value and combines it with the
        /// attendance date. Returns false for blank or unreadable values.</summary>
        public static bool TryGetCheckIn(DateTime attendanceDate, string timeIn, out DateTime checkIn)
        {
            checkIn = DateTime.MinValue;
            if (string.IsNullOrWhiteSpace(timeIn)) return false;

            var text = timeIn.Trim();

            TimeSpan timeOfDay;
            if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out timeOfDay))
            {
                if (timeOfDay < TimeSpan.Zero || timeOfDay >= TimeSpan.FromDays(1)) return false;
                checkIn = attendanceDate.Date + timeOfDay;
                return true;
            }

            DateTime parsed;
            if (DateTime.TryParseExact(text, ExactFormats, CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out parsed))
            {
                checkIn = attendanceDate.Date + parsed.TimeOfDay;
                return true;
            }

            return false;
        }

        /// <summary>Exactly minMinutes is allowed; a future check-in counts as
        /// too early because the difference is negative.</summary>
        public static bool IsTooEarly(DateTime checkIn, DateTime now, int minMinutes)
        {
            return (now - checkIn).TotalMinutes < minMinutes;
        }
    }
}
