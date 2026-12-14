using System;
using System.Collections.Generic;
using System.Drawing;

namespace FacialAttendance.Logic
{
    public enum EyeState
    {
        Unknown,
        Open,
        Closed
    }

    public sealed class BlinkFrame
    {
        public int TimeMs { get; set; }
        public EyeState State { get; set; }
        public Rectangle Rect { get; set; }
        public bool HasPrimaryFace { get; set; }

        /// <summary>Mean absolute pixel difference from the previous face crop.
        /// NaN when it cannot be measured (first frame, missing face, tests).</summary>
        public double ChangeFromPrevious { get; set; } = double.NaN;
    }

    public sealed class BlinkResult
    {
        public bool Passed { get; set; }
        public string Reason { get; set; }
        public int OpenBeforeCue { get; set; }
        public int BlinksInWindow { get; set; }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  BlinkAnalyzer.cs  —  Pure blink-on-cue decision (R9).
    //  Input is an ordered per-frame eye-state series; no OpenCV dependency.
    // ═══════════════════════════════════════════════════════════════════════
    public static class BlinkAnalyzer
    {
        public const double MinRectIou = 0.7;
        public const int MinOpenBeforeCue = 3;
        public const int MinBlinkMs = 60;
        public const int MaxBlinkMs = 700;
        public const int MaxClosedRunMs = 700;
        public const double MinFaceFrameShare = 0.70;
        public const double MaxSpanTolerance = 0.30;
        public const double FrozenDifferenceEpsilon = 0.5;
        public const double MaxFrozenShare = 0.90;
        public const int MinFrames = 5;

        public static BlinkResult Analyze(IList<BlinkFrame> frames, int cueMs,
                                          int captureMs, int blinkWindowMs)
        {
            var result = new BlinkResult { Passed = false, Reason = "LIVENESS_FAILED" };

            if (frames == null || frames.Count < MinFrames)
            {
                result.Reason = "Too few frames were captured.";
                return result;
            }

            // Timestamps strictly increasing.
            for (var i = 1; i < frames.Count; i++)
            {
                if (frames[i].TimeMs <= frames[i - 1].TimeMs)
                {
                    result.Reason = "Frame timestamps are not increasing.";
                    return result;
                }
            }

            // Capture-span sanity: within ±30% of the requested duration.
            var span = frames[frames.Count - 1].TimeMs - frames[0].TimeMs;
            if (captureMs > 0 && Math.Abs(span - captureMs) > MaxSpanTolerance * captureMs)
            {
                result.Reason = "Capture duration was too short.";
                return result;
            }

            // Frozen / repeated frames must not dominate the burst.
            var measuredPairs = 0;
            var frozenPairs = 0;
            for (var i = 1; i < frames.Count; i++)
            {
                var diff = frames[i].ChangeFromPrevious;
                if (double.IsNaN(diff)) continue;

                measuredPairs++;
                if (diff < FrozenDifferenceEpsilon) frozenPairs++;
            }

            if (measuredPairs > 0 &&
                (double)frozenPairs / measuredPairs >= MaxFrozenShare)
            {
                result.Reason = "The video looks frozen or duplicated.";
                return result;
            }

            // Frames that actually contain the primary face.
            var faceFrames = new List<BlinkFrame>();
            foreach (var frame in frames)
            {
                if (frame.HasPrimaryFace && frame.Rect.Width > 0 && frame.Rect.Height > 0)
                    faceFrames.Add(frame);
            }

            if ((double)faceFrames.Count / frames.Count < MinFaceFrameShare)
            {
                result.Reason = "The face was not visible in enough frames.";
                return result;
            }

            var openBeforeCue = 0;
            foreach (var frame in faceFrames)
            {
                if (frame.TimeMs >= cueMs) break;
                if (frame.State == EyeState.Open) openBeforeCue++;
            }

            result.OpenBeforeCue = openBeforeCue;
            if (openBeforeCue < MinOpenBeforeCue)
            {
                result.Reason = "Not enough open-eye frames before the cue.";
                return result;
            }

            // Structure: segments that are not Open, between Open frames.
            var anyBlink = false;
            var blinksInWindow = 0;
            var i2 = 0;

            while (i2 < faceFrames.Count)
            {
                if (faceFrames[i2].State == EyeState.Open)
                {
                    i2++;
                    continue;
                }

                var start = i2;
                var closedCount = 0;
                var unknownCount = 0;
                var firstClosed = -1;
                var lastClosed = -1;

                while (i2 < faceFrames.Count && faceFrames[i2].State != EyeState.Open)
                {
                    if (faceFrames[i2].State == EyeState.Closed)
                    {
                        closedCount++;
                        if (firstClosed < 0) firstClosed = i2;
                        lastClosed = i2;
                    }
                    else
                    {
                        unknownCount++;
                    }
                    i2++;
                }

                var end = i2;
                var boundedLeft = start > 0 && faceFrames[start - 1].State == EyeState.Open;
                var boundedRight = end < faceFrames.Count && faceFrames[end].State == EyeState.Open;

                if (closedCount == 0) continue;

                var onset = faceFrames[firstClosed].TimeMs;
                var endTime = end < faceFrames.Count
                    ? faceFrames[end].TimeMs
                    : faceFrames[lastClosed].TimeMs + EstimateStep(faceFrames);
                var duration = endTime - onset;

                if (duration > MaxClosedRunMs)
                {
                    result.Reason = "The eyes stayed closed for too long.";
                    return result;
                }

                // A valid blink is Closed (with at most one Unknown at an edge)
                // bounded by Open frames on both sides.
                if (!boundedLeft || !boundedRight || unknownCount > 1) continue;
                if (duration < MinBlinkMs || duration > MaxBlinkMs) continue;

                if (!RectStable(faceFrames, start, end))
                {
                    result.Reason = "The face moved too much during the blink.";
                    return result;
                }

                anyBlink = true;

                if (onset >= cueMs && onset <= cueMs + blinkWindowMs)
                    blinksInWindow++;
            }

            result.BlinksInWindow = blinksInWindow;

            if (!anyBlink)
            {
                result.Reason = "No blink was detected.";
                return result;
            }

            if (blinksInWindow == 0)
            {
                result.Reason = "The blink did not happen after the cue.";
                return result;
            }

            result.Passed = true;
            result.Reason = "OK";
            return result;
        }

        private static int EstimateStep(IList<BlinkFrame> frames)
        {
            if (frames.Count < 2) return 100;
            var step = frames[1].TimeMs - frames[0].TimeMs;
            return step > 0 ? step : 100;
        }

        private static bool RectStable(IList<BlinkFrame> frames, int start, int end)
        {
            var first = start > 0 ? start - 1 : start;
            var last = end < frames.Count ? end : end - 1;

            for (var i = first; i < last; i++)
            {
                var a = frames[i].Rect;
                var b = frames[i + 1].Rect;
                if (a.Width <= 0 || a.Height <= 0 || b.Width <= 0 || b.Height <= 0) continue;

                if (IntersectionOverUnion(a, b) < MinRectIou)
                    return false;
            }

            return true;
        }

        public static double IntersectionOverUnion(Rectangle a, Rectangle b)
        {
            var x1 = Math.Max(a.X, b.X);
            var y1 = Math.Max(a.Y, b.Y);
            var x2 = Math.Min(a.X + a.Width, b.X + b.Width);
            var y2 = Math.Min(a.Y + a.Height, b.Y + b.Height);

            if (x2 <= x1 || y2 <= y1) return 0.0;

            var intersection = (double)(x2 - x1) * (y2 - y1);
            var union = (double)a.Width * a.Height + (double)b.Width * b.Height - intersection;
            return union <= 0 ? 0.0 : intersection / union;
        }
    }
}
