<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="DashBoard.aspx.cs"
         Inherits="FacialAttendance.DashBoard" %>
<!DOCTYPE html>
<html lang="en">
<head runat="server">
    <meta charset="UTF-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>Habib Qatar — Attendance Management</title>
    <link rel="preconnect" href="https://fonts.googleapis.com" />
    <link href="https://fonts.googleapis.com/css2?family=Syne:wght@400;600;700;800&family=DM+Mono:wght@300;400;500&display=swap" rel="stylesheet" />
    <style>
        :root {
            --bg:       #04080f;
            --surface:  #0b1220;
            --card:     #111927;
            --border:   #1e2d45;
            --accent:   #00e5ff;
            --accent2:  #ff6b35;
            --accent3:  #7c3aed;
            --text:     #e8f4fd;
            --muted:    #4a6080;
            --success:  #00d97e;
        }

        *, *::before, *::after { box-sizing: border-box; margin: 0; padding: 0; }

        body {
            background: var(--bg);
            color: var(--text);
            font-family: 'DM Mono', monospace;
            min-height: 100vh;
            overflow-x: hidden;
        }

        /* ── Grid background ── */
        body::before {
            content: '';
            position: fixed;
            inset: 0;
            background-image:
                linear-gradient(rgba(0,229,255,.04) 1px, transparent 1px),
                linear-gradient(90deg, rgba(0,229,255,.04) 1px, transparent 1px);
            background-size: 40px 40px;
            pointer-events: none;
            z-index: 0;
        }

        /* ── Glow orbs ── */
        .orb {
            position: fixed;
            border-radius: 50%;
            filter: blur(100px);
            pointer-events: none;
            z-index: 0;
            opacity: .35;
        }
        .orb-1 { width:600px; height:600px; background:var(--accent3); top:-200px; left:-200px; }
        .orb-2 { width:400px; height:400px; background:var(--accent);  bottom:-100px; right:-100px; }

        /* ── Layout ── */
        .shell {
            position: relative;
            z-index: 1;
            min-height: 100vh;
            display: flex;
            flex-direction: column;
            align-items: center;
            justify-content: center;
            padding: 3rem 2rem;
        }

        /* ── Header ── */
        header { text-align: center; margin-bottom: 4rem; }

        .logo-badge {
            display: inline-flex;
            align-items: center;
            gap: .6rem;
            background: rgba(0,229,255,.08);
            border: 1px solid rgba(0,229,255,.25);
            border-radius: 999px;
            padding: .4rem 1.2rem;
            font-size: .7rem;
            letter-spacing: .15em;
            color: var(--accent);
            text-transform: uppercase;
            margin-bottom: 1.5rem;
        }
        .logo-badge::before {
            content: '';
            width: 8px; height: 8px;
            border-radius: 50%;
            background: var(--accent);
            animation: pulse 2s ease-in-out infinite;
        }
        @keyframes pulse {
            0%,100% { opacity:1; transform:scale(1); }
            50%      { opacity:.4; transform:scale(1.4); }
        }

        h1 {
            font-family: 'Syne', sans-serif;
            font-size: clamp(2.5rem, 6vw, 4.5rem);
            font-weight: 800;
            line-height: 1.05;
            letter-spacing: -.02em;
        }
        h1 span { color: var(--accent); }

        .subtitle {
            margin-top: .8rem;
            color: var(--muted);
            font-size: .85rem;
            letter-spacing: .05em;
        }

        /* ── Cards ── */
        .card-grid {
            display: grid;
            grid-template-columns: repeat(auto-fit, minmax(260px, 1fr));
            gap: 1.5rem;
            width: 100%;
            max-width: 900px;
        }

        .nav-card {
            position: relative;
            background: var(--card);
            border: 1px solid var(--border);
            border-radius: 16px;
            padding: 2.2rem 2rem;
            cursor: pointer;
            overflow: hidden;
            transition: transform .25s ease, border-color .25s ease, box-shadow .25s ease;
            text-decoration: none;
        }
        .nav-card:hover {
            transform: translateY(-4px);
            border-color: var(--accent-color, var(--accent));
            box-shadow: 0 0 40px rgba(0,229,255,.12);
        }

        .nav-card[data-color="cyan"]    { --accent-color: var(--accent); }
        .nav-card[data-color="orange"]  { --accent-color: var(--accent2); }
        .nav-card[data-color="purple"]  { --accent-color: var(--accent3); }

        .card-glow {
            position: absolute;
            inset: 0;
            border-radius: 16px;
            opacity: 0;
            transition: opacity .3s;
            background: radial-gradient(circle at 50% 0%, var(--accent-color, var(--accent)), transparent 70%);
        }
        .nav-card:hover .card-glow { opacity: .08; }

        .card-icon {
            width: 52px; height: 52px;
            border-radius: 12px;
            display: flex; align-items: center; justify-content: center;
            font-size: 1.4rem;
            margin-bottom: 1.4rem;
            background: rgba(255,255,255,.05);
            border: 1px solid rgba(255,255,255,.07);
        }
        .nav-card[data-color="cyan"]   .card-icon { color: var(--accent); }
        .nav-card[data-color="orange"] .card-icon { color: var(--accent2); }
        .nav-card[data-color="purple"] .card-icon { color: var(--accent3); }

        .card-title {
            font-family: 'Syne', sans-serif;
            font-size: 1.15rem;
            font-weight: 700;
            margin-bottom: .5rem;
        }

        .card-desc {
            color: var(--muted);
            font-size: .78rem;
            line-height: 1.6;
        }

        .card-arrow {
            position: absolute;
            bottom: 1.5rem;
            right: 1.5rem;
            color: var(--muted);
            font-size: 1.2rem;
            transition: transform .25s ease, color .25s ease;
        }
        .nav-card:hover .card-arrow {
            transform: translate(3px,-3px);
            color: var(--accent-color, var(--accent));
        }

        /* ── Session bar ── */
        .session-bar {
            width: 100%;
            max-width: 900px;
            display: flex;
            flex-wrap: wrap;
            align-items: center;
            gap: .5rem;
            padding: .55rem .9rem;
            margin-bottom: 2rem;
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 10px;
            font-size: .72rem;
            color: var(--muted);
        }
        .session-bar strong { color: var(--text); font-weight: 500; }
        .session-bar .sep { color: var(--border); }
        .session-bar a {
            margin-left: auto;
            color: var(--accent2);
            text-decoration: none;
            border: 1px solid rgba(255,107,53,.3);
            border-radius: 6px;
            padding: .2rem .6rem;
        }
        .session-bar a:hover { background: rgba(255,107,53,.1); }

        .notice {
            width: 100%;
            max-width: 900px;
            display: block;
            margin-bottom: 1.5rem;
            padding: .75rem 1rem;
            border-radius: 10px;
            background: rgba(255,107,53,.1);
            border: 1px solid rgba(255,107,53,.3);
            color: var(--accent2);
            font-size: .78rem;
        }

        /* ── Footer ── */
        footer {
            margin-top: 4rem;
            color: var(--muted);
            font-size: .72rem;
            letter-spacing: .08em;
            text-align: center;
        }

        /* ── Status bar ── */
        .status-bar {
            display: flex;
            gap: 2rem;
            justify-content: center;
            margin-top: 3rem;
            padding: 1rem 2rem;
            background: var(--surface);
            border: 1px solid var(--border);
            border-radius: 10px;
            font-size: .72rem;
            color: var(--muted);
        }
        .status-item { display:flex; align-items:center; gap:.5rem; }
        .dot { width:6px;height:6px;border-radius:50%; }
        .dot.green { background:var(--success); }
        .dot.cyan  { background:var(--accent); }
    </style>
</head>
<body>
    <form id="form1" runat="server">
        <div class="orb orb-1"></div>
        <div class="orb orb-2"></div>

        <div class="shell">
            <div class="session-bar">
                <span>Signed in as <strong><%: FacialAttendance.Security.Auth.UserId %></strong></span>
                <span class="sep">·</span>
                <span><%: FacialAttendance.Security.Auth.Role %></span>
                <span class="sep">·</span>
                <span>Branch <%: FacialAttendance.Security.Auth.BranchCode %></span>
                <a href="Logout.aspx">Logout</a>
            </div>

            <asp:Label ID="lblNotice" runat="server" CssClass="notice" Visible="false" role="alert"></asp:Label>

            <header>
                <div class="logo-badge">Facial Attendance System</div>
                <h1>Habib<span>Qatar</span></h1>
                <p class="subtitle">Real-time facial recognition &bull; Powered by Emgu.CV &bull; .NET 4.7.2</p>
            </header>

            <div class="card-grid">
                <!-- Register -->
                <a href="Register.aspx" class="nav-card" data-color="cyan" id="lnkRegister" runat="server">
                    <div class="card-glow"></div>
                    <div class="card-icon">👤</div>
                    <div class="card-title">Employee Registration</div>
                    <div class="card-desc">Capture and store facial biometric templates for new employees.</div>
                    <div class="card-arrow">↗</div>
                </a>

                <!-- Check-In -->
                <a href="CheckIn.aspx" class="nav-card" data-color="orange">
                    <div class="card-glow"></div>
                    <div class="card-icon">🟢</div>
                    <div class="card-title">Attendance Check-In</div>
                    <div class="card-desc">Face-scan arrival logging with duplicate prevention for today.</div>
                    <div class="card-arrow">↗</div>
                </a>

                <!-- Check-Out -->
                <a href="CheckOut.aspx" class="nav-card" data-color="purple">
                    <div class="card-glow"></div>
                    <div class="card-icon">🔴</div>
                    <div class="card-title">Attendance Check-Out</div>
                    <div class="card-desc">Record departure time; skips employees already marked out.</div>
                    <div class="card-arrow">↗</div>
                </a>
            </div>

            <div class="status-bar">
                <div class="status-item">
                    <span class="dot green"></span>
                    <span>SQL Server: Connected</span>
                </div>
                <div class="status-item">
                    <span class="dot cyan"></span>
                    <span>Emgu.CV: Active</span>
                </div>
                <div class="status-item">
                    <span class="dot green"></span>
                    <asp:Label ID="lblSvrDate" runat="server" Text=""></asp:Label>
                </div>
            </div>

            <footer>FaceTrack &copy; <%= DateTime.Now.Year %> &mdash; ASP.NET Web Forms + Emgu.CV LBPH Recognition</footer>
        </div>
    </form>
</body>
</html>
