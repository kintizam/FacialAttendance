using System;
using System.Collections.Generic;
using System.Configuration;
using System.Drawing;
using System.IO;
using System.Web;
using Emgu.CV;
using Emgu.CV.CvEnum;
using Emgu.CV.Face;
using Emgu.CV.Structure;
using Emgu.CV.Util;

namespace FacialAttendance
{
    // ═══════════════════════════════════════════════════════════════════════
    //  FaceRecognitionEngine.cs
    //  Wraps Emgu.CV cascade detection + LBPH face recognition.
    //  Thread-safe singleton via lock; cache invalidated on new registration.
    // ═══════════════════════════════════════════════════════════════════════
    public static class FaceRecognitionEngine
    {
        // ── Singleton recognizer cache ───────────────────────────────────────
        private static LBPHFaceRecognizer _recognizer;
        private static List<string>       _labelMap;   // index → employee_code
        private static readonly object    _lock = new object();

        // ── Constants ────────────────────────────────────────────────────────
        private const int FaceWidth  = 100;
        private const int FaceHeight = 100;

        // Threshold: LBPH confidence — lower is better. ~80 is a practical default.
        private static double Threshold =>
            double.TryParse(ConfigurationManager.AppSettings["RecognitionThreshold"],
                            out double t) ? t : 80.0;

        // ── Cascade classifier path ──────────────────────────────────────────
        private static string CascadePath(HttpContext ctx) =>
            ctx.Server.MapPath(
                ConfigurationManager.AppSettings["HaarCascadePath"]
                ?? "~/App_Data/haarcascade_frontalface_default.xml");

        // ── Public: invalidate cache after new registration ──────────────────
        public static void InvalidateCache()
        {
            lock (_lock)
            {
                _recognizer?.Dispose();
                _recognizer = null;
                _labelMap   = null;
            }
        }

        // ── Public: detect faces in an image ────────────────────────────────
        /// <summary>
        /// Detects faces in a JPEG byte array.
        /// Returns array of cropped, grayscale, normalised face bitmaps (100×100).
        /// Also outputs the rectangles for UI overlay.
        /// </summary>
        public static List<(byte[] GrayFaceJpeg, Rectangle Rect)>
            DetectFaces(byte[] jpegBytes, HttpContext ctx)
        {
            var results = new List<(byte[] GrayFaceJpeg, Rectangle Rect)>();

            using (var ms  = new MemoryStream(jpegBytes))
            using (var bmp = new Bitmap(ms))
            using (var colorMat = BitmapToMat(bmp))
            using (var grayMat  = new Mat())
            {
                CvInvoke.CvtColor(colorMat, grayMat, ColorConversion.Bgr2Gray);
                CvInvoke.EqualizeHist(grayMat, grayMat);

                using (var cascade = new CascadeClassifier(CascadePath(ctx)))
                {
                    var faces = cascade.DetectMultiScale(
                        grayMat,
                        scaleFactor:    1.1,
                        minNeighbors:   4,
                        minSize:        new Size(60, 60),
                        maxSize:        new Size(400, 400));

                    foreach (var rect in faces)
                    {
                        using (var faceRoi = new Mat(grayMat, rect))
                        using (var resized = new Mat())
                        {
                            CvInvoke.Resize(faceRoi, resized,
                                            new Size(FaceWidth, FaceHeight),
                                            interpolation: Inter.Linear);

                            results.Add((MatToJpeg(resized), rect));
                        }
                    }
                }
            }
            return results;
        }

        // ── Public: train recognizer from DB ────────────────────────────────
        private static void EnsureTrained(HttpContext ctx)
        {
            lock (_lock)
            {
                if (_recognizer != null) return;

                var records = DatabaseHelper.GetAllFaceRecords();
                if (records.Count == 0)
                    throw new InvalidOperationException(
                        "No face templates in Emp_Registation. Register employees first.");

                _labelMap = new List<string>();
                var images = new VectorOfMat();
                var labels = new VectorOfInt();

                int labelIdx = 0;
                // Group by employee_code so all captures share one label
                var codeMap = new Dictionary<string, int>();

                foreach (var rec in records)
                {
                    if (!codeMap.ContainsKey(rec.EmployeeCode))
                    {
                        codeMap[rec.EmployeeCode] = labelIdx;
                        _labelMap.Add(rec.EmployeeCode);
                        labelIdx++;
                    }

                    using (var ms  = new MemoryStream(rec.ImageData))
                    using (var bmp = new Bitmap(ms))
                    using (var mat = BitmapToMat(bmp))
                    using (var gray = new Mat())
                    using (var resized = new Mat())
                    {
                        // Convert stored image to 100×100 gray
                        if (mat.NumberOfChannels > 1)
                            CvInvoke.CvtColor(mat, gray, ColorConversion.Bgr2Gray);
                        else
                            mat.CopyTo(gray);

                        CvInvoke.Resize(gray, resized,
                                        new Size(FaceWidth, FaceHeight));

                        var clone = resized.Clone();   // VectorOfMat takes ownership
                        images.Push(clone);
                        labels.Push(new[] { codeMap[rec.EmployeeCode] });
                    }
                }

                _recognizer = new LBPHFaceRecognizer(
                    radius: 1, neighbors: 8, gridX: 8, gridY: 8,
                    threshold: Threshold);
                _recognizer.Train(images, labels);
            }
        }

        // ── Public: recognise a single face crop ────────────────────────────
        /// <summary>
        /// Recognises a 100×100 gray JPEG crop.
        /// Returns (employee_code, confidence) or (null, -1) on no match.
        /// </summary>
        public static (string EmployeeCode, double Confidence)
            Recognize(byte[] grayFaceJpeg, HttpContext ctx)
        {
            EnsureTrained(ctx);

            using (var ms  = new MemoryStream(grayFaceJpeg))
            using (var bmp = new Bitmap(ms))
            using (var mat = BitmapToMat(bmp))
            using (var gray = new Mat())
            {
                if (mat.NumberOfChannels > 1)
                    CvInvoke.CvtColor(mat, gray, ColorConversion.Bgr2Gray);
                else
                    mat.CopyTo(gray);

                var result = _recognizer.Predict(gray);

                if (result.Label < 0 || result.Distance > Threshold)
                    return (null, result.Distance);

                lock (_lock)
                {
                    if (result.Label >= _labelMap.Count)
                        return (null, result.Distance);

                    return (_labelMap[result.Label], result.Distance);
                }
            }
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        /* public static Mat BitmapToMat(Bitmap bmp)
         {
             var mat = new Mat();
             using (var img = bmp.ToImage<Emgu.CV.Structure.Bgr, byte>())
                 mat = img.Mat.Clone();
             return mat;
         }*/

        public static Mat BitmapToMat(Bitmap bmp)
        {
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Bmp);
                byte[] buffer = ms.ToArray();
                Mat mat = new Mat();
                CvInvoke.Imdecode(buffer, ImreadModes.AnyColor, mat);
                return mat;
            }
        }

        public static byte[] MatToJpeg(Mat mat)
        {
            using (var buf = new Emgu.CV.Util.VectorOfByte())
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
    }
}
