using System;
using System.Collections.Generic;
using System.Linq;

namespace FacialAttendance.Logic
{
    public sealed class VoteFrame
    {
        /// <summary>Employee code predicted for this frame, or null when the
        /// recogniser returned no usable label.</summary>
        public string Label { get; set; }
        public double Distance { get; set; }
    }

    public sealed class VoteResult
    {
        /// <summary>OK, NOT_RECOGNISED or AMBIGUOUS_IDENTITY.</summary>
        public string Code { get; set; }
        public string EmployeeCode { get; set; }
        public double MedianDistance { get; set; }
        public int VotePercent { get; set; }
        public int WinnerVotes { get; set; }
        public int EvaluatedFrames { get; set; }

        public bool Accepted
        {
            get { return string.Equals(Code, "OK", StringComparison.Ordinal); }
        }
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  RecognitionVoting.cs  —  Pure multi-frame voting rule (R8.4).
    //  Only frames whose distance is within the threshold may vote.
    // ═══════════════════════════════════════════════════════════════════════
    public static class RecognitionVoting
    {
        public const string CodeOk = "OK";
        public const string CodeNotRecognised = "NOT_RECOGNISED";
        public const string CodeAmbiguous = "AMBIGUOUS_IDENTITY";

        public static VoteResult Decide(IList<VoteFrame> frames, double threshold,
                                         int minAgreePercent)
        {
            var evaluated = frames == null ? 0 : frames.Count;
            var result = new VoteResult
            {
                Code = CodeNotRecognised,
                EvaluatedFrames = evaluated,
                VotePercent = 0
            };

            if (evaluated == 0)
                return result;

            // A frame votes only when it produced a label within the threshold.
            var votes = new List<VoteFrame>();
            foreach (var frame in frames)
            {
                if (frame == null) continue;
                if (string.IsNullOrEmpty(frame.Label)) continue;
                if (double.IsNaN(frame.Distance) || frame.Distance > threshold) continue;
                votes.Add(frame);
            }

            if (votes.Count == 0)
                return result;

            var grouped = votes
                .GroupBy(v => v.Label, StringComparer.Ordinal)
                .Select(g => new
                {
                    Label = g.Key,
                    Count = g.Count(),
                    Distances = g.Select(v => v.Distance).OrderBy(d => d).ToList()
                })
                .OrderByDescending(g => g.Count)
                .ThenBy(g => Median(g.Distances))
                .ToList();

            var winner = grouped[0];

            if (winner.Count < 3)
                return result;

            // A tie for the most votes is never accepted, even if the quorum
            // would otherwise be met.
            if (grouped.Count > 1 && grouped[1].Count == winner.Count)
            {
                result.Code = CodeAmbiguous;
                result.WinnerVotes = winner.Count;
                result.MedianDistance = Median(winner.Distances);
                result.VotePercent = Percent(winner.Count, evaluated);
                return result;
            }

            // Agreement quorum: winner votes must reach minAgreePercent of the
            // evaluated frames, with an absolute minimum of three votes.
            var required = Math.Max(3, (int)Math.Floor(minAgreePercent / 100.0 * evaluated));
            if (winner.Count < required)
            {
                result.WinnerVotes = winner.Count;
                result.MedianDistance = Median(winner.Distances);
                result.VotePercent = Percent(winner.Count, evaluated);
                return result;
            }

            var median = Median(winner.Distances);
            if (median > threshold)
            {
                result.WinnerVotes = winner.Count;
                result.MedianDistance = median;
                result.VotePercent = Percent(winner.Count, evaluated);
                return result;
            }

            // A strong runner-up means the burst is not clearly one person.
            if (grouped.Count > 1 && grouped[1].Count >= 0.3 * winner.Count)
            {
                result.Code = CodeAmbiguous;
                result.EmployeeCode = winner.Label;
                result.WinnerVotes = winner.Count;
                result.MedianDistance = median;
                result.VotePercent = Percent(winner.Count, evaluated);
                return result;
            }

            result.Code = CodeOk;
            result.EmployeeCode = winner.Label;
            result.WinnerVotes = winner.Count;
            result.MedianDistance = median;
            result.VotePercent = Percent(winner.Count, evaluated);
            return result;
        }

        private static double Median(IList<double> sorted)
        {
            if (sorted == null || sorted.Count == 0) return double.MaxValue;
            var middle = sorted.Count / 2;
            if (sorted.Count % 2 == 1) return sorted[middle];
            return (sorted[middle - 1] + sorted[middle]) / 2.0;
        }

        private static int Percent(int votes, int evaluated)
        {
            if (evaluated <= 0) return 0;
            return (int)Math.Round(votes * 100.0 / evaluated, MidpointRounding.AwayFromZero);
        }
    }
}
