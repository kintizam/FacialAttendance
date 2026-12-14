<%@ Page Language="C#" AutoEventWireup="true" CodeBehind="Default.aspx.cs" Inherits="FacialAttendance.Default" %>


<!DOCTYPE html>
<html lang="en">
<head runat="server">
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1" />
    <title> HABIB QATAR :: Attendance System | Secure Access</title>
    
    <link href="https://cdn.jsdelivr.net/npm/bootstrap@5.3.0/dist/css/bootstrap.min.css" rel="stylesheet" />
    <link href="https://cdnjs.cloudflare.com/ajax/libs/font-awesome/6.4.0/css/all.min.css" rel="stylesheet" />
    <link href="https://fonts.googleapis.com/css2?family=Plus+Jakarta+Sans:wght@300;400;600;700&display=swap" rel="stylesheet" />

    <style>
        body {
            font-family: 'Plus Jakarta Sans', sans-serif;
            /* Professional Office Background */
            background: linear-gradient(rgba(15, 23, 42, 0.7), rgba(15, 23, 42, 0.8)), 
                        url('https://images.unsplash.com/photo-1497366216548-37526070297c?auto=format&fit=crop&q=80&w=1600');
            background-size: cover;
            background-position: center;
            background-attachment: fixed;
            height: 100vh;
            display: flex;
            align-items: center;
            justify-content: center;
            margin: 0;
        }

        .login-card {
            background: rgba(255, 255, 255, 0.1);
            backdrop-filter: blur(12px);
            -webkit-backdrop-filter: blur(12px);
            border: 1px solid rgba(255, 255, 255, 0.2);
            border-radius: 24px;
            padding: 2.5rem;
            width: 100%;
            max-width: 420px;
            box-shadow: 0 20px 40px rgba(0, 0, 0, 0.4);
            color: #ffffff;
        }

        .clock-display {
            font-size: 2.8rem;
            font-weight: 700;
            color: #38bdf8;
            margin-bottom: 0;
            text-shadow: 0 2px 10px rgba(56, 189, 248, 0.3);
        }

        .date-display {
            font-size: 0.85rem;
            text-transform: uppercase;
            letter-spacing: 2px;
            color: rgba(255, 255, 255, 0.6);
            margin-bottom: 2rem;
        }

        .form-control {
            background: rgba(255, 255, 255, 0.05);
            border: 1px solid rgba(255, 255, 255, 0.2);
            color: #fff;
            border-radius: 12px;
            padding: 12px 15px;
        }

        .form-control:focus {
            background: rgba(255, 255, 255, 0.1);
            border-color: #38bdf8;
            color: #fff;
            box-shadow: none;
        }

        .btn-primary-custom {
            background: #38bdf8;
            border: none;
            color: #0f172a;
            font-weight: 700;
            border-radius: 12px;
            padding: 12px;
            transition: all 0.3s ease;
        }

        .btn-primary-custom:hover {
            background: #7dd3fc;
            transform: translateY(-2px);
        }

        .biometric-icon {
            font-size: 1.5rem;
            color: rgba(255, 255, 255, 0.5);
            transition: 0.3s;
            cursor: pointer;
        }

        .biometric-icon:hover {
            color: #38bdf8;
        }
    </style>
</head>
<body>
    <form id="form1" runat="server">
        <div class="login-card text-center">
            <div class="mb-4">
                <h4 class="fw-bold mb-1">HABIB QATAR</h4>
                <p class="small text-white-50">Attendance Management System</p>
            </div>

            <div id="txtClock" class="clock-display">00:00:00</div>
            <div id="txtDate" class="date-display">Loading...</div>

            <div class="text-start">
                <div class="mb-3">
                    <label class="form-label small ms-1 text-white-50">USER ID</label>
                    <div class="input-group">
                        <span class="input-group-text bg-transparent border-end-0 border-white-20 text-white-50">
                            <i class="fa-solid fa-user-tag"></i>
                        </span>
                        <asp:TextBox ID="txtEmployeeID" runat="server" CssClass="form-control border-start-0" placeholder="E123456" required="required" autocomplete="username"></asp:TextBox>
                    </div>
                </div>

                <div class="mb-4">
                    <label class="form-label small ms-1 text-white-50">Password</label>
                    <div class="input-group">
                        <span class="input-group-text bg-transparent border-end-0 border-white-20 text-white-50">
                            <i class="fa-solid fa-key"></i>
                        </span>
                        <asp:TextBox ID="txtPassword" runat="server" CssClass="form-control border-start-0" TextMode="Password" placeholder="••••••••" required="required" autocomplete="current-password"></asp:TextBox>
                    </div>
                </div>
            </div>

            <asp:Label ID="lblMessage" runat="server" CssClass="alert alert-danger d-block text-start" Visible="false" role="alert"></asp:Label>

            <asp:Button ID="btnLogin" runat="server" Text="LOGIN" CssClass="btn-primary-custom w-100 shadow-sm" OnClick="btnLogin_Click" />

          <!--  <div class="d-flex justify-content-center gap-4 mt-4">
                <div title="Fingerprint Access"><i class="fa-solid fa-fingerprint biometric-icon"></i></div>
                <div title="Face Recognition"><i class="fa-solid fa-face-viewfinder biometric-icon"></i></div>
                <div title="NFC Tag"><i class="fa-solid fa-id-card biometric-icon"></i></div>
            </div> -->

            <div class="mt-4 pt-2 border-top border-white-10">
                <a href="mailto:kashif@habibqatar.com.pk" class="text-white-50 text-decoration-none small">Trouble signing in? Contact IT Support</a>
            </div>
        </div>
    </form>

    <script>
        function updateClock() {
            const now = new Date();
            const time = now.toLocaleTimeString('en-US', { hour12: false });
            const date = now.toLocaleDateString('en-GB', { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' });
            document.getElementById('txtClock').innerText = time;
            document.getElementById('txtDate').innerText = date;
        }
        setInterval(updateClock, 1000);
        updateClock();
    </script>
</body>
</html>
