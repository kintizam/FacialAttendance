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
        <asp:HiddenField ID="hfEmpName"    runat="server" />

        <div class="topbar">
            <button type="button" class="back-btn" onclick="location.href='Dashboard.aspx'">← Back</button>
            <span class="page-title">Employee Registration</span>
            <span class="badge">Emgu.CV Detection</span>
        </div>

        <div class="page">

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
                    <button type="button" id="btnCapture"  class="btn btn-primary" onclick="captureAndDetect()" disabled>🔍 Start Capture</button>
                    <asp:Button ID="btnSave" runat="server" Text="💾 Save to Database"
                        CssClass="btn btn-success"
                        OnClick="btnSave_Click"
                        Enabled="false" />
                </div>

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
    const hfName   = document.getElementById('<%= hfEmpName.ClientID %>');

    let stream = null;
    let isCapturing = false;

    // ── Employee dropdown change ──────────────────────────────────────────
    function onEmployeeChange(sel) {
        const opt = sel.options[sel.selectedIndex];
        const code = opt.getAttribute('data-code') || '';
        document.getElementById('txtEmpCodeDisplay').value = code;
        hfCode.value = code;
        hfName.value = opt.text;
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
            showStatus('Camera started. Select an employee and click Capture.', 'info');
        } catch (err) {
            showStatus('Camera access denied: ' + err.message, 'err');
        }
    }

    // ── Capture frame and send to server for detection ────────────────────
    async function captureAndDetect() {
        if (!stream) { showStatus('Start the camera first.', 'err'); return; }

        const ddl  = document.getElementById('<%= ddlEmployee.ClientID %>');
        const code = hfCode.value;
        if (!code) { showStatus('Please select an employee first.', 'err'); return; }

        if (isCapturing) return;
        isCapturing = true;

        const btn = document.getElementById('btnCapture');
        btn.innerHTML = '<span class="spinner"></span> Detecting…';
        btn.disabled  = true;

        try {
            // Draw current video frame to canvas
            canvas.width  = video.videoWidth  || 640;
            canvas.height = video.videoHeight || 480;
            ctx.drawImage(video, 0, 0, canvas.width, canvas.height);

            // Convert to Blob (JPEG)
            const blob = await new Promise(res => canvas.toBlob(res, 'image/jpeg', 0.85));

            // POST to handler
            const resp = await fetch('Handlers/FrameHandler.ashx?action=detect', {
                method: 'POST',
                headers: { 'Content-Type': 'application/octet-stream' },
                body: blob
            });
            const data = await resp.json();

            if (!data.success) {
                showStatus('⚠ ' + data.message, 'err');
            } else {
                // Display detected face crop
                const img  = document.getElementById('<%= imgFaceCrop.ClientID %>');
                const ph   = document.getElementById('facePlaceholder');
                img.src    = 'data:image/jpeg;base64,' + data.faceBase64;
                img.style.display = 'block';
                ph.style.display  = 'none';

                // Store base64 in hidden field for server save
                hfBase64.value = data.faceBase64;

                // Enable Save button
                document.getElementById('<%= btnSave.ClientID %>').disabled = false;
                showStatus('✅ Face detected successfully! Click "Save to Database" to register.', 'ok');
            }
        } catch (err) {
            showStatus('Error: ' + err.message, 'err');
        } finally {
            btn.innerHTML = '🔍 Start Capture';
            btn.disabled  = false;
            isCapturing   = false;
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
