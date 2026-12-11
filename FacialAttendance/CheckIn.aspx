<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="CheckIn.aspx.cs"
         Inherits="FacialAttendance.CheckIn" %>
<!DOCTYPE html>
<html lang="en">
<head runat="server">
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>FaceTrack — Check-In</title>
    <link rel="preconnect" href="https://fonts.googleapis.com" />
    <link href="https://fonts.googleapis.com/css2?family=Syne:wght@600;700;800&family=DM+Mono:wght@300;400;500&display=swap" rel="stylesheet" />
    <style>
        :root {
            --bg:#04080f; --surface:#0b1220; --card:#111927;
            --border:#1e2d45; --accent:#ff6b35; --text:#e8f4fd;
            --muted:#4a6080; --success:#00d97e; --danger:#ff4d6d;
            --blue:#00e5ff;
        }
        *, *::before, *::after { box-sizing:border-box; margin:0; padding:0; }
        body { background:var(--bg); color:var(--text); font-family:'DM Mono',monospace; min-height:100vh; }
        body::before {
            content:''; position:fixed; inset:0;
            background-image:
                linear-gradient(rgba(255,107,53,.03) 1px, transparent 1px),
                linear-gradient(90deg, rgba(255,107,53,.03) 1px, transparent 1px);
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
            background:rgba(255,107,53,.08); border:1px solid rgba(255,107,53,.25);
            color:var(--accent); border-radius:999px; padding:.3rem .9rem; text-transform:uppercase;
        }

        .page { position:relative; z-index:1; max-width:1100px; margin:0 auto; padding:2rem; }

        /* ── Live clock ── */
        .live-clock {
            text-align:center; margin-bottom:2rem;
            font-family:'Syne',sans-serif; font-size:3rem; font-weight:800;
            letter-spacing:-.02em; color:var(--accent);
            text-shadow: 0 0 40px rgba(255,107,53,.4);
        }
        .live-date { font-family:'DM Mono',monospace; font-size:.85rem; color:var(--muted); margin-top:.3rem; }

        .two-col {
            display:grid; grid-template-columns:3fr 2fr; gap:1.5rem;
        }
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
            background:var(--accent); animation:blink 1s step-end infinite;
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
            position:absolute; border:2px solid var(--success);
            border-radius:4px; display:none;
            box-shadow:0 0 15px rgba(0,217,126,.5);
            pointer-events:none; transition:all .1s ease;
        }

        .scan-line {
            position:absolute; left:0; right:0; height:2px;
            background:linear-gradient(90deg, transparent, var(--accent), transparent);
            animation:scan 2s linear infinite; pointer-events:none; opacity:.6;
        }
        @keyframes scan{ 0%{top:0%} 100%{top:100%} }

        canvas { display:none; }

        /* ── Controls ── */
        .controls { margin-top:1rem; display:flex; gap:.8rem; flex-wrap:wrap; }
        .btn {
            flex:1; min-width:130px; padding:.7rem 1rem;
            border:none; border-radius:8px; font-family:'DM Mono',monospace;
            font-size:.8rem; cursor:pointer; transition:all .2s;
        }
        .btn-cam  { background:var(--surface); border:1px solid var(--border); color:var(--muted); }
        .btn-cam:hover  { border-color:var(--blue); color:var(--blue); }
        .btn-scan { background:var(--accent); color:#04080f; font-weight:600; }
        .btn-scan:hover { filter:brightness(1.15); }
        .btn-scan.active { background:var(--danger); }
        .btn-scan:disabled { opacity:.4; cursor:not-allowed; }

        /* ── Check-in list box ── */
        .checkin-list {
            height:380px; overflow-y:auto;
            display:flex; flex-direction:column; gap:.5rem;
        }
        .checkin-list::-webkit-scrollbar { width:4px; }
        .checkin-list::-webkit-scrollbar-track { background:transparent; }
        .checkin-list::-webkit-scrollbar-thumb { background:var(--border); border-radius:4px; }

        .checkin-item {
            display:flex; align-items:center; justify-content:space-between;
            padding:.65rem .9rem; border-radius:8px;
            background:rgba(0,217,126,.06); border:1px solid rgba(0,217,126,.15);
            animation:slideIn .35s ease;
        }
        @keyframes slideIn{ from{opacity:0;transform:translateY(-6px)} to{opacity:1;transform:none} }

        .checkin-name {
            font-size:.82rem; color:var(--text); font-weight:500;
            white-space:nowrap; overflow:hidden; text-overflow:ellipsis; max-width:60%;
        }
        .checkin-time {
            font-size:.75rem; color:var(--success); letter-spacing:.04em;
            white-space:nowrap;
        }

        .list-empty {
            text-align:center; color:var(--muted);
            padding:3rem 1rem; font-size:.8rem;
        }

        .list-count {
            font-size:.7rem; color:var(--success);
            margin-left:auto; background:rgba(0,217,126,.1);
            border:1px solid rgba(0,217,126,.2); border-radius:999px;
            padding:.15rem .6rem;
        }

        /* ── Counter ── */
        .counter-row { display:flex; gap:1rem; margin-bottom:1.5rem; }
        .counter-card {
            flex:1; background:var(--card); border:1px solid var(--border);
            border-radius:10px; padding:1rem; text-align:center;
        }
        .counter-card .num {
            font-family:'Syne',sans-serif; font-size:2rem; font-weight:800; color:var(--accent);
        }
        .counter-card .lbl { font-size:.7rem; color:var(--muted); text-transform:uppercase; letter-spacing:.08em; }

        .spinner {
            display:inline-block; width:12px; height:12px;
            border:2px solid rgba(4,8,15,.3); border-top-color:#04080f;
            border-radius:50%; animation:spin .6s linear infinite;
            vertical-align:middle; margin-right:.3rem;
        }
        @keyframes spin{ to{transform:rotate(360deg)} }
    </style>
</head>
<body>
    <form id="form1" runat="server">

        <div class="topbar">
            <button type="button" class="back-btn" onclick="location.href='DashBoard.aspx'">← Back</button>
            <span class="page-title">🟢 Attendance Check-In</span>
            <span class="badge">Live Recognition</span>
        </div>

        <div class="page">

            <!-- Live clock -->
            <div class="live-clock" id="clockDisplay">00:00:00</div>
            <div class="live-date" style="text-align:center;margin-bottom:2rem" id="dateDisplay"></div>

            <!-- Counters -->
            <div class="counter-row">
                <div class="counter-card">
                    <div class="num" id="cntCheckedIn">0</div>
                    <div class="lbl">Checked In Today</div>
                </div>
                <div class="counter-card">
                    <div class="num" id="cntAttempts">0</div>
                    <div class="lbl">Recognition Attempts</div>
                </div>
                <div class="counter-card">
                    <div class="num" id="cntFails">0</div>
                    <div class="lbl">No Match</div>
                </div>
            </div>

            <div class="two-col">
                <!-- Camera feed -->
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

                <!-- Today's Check-In List -->
                <div class="panel">
                    <div class="panel-header">
                        <div class="live-dot" style="background:var(--success)"></div>
                        Today's Check-Ins
                        <span class="list-count" id="listCount">0</span>
                    </div>
                    <div class="panel-body">
                        <div class="checkin-list" id="checkinList">
                            <div class="list-empty" id="listEmpty">No check-ins yet today…</div>
                        </div>
                    </div>
                </div>
            </div>

        </div>
    </form>

    <script>
        // ═══════════════════════════════════════════════════════════════════════
        //  CheckIn.aspx — JavaScript
        //  Auto-scans video frames every N ms → POST → FrameHandler?action=checkin
        //  Refreshes the check-in list every 10 s and after every successful scan
        // ═══════════════════════════════════════════════════════════════════════

        const video = document.getElementById('videoFeed');
        const canvas = document.getElementById('captureCanvas');
        const ctx2d = canvas.getContext('2d');
        const overlay = document.getElementById('faceOverlay');

        let stream = null;
        let scanTimer = null;
        let isScanning = false;
        let isBusy = false;
        let cnt = { checkedIn: 0, attempts: 0, fails: 0 };

        const cooldowns = {};
        const COOLDOWN_MS = 10000;
        const INTERVAL_MS = <%= System.Configuration.ConfigurationManager.AppSettings["CaptureIntervalMs"] ?? "800" %>;

        // ── Live clock ──────────────────────────────────────────────────────
        (function tick() {
            const now = new Date();
            document.getElementById('clockDisplay').textContent =
                now.toLocaleTimeString('en-GB');
            document.getElementById('dateDisplay').textContent =
                now.toLocaleDateString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' });
            setTimeout(tick, 500);
        })();

        // ── Camera ─────────────────────────────────────────────────────────
        async function startCamera() {
            try {
                stream = await navigator.mediaDevices.getUserMedia({
                    video: { width: { ideal: 640 }, height: { ideal: 480 }, facingMode: 'user' },
                    audio: false
                });
                video.srcObject = stream;
                document.getElementById('btnToggleScan').disabled = false;
            } catch (err) {
                alert('Camera error: ' + err.message);
            }
        }

        // ── Auto-scan toggle ────────────────────────────────────────────────
        function toggleAutoScan() {
            const btn = document.getElementById('btnToggleScan');
            if (!isScanning) {
                isScanning = true;
                btn.textContent = '⏹ Stop Scanning';
                btn.classList.add('active');
                scanTimer = setInterval(scanFrame, INTERVAL_MS);
            } else {
                isScanning = false;
                btn.textContent = '🔍 Start Scanning';
                btn.classList.remove('active');
                clearInterval(scanTimer);
                overlay.style.display = 'none';
            }
        }

        // ── Capture one frame and send to server ────────────────────────────
        async function scanFrame() {
            if (isBusy || !stream) return;
            isBusy = true;

            try {
                canvas.width = video.videoWidth || 640;
                canvas.height = video.videoHeight || 480;
                ctx2d.drawImage(video, 0, 0, canvas.width, canvas.height);

                const blob = await new Promise(r => canvas.toBlob(r, 'image/jpeg', 0.82));

                const resp = await fetch('Handlers/FrameHandler.ashx?action=checkin', {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/octet-stream' },
                    body: blob
                });
                const data = await resp.json();

                cnt.attempts++;
                document.getElementById('cntAttempts').textContent = cnt.attempts;

                if (!data.success) {
                    if (data.message && data.message.includes('not recognised')) {
                        cnt.fails++;
                        document.getElementById('cntFails').textContent = cnt.fails;
                    }
                    overlay.style.display = 'none';
                    return;
                }

                const empCode = data.employeeCode;

                // Cooldown check
                const last = cooldowns[empCode] || 0;
                if (Date.now() - last < COOLDOWN_MS) return;
                cooldowns[empCode] = Date.now();

                // Face overlay box
                if (data.rect) {
                    const scaleX = video.clientWidth / canvas.width;
                    const scaleY = video.clientHeight / canvas.height;
                    overlay.style.left = (data.rect.x * scaleX) + 'px';
                    overlay.style.top = (data.rect.y * scaleY) + 'px';
                    overlay.style.width = (data.rect.width * scaleX) + 'px';
                    overlay.style.height = (data.rect.height * scaleY) + 'px';
                    overlay.style.display = 'block';
                }

                if (data.acted) {
                    cnt.checkedIn++;
                    document.getElementById('cntCheckedIn').textContent = cnt.checkedIn;
                    // Refresh the list immediately after a new check-in
                    loadCheckinList();
                }

            } catch (err) {
                console.error('scanFrame error:', err);
            } finally {
                isBusy = false;
            }
        }

        // ── Today's Check-In List ───────────────────────────────────────────
        async function loadCheckinList() {
            try {
                const resp = await fetch('CheckIn.aspx?getlist=1', { cache: 'no-store' });
                const data = await resp.json();

                const list = document.getElementById('checkinList');
                const empty = document.getElementById('listEmpty');
                const count = document.getElementById('listCount');

                if (!data || data.length === 0) {
                    list.innerHTML = '<div class="list-empty" id="listEmpty">No check-ins yet today…</div>';
                    count.textContent = '0';
                    return;
                }

                count.textContent = data.length;

                // Rebuild list — newest first (server already orders DESC)
                list.innerHTML = data.map(item => `
                <div class="checkin-item">
                    <span class="checkin-name" title="${escHtml(item.name)}">${escHtml(item.name)}</span>
                    <span class="checkin-time">✅ ${escHtml(item.timeIn)}</span>
                </div>
            `).join('');

            } catch (err) {
                console.error('loadCheckinList error:', err);
            }
        }

        function escHtml(str) {
            return String(str)
                .replace(/&/g, '&amp;').replace(/</g, '&lt;')
                .replace(/>/g, '&gt;').replace(/"/g, '&quot;');
        }

        // Load on page open, then refresh every 30 seconds
        loadCheckinList();
        setInterval(loadCheckinList, 30000);

        window.addEventListener('beforeunload', () => {
            if (stream) stream.getTracks().forEach(t => t.stop());
            clearInterval(scanTimer);
        });
    </script>
</body>
</html>
