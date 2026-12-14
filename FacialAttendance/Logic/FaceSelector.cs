using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace FacialAttendance.Logic
{
    public enum FaceSelectionStatus
    {
        Ok,
        NoFace,
        TooSmall,
        MultipleFaces
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  FaceSelector.cs  —  Pure per-frame primary-face rule (R7).
    //  No System.Web / Emgu dependency: unit-testable with plain rectangles.
    // ═══════════════════════════════════════════════════════════════════════
    public static class FaceSelector
    {
        /// <summary>
        /// Picks the largest detected face. A comparably large second face is
        /// treated as a bystander and rejects the frame; small background faces
        /// are ignored.
        /// </summary>
        public static FaceSelectionStatus PickPrimary(
            IList<Rectangle> faces, int minFacePx, double secondFaceAreaRatio,
            out Rectangle primary)
        {
            primary = Rectangle.Empty;

            if (faces == null || faces.Count == 0)
                return FaceSelectionStatus.NoFace;

            var ordered = faces
                .Where(f => f.Width > 0 && f.Height > 0)
                .OrderByDescending(f => (long)f.Width * f.Height)
                .ToList();

            if (ordered.Count == 0)
                return FaceSelectionStatus.NoFace;

            var largest = ordered[0];
            if (Math.Min(largest.Width, largest.Height) < minFacePx)
                return FaceSelectionStatus.TooSmall;

            if (ordered.Count > 1)
            {
                var second = ordered[1];
                var largestArea = (double)largest.Width * largest.Height;
                var secondArea = (double)second.Width * second.Height;

                if (secondArea >= secondFaceAreaRatio * largestArea)
                    return FaceSelectionStatus.MultipleFaces;
            }

            primary = largest;
            return FaceSelectionStatus.Ok;
        }
    }
}
