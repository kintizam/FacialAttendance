<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="CheckOut.aspx.cs"
         Inherits="FacialAttendance.CheckOut" %>
<!DOCTYPE html>
<html lang="en">
<head runat="server">
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>FaceTrack — Check-Out</title>
    <link rel="preconnect" href="https://fonts.googleapis.com" />
    <link href="https://fonts.googleapis.com/css2?family=Syne:wght@600;700;800&family=DM+Mono:wght@300;400;500&display=swap" rel="stylesheet" />
    <style>
        :root {
            --bg:#04080f; --surface:#0b1220; --card:#111927;
            --border:#1e2d45; --accent:#7c3aed; --text:#e8f4fd;
            --muted:#4a6080; --success:#00d97e; --danger:#ff4d6d;
            --orange:#ff6b35; --blue:#00e5ff;
        }
        *, *::before, *::after { box-sizing:border-box; margin:0; padding:0; }
        body { background:var(--bg); color:var(--text); font-family:'DM Mono',monospace; min-height:100vh; }
        body::before {
            content:''; position:fixed; inset:0;
            background-image:
                linear-gradient(rgba(124,58,237,.03) 1px, transparent 1px),
                linear-gradient(90deg, rgba(124,58,237,.03) 1px, transparent 1px);
            background-size:40px 40px; pointer-events:none; z-index:0;
        }

        .topbar {
            position:sticky; top:0; z-index:100;
            background:rgba(4,8,15,.9); backdrop-filter:blur(12px);
            border-bottom:1px solid var(--border);
            padding:.9rem 2rem; display:flex; align-items:center; gap:1rem;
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
            background:rgba(124,58,237,.1); border:1px solid rgba(124,58,237,.3);
            color:#a78bfa; border-radius:999px; padding:.3rem .9rem; text-transform:uppercase;
        }

        .page { position:relative; z-index:1; max-width:1100px; margin:0 auto; padding:2rem; }

        .live-clock {
            text-align:center; margin-bottom:2rem;
            font-family:'Syne',sans-serif; font-size:3rem; font-weight:800;
            letter-spacing:-.02em; color:#a78bfa;
            text-shadow: 0 0 40px rgba(124,58,237,.5);
        }
        .live-date { font-family:'DM Mono',monospace; font-size:.85rem; color:var(--muted); margin-top:.3rem; }

        .two-col { display:grid; grid-template-columns:3fr 2fr; gap:1.5rem; }
        @media(max-width:768px){ .two-col{ grid-template-columns:1fr; } }

        .panel {
            background:var(--card); border:1px solid var(--border);
            border-radius:14px; overflow:hidden;
        }
        .panel-header {
            padding:1rem 1.4rem; border-bottom:1px solid var(--border);
            display:flex; align-items:center; gap:.7rem;
            font-size:.78rem; letter-spacing:.08em; color:var(--muted); text-transform:uppercase;
        }
        .live-dot {
            width:8px; height:8px; border-radius:50%;
            background:#a78bfa; animation:blink 1s step-end infinite;
        }
        @keyframes blink{ 0%,100%{opacity:1}50%{opacity:0} }
        .panel-body { padding:1.2rem; }

        .cam-box {
            width:100%; aspect-ratio:4/3; background:#000;
            border-radius:8px; overflow:hidden; position:relative;
            display:flex; align-items:center; justify-content:center;
        }
        .cam-box video { width:100%; height:100%; object-fit:cover; }

        #faceOverlay {
            position:absolute; border:2px solid #a78bfa;
            border-radius:4px; display:none;
            box-shadow:0 0 15px rgba(124,58,237,.6);
            pointer-events:none;
        }

        .scan-line {
            position:absolute; left:0; right:0; height:2px;
            background:linear-gradient(90deg, transparent, #a78bfa, transparent);
            animation:scan 2s linear infinite; pointer-events:none; opacity:.5;
        }
        @keyframes scan{ 0%{top:0%} 100%{top:100%} }

        canvas { display:none; }

        .controls { margin-top:1rem; display:flex; gap:.8rem; flex-wrap:wrap; }
        .btn {
            flex:1; min-width:130px; padding:.7rem 1rem;
            border:none; border-radius:8px; font-family:'DM Mono',monospace;
            font-size:.8rem; cursor:pointer; transition:all .2s;
        }
        .btn-cam  { background:var(--surface); border:1px solid var(--border); color:var(--muted); }
        .btn-cam:hover  { border-color:var(--blue); color:var(--blue); }
        .btn-scan { background:#7c3aed; color:#fff; font-weight:600; }
        .btn-scan:hover { background:#6d28d9; }
        .btn-scan.active { background:var(--danger); }
        .btn-scan:disabled { opacity:.4; cursor:not-allowed; }

        .log-box {
            height:380px; overflow-y:auto;
            display:flex; flex-direction:column-reverse;
        }
        .log-entry {
            padding:.6rem .8rem; border-radius:6px; margin-bottom:.4rem;
            font-size:.75rem; line-height:1.5;
            animation:slideIn .3s ease;
        }
        @keyframes slideIn{ from{opacity:0;transform:translateX(10px)} to{opacity:1;transform:none} }
        .log-entry.ok   { background:rgba(0,217,126,.1); border-left:3px solid var(--success); color:var(--success); }
        .log-entry.skip { background:rgba(167,139,250,.08); border-left:3px solid #7c3aed; color:#a78bfa; }
        .log-entry.err  { background:rgba(255,77,109,.1); border-left:3px solid var(--danger); color:var(--danger); }
        .log-entry.info { background:rgba(0,229,255,.07); border-left:3px solid var(--blue); color:var(--blue); }

        .log-empty {
            text-align:center; color:var(--muted); padding:3rem 1rem; font-size:.8rem;
        }

        .counter-row { display:flex; gap:1rem; margin-bottom:1.5rem; }
        .counter-card {
            flex:1; background:var(--card); border:1px solid var(--border);
            border-radius:10px; padding:1rem; text-align:center;
        }
        .counter-card .num {
            font-family:'Syne',sans-serif; font-size:2rem; font-weight:800; color:#a78bfa;
        }
        .counter-card .lbl { font-size:.7rem; color:var(--muted); text-transform:uppercase; letter-spacing:.08em; }
    </style>
</head>
<body>
    <form id="form1" runat="server">

        <div class="topbar">
            <button type="button" class="back-btn" onclick="location.href='Dashboard.aspx'">← Back</button>
            <span class="page-title">🔴 Attendance Check-Out</span>
            <span class="badge">Live Recognition</span>
        </div>

        <div class="page">

            <div class="live-clock" id="clockDisplay">00:00:00</div>
            <div class="live-date" style="text-align:center;margin-bottom:2rem" id="dateDisplay"></div>

            <div class="counter-row">
                <div class="counter-card">
                    <div class="num" id="cntCheckedOut">0</div>
                    <div class="lbl">Checked Out Today</div>
                </div>
                <div class="counter-card">
                    <div class="num" id="cntAttempts">0</div>
                    <div class="lbl">Recognition Attempts</div>
                </div>
                <div class="counter-card">
                    <div class="num" id="cntSkipped">0</div>
                    <div class="lbl">Already Out / Skipped</div>
                </div>
            </div>

            <div class="two-col">
                <div class="panel">
                    <div class="panel-header">
                        <div class="live-dot"></div>Live Camera Feed
                    </div>
                    <div class="panel-body">
                        <div class="cam-box">
                            <video id="videoFeed" autoplay playsinline muted></video>
                            <div id="faceOverlay"></div>
                            <div class="scan-line"></div>
                        </div>
                        <canvas id="captureCanvas"></canvas>
                        <div class="controls">
                            <button type="button" class="btn btn-cam" onclick="startCamera()">📷 Start Camera</button>
                            <button type="button" id="btnToggleScan" class="btn btn-scan"
                                    onclick="toggleAutoScan()" disabled>🔍 Start Scanning</button>
                        </div>
                    </div>
                </div>

                <div class="panel">
                    <div class="panel-header">
                        <div class="live-dot"></div>Recognition Log
                        <button type="button" onclick="clearLog()"
                                style="margin-left:auto;background:none;border:none;color:var(--muted);cursor:pointer;font-size:.7rem">Clear</button>
                    </div>
                    <div class="panel-body">
                        <div class="log-box" id="logBox">
                            <div class="log-empty">Check-out logs will appear here…</div>
                        </div>
                    </div>
                </div>
            </div>

            <asp:ListBox ID="lbLog" runat="server" Visible="false" Rows="10" />

        </div>
    </form>

    <script>
    // ═══════════════════════════════════════════════════════════════════════
    //  CheckOut.aspx — JavaScript bridge
    //  Identical to CheckIn but posts to action=checkout
    // ═══════════════════════════════════════════════════════════════════════

    const video   = document.getElementById('videoFeed');
    const canvas  = document.getElementById('captureCanvas');
    const ctx2d   = canvas.getContext('2d');
    const logBox  = document.getElementById('logBox');
    const overlay = document.getElementById('faceOverlay');

    let stream    = null;
    let scanTimer = null;
    let isScanning= false;
    let isBusy    = false;
    let cnt = { checkedOut:0, attempts:0, skipped:0 };
    const cooldowns  = {};
    const COOLDOWN_MS = 10000;
    const INTERVAL_MS = <%= System.Configuration.ConfigurationManager.AppSettings["CaptureIntervalMs"] ?? "800" %>;

    (function tick() {
        const now = new Date();
        document.getElementById('clockDisplay').textContent = now.toLocaleTimeString('en-GB');
        document.getElementById('dateDisplay').textContent =
            now.toLocaleDateString('en-GB',{weekday:'long',day:'numeric',month:'long',year:'numeric'});
        setTimeout(tick, 500);
    })();

    async function startCamera() {
        try {
            stream = await navigator.mediaDevices.getUserMedia({
                video:{width:{ideal:640},height:{ideal:480},facingMode:'user'},
                audio:false
            });
            video.srcObject = stream;
            document.getElementById('btnToggleScan').disabled = false;
            addLog('Camera started. Ready to scan for check-out.', 'info');
        } catch(err) {
            addLog('❌ Camera error: ' + err.message, 'err');
        }
    }

    function toggleAutoScan() {
        const btn = document.getElementById('btnToggleScan');
        if (!isScanning) {
            isScanning = true;
            btn.textContent = '⏹ Stop Scanning';
            btn.classList.add('active');
            addLog('🔴 Auto-scanning started for check-out…', 'info');
            scanTimer = setInterval(scanFrame, INTERVAL_MS);
        } else {
            isScanning = false;
            btn.textContent = '🔍 Start Scanning';
            btn.classList.remove('active');
            clearInterval(scanTimer);
            overlay.style.display = 'none';
            addLog('⏹ Scanning paused.', 'info');
        }
    }

    async function scanFrame() {
        if (isBusy || !stream) return;
        isBusy = true;
        try {
            canvas.width  = video.videoWidth  || 640;
            canvas.height = video.videoHeight || 480;
            ctx2d.drawImage(video, 0, 0, canvas.width, canvas.height);

            const blob = await new Promise(r => canvas.toBlob(r, 'image/jpeg', 0.82));

            const resp = await fetch('Handlers/FrameHandler.ashx?action=checkout', {
                method:'POST',
                headers:{'Content-Type':'application/octet-stream'},
                body: blob
            });
            const data = await resp.json();

            cnt.attempts++;
            document.getElementById('cntAttempts').textContent = cnt.attempts;

            if (!data.success) {
                if (data.message && data.message.includes('not recognised')) {
                    // silent non-match
                }
                overlay.style.display = 'none';
                return;
            }

            const empCode = data.employeeCode;
            const last    = cooldowns[empCode] || 0;
            if (Date.now() - last < COOLDOWN_MS) return;
            cooldowns[empCode] = Date.now();

            if (data.acted) {
                cnt.checkedOut++;
                document.getElementById('cntCheckedOut').textContent = cnt.checkedOut;
                addLog(data.message, 'ok');
            } else {
                cnt.skipped++;
                document.getElementById('cntSkipped').textContent = cnt.skipped;
                addLog(data.message, 'skip');
            }

        } catch(err) {
            // silent
        } finally {
            isBusy = false;
        }
    }

    function addLog(msg, type) {
        const ph = logBox.querySelector('.log-empty');
        if (ph) ph.remove();
        const el = document.createElement('div');
        el.className = 'log-entry ' + (type || 'info');
        el.textContent = msg;
        logBox.prepend(el);
        const entries = logBox.querySelectorAll('.log-entry');
        if (entries.length > 100) entries[entries.length-1].remove();
    }

    function clearLog() {
        logBox.innerHTML = '<div class="log-empty">Log cleared.</div>';
    }

    window.addEventListener('beforeunload', () => {
        if (stream) stream.getTracks().forEach(t => t.stop());
        clearInterval(scanTimer);
    });
    </script>
</body>
</html>
