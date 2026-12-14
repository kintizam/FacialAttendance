using System;
using System.Collections.Generic;
using System.Drawing;
using FacialAttendance.Logic;
using FacialAttendance.Security;
using Xunit;

// ═══════════════════════════════════════════════════════════════════════════
//  LogicTests.cs  —  Unit tests for the pure Logic/* rules and role mapping.
//  No System.Web, no database, no camera: every input is synthesised.
// ═══════════════════════════════════════════════════════════════════════════
namespace FacialAttendance.Tests
{
    public class RolesTests
    {
        [Theory]
        [InlineData("FayyazAB")]
        [InlineData("fayyazab")]
        [InlineData("KASHIF")]
        [InlineData("kashif ")]
        public void KnownAdmins_AreAdmin(string userId)
        {
            Assert.Equal(Roles.Admin, Roles.ForUser(userId));
        }

        [Theory]
        [InlineData("alice")]
        [InlineData("")]
        [InlineData(null)]
        public void EverythingElse_IsUser(string userId)
        {
            Assert.Equal(Roles.User, Roles.ForUser(userId));
        }
    }

    public class FaceSelectorTests
    {
        private const int MinPx = 110;
        private const double Ratio = 0.5;

        [Fact]
        public void NoFaces_ReturnsNoFace()
        {
            Rectangle primary;
            var status = FaceSelector.PickPrimary(
                new List<Rectangle>(), MinPx, Ratio, out primary);

            Assert.Equal(FaceSelectionStatus.NoFace, status);
            Assert.Equal(Rectangle.Empty, primary);
        }

        [Fact]
        public void OneBigFace_IsOk()
        {
            Rectangle primary;
            var face = new Rectangle(0, 0, 200, 200);
            var status = FaceSelector.PickPrimary(
                new[] { face }, MinPx, Ratio, out primary);

            Assert.Equal(FaceSelectionStatus.Ok, status);
            Assert.Equal(face, primary);
        }

        [Fact]
        public void OneSmallFace_IsTooSmall()
        {
            Rectangle primary;
            var status = FaceSelector.PickPrimary(
                new[] { new Rectangle(0, 0, 80, 80) }, MinPx, Ratio, out primary);

            Assert.Equal(FaceSelectionStatus.TooSmall, status);
        }

        [Fact]
        public void TwoComparableFaces_IsMultiple()
        {
            Rectangle primary;
            var status = FaceSelector.PickPrimary(
                new[] { new Rectangle(0, 0, 200, 200), new Rectangle(300, 0, 190, 190) },
                MinPx, Ratio, out primary);

            Assert.Equal(FaceSelectionStatus.MultipleFaces, status);
        }

        [Fact]
        public void BigAndTinyFaces_PicksBig()
        {
            Rectangle primary;
            var big = new Rectangle(0, 0, 240, 240);
            var status = FaceSelector.PickPrimary(
                new[] { big, new Rectangle(500, 0, 50, 50) }, MinPx, Ratio, out primary);

            Assert.Equal(FaceSelectionStatus.Ok, status);
            Assert.Equal(big, primary);
        }

        [Fact]
        public void UnsortedInput_StillPicksLargest()
        {
            Rectangle primary;
            var big = new Rectangle(100, 100, 250, 250);
            var status = FaceSelector.PickPrimary(
                new[]
                {
                    new Rectangle(0, 0, 50, 50),
                    big,
                    new Rectangle(600, 0, 40, 40)
                },
                MinPx, Ratio, out primary);

            Assert.Equal(FaceSelectionStatus.Ok, status);
            Assert.Equal(big, primary);
        }
    }

    public class RecognitionVotingTests
    {
        private const double Threshold = 70;
        private const int MinAgreePercent = 60;

        private static List<VoteFrame> Votes(int count, string label,
                                             double distance = 20)
        {
            var list = new List<VoteFrame>();
            for (var i = 0; i < count; i++)
                list.Add(new VoteFrame { Label = label, Distance = distance });
            return list;
        }

        private static void AddUnlabelled(List<VoteFrame> list, int count)
        {
            for (var i = 0; i < count; i++)
                list.Add(new VoteFrame { Label = null, Distance = double.MaxValue });
        }

        [Fact]
        public void Unanimous_IsAccepted()
        {
            var result = RecognitionVoting.Decide(
                Votes(12, "A"), Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeOk, result.Code);
            Assert.Equal("A", result.EmployeeCode);
            Assert.Equal(12, result.WinnerVotes);
            Assert.Equal(100, result.VotePercent);
        }

        [Fact]
        public void SevenOfTwelve_IsAcceptedAtSixtyPercent()
        {
            var frames = Votes(7, "A");
            AddUnlabelled(frames, 5);

            var result = RecognitionVoting.Decide(frames, Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeOk, result.Code);
            Assert.Equal(7, result.WinnerVotes);
            Assert.Equal(58, result.VotePercent);
        }

        [Fact]
        public void FiveOfTwelve_IsRejected()
        {
            var frames = Votes(5, "A");
            AddUnlabelled(frames, 7);

            var result = RecognitionVoting.Decide(frames, Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeNotRecognised, result.Code);
        }

        [Fact]
        public void SixSixSplit_IsAmbiguous()
        {
            var frames = Votes(6, "A");
            frames.AddRange(Votes(6, "B"));

            var result = RecognitionVoting.Decide(frames, Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeAmbiguous, result.Code);
        }

        [Fact]
        public void AllDistancesAboveThreshold_IsNotRecognised()
        {
            var result = RecognitionVoting.Decide(
                Votes(12, "A", 80), Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeNotRecognised, result.Code);
        }

        [Fact]
        public void FewerThanThreeVotes_IsRejected()
        {
            var frames = Votes(2, "A");
            AddUnlabelled(frames, 10);

            var result = RecognitionVoting.Decide(frames, Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeNotRecognised, result.Code);
        }

        [Fact]
        public void StrongRunnerUp_IsAmbiguous()
        {
            var frames = Votes(8, "A");
            frames.AddRange(Votes(3, "B"));
            AddUnlabelled(frames, 1);

            var result = RecognitionVoting.Decide(frames, Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeAmbiguous, result.Code);
        }

        [Fact]
        public void MedianDistance_IsReported()
        {
            var frames = new List<VoteFrame>
            {
                new VoteFrame { Label = "A", Distance = 30 },
                new VoteFrame { Label = "A", Distance = 10 },
                new VoteFrame { Label = "A", Distance = 20 }
            };

            var result = RecognitionVoting.Decide(frames, Threshold, MinAgreePercent);

            Assert.Equal(RecognitionVoting.CodeOk, result.Code);
            Assert.Equal(20, result.MedianDistance, 3);
        }
    }

    public class CheckoutRulesTests
    {
        private static readonly DateTime Day = new DateTime(2026, 1, 2);

        [Fact]
        public void ParsesTwentyFourHourTime()
        {
            DateTime checkIn;
            Assert.True(CheckoutRules.TryGetCheckIn(Day, "09:15:32", out checkIn));
            Assert.Equal(Day.AddHours(9).AddMinutes(15).AddSeconds(32), checkIn);
        }

        [Fact]
        public void ParsesTimeWithFractionalSeconds()
        {
            DateTime checkIn;
            Assert.True(CheckoutRules.TryGetCheckIn(Day, "09:15:32.1234567", out checkIn));
            Assert.Equal(9, checkIn.Hour);
            Assert.Equal(15, checkIn.Minute);
            Assert.Equal(32, checkIn.Second);
        }

        [Fact]
        public void ParsesTwelveHourTimeWithAmPm()
        {
            DateTime checkIn;
            Assert.True(CheckoutRules.TryGetCheckIn(Day, "9:05 AM", out checkIn));
            Assert.Equal(Day.AddHours(9).AddMinutes(5), checkIn);
        }

        [Fact]
        public void ExactlyThirtyMinutes_IsAllowed()
        {
            var checkIn = Day.AddHours(9);
            Assert.False(CheckoutRules.IsTooEarly(checkIn, Day.AddHours(9).AddMinutes(30), 30));
        }

        [Fact]
        public void TwentyNineFiftyNine_IsTooEarly()
        {
            var checkIn = Day.AddHours(9);
            Assert.True(CheckoutRules.IsTooEarly(
                checkIn, Day.AddHours(9).AddMinutes(29).AddSeconds(59), 30));
        }

        [Fact]
        public void FutureCheckIn_IsTooEarly()
        {
            var checkIn = Day.AddHours(10);
            Assert.True(CheckoutRules.IsTooEarly(checkIn, Day.AddHours(9), 30));
        }

        [Fact]
        public void Garbage_FailsToParse()
        {
            DateTime checkIn;
            Assert.False(CheckoutRules.TryGetCheckIn(Day, "not a time", out checkIn));
            Assert.Equal(DateTime.MinValue, checkIn);
        }
    }

    public class BlinkAnalyzerTests
    {
        private const int CueMs = 1500;
        private const int CaptureMs = 3600;
        private const int BlinkWindowMs = 1500;
        private const int StepMs = 100;

        private static readonly Rectangle StableRect = new Rectangle(10, 10, 100, 100);

        private static List<BlinkFrame> Series(Func<int, EyeState> stateAt,
                                               Func<int, Rectangle> rectAt = null,
                                               Func<int, bool> faceAt = null,
                                               double change = 1.0)
        {
            var frames = new List<BlinkFrame>();
            for (var t = 0; t <= CaptureMs; t += StepMs)
            {
                frames.Add(new BlinkFrame
                {
                    TimeMs = t,
                    State = stateAt(t),
                    Rect = rectAt == null ? StableRect : rectAt(t),
                    HasPrimaryFace = faceAt == null || faceAt(t),
                    ChangeFromPrevious = change
                });
            }
            return frames;
        }

        private static BlinkResult Analyze(IList<BlinkFrame> frames)
        {
            return BlinkAnalyzer.Analyze(frames, CueMs, CaptureMs, BlinkWindowMs);
        }

        [Fact]
        public void GenuineBlinkInsideWindow_Passes()
        {
            var frames = Series(t => t >= 1600 && t <= 1800 ? EyeState.Closed : EyeState.Open);
            var result = Analyze(frames);

            Assert.True(result.Passed);
            Assert.Equal("OK", result.Reason);
            Assert.Equal(1, result.BlinksInWindow);
        }

        [Fact]
        public void BlinkBeforeCue_Fails()
        {
            var frames = Series(t => t >= 300 && t <= 500 ? EyeState.Closed : EyeState.Open);
            var result = Analyze(frames);

            Assert.False(result.Passed);
        }

        [Fact]
        public void NeverCloses_Fails()
        {
            var frames = Series(t => EyeState.Open);
            var result = Analyze(frames);

            Assert.False(result.Passed);
        }

        [Fact]
        public void EyesClosedTooLong_Fails()
        {
            var frames = Series(t => t >= 1600 && t <= 2400 ? EyeState.Closed : EyeState.Open);
            var result = Analyze(frames);

            Assert.False(result.Passed);
        }

        [Fact]
        public void JitteringRectangles_Fail()
        {
            var frames = Series(
                t => t >= 1600 && t <= 1800 ? EyeState.Closed : EyeState.Open,
                t => (t / StepMs) % 2 == 0
                    ? new Rectangle(0, 0, 100, 100)
                    : new Rectangle(200, 200, 100, 100));
            var result = Analyze(frames);

            Assert.False(result.Passed);
        }

        [Fact]
        public void TooFewFrames_Fails()
        {
            var frames = new List<BlinkFrame>();
            for (var t = 0; t <= 300; t += StepMs)
            {
                frames.Add(new BlinkFrame
                {
                    TimeMs = t,
                    State = EyeState.Open,
                    Rect = StableRect,
                    HasPrimaryFace = true,
                    ChangeFromPrevious = 1.0
                });
            }

            var result = Analyze(frames);
            Assert.False(result.Passed);
        }

        [Fact]
        public void NonMonotonicTimestamps_Fail()
        {
            var frames = Series(t => t >= 1600 && t <= 1800 ? EyeState.Closed : EyeState.Open);
            frames[5].TimeMs = frames[4].TimeMs;

            var result = Analyze(frames);
            Assert.False(result.Passed);
        }

        [Fact]
        public void FrozenBurst_Fails()
        {
            var frames = Series(
                t => t >= 1600 && t <= 1800 ? EyeState.Closed : EyeState.Open,
                change: 0.0);

            var result = Analyze(frames);
            Assert.False(result.Passed);
        }

        [Fact]
        public void FacePresentInTooFewFrames_Fails()
        {
            var frames = Series(
                t => t >= 1600 && t <= 1800 ? EyeState.Closed : EyeState.Open,
                faceAt: t => t < 2000);

            var result = Analyze(frames);
            Assert.False(result.Passed);
        }

        [Fact]
        public void UnknownAtOneEdgeOfBlink_StillPasses()
        {
            var frames = Series(
                t => t == 1600
                        ? EyeState.Unknown
                        : (t >= 1700 && t <= 1800 ? EyeState.Closed : EyeState.Open));

            var result = Analyze(frames);
            Assert.True(result.Passed);
        }

        [Fact]
        public void GenuineBlink_HasEnoughOpenFramesBeforeCue()
        {
            var frames = Series(t => t >= 1600 && t <= 1800 ? EyeState.Closed : EyeState.Open);
            var result = Analyze(frames);

            Assert.True(result.OpenBeforeCue >= BlinkAnalyzer.MinOpenBeforeCue);
        }

        [Fact]
        public void IntersectionOverUnion_DisjointRectangles_IsZero()
        {
            var iou = BlinkAnalyzer.IntersectionOverUnion(
                new Rectangle(0, 0, 10, 10),
                new Rectangle(20, 20, 10, 10));

            Assert.Equal(0.0, iou, 6);
        }
    }

    public class BranchPolicyTests
    {
        [Theory]
        [InlineData("HO", "HO")]
        [InlineData("HO", "ho")]
        [InlineData(" HO ", "HO")]
        [InlineData("KHI-01", "khi-01 ")]
        public void SameBranch_IsAllowed(string employee, string session)
        {
            Assert.True(BranchPolicy.Matches(employee, session));
        }

        [Theory]
        [InlineData("HO", "KHI-01")]
        [InlineData("HO", null)]
        [InlineData(null, "HO")]
        [InlineData("", "")]
        [InlineData("   ", "HO")]
        public void UnknownOrDifferentBranch_IsDenied(string employee, string session)
        {
            Assert.False(BranchPolicy.Matches(employee, session));
        }
    }
}
