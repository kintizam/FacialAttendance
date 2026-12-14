<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Register.aspx.cs"
         Inherits="FacialAttendance.Register" %>
<!DOCTYPE html>
<html lang="en">
<head runat="server">
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>FaceTrack — Employee Registration</title>
    <link rel="preconnect" href="https://fonts.googleapis.com" />
    <link href="https://fonts.googleapis.com/css2?family=Syne:wght@600;700;800&family=DM+Mono:wght@300;400;500&display=swap" rel="stylesheet" />
    <style>
        :root {
            --bg:      #04080f; --surface: #0b1220; --card: #111927;
            --border:  #1e2d45; --accent:  #00e5ff; --text: #e8f4fd;
            --muted:   #4a6080; --success: #00d97e; --warn: #ffb84d;
            --danger:  #ff4d6d;
        }
        *, *::before, *::after { box-sizing: border-box; margin: 0; padding: 0; }
        body {
            background: var(--bg); color: var(--text);
            font-family: 'DM Mono', monospace; min-height: 100vh;
        }
        body::before {
            content:''; position:fixed; inset:0;
            background-image:
                linear-gradient(rgba(0,229,255,.03) 1px, transparent 1px),
                linear-gradient(90deg, rgba(0,229,255,.03) 1px, transparent 1px);
            background-size:40px 40px; pointer-events:none; z-index:0;
        }

        /* ── Top bar ── */
        .topbar {
            position:sticky; top:0; z-index:100;
            background:rgba(4,8,15,.85);
            backdrop-filter:blur(12px);
            border-bottom:1px solid var(--border);
            padding:.9rem 2rem;
            display:flex; align-items:center; gap:1rem;
        }
        .back-btn {
            background:transparent; border:1px solid var(--border);
            color:var(--muted); border-radius:8px; padding:.35rem .8rem;
            font-family:'DM Mono',monospace; font-size:.75rem; cursor:pointer;
            transition:all .2s;
        }
        .back-btn:hover { border-color:var(--accent); color:var(--accent); }
        .page-title { font-family:'Syne',sans-serif; font-weight:700; font-size:1.05rem; }
        .badge {
            margin-left:auto; font-size:.65rem; letter-spacing:.12em;
            background:rgba(0,229,255,.08); border:1px solid rgba(0,229,255,.2);
            color:var(--accent); border-radius:999px; padding:.3rem .9rem;
            text-transform:uppercase;
        }

        /* ── Layout ── */
        .page { position:relative; z-index:1; max-width:1100px; margin:0 auto; padding:2rem; }

        .two-col {
            display:grid; grid-template-columns:1fr 1fr; gap:1.5rem;
            margin-bottom:1.5rem;
        }
        @media(max-width:768px){ .two-col{ grid-template-columns:1fr; } }

        /* ── Panels ── */
        .panel {
            background:var(--card); border:1px solid var(--border);
            border-radius:14px; overflow:hidden;
        }
        .panel-header {
            padding:1rem 1.4rem; border-bottom:1px solid var(--border);
            display:flex; align-items:center; gap:.7rem;
            font-size:.8rem; font-weight:500; letter-spacing:.06em;
            color:var(--muted); text-transform:uppercase;
        }
        .panel-header .dot {
            width:8px;height:8px;border-radius:50%;
            background:var(--accent); animation:pulse 2s ease-in-out infinite;
        }
        @keyframes pulse{ 0%,100%{opacity:1}50%{opacity:.3} }
        .panel-body { padding:1.2rem; }

        /* ── Video / image containers ── */
        .cam-box {
            width:100%; aspect-ratio:4/3;
            background:#000;
            border-radius:8px; overflow:hidden;
            display:flex; align-items:center; justify-content:center;
            position:relative;
        }
        .cam-box video, .cam-box img { width:100%; height:100%; object-fit:cover; }
        .cam-overlay {
            position:absolute; inset:0;
            border:2px solid var(--accent);
            border-radius:8px; pointer-events:none;
            animation:scanline 3s linear infinite;
        }
        @keyframes scanline{
            0%{ box-shadow:inset 0 -100% 0 rgba(0,229,255,.04); }
            100%{ box-shadow:inset 0 100% 0 rgba(0,229,255,.04); }
        }
        .cam-placeholder {
            text-align:center; color:var(--muted); padding:2rem;
        }
        .cam-placeholder .icon { font-size:3rem; margin-bottom:.8rem; }
        .cam-placeholder p { font-size:.78rem; }

        #imgFaceCrop {
            width:100%; height:100%; object-fit:cover;
            filter: grayscale(1) contrast(1.1);
        }

        /* ── Form controls ── */
        .form-section { background:var(--card); border:1px solid var(--border); border-radius:14px; padding:1.4rem; }
        .form-row { display:grid; grid-template-columns:1fr 1fr; gap:1rem; margin-bottom:1rem; }
        @media(max-width:600px){ .form-row{ grid-template-columns:1fr; } }

        label { display:block; font-size:.72rem; letter-spacing:.08em; color:var(--muted); margin-bottom:.4rem; text-transform:uppercase; }

        select, input[type=text] {
            width:100%; background:var(--surface); border:1px solid var(--border);
            color:var(--text); border-radius:8px; padding:.6rem .9rem;
            font-family:'DM Mono',monospace; font-size:.82rem;
            transition:border-color .2s;
        }
        select:focus, input:focus {
            outline:none; border-color:var(--accent);
            box-shadow:0 0 0 3px rgba(0,229,255,.1);
        }
        select option { background:var(--surface); }

        /* ── Buttons ── */
        .btn-row { display:flex; gap:1rem; flex-wrap:wrap; margin-top:1.2rem; }
        .btn {
            flex:1; min-width:140px;
            padding:.75rem 1.2rem;
            border:none; border-radius:10px;
            font-family:'DM Mono',monospace; font-size:.82rem;
            font-weight:500; cursor:pointer;
            transition:all .2s ease; letter-spacing:.04em;
        }
        .btn-primary {
            background:var(--accent); color:#04080f;
        }
        .btn-primary:hover { background:#33edff; transform:translateY(-1px); }
        .btn-primary:disabled { opacity:.4; cursor:not-allowed; transform:none; }

        .btn-success {
            background:var(--success); color:#04080f;
        }
        .btn-success:hover { background:#33e8a0; transform:translateY(-1px); }
        .btn-success:disabled { opacity:.4; cursor:not-allowed; transform:none; }

        .btn-outline {
            background:transparent; color:var(--muted);
            border:1px solid var(--border);
        }
        .btn-outline:hover { border-color:var(--muted); color:var(--text); }

        /* ── Session bar ── */
        .session-bar {
            display:flex; flex-wrap:wrap; align-items:center; gap:.5rem;
            background:var(--card); border:1px solid var(--border);
            border-radius:10px; padding:.55rem .9rem; margin-bottom:1.5rem;
            font-size:.72rem; color:var(--muted);
        }
        .session-bar strong { color:var(--text); font-weight:500; }
        .session-bar a {
            margin-left:auto; color:var(--accent); text-decoration:none;
            border:1px solid rgba(0,229,255,.25); border-radius:6px; padding:.2rem .6rem;
        }
        .session-bar a:hover { background:rgba(0,229,255,.08); }

        .server-error {
            display:block; margin-bottom:1rem; padding:.75rem 1rem;
            border-radius:8px; font-size:.8rem;
            background:rgba(255,77,109,.12); border:1px solid rgba(255,77,109,.3);
            color:var(--danger);
        }

        /* ── Capture progress ── */
        .capture-progress { margin-top:1.2rem; }
        .capture-prompt {
            font-size:.8rem; color:var(--text); margin-bottom:.55rem;
            min-height:1.2em;
        }
        .progress-track {
            width:100%; height:8px; background:var(--surface);
            border:1px solid var(--border); border-radius:999px; overflow:hidden;
        }
        .progress-bar {
            width:0%; height:100%; background:var(--accent);
            transition:width .25s ease;
        }
        .capture-count { margin-top:.45rem; font-size:.7rem; color:var(--muted); }
        .replace-check {
            display:block; margin-top:1rem; font-size:.78rem; color:var(--muted);
        }
        .replace-check input { margin-right:.45rem; vertical-align:middle; }

        /* ── Status message ── */
        #statusMsg {
            margin-top:1rem; padding:.8rem 1rem;
            border-radius:8px; font-size:.8rem;
            display:none;
        }
        #statusMsg.ok   { background:rgba(0,217,126,.12); border:1px solid rgba(0,217,126,.3); color:var(--success); }
        #statusMsg.err  { background:rgba(255,77,109,.12); border:1px solid rgba(255,77,109,.3); color:var(--danger); }
        #statusMsg.info { background:rgba(0,229,255,.08);  border:1px solid rgba(0,229,255,.2); color:var(--accent); }

        /* ── Canvas (hidden — used for frame capture) ── */
        canvas { display:none; }

        /* ── Spinner ── */
        .spinner {
            display:inline-block; width:14px;height:14px;
            border:2px solid rgba(4,8,15,.4); border-top-color:#04080f;
            border-radius:50%; animation:spin .6s linear infinite;
            vertical-align:middle; margin-right:.4rem;
        }
        @keyframes spin{ to{ transform:rotate(360deg); } }
    </style>
</head>
<body>
    <form id="form1" runat="server">
        <!-- Hidden server-side storage for captured face -->
        <asp:HiddenField ID="hfFaceBase64" runat="server" />
        <asp:HiddenField ID="hfEmpCode"    runat="server" />

        <div class="topbar">
            <button type="button" class="back-btn" onclick="location.href='DashBoard.aspx'">← Back</button>
            <span class="page-title">Employee Registration</span>
            <span class="badge">Emgu.CV Detection</span>
        </div>

        <div class="page">

            <div class="session-bar">
                <span>Signed in as <strong><%: FacialAttendance.Security.Auth.UserId %></strong></span>
                <span>·</span>
                <span><%: FacialAttendance.Security.Auth.Role %></span>
                <span>·</span>
                <span>Branch <%: FacialAttendance.Security.Auth.BranchCode %></span>
                <a href="Logout.aspx">Logout</a>
            </div>

            <asp:Label ID="lblPageError" runat="server" CssClass="server-error" Visible="false" role="alert"></asp:Label>

            <div class="two-col">
                <!-- ── Live Stream ── -->
                <div class="panel">
                    <div class="panel-header"><div class="dot"></div>Live Camera Feed</div>
                    <div class="panel-body">
                        <div class="cam-box" id="camBox">
                            <video id="videoFeed" autoplay playsinline muted></video>
                            <div class="cam-overlay"></div>
                        </div>
                        <canvas id="captureCanvas"></canvas>
                    </div>
                </div>

                <!-- ── Detected Face Crop ── -->
                <div class="panel">
                    <div class="panel-header"><div class="dot" style="background:var(--success)"></div>Detected Face (Greyscale)</div>
                    <div class="panel-body">
                        <div class="cam-box">
                            <div id="facePlaceholder" class="cam-placeholder">
                                <div class="icon">🔲</div>
                                <p>Detected face will appear here after capture</p>
                            </div>
                            <%-- Server-side Image control for postback display --%>
                            <asp:Image ID="imgFaceCrop" runat="server" CssClass="" style="display:none;width:100%;height:100%;object-fit:cover;filter:grayscale(1)" AlternateText="Detected Face" />
                        </div>
                    </div>
                </div>
            </div>

            <!-- ── Form Section ── -->
            <div class="form-section">
                <div class="form-row">
                    <div>
                        <label for="ddlEmployee">Select Employee</label>
                        <asp:DropDownList ID="ddlEmployee" runat="server"
                            CssClass=""
                            onchange="onEmployeeChange(this)">
                        </asp:DropDownList>
                    </div>
                    <div>
                        <label>Employee Code</label>
                        <input type="text" id="txtEmpCodeDisplay" readonly placeholder="Auto-filled from selection" />
                    </div>
                </div>

                <div class="btn-row">
                    <button type="button" id="btnStartCam" class="btn btn-outline" onclick="startCamera()">📷 Start Camera</button>
                    <button type="button" id="btnCapture"  class="btn btn-primary" onclick="startGuidedCapture()" disabled>🔍 Start Guided Capture</button>
                    <asp:Button ID="btnSave" runat="server" Text="💾 Save to Database"
                        CssClass="btn btn-success"
                        OnClick="btnSave_Click"
                        Enabled="false" />
                </div>

                <div class="capture-progress">
                    <div class="capture-prompt" id="promptText">Select an employee, start the camera, then begin the guided capture.</div>
                    <div class="progress-track"><div class="progress-bar" id="progressBar"></div></div>
                    <div class="capture-count" id="sampleCount">0 / <%= FacialAttendance.AppConfig.RegisterSamplesRequired %> samples</div>
                </div>

                <asp:CheckBox ID="chkReplace" runat="server" CssClass="replace-check"
                    Text=" Replace existing templates for this employee" />

                <div id="statusMsg"></div>
            </div>

        </div><!-- /page -->
    </form>

    <script>
    // ═══════════════════════════════════════════════════════════════════════
    //  Register.aspx — Client-side JavaScript Bridge
    //  WebRTC camera → canvas capture → POST to FrameHandler.ashx?action=detect
    // ═══════════════════════════════════════════════════════════════════════

    const video   = document.getElementById('videoFeed');
    const canvas  = document.getElementById('captureCanvas');
    const ctx     = canvas.getContext('2d');
    const hfBase64 = document.getElementById('<%= hfFaceBase64.ClientID %>');
    const hfCode   = document.getElementById('<%= hfEmpCode.ClientID %>');

    let stream    = null;
    let running   = false;
    let samples   = [];
    let lastGray  = null;

    const REQUIRED = <%= FacialAttendance.AppConfig.RegisterSamplesRequired %>;

    const PROMPTS = [
        'Look straight ahead',
        'Look straight ahead',
        'Look straight ahead',
        'Turn your head slightly LEFT',
        'Turn your head slightly RIGHT',
        'Tilt your head slightly UP',
        'Tilt your head slightly DOWN',
        'Neutral expression',
        'Look straight ahead',
        'Turn your head slightly LEFT',
        'Turn your head slightly RIGHT',
        'Neutral expression'
    ];

    function buildPrompts(count) {
        const list = PROMPTS.slice();
        while (list.length < count) list.push('Look straight ahead');
        return list.slice(0, count);
    }

    function sleep(ms) {
        return new Promise(res => setTimeout(res, ms));
    }

    // ── Employee dropdown change ──────────────────────────────────────────
    function onEmployeeChange(sel) {
        if (running) return;
        const opt = sel.options[sel.selectedIndex];
        const code = opt.getAttribute('data-code') || '';
        document.getElementById('txtEmpCodeDisplay').value = code;
        hfCode.value = code;
        resetSamples();
        if (code) {
            showStatus('Employee selected. Start the camera and begin the guided capture.', 'info');
        }
    }

    function resetSamples() {
        samples  = [];
        lastGray = null;
        hfBase64.value = '';
        setProgress(0, 0);
        document.getElementById('<%= btnSave.ClientID %>').disabled = true;
        document.getElementById('promptText').textContent =
            'Select an employee, start the camera, then begin the guided capture.';
    }

    // ── Start camera ──────────────────────────────────────────────────────
    async function startCamera() {
        try {
            stream = await navigator.mediaDevices.getUserMedia({
                video: { width: { ideal: 640 }, height: { ideal: 480 }, facingMode: 'user' },
                audio: false
            });
            video.srcObject = stream;
            document.getElementById('btnCapture').disabled = false;
            document.getElementById('btnStartCam').textContent = '✅ Camera Active';
            document.getElementById('promptText').textContent =
                'Camera ready. Select an employee and click "Start Guided Capture".';
            showStatus('Camera started. Select an employee and click Start Guided Capture.', 'info');
        } catch (err) {
            showStatus('Camera access was denied or is unavailable. Serve the site over HTTPS or use localhost.', 'err');
        }
    }

    // ── One detect request (raw JPEG) ─────────────────────────────────────
    async function detectFrame() {
        canvas.width  = video.videoWidth  || 640;
        canvas.height = video.videoHeight || 480;
        ctx.drawImage(video, 0, 0, canvas.width, canvas.height);

        const blob = await new Promise(res => canvas.toBlob(res, 'image/jpeg', 0.85));

        const resp = await fetch('Handlers/FrameHandler.ashx?action=detect', {
            method: 'POST',
            headers: { 'Content-Type': 'application/octet-stream', 'X-FA-Request': '1' },
            body: blob,
            credentials: 'same-origin'
        });

        if (resp.status === 401) {
            location.href = 'Default.aspx';
            return { ok: false, status: 'auth' };
        }
        if (resp.status === 403) {
            return { ok: false, status: 'forbidden', message: 'Administrator access is required.' };
        }

        const data = await resp.json();
        return { ok: !!data.success, status: data.code, message: data.message, data: data };
    }

    // ── Grayscale 100×100 pixel compare (near-duplicate guard) ────────────
    function toGray100(base64) {
        return new Promise((resolve, reject) => {
            const img = new Image();
            img.onload = () => {
                const c = document.createElement('canvas');
                c.width = 100; c.height = 100;
                const g = c.getContext('2d');
                g.drawImage(img, 0, 0, 100, 100);
                const src = g.getImageData(0, 0, 100, 100).data;
                const gray = new Uint8ClampedArray(100 * 100);
                for (let i = 0; i < gray.length; i++) {
                    gray[i] = Math.round(0.299 * src[i * 4] +
                                         0.587 * src[i * 4 + 1] +
                                         0.114 * src[i * 4 + 2]);
                }
                resolve(gray);
            };
            img.onerror = reject;
            img.src = 'data:image/jpeg;base64,' + base64;
        });
    }

    function meanAbsDiff(a, b) {
        let sum = 0;
        for (let i = 0; i < a.length; i++) sum += Math.abs(a[i] - b[i]);
        return sum / a.length;
    }

    // ── Progress / preview helpers ────────────────────────────────────────
    function setProgress(done, accepted) {
        const pct = REQUIRED > 0 ? Math.min(100, (done / REQUIRED) * 100) : 0;
        document.getElementById('progressBar').style.width = pct + '%';
        document.getElementById('sampleCount').textContent =
            accepted + ' / ' + REQUIRED + ' samples';
    }

    function updatePreview(base64) {
        const img = document.getElementById('<%= imgFaceCrop.ClientID %>');
        const ph  = document.getElementById('facePlaceholder');
        img.src = 'data:image/jpeg;base64,' + base64;
        img.style.display = 'block';
        ph.style.display  = 'none';
    }

    // ── Guided multi-sample capture ───────────────────────────────────────
    async function startGuidedCapture() {
        if (!stream) { showStatus('Start the camera first.', 'err'); return; }
        if (!hfCode.value) { showStatus('Please select an employee first.', 'err'); return; }
        if (running) return;

        running  = true;
        samples  = [];
        lastGray = null;
        hfBase64.value = '';

        const btn      = document.getElementById('btnCapture');
        const saveBtn  = document.getElementById('<%= btnSave.ClientID %>');
        const prompts  = buildPrompts(REQUIRED);

        btn.disabled = true;
        saveBtn.disabled = true;
        setProgress(0, 0);

        let aborted = false;

        for (let i = 0; i < REQUIRED && !aborted; i++) {
            const prompt = prompts[i];
            document.getElementById('promptText').textContent =
                prompt + ' — sample ' + (i + 1) + ' of ' + REQUIRED;

            let accepted = false;

            for (let attempt = 0; attempt < 6 && !accepted && !aborted; attempt++) {
                await sleep(attempt === 0 ? 600 : 400);

                let r;
                try {
                    r = await detectFrame();
                } catch (err) {
                    showStatus('Network error while contacting the server. Please retry.', 'err');
                    continue;
                }

                if (r.status === 'auth') { aborted = true; break; }
                if (!r.ok) {
                    showStatus('⚠ ' + (r.message || 'Face detection failed.'), 'err');
                    continue;
                }

                let gray;
                try {
                    gray = await toGray100(r.data.faceBase64);
                } catch (err) {
                    showStatus('Could not read the captured sample. Please retry.', 'err');
                    continue;
                }

                if (lastGray && meanAbsDiff(lastGray, gray) < 8) {
                    showStatus('Sample too similar — ' + prompt.toLowerCase() + ' and try again.', 'err');
                    continue;
                }

                samples.push(r.data.faceBase64);
                lastGray = gray;
                updatePreview(r.data.faceBase64);
                setProgress(i + 1, samples.length);
                showStatus('✅ Sample ' + samples.length + ' of ' + REQUIRED + ' captured.', 'ok');
                accepted = true;
            }

            if (!accepted && !aborted) {
                aborted = true;
                showStatus('Could not capture a good sample. Check lighting, face the camera and try again.', 'err');
            }

            if (!aborted && i < REQUIRED - 1) await sleep(400);
        }

        running = false;
        btn.disabled = false;

        if (!aborted && samples.length === REQUIRED) {
            hfBase64.value = JSON.stringify(samples);
            saveBtn.disabled = false;
            document.getElementById('promptText').textContent =
                'All samples captured. Click Save to Database.';
            showStatus('✅ ' + REQUIRED + ' samples captured. Click Save to Database.', 'ok');
        } else if (!aborted) {
            setProgress(samples.length, samples.length);
            showStatus('Capture incomplete. Please run the guided capture again.', 'err');
        } else {
            setProgress(samples.length, samples.length);
        }
    }


    // ── Status helper ─────────────────────────────────────────────────────
    function showStatus(msg, type) {
        const el = document.getElementById('statusMsg');
        el.textContent  = msg;
        el.className    = type;
        el.style.display = 'block';
    }

    // ── Stop stream on unload ─────────────────────────────────────────────
    window.addEventListener('beforeunload', () => {
        if (stream) stream.getTracks().forEach(t => t.stop());
    });
    </script>
</body>
</html>
