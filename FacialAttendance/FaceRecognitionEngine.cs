using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Face;
using Emgu.CV.Structure;
using Emgu.CV.Util;
using FacialAttendance.Data;
using FacialAttendance.Logic;

namespace FacialAttendance
{
    // ── Result / frame types ────────────────────────────────────────────────
    public sealed class FaceDetection
    {
        public Rectangle Rect { get; set; }
        public byte[] GrayFaceJpeg { get; set; }
        public double Sharpness { get; set; }
        public double Brightness { get; set; }
        public int FaceWidth { get { return Rect.Width; } }
    }

    public sealed class FrameAnalysis
    {
        public int Index { get; set; }
        public int TimeMs { get; set; }
        public FaceSelectionStatus Selection { get; set; }
        public int FaceCount { get; set; }
        public Rectangle Rect { get; set; }
        public byte[] CropJpeg { get; set; }
        public double Sharpness { get; set; }
        public double Brightness { get; set; }
        public EyeState EyeState { get; set; }
        public double ChangeFromPrevious { get; set; } = double.NaN;
    }

    public sealed class MatchResult
    {
        public const string CodeOk = "OK";
        public const string CodeNotRecognised = "NOT_RECOGNISED";
        public const string CodeAmbiguous = "AMBIGUOUS_IDENTITY";
        public const string CodeNoTemplates = "NO_TEMPLATES";

        public string Code { get; set; }
        public string EmployeeCode { get; set; }
        public double MedianDistance { get; set; }
        public int VotePercent { get; set; }
        public int WinnerVotes { get; set; }
        public int EvaluatedFrames { get; set; }

        public bool Accepted
        {
            get { return string.Equals(Code, CodeOk, StringComparison.Ordinal); }
        }
    }

    /// <summary>Seam for a future deep-embedding matcher (R8.9).</summary>
    public interface IFaceMatcher
    {
        void Invalidate();
        MatchResult Identify(IList<byte[]> faceCrops);
    }

    // ═══════════════════════════════════════════════════════════════════════
    //  FaceRecognitionEngine.cs
    //  Haar cascade pool + LBPH recognition with real distances, multi-frame
    //  voting, enrolment quality metrics and a lock-protected recognizer swap.
    // ═══════════════════════════════════════════════════════════════════════
    public static class FaceRecognitionEngine
    {
        public const int FaceWidth = 100;
        public const int FaceHeight = 100;

        private static readonly IFaceMatcher Matcher = new LbphFaceMatcher();
        private static readonly LbphFaceMatcher Lbph = (LbphFaceMatcher)Matcher;

        private static readonly ConcurrentBag<CascadeClassifier> CascadePool =
            new ConcurrentBag<CascadeClassifier>();
        private static readonly ConcurrentBag<CascadeClassifier> EyePool =
            new ConcurrentBag<CascadeClassifier>();
        private static readonly ConcurrentBag<CascadeClassifier> GlassesPool =
            new ConcurrentBag<CascadeClassifier>();
        private static readonly object EyeGate = new object();
        private static bool _eyeCascadeMissingLogged;
        private static bool _glassesCascadeMissingLogged;

        private static readonly object CascadeGate = new object();

        // Set when a burst takes longer than the 2.5 s budget; later attempts
        // run detection on a half-size copy of the frame.
        private static volatile bool _fastMode;

        // ── Public: cache management ────────────────────────────────────────
        public static void InvalidateCache()
        {
            Matcher.Invalidate();
        }

        public static void Warmup()
        {
            Lbph.Warmup();
        }

        // ── Public: preprocessing ───────────────────────────────────────────
        /// <summary>
        /// Decodes a JPEG and applies the historic preprocessing:
        /// colour decode → grayscale → EqualizeHist on the whole frame.
        /// Caller owns (and must dispose) the returned Mat.
        /// </summary>
        public static Mat Preprocess(byte[] jpegBytes)
        {
            if (jpegBytes == null || jpegBytes.Length == 0)
                throw new ArgumentException("Empty image.", "jpegBytes");

            var color = new Mat();
            var gray = new Mat();
            try
            {
                CvInvoke.Imdecode(jpegBytes, ImreadModes.Color, color);
                if (color.IsEmpty)
                    throw new ArgumentException("Unreadable image.", "jpegBytes");

                CvInvoke.CvtColor(color, gray, ColorConversion.Bgr2Gray);
                CvInvoke.EqualizeHist(gray, gray);
                return gray;
            }
            catch
            {
                gray.Dispose();
                throw;
            }
            finally
            {
                color.Dispose();
            }
        }

        // ── Public: detection ───────────────────────────────────────────────
        /// <summary>Returns detected face rectangles ordered by area, largest first.</summary>
        public static List<Rectangle> DetectFaceRects(Mat gray)
        {
            return DetectFaceRects(gray, 60);
        }

        /// <summary>Returns detected face rectangles ordered by area, largest first.</summary>
        public static List<Rectangle> DetectFaceRects(Mat gray, int minSizePx)
        {
            var cascade = RentCascade();
            try
            {
                var min = Math.Max(20, minSizePx);
                var faces = cascade.DetectMultiScale(
                    gray,
                    scaleFactor: 1.1,
                    minNeighbors: 5,
                    minSize: new Size(min, min),
                    maxSize: new Size(Math.Max(min, gray.Width), Math.Max(min, gray.Height)));

                return faces
                    .Where(r => r.Width > 0 && r.Height > 0)
                    .OrderByDescending(r => (long)r.Width * r.Height)
                    .ToList();
            }
            finally
            {
                CascadePool.Add(cascade);
            }
        }

        /// <summary>
        /// Detects faces in a JPEG and returns a 100×100 gray crop plus quality
        /// metrics for each face, largest first. Used by enrolment.
        /// </summary>
        public static List<FaceDetection> DetectFaces(byte[] jpegBytes, HttpContext ctx)
        {
            var results = new List<FaceDetection>();

            using (var gray = Preprocess(jpegBytes))
            {
                foreach (var rect in DetectFaceRects(gray))
                {
                    var safe = Clamp(rect, gray.Width, gray.Height);
                    if (safe.Width < 1 || safe.Height < 1) continue;

                    var crop = BuildCrop(gray, safe);
                    if (crop == null) continue;

                    results.Add(new FaceDetection
                    {
                        Rect = rect,
                        GrayFaceJpeg = crop.Jpeg,
                        Sharpness = crop.Sharpness,
                        Brightness = crop.Brightness
                    });
                }
            }

            return results
                .OrderByDescending(f => (long)f.Rect.Width * f.Rect.Height)
                .ToList();
        }

        /// <summary>
        /// Detects and preprocesses every captured burst frame. The primary
        /// face decision is made by the pure FaceSelector rule. Also records
        /// the eye state (for liveness) and the change from the previous crop
        /// (for the frozen-frame check).
        /// </summary>
        public static List<FrameAnalysis> AnalyzeFrames(IList<byte[]> jpegs, IList<int> timesMs)
        {
            var results = new List<FrameAnalysis>();
            if (jpegs == null) return results;

            var stopwatch = Stopwatch.StartNew();
            var anyEyeOpen = false;

            AnalyzePass(jpegs, timesMs, false, results, ref anyEyeOpen);

            // Eyeglasses fallback: when the plain eye cascade found no open
            // eyes anywhere in the burst, retry with the eyeglasses cascade.
            if (!anyEyeOpen && HasCascade(AppConfig.EyeGlassesCascadePath))
            {
                var retry = new List<FrameAnalysis>();
                var ignored = false;
                AnalyzePass(jpegs, timesMs, true, retry, ref ignored);

                if (retry.Count == results.Count)
                {
                    for (var i = 0; i < results.Count; i++)
                        results[i].EyeState = retry[i].EyeState;
                }
            }

            if (stopwatch.ElapsedMilliseconds > 2500)
            {
                _fastMode = true;
            }

            return results;
        }

        private static void AnalyzePass(IList<byte[]> jpegs, IList<int> timesMs,
                                        bool useGlasses, List<FrameAnalysis> results,
                                        ref bool anyEyeOpen)
        {
            var minFacePx = Math.Max(20, AppConfig.MinFacePx);
            var secondRatio = AppConfig.SecondFaceAreaRatio;
            byte[] previousCrop = null;

            for (var i = 0; i < jpegs.Count; i++)
            {
                var timeMs = timesMs != null && i < timesMs.Count ? timesMs[i] : i;
                var analysis = new FrameAnalysis
                {
                    Index = i,
                    TimeMs = timeMs,
                    Selection = FaceSelectionStatus.NoFace
                };

                try
                {
                    using (var gray = Preprocess(jpegs[i]))
                    {
                        Mat detectImage = gray;
                        Mat half = null;
                        var scale = 1.0;

                        if (_fastMode)
                        {
                            half = new Mat();
                            CvInvoke.Resize(gray, half,
                                new Size(Math.Max(1, gray.Width / 2), Math.Max(1, gray.Height / 2)));
                            detectImage = half;
                            scale = 2.0;
                        }

                        List<Rectangle> rects;
                        try
                        {
                            rects = DetectFaceRects(detectImage, scale == 1.0 ? 60 : 30);
                        }
                        finally
                        {
                            if (half != null) half.Dispose();
                        }

                        if (scale != 1.0)
                        {
                            rects = rects
                                .Select(r => new Rectangle(
                                    (int)Math.Round(r.X * scale),
                                    (int)Math.Round(r.Y * scale),
                                    (int)Math.Round(r.Width * scale),
                                    (int)Math.Round(r.Height * scale)))
                                .ToList();
                        }

                        analysis.FaceCount = rects.Count;

                        Rectangle primary;
                        analysis.Selection = FaceSelector.PickPrimary(
                            rects, minFacePx, secondRatio, out primary);

                        if (analysis.Selection == FaceSelectionStatus.Ok)
                        {
                            var safe = Clamp(primary, gray.Width, gray.Height);
                            var crop = safe.Width < 1 || safe.Height < 1
                                ? null
                                : BuildCrop(gray, safe);

                            if (crop == null)
                            {
                                analysis.Selection = FaceSelectionStatus.NoFace;
                                previousCrop = null;
                            }
                            else
                            {
                                analysis.Rect = safe;
                                analysis.CropJpeg = crop.Jpeg;
                                analysis.Sharpness = crop.Sharpness;
                                analysis.Brightness = crop.Brightness;
                                analysis.ChangeFromPrevious = previousCrop == null
                                    ? double.NaN
                                    : MeanAbsoluteDifference(previousCrop, crop.GrayBytes);
                                previousCrop = crop.GrayBytes;

                                analysis.EyeState = DetectEyeState(gray, safe, useGlasses);
                                if (analysis.EyeState == EyeState.Open) anyEyeOpen = true;
                            }
                        }
                        else
                        {
                            previousCrop = null;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("FaceRecognitionEngine.AnalyzeFrames[" + i + "]", ex);
                    analysis.Selection = FaceSelectionStatus.NoFace;
                }

                results.Add(analysis);
            }
        }

        /// <summary>Maps burst analyses onto the pure blink rule (R9.4).</summary>
        public static BlinkResult EvaluateLiveness(IList<FrameAnalysis> frames,
                                                   int cueMs, int captureMs, int blinkWindowMs)
        {
            var blinkFrames = new List<BlinkFrame>();
            if (frames != null)
            {
                foreach (var f in frames)
                {
                    blinkFrames.Add(new BlinkFrame
                    {
                        TimeMs = f.TimeMs,
                        State = f.EyeState,
                        Rect = f.Rect,
                        HasPrimaryFace = f.Selection == FaceSelectionStatus.Ok,
                        ChangeFromPrevious = f.ChangeFromPrevious
                    });
                }
            }

            return BlinkAnalyzer.Analyze(blinkFrames, cueMs, captureMs, blinkWindowMs);
        }

        // ── Public: recognition ─────────────────────────────────────────────
        /// <summary>
        /// Predicts up to 12 sharpest crops and applies multi-frame voting.
        /// </summary>
        public static MatchResult Identify(IList<byte[]> faceCrops)
        {
            return Matcher.Identify(faceCrops);
        }

        /// <summary>Legacy single-crop helper kept while the burst client lands.</summary>
        public static (string EmployeeCode, double Confidence) Recognize(byte[] grayFaceJpeg, HttpContext ctx)
        {
            var match = Identify(new List<byte[]> { grayFaceJpeg });
            if (match != null && match.Accepted)
                return (match.EmployeeCode, match.MedianDistance);

            return (null, match == null ? -1 : match.MedianDistance);
        }

        // ── Legacy helpers ──────────────────────────────────────────────────
        public static Mat BitmapToMat(Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp);
                var mat = new Mat();
                CvInvoke.Imdecode(ms.ToArray(), ImreadModes.AnyColor, mat);
                return mat;
            }
        }

        public static byte[] MatToJpeg(Mat mat)
        {
            using (var buf = new VectorOfByte())
            {
                CvInvoke.Imencode(".jpg", mat, buf);
                return buf.ToArray();
            }
        }

        public static byte[] BitmapToJpeg(Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Jpeg);
                return ms.ToArray();
            }
        }

        // ── Internals ───────────────────────────────────────────────────────
        private sealed class Crop
        {
            public byte[] Jpeg;
            public byte[] GrayBytes;
            public double Sharpness;
            public double Brightness;
        }

        private static Crop BuildCrop(Mat gray, Rectangle rect)
        {
            using (var roi = new Mat(gray, rect))
            using (var resized = new Mat())
            {
                if (roi.IsEmpty) return null;

                CvInvoke.Resize(roi, resized, new Size(FaceWidth, FaceHeight),
                    interpolation: Inter.Linear);

                return new Crop
                {
                    Jpeg = MatToJpeg(resized),
                    GrayBytes = (byte[])resized.GetData(false),
                    Sharpness = ComputeSharpness(resized),
                    Brightness = ComputeBrightness(resized)
                };
            }
        }

        private static double MeanAbsoluteDifference(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length == 0 || a.Length != b.Length)
                return double.NaN;

            long sum = 0;
            for (var i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]);
            return (double)sum / a.Length;
        }

        // ── Eye state for liveness (R9.3) ───────────────────────────────────
        private static EyeState DetectEyeState(Mat gray, Rectangle face, bool useGlasses)
        {
            var bandHeight = (int)Math.Round(face.Height * 0.60);
            if (bandHeight < 10) return EyeState.Unknown;

            var band = Clamp(new Rectangle(face.X, face.Y, face.Width, bandHeight),
                             gray.Width, gray.Height);
            if (band.Width < 10 || band.Height < 10) return EyeState.Unknown;

            var cascade = useGlasses ? RentGlassesCascade() : RentEyeCascade();
            if (cascade == null) return EyeState.Unknown;

            var pool = useGlasses ? GlassesPool : EyePool;
            try
            {
                using (var roi = new Mat(gray, band))
                {
                    var minSide = Math.Max(8, (int)Math.Round(face.Width * 0.12));
                    var eyes = cascade.DetectMultiScale(
                        roi,
                        scaleFactor: 1.1,
                        minNeighbors: 6,
                        minSize: new Size(minSide, minSide),
                        maxSize: new Size(Math.Max(minSide, band.Width),
                                          Math.Max(minSide, band.Height)));

                    if (eyes == null || eyes.Length == 0)
                        return EyeState.Closed;

                    var left = false;
                    var right = false;
                    foreach (var eye in eyes)
                    {
                        if (eye.Width <= 0 || eye.Height <= 0) continue;
                        var centreX = eye.X + eye.Width / 2.0;
                        if (centreX < band.Width / 2.0) left = true;
                        else right = true;
                    }

                    return left && right ? EyeState.Open : EyeState.Unknown;
                }
            }
            finally
            {
                pool.Add(cascade);
            }
        }

        private static bool HasCascade(string virtualPath)
        {
            var path = AppConfig.MapPath(virtualPath);
            return !string.IsNullOrEmpty(path) && File.Exists(path);
        }

        private static CascadeClassifier RentEyeCascade()
        {
            CascadeClassifier cascade;
            if (EyePool.TryTake(out cascade)) return cascade;

            lock (EyeGate)
            {
                var path = AppConfig.MapPath(AppConfig.EyeCascadePath);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    if (!_eyeCascadeMissingLogged)
                    {
                        _eyeCascadeMissingLogged = true;
                        Log.Warn("FaceRecognitionEngine",
                            "Eye cascade missing: " + AppConfig.EyeCascadePath);
                    }
                    return null;
                }

                return new CascadeClassifier(path);
            }
        }

        private static CascadeClassifier RentGlassesCascade()
        {
            CascadeClassifier cascade;
            if (GlassesPool.TryTake(out cascade)) return cascade;

            lock (EyeGate)
            {
                var path = AppConfig.MapPath(AppConfig.EyeGlassesCascadePath);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    if (!_glassesCascadeMissingLogged)
                    {
                        _glassesCascadeMissingLogged = true;
                        Log.Warn("FaceRecognitionEngine",
                            "Eyeglasses cascade missing: " + AppConfig.EyeGlassesCascadePath);
                    }
                    return null;
                }

                return new CascadeClassifier(path);
            }
        }

        private static double ComputeSharpness(Mat gray)
        {
            using (var lap = new Mat())
            {
                CvInvoke.Laplacian(gray, lap, DepthType.Cv64F, 3, 1.0, 0.0, BorderType.Default);
                var mean = new MCvScalar();
                var stddev = new MCvScalar();
                CvInvoke.MeanStdDev(lap, ref mean, ref stddev, null);
                return stddev.V0 * stddev.V0;
            }
        }

        private static double ComputeBrightness(Mat gray)
        {
            var mean = new MCvScalar();
            var stddev = new MCvScalar();
            CvInvoke.MeanStdDev(gray, ref mean, ref stddev, null);
            return mean.V0;
        }

        private static Rectangle Clamp(Rectangle rect, int width, int height)
        {
            var x = Math.Max(0, rect.X);
            var y = Math.Max(0, rect.Y);
            var right = Math.Min(width, rect.X + rect.Width);
            var bottom = Math.Min(height, rect.Y + rect.Height);
            return new Rectangle(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
        }

        private static CascadeClassifier RentCascade()
        {
            CascadeClassifier cascade;
            if (CascadePool.TryTake(out cascade)) return cascade;

            lock (CascadeGate)
            {
                var path = AppConfig.MapPath(AppConfig.HaarCascadePath);
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                    throw new InvalidOperationException(
                        "The Haar face cascade is missing. Expected: " + AppConfig.HaarCascadePath);

                return new CascadeClassifier(path);
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        //  LBPH implementation of IFaceMatcher
        // ═══════════════════════════════════════════════════════════════════
        private sealed class LbphFaceMatcher : IFaceMatcher
        {
            private readonly ReaderWriterLockSlim _lock = new ReaderWriterLockSlim();
            private readonly object _trainGate = new object();

            private LBPHFaceRecognizer _recognizer;
            private List<string> _labels;

            public void Invalidate()
            {
                LBPHFaceRecognizer old;
                _lock.EnterWriteLock();
                try
                {
                    old = _recognizer;
                    _recognizer = null;
                    _labels = null;
                }
                finally
                {
                    _lock.ExitWriteLock();
                }

                if (old != null) old.Dispose();
            }

            public void Warmup()
            {
                try
                {
                    EnsureTrained();
                }
                catch (Exception ex)
                {
                    // No templates is a normal state on a fresh install.
                    Log.Warn("FaceRecognitionEngine.Warmup", ex.Message);
                }
            }

            public MatchResult Identify(IList<byte[]> faceCrops)
            {
                var notRecognised = new MatchResult
                {
                    Code = MatchResult.CodeNotRecognised,
                    MedianDistance = double.MaxValue
                };

                if (faceCrops == null || faceCrops.Count == 0)
                    return notRecognised;

                var prepared = PrepareCrops(faceCrops);
                try
                {
                    if (!EnsureTrained())
                    {
                        return new MatchResult
                        {
                            Code = MatchResult.CodeNoTemplates,
                            MedianDistance = double.MaxValue
                        };
                    }

                    var threshold = AppConfig.RecognitionThreshold;
                    var minAgree = AppConfig.RecognitionMinAgreePercent;
                    var votes = new List<VoteFrame>();

                    _lock.EnterReadLock();
                    try
                    {
                        if (_recognizer == null || _labels == null)
                        {
                            return new MatchResult
                            {
                                Code = MatchResult.CodeNoTemplates,
                                MedianDistance = double.MaxValue
                            };
                        }

                        foreach (var item in prepared)
                        {
                            var prediction = _recognizer.Predict(item.Mat);
                            string label = null;
                            if (prediction.Label >= 0 && prediction.Label < _labels.Count)
                                label = _labels[prediction.Label];

                            votes.Add(new VoteFrame { Label = label, Distance = prediction.Distance });
                        }
                    }
                    finally
                    {
                        _lock.ExitReadLock();
                    }

                    var vote = RecognitionVoting.Decide(votes, threshold, minAgree);
                    return new MatchResult
                    {
                        Code = vote.Code,
                        EmployeeCode = vote.EmployeeCode,
                        MedianDistance = vote.MedianDistance,
                        VotePercent = vote.VotePercent,
                        WinnerVotes = vote.WinnerVotes,
                        EvaluatedFrames = vote.EvaluatedFrames
                    };
                }
                finally
                {
                    foreach (var item in prepared) item.Mat.Dispose();
                }
            }

            private sealed class PreparedCrop
            {
                public Mat Mat;
                public double Sharpness;
            }

            private static List<PreparedCrop> PrepareCrops(IList<byte[]> faceCrops)
            {
                var prepared = new List<PreparedCrop>();
                foreach (var bytes in faceCrops)
                {
                    if (bytes == null || bytes.Length == 0) continue;

                    Mat gray = null;
                    try
                    {
                        using (var color = new Mat())
                        {
                            CvInvoke.Imdecode(bytes, ImreadModes.Color, color);
                            if (color.IsEmpty) continue;

                            gray = new Mat();
                            CvInvoke.CvtColor(color, gray, ColorConversion.Bgr2Gray);
                        }

                        var resized = new Mat();
                        CvInvoke.Resize(gray, resized, new Size(FaceWidth, FaceHeight),
                            interpolation: Inter.Linear);
                        gray.Dispose();

                        prepared.Add(new PreparedCrop
                        {
                            Mat = resized,
                            Sharpness = ComputeSharpness(resized)
                        });
                    }
                    catch
                    {
                        if (gray != null) gray.Dispose();
                    }
                }

                return prepared
                    .OrderByDescending(p => p.Sharpness)
                    .Take(12)
                    .ToList();
            }

            private bool EnsureTrained()
            {
                _lock.EnterReadLock();
                try
                {
                    if (_recognizer != null) return true;
                }
                finally
                {
                    _lock.ExitReadLock();
                }

                lock (_trainGate)
                {
                    _lock.EnterReadLock();
                    try
                    {
                        if (_recognizer != null) return true;
                    }
                    finally
                    {
                        _lock.ExitReadLock();
                    }

                    var records = FaceTemplateRepository.GetAllFaceRecords();
                    if (records == null || records.Count == 0) return false;

                    var labels = new List<string>();
                    var codeMap = new Dictionary<string, int>(StringComparer.Ordinal);
                    var images = new VectorOfMat();
                    var labelVector = new VectorOfInt();
                    var owned = new List<Mat>();
                    LBPHFaceRecognizer trained = null;

                    try
                    {
                        foreach (var record in records)
                        {
                            if (record.ImageData == null || record.ImageData.Length == 0) continue;

                            var code = (record.EmployeeCode ?? string.Empty).Trim();
                            if (code.Length == 0) continue;

                            int label;
                            if (!codeMap.TryGetValue(code, out label))
                            {
                                label = labels.Count;
                                codeMap[code] = label;
                                labels.Add(code);
                            }

                            var crop = DecodeGray100(record.ImageData);
                            if (crop == null) continue;

                            owned.Add(crop);
                            images.Push(crop);
                            labelVector.Push(new[] { label });
                        }

                        if (owned.Count == 0) return false;

                        // threshold: double.MaxValue keeps every real distance visible (R8.2).
                        trained = new LBPHFaceRecognizer(1, 8, 8, 8, double.MaxValue);
                        trained.Train(images, labelVector);

                        _lock.EnterWriteLock();
                        try
                        {
                            var old = _recognizer;
                            _recognizer = trained;
                            _labels = labels;
                            trained = null;
                            old?.Dispose();
                        }
                        finally
                        {
                            _lock.ExitWriteLock();
                        }

                        return true;
                    }
                    finally
                    {
                        if (trained != null) trained.Dispose();
                        images.Dispose();
                        labelVector.Dispose();
                        foreach (var mat in owned) mat.Dispose();
                    }
                }
            }

            private static Mat DecodeGray100(byte[] jpeg)
            {
                try
                {
                    using (var color = new Mat())
                    {
                        CvInvoke.Imdecode(jpeg, ImreadModes.Color, color);
                        if (color.IsEmpty) return null;

                        var gray = new Mat();
                        CvInvoke.CvtColor(color, gray, ColorConversion.Bgr2Gray);

                        var resized = new Mat();
                        CvInvoke.Resize(gray, resized, new Size(FaceWidth, FaceHeight),
                            interpolation: Inter.Linear);
                        gray.Dispose();
                        return resized;
                    }
                }
                catch
                {
                    return null;
                }
            }
        }
    }
}
