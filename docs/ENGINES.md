# Engines — detection, recognition, liveness

Three areas do the computer-vision work:

| Area | Files | Responsibility |
|------|-------|----------------|
| `FaceRecognitionEngine` | `FacialAttendance/FaceRecognitionEngine.cs` | cascade detection, quality metrics, 100×100 crops, LBPH matching, liveness mapping |
| Pure rules | `FacialAttendance/Logic/FaceSelector.cs`, `RecognitionVoting.cs`, `BlinkAnalyzer.cs`, `LivenessChallenge.cs` | decisions with no framework/camera dependency |
| `FrameHandler` | `FacialAttendance/Handlers/FrameHandler.ashx.cs` | orchestration, limits, audit |

This document is the implementation-level reference: geometry, formulas,
thresholds and lock/caching semantics.

---

## 1. FaceRecognitionEngine

### 1.1 Preprocessing

`Preprocess(byte[] jpeg)`:

1. `Imdecode` the JPEG as colour;
2. `CvtColor(Bgr2Gray)`;
3. `EqualizeHist` on the whole frame (historic behaviour, improves detection
   under uneven light).

The caller owns the returned `Mat` and must dispose it.

### 1.2 Detection

`DetectFaceRects(Mat gray, int minSizePx)`:

* Haar frontal-face cascade, `scaleFactor=1.1`, `minNeighbors=5`,
  `minSize=(min,min)` with `min = max(20, minSizePx)`;
* results filtered to positive width/height and **ordered largest-first**.

The cascade is **pooled** (`CascadePool`): a rented classifier is returned to
the pool in `finally`, so the 930 KB XML is not re-read on every scan.
`DetectFaces` also uses a **half-resolution** detection path once a burst is
slow (`_fastMode`, set when `AnalyzeFrames` exceeds 2.5 s), scaling rectangles
back to full resolution.

### 1.3 Crops and quality

For each face, `BuildCrop` clamps the rectangle to the frame, resizes to
**100×100** with linear interpolation, and records:

| Metric | Formula | Used by |
|--------|---------|---------|
| `Sharpness` | Laplacian variance | enrolment gate (`< 60` blurry), sharpest-frame selection |
| `Brightness` | mean gray value | enrolment gate (`< 60` dark, `> 200` bright) |

The JPEG crop is the only thing persisted (`Emp_Registation.ImageData`); frames
are never stored.

### 1.4 Recognition (LBPH)

`Identify(IList<byte[]> crops)`:

1. prepare each crop to 100×100 gray, compute its sharpness;
2. keep at most **12 sharpest** crops;
3. lazily train a process-wide `LBPHFaceRecognizer(radius=1, neighbors=8,
   gridX=8, gridY=8, threshold=double.MaxValue)` from every
   `Emp_Registation` row;
4. predict each prepared crop to get `(label, distance)`;
5. pass the per-frame votes to `RecognitionVoting.Decide`.

The recogniser is trained with `double.MaxValue`, so it always returns the
**real** LBPH distance; the application threshold is applied in the voting
rule. That makes calibration meaningful.

Concurrency: the recogniser is guarded by a `ReaderWriterLockSlim`. Training
happens under the write lock and swaps a fully-built instance; prediction takes
the read lock. `InvalidateCache()` is called after enrolment so a new employee
is recognised without an app restart.

`Warmup()` trains once at page load and swallows "no templates yet", so the
first scan is not penalised.

### 1.5 Multi-frame voting

`RecognitionVoting.Decide(frames, threshold, minAgreePercent)`:

* a frame votes only when it has a label and `distance <= threshold`;
* the winner is the label with the most votes (ties by lower median distance);
* fewer than **3** winner votes → `NOT_RECOGNISED`;
* a tie for most votes → `AMBIGUOUS_IDENTITY`;
* required quorum = `max(3, floor(minAgreePercent / 100 × evaluatedFrames))`;
* a runner-up with at least **30 %** of the winner's votes →
  `AMBIGUOUS_IDENTITY`;
* otherwise, with a median distance within the threshold → `OK`.

> **Deviation:** the brief says "ceil" for the quorum; the implementation uses
> `floor` with an absolute minimum of 3 so the acceptance case "7/12 votes at
> 60 %" is accepted. This is documented in the final report.

`VotePercent` is `round(winnerVotes × 100 / evaluatedFrames)`.

---

## 2. FaceSelector

Per frame, `PickPrimary(faces, minFacePx, secondFaceAreaRatio, out primary)`:

* no positive-area face → `NoFace`;
* order by area descending;
* largest side < `MinFacePx` → `TooSmall`;
* a second face with area ≥ `SecondFaceAreaRatio × largestArea` →
  `MultipleFaces`;
* otherwise `Ok`, returning the largest face.

Small distant bystanders are ignored. The handler adds a **burst-level** rule:
if at least 20 % of frames report multiple faces, the whole scan is
`MULTIPLE_FACES`.

---

## 3. Liveness (Layer A)

### 3.1 Challenge

`LivenessChallenge` stores one pending challenge per session:

* random id, random cue in `[LivenessCueMinMs, LivenessCueMaxMs]`;
* capture duration `LivenessCaptureMs`, rate `LivenessFps`;
* single use (`TryConsume` removes it);
* TTL `ChallengeTtlSeconds`.

Three consecutive failures lock the session for **30 seconds**
(`LivenessChallenge.GetLockRemainingSeconds`), enforced server-side in both
`challenge` and `checkin`/`checkout`.

### 3.2 Eye state

For the primary face, `DetectEyeState` runs the eye cascade on the upper **60 %**
of the face rectangle:

* at least two detected eyes → `Open`;
* zero detected eyes → `Closed`;
* exactly one → `Unknown`.

If the plain eye cascade finds **no open eyes anywhere** in the burst, the
eyeglasses cascade (`haarcascade_eye_tree_eyeglasses.xml`) is tried and its
states replace the first pass. This avoids rejecting people who wear glasses.

### 3.3 BlinkAnalyzer

Input is an ordered series of `BlinkFrame`
(`TimeMs`, `State`, `Rect`, `HasPrimaryFace`, `ChangeFromPrevious`). The rule
fails when any of these holds:

| Check | Threshold |
|-------|-----------|
| too few frames | `< 5` |
| timestamps not strictly increasing | any |
| capture span outside requested duration | `> 30 %` off |
| frozen / duplicated frames | `≥ 90 %` of pairs have mean diff `< 0.5` |
| primary face present in too few frames | `< 70 %` |
| open-eye frames before the cue | `< 3` |
| eyes closed in one run | `> 700 ms` |
| blink duration | `< 60 ms` or `> 700 ms` |
| face rectangle movement during blink | IoU `< 0.7` |

A valid blink is a `Closed` run (at most one `Unknown` at an edge) bounded by
`Open` frames, with onset inside `[cueMs, cueMs + blinkWindowMs]`. It passes only
when at least one such blink exists after the cue.

### 3.4 Replay resistance

* the cue time is **random** per scan and single-use;
* the burst must be internally consistent (timestamps, span, motion);
* frozen/duplicated frames are rejected;
* a previous success cannot be replayed because its challenge is consumed and
  expires.

### 3.5 Layer B (optional ONNX)

If `App_Data/antispoof.onnx` is present, a MiniFASNet-style model can be scored
with OpenCV DNN and required to reach `AntiSpoofMinScore`. **No model file
ships in this repository, so Layer B is disabled**; it is never a hard
dependency.

---

## 4. Limits and resource handling

| Limit | Value |
|-------|-------|
| frames per burst | 60 |
| bytes per frame | 300 KB |
| total burst | 12 MB |
| crop sent to recogniser | 100×100 gray |
| crops actually predicted | 12 sharpest |

Every `Mat` and `Bitmap` is in a `using` (or explicitly disposed). Cascades are
pooled; the recogniser is replaced only after a successful training pass.
`AnalyzeFrames` catches per-frame failures, logs them, and marks that frame
`NoFace`, so one corrupt JPEG cannot fail the whole scan.
