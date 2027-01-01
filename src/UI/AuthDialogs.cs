using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MedicalTextExpander {
    public class LoginRegisterDialog : Form {
        private ExpanderContext context;
        private WardUserManager userManager;
        public bool IsStartupGate { get; private set; }

        // Navigation & Panels
        private Panel pnlHeader;
        private Panel pnlTabBar;
        private Panel pnlContent;
        private Button btnTabLogin;
        private Button btnTabRegister;
        private Panel pnlLogin;
        private Panel pnlRegister;
        private Panel pnlForgot;

        // Login Controls
        private TextBox txtLoginUser;
        private TextBox txtLoginPass;
        private CheckBox chkLoginShowPass;
        private CheckBox chkLoginRemember;
        private Label lblLoginError;
        private Button btnLoginSubmit;

        // Register Controls
        private TextBox txtRegUser;
        private TextBox txtRegDisplay;
        private TextBox txtRegEmail;
        private TextBox txtRegPass;
        private TextBox txtRegConfirm;
        private CheckBox chkRegShowPass;
        private CheckBox chkRegRemember;
        private Label lblRegError;
        private Button btnRegSubmit;

        // Forgot Password Controls & Sub-panels
        private Panel pnlForgotOtp;
        private Panel pnlForgotVerify;
        private Panel pnlForgotPin;

        // Step 1: Request OTP
        private TextBox txtForgotIdent;
        private Label lblForgotMsg1;
        private Button btnSendOtp;

        // Step 2: Verify OTP
        private string forgotTargetUser = "";
        private Label lblOtpSentNotice;
        private TextBox txtForgotOtp;
        private TextBox txtForgotNewPass;
        private TextBox txtForgotConfirmPass;
        private CheckBox chkForgotShowPass;
        private Label lblForgotMsg2;
        private Button btnSubmitOtp;

        // Step 3: Ward PIN fallback
        private TextBox txtPinUser;
        private TextBox txtPinCode;
        private TextBox txtPinNewPass;
        private TextBox txtPinConfirmPass;
        private CheckBox chkPinShowPass;
        private Label lblPinMsg;
        private Button btnSubmitPin;

        // Bottom Exit / Cancel Button
        private Button btnBottomClose;
        private string alertNotice;

        public LoginRegisterDialog(ExpanderContext ctx, bool isStartupGate = false, string alertNotice = null) {
            context = ctx;
            userManager = ctx != null ? ctx.UserManager : null;
            IsStartupGate = isStartupGate;
            this.alertNotice = alertNotice;
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "🔐 เข้าสู่ระบบ / ลงทะเบียนผู้ใช้งาน (Ward Authentication)";
            this.ClientSize = new Size(460, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Regular);

            // 1. Header Banner Panel (Y: 0..68)
            pnlHeader = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 68),
                BackColor = Color.FromArgb(13, 148, 136)
            };
            var lblTitle = new Label {
                Text = "🏥 Medical & Nursing Text Expander",
                Font = new Font("Leelawadee UI", 12f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 12),
                AutoSize = true
            };
            var lblSub = new Label {
                Text = "ระบบบันทึกและจัดการข้อมูลผู้ป่วยรายเตียง (Multi-User Ward System)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(204, 251, 241),
                Location = new Point(18, 38),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblSub);
            this.Controls.Add(pnlHeader);

            // 2. Tab Bar Panel (Y: 68..112)
            pnlTabBar = new Panel {
                Location = new Point(0, 68),
                Size = new Size(460, 44),
                BackColor = Color.FromArgb(241, 245, 249)
            };

            btnTabLogin = new Button {
                Text = "🔐 เข้าสู่ระบบ (Login)",
                Size = new Size(206, 36),
                Location = new Point(16, 4),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnTabLogin.FlatAppearance.BorderSize = 0;
            btnTabLogin.Click += (s, e) => SwitchTab(true);

            btnTabRegister = new Button {
                Text = "📝 ลงทะเบียนใหม่ (Register)",
                Size = new Size(206, 36),
                Location = new Point(236, 4),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnTabRegister.FlatAppearance.BorderSize = 0;
            btnTabRegister.Click += (s, e) => SwitchTab(false);

            pnlTabBar.Controls.Add(btnTabLogin);
            pnlTabBar.Controls.Add(btnTabRegister);
            this.Controls.Add(pnlTabBar);

            // 3. Content Panel Container (Y: 112..560)
            pnlContent = new Panel {
                Location = new Point(0, 112),
                Size = new Size(460, 448),
                BackColor = Color.White
            };

            // Build Login Panel (child of pnlContent)
            pnlLogin = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White
            };
            BuildLoginControls();
            pnlContent.Controls.Add(pnlLogin);

            // Build Register Panel (child of pnlContent)
            pnlRegister = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildRegisterControls();
            pnlContent.Controls.Add(pnlRegister);

            // Build Forgot Password Panel (child of pnlContent)
            pnlForgot = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildForgotControls();
            pnlContent.Controls.Add(pnlForgot);

            this.Controls.Add(pnlContent);

            // Default to Login Tab
            SwitchTab(true);
        }

        private void SwitchTab(bool isLogin) {
            pnlLogin.Visible = isLogin;
            pnlRegister.Visible = !isLogin;
            pnlForgot.Visible = false;

            if (isLogin) {
                btnTabLogin.BackColor = Color.FromArgb(13, 148, 136);
                btnTabLogin.ForeColor = Color.White;
                btnTabRegister.BackColor = Color.FromArgb(241, 245, 249);
                btnTabRegister.ForeColor = Color.FromArgb(71, 85, 105);
                this.AcceptButton = btnLoginSubmit;
                txtLoginUser.Focus();
            } else {
                btnTabRegister.BackColor = Color.FromArgb(13, 148, 136);
                btnTabRegister.ForeColor = Color.White;
                btnTabLogin.BackColor = Color.FromArgb(241, 245, 249);
                btnTabLogin.ForeColor = Color.FromArgb(71, 85, 105);
                this.AcceptButton = btnRegSubmit;
                txtRegUser.Focus();
            }
        }

        private void SwitchToForgotMode() {
            pnlLogin.Visible = false;
            pnlRegister.Visible = false;
            pnlForgot.Visible = true;

            btnTabLogin.BackColor = Color.FromArgb(241, 245, 249);
            btnTabLogin.ForeColor = Color.FromArgb(71, 85, 105);
            btnTabRegister.BackColor = Color.FromArgb(241, 245, 249);
            btnTabRegister.ForeColor = Color.FromArgb(71, 85, 105);

            SwitchForgotSubTab("otp");
        }

        private void SwitchForgotSubTab(string mode) {
            pnlForgotOtp.Visible = (mode == "otp");
            pnlForgotVerify.Visible = (mode == "verify");
            pnlForgotPin.Visible = (mode == "pin");

            if (mode == "otp") {
                this.AcceptButton = btnSendOtp;
                txtForgotIdent.Focus();
            } else if (mode == "verify") {
                this.AcceptButton = btnSubmitOtp;
                txtForgotOtp.Focus();
            } else if (mode == "pin") {
                this.AcceptButton = btnSubmitPin;
                txtPinUser.Focus();
            }
        }

        private void BuildLoginControls() {
            int y = 14;
            var lblUser = new Label { Text = "ชื่อผู้ใช้งาน (Username หรือ Display Name):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlLogin.Controls.Add(lblUser);
            y += 24;

            txtLoginUser = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 28),
                Font = new Font("Segoe UI", 10.5f),
                Text = ""
            };
            pnlLogin.Controls.Add(txtLoginUser);
            y += 36;

            var lblPass = new Label { Text = "รหัสผ่าน (Password):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlLogin.Controls.Add(lblPass);
            y += 24;

            txtLoginPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 28),
                Font = new Font("Segoe UI", 10.5f),
                UseSystemPasswordChar = true
            };
            pnlLogin.Controls.Add(txtLoginPass);
            y += 34;

            chkLoginShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkLoginShowPass.CheckedChanged += (s, e) => {
                txtLoginPass.UseSystemPasswordChar = !chkLoginShowPass.Checked;
            };
            pnlLogin.Controls.Add(chkLoginShowPass);

            chkLoginRemember = new CheckBox {
                Text = "จดจำการเข้าสู่ระบบในเครื่องนี้",
                Location = new Point(155, y),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };
            pnlLogin.Controls.Add(chkLoginRemember);
            y += 28;

            var lnkForgot = new LinkLabel {
                Text = "❓ ลืมรหัสผ่าน? (กู้คืนด้วย OTP ทางอีเมล หรือ PIN วอร์ด)",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(13, 148, 136),
                Cursor = Cursors.Hand,
                Font = new Font("Leelawadee UI", 9f)
            };
            lnkForgot.LinkClicked += (s, e) => SwitchToForgotMode();
            pnlLogin.Controls.Add(lnkForgot);
            y += 26;

            lblLoginError = new Label {
                Text = !string.IsNullOrEmpty(alertNotice) ? alertNotice : "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 34),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlLogin.Controls.Add(lblLoginError);
            y += 36;

            btnLoginSubmit = new Button {
                Text = "เข้าสู่ระบบ (Login)",
                Location = new Point(24, y),
                Size = new Size(286, 40),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnLoginSubmit.FlatAppearance.BorderSize = 0;
            btnLoginSubmit.Click += (s, e) => DoLogin();
            pnlLogin.Controls.Add(btnLoginSubmit);

            btnBottomClose = new Button {
                Text = IsStartupGate ? "ปิดโปรแกรม" : "ยกเลิก",
                DialogResult = DialogResult.Cancel,
                Location = new Point(318, y),
                Size = new Size(118, 40),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnBottomClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            pnlLogin.Controls.Add(btnBottomClose);
            y += 50;

            var lnkGoRegister = new LinkLabel {
                Text = "👉 ยังไม่มีบัญชีผู้ใช้งาน? กดที่นี่เพื่อลงทะเบียนและเข้าใช้งานได้เลย",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(13, 148, 136),
                Cursor = Cursors.Hand
            };
            lnkGoRegister.LinkClicked += (s, e) => SwitchTab(false);
            pnlLogin.Controls.Add(lnkGoRegister);
        }

        private void BuildRegisterControls() {
            int y = 8;
            var lblU = new Label { Text = "ชื่อผู้ใช้งานภาษาอังกฤษ (Username):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblU);
            y += 20;

            txtRegUser = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlRegister.Controls.Add(txtRegUser);
            y += 32;

            var lblD = new Label { Text = "ชื่อแสดง / ชื่อเรียกพยาบาล (Display Name):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblD);
            y += 20;

            txtRegDisplay = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlRegister.Controls.Add(txtRegDisplay);
            y += 32;

            var lblE = new Label { Text = "อีเมลสำหรับกู้คืนรหัสผ่าน (Email for recovery):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblE);
            y += 20;

            txtRegEmail = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlRegister.Controls.Add(txtRegEmail);
            y += 32;

            var lblP = new Label { Text = "รหัสผ่าน (Password, อย่างน้อย 4 ตัว):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblP);
            y += 20;

            txtRegPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlRegister.Controls.Add(txtRegPass);
            y += 32;

            var lblC = new Label { Text = "ยืนยันรหัสผ่าน (Confirm Password):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblC);
            y += 20;

            txtRegConfirm = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlRegister.Controls.Add(txtRegConfirm);
            y += 30;

            chkRegShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkRegShowPass.CheckedChanged += (s, e) => {
                txtRegPass.UseSystemPasswordChar = !chkRegShowPass.Checked;
                txtRegConfirm.UseSystemPasswordChar = !chkRegShowPass.Checked;
            };
            pnlRegister.Controls.Add(chkRegShowPass);

            chkRegRemember = new CheckBox {
                Text = "จดจำการเข้าสู่ระบบ",
                Location = new Point(160, y),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };
            pnlRegister.Controls.Add(chkRegRemember);
            y += 26;

            lblRegError = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 20),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlRegister.Controls.Add(lblRegError);
            y += 22;

            btnRegSubmit = new Button {
                Text = "📝 ลงทะเบียนและเริ่มใช้งานทันที",
                Location = new Point(24, y),
                Size = new Size(286, 38),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnRegSubmit.FlatAppearance.BorderSize = 0;
            btnRegSubmit.Click += (s, e) => DoRegister();
            pnlRegister.Controls.Add(btnRegSubmit);

            var btnRegCancel = new Button {
                Text = IsStartupGate ? "ปิดโปรแกรม" : "ยกเลิก",
                DialogResult = DialogResult.Cancel,
                Location = new Point(318, y),
                Size = new Size(118, 38),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnRegCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            pnlRegister.Controls.Add(btnRegCancel);
            y += 46;

            var lnkGoLogin = new LinkLabel {
                Text = "👈 มีบัญชีผู้ใช้งานอยู่แล้ว? กดที่นี่เพื่อเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(13, 148, 136),
                Cursor = Cursors.Hand
            };
            lnkGoLogin.LinkClicked += (s, e) => SwitchTab(true);
            pnlRegister.Controls.Add(lnkGoLogin);
        }

        private void BuildForgotControls() {
            // Sub-panel 1: Request OTP
            pnlForgotOtp = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White
            };
            BuildForgotStep1();
            pnlForgot.Controls.Add(pnlForgotOtp);

            // Sub-panel 2: Verify OTP
            pnlForgotVerify = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildForgotStep2();
            pnlForgot.Controls.Add(pnlForgotVerify);

            // Sub-panel 3: Ward PIN fallback
            pnlForgotPin = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildForgotStep3();
            pnlForgot.Controls.Add(pnlForgotPin);
        }

        private void BuildForgotStep1() {
            int y = 16;
            var lblH = new Label {
                Text = "🔑 กู้คืนรหัสผ่านด้วยรหัส OTP ทางอีเมล",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(13, 148, 136),
                Location = new Point(24, y),
                AutoSize = true
            };
            pnlForgotOtp.Controls.Add(lblH);
            y += 28;

            var lblDesc = new Label {
                Text = "ระบบจะส่งรหัสยืนยัน OTP 6 หลักไปยังอีเมลที่คุณลงทะเบียนไว้ (มีอายุ 10 นาที)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(24, y),
                Size = new Size(412, 34)
            };
            pnlForgotOtp.Controls.Add(lblDesc);
            y += 38;

            var lblId = new Label { Text = "ชื่อผู้ใช้งาน (Username) หรืออีเมล:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotOtp.Controls.Add(lblId);
            y += 24;

            txtForgotIdent = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 28),
                Font = new Font("Segoe UI", 10.5f)
            };
            pnlForgotOtp.Controls.Add(txtForgotIdent);
            y += 38;

            lblForgotMsg1 = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 40),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlForgotOtp.Controls.Add(lblForgotMsg1);
            y += 44;

            btnSendOtp = new Button {
                Text = "📨 ส่งรหัส OTP ไปยังอีเมล (Send OTP)",
                Location = new Point(24, y),
                Size = new Size(412, 42),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSendOtp.FlatAppearance.BorderSize = 0;
            btnSendOtp.Click += (s, e) => DoSendForgotOtp();
            pnlForgotOtp.Controls.Add(btnSendOtp);
            y += 56;

            var lnkToPin = new LinkLabel {
                Text = "🛡️ ไม่มีอีเมลหรือเน็ตนอกมีปัญหา? ใช้รหัสผ่านสำรองวอร์ด (Ward Master PIN)",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(15, 118, 110),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            lnkToPin.LinkClicked += (s, e) => SwitchForgotSubTab("pin");
            pnlForgotOtp.Controls.Add(lnkToPin);
            y += 34;

            var lnkBack = new LinkLabel {
                Text = "👈 ยกเลิกและกลับไปหน้าเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand
            };
            lnkBack.LinkClicked += (s, e) => SwitchTab(true);
            pnlForgotOtp.Controls.Add(lnkBack);
        }

        private void BuildForgotStep2() {
            int y = 14;
            var lblH = new Label {
                Text = "✉️ ยืนยันรหัส OTP และตั้งรหัสผ่านใหม่",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(13, 148, 136),
                Location = new Point(24, y),
                AutoSize = true
            };
            pnlForgotVerify.Controls.Add(lblH);
            y += 26;

            lblOtpSentNotice = new Label {
                Text = "รหัส OTP ถูกส่งไปยังอีเมลของคุณแล้ว (อายุ 10 นาที)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(15, 118, 110),
                Location = new Point(24, y),
                Size = new Size(412, 22)
            };
            pnlForgotVerify.Controls.Add(lblOtpSentNotice);
            y += 26;

            var lblOtp = new Label { Text = "กรอกรหัส OTP 6 หลักที่ได้รับ:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotVerify.Controls.Add(lblOtp);
            y += 22;

            txtForgotOtp = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 32),
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center,
                MaxLength = 6
            };
            pnlForgotVerify.Controls.Add(txtForgotOtp);
            y += 40;

            var lblP = new Label { Text = "กำหนดรหัสผ่านใหม่ (อย่างน้อย 4 ตัวอักษร):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotVerify.Controls.Add(lblP);
            y += 22;

            txtForgotNewPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotVerify.Controls.Add(txtForgotNewPass);
            y += 32;

            var lblC = new Label { Text = "ยืนยันรหัสผ่านใหม่อีกครั้ง:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotVerify.Controls.Add(lblC);
            y += 22;

            txtForgotConfirmPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotVerify.Controls.Add(txtForgotConfirmPass);
            y += 30;

            chkForgotShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkForgotShowPass.CheckedChanged += (s, e) => {
                txtForgotNewPass.UseSystemPasswordChar = !chkForgotShowPass.Checked;
                txtForgotConfirmPass.UseSystemPasswordChar = !chkForgotShowPass.Checked;
            };
            pnlForgotVerify.Controls.Add(chkForgotShowPass);
            y += 24;

            lblForgotMsg2 = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 20),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlForgotVerify.Controls.Add(lblForgotMsg2);
            y += 22;

            btnSubmitOtp = new Button {
                Text = "💾 ยืนยันรหัส OTP และเริ่มใช้งานทันที",
                Location = new Point(24, y),
                Size = new Size(270, 38),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSubmitOtp.FlatAppearance.BorderSize = 0;
            btnSubmitOtp.Click += (s, e) => DoVerifyForgotOtp();
            pnlForgotVerify.Controls.Add(btnSubmitOtp);

            var btnResend = new Button {
                Text = "🔄 ส่ง OTP ใหม่",
                Location = new Point(302, y),
                Size = new Size(134, 38),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnResend.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnResend.Click += (s, e) => SwitchForgotSubTab("otp");
            pnlForgotVerify.Controls.Add(btnResend);
            y += 46;

            var lnkBack = new LinkLabel {
                Text = "👈 ยกเลิกและกลับไปหน้าเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand
            };
            lnkBack.LinkClicked += (s, e) => SwitchTab(true);
            pnlForgotVerify.Controls.Add(lnkBack);
        }

        private void BuildForgotStep3() {
            int y = 14;
            var lblH = new Label {
                Text = "🛡️ กู้คืนรหัสผ่านด้วยรหัสสำรองวอร์ด (Ward Master PIN)",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 118, 110),
                Location = new Point(24, y),
                AutoSize = true
            };
            pnlForgotPin.Controls.Add(lblH);
            y += 26;

            var lblDesc = new Label {
                Text = "สำหรับกรณีฉุกเฉิน / พยาบาลไม่มีอีเมล / เน็ตภายนอกติดขัด (ติดต่อหัวหน้าเวรหรือ Admin เพื่อขอ PIN)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(24, y),
                Size = new Size(412, 22)
            };
            pnlForgotPin.Controls.Add(lblDesc);
            y += 26;

            var lblU = new Label { Text = "ชื่อผู้ใช้งาน (Username) ที่ต้องการรีเซ็ต:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblU);
            y += 20;

            txtPinUser = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlForgotPin.Controls.Add(txtPinUser);
            y += 32;

            var lblPin = new Label { Text = "รหัสผ่านสำรองวอร์ด (Ward Master PIN) หรือรหัส Admin:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblPin);
            y += 20;

            txtPinCode = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotPin.Controls.Add(txtPinCode);
            y += 32;

            var lblP = new Label { Text = "กำหนดรหัสผ่านใหม่ (อย่างน้อย 4 ตัวอักษร):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblP);
            y += 20;

            txtPinNewPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotPin.Controls.Add(txtPinNewPass);
            y += 32;

            var lblC = new Label { Text = "ยืนยันรหัสผ่านใหม่อีกครั้ง:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblC);
            y += 20;

            txtPinConfirmPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotPin.Controls.Add(txtPinConfirmPass);
            y += 28;

            chkPinShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkPinShowPass.CheckedChanged += (s, e) => {
                txtPinCode.UseSystemPasswordChar = !chkPinShowPass.Checked;
                txtPinNewPass.UseSystemPasswordChar = !chkPinShowPass.Checked;
                txtPinConfirmPass.UseSystemPasswordChar = !chkPinShowPass.Checked;
            };
            pnlForgotPin.Controls.Add(chkPinShowPass);
            y += 24;

            lblPinMsg = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 20),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlForgotPin.Controls.Add(lblPinMsg);
            y += 22;

            btnSubmitPin = new Button {
                Text = "💾 ยืนยัน PIN และตั้งรหัสผ่านใหม่",
                Location = new Point(24, y),
                Size = new Size(270, 38),
                BackColor = Color.FromArgb(15, 118, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSubmitPin.FlatAppearance.BorderSize = 0;
            btnSubmitPin.Click += (s, e) => DoResetWithWardPin();
            pnlForgotPin.Controls.Add(btnSubmitPin);

            var btnToOtp = new Button {
                Text = "📨 ไปใช้ OTP อีเมล",
                Location = new Point(302, y),
                Size = new Size(134, 38),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnToOtp.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnToOtp.Click += (s, e) => SwitchForgotSubTab("otp");
            pnlForgotPin.Controls.Add(btnToOtp);
            y += 46;

            var lnkBack = new LinkLabel {
                Text = "👈 ยกเลิกและกลับไปหน้าเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand
            };
            lnkBack.LinkClicked += (s, e) => SwitchTab(true);
            pnlForgotPin.Controls.Add(lnkBack);
        }

        private void DoSendForgotOtp() {
            lblForgotMsg1.Text = "";
            if (userManager == null) return;
            string target = txtForgotIdent.Text.Trim();
            if (string.IsNullOrEmpty(target)) {
                lblForgotMsg1.Text = "กรุณากรอก Username หรือ อีเมลของคุณ";
                txtForgotIdent.Focus();
                return;
            }

            btnSendOtp.Enabled = false;
            btnSendOtp.Text = "⏳ กำลังส่งรหัส OTP...";
            string maskedEmail, targetUser, err;
            bool ok = userManager.RequestPasswordResetOtp(target, out maskedEmail, out targetUser, out err);
            btnSendOtp.Enabled = true;
            btnSendOtp.Text = "📨 ส่งรหัส OTP ไปยังอีเมล (Send OTP)";

            if (ok) {
                forgotTargetUser = targetUser;
                lblOtpSentNotice.Text = string.Format("✉️ รหัส OTP ถูกส่งไปยัง: {0} แล้ว (อายุ 10 นาที)", maskedEmail);
                txtForgotOtp.Text = "";
                txtForgotNewPass.Text = "";
                txtForgotConfirmPass.Text = "";
                lblForgotMsg2.Text = "";
                SwitchForgotSubTab("verify");
            } else {
                lblForgotMsg1.Text = err;
                if (err.Contains("Master PIN") || err.Contains("9844")) {
                    txtPinUser.Text = target;
                }
            }
        }

        private void DoVerifyForgotOtp() {
            lblForgotMsg2.Text = "";
            if (userManager == null) return;
            if (string.IsNullOrEmpty(txtForgotOtp.Text.Trim())) {
                lblForgotMsg2.Text = "กรุณากรอกรหัส OTP 6 หลัก";
                txtForgotOtp.Focus();
                return;
            }
            if (txtForgotNewPass.Text != txtForgotConfirmPass.Text) {
                lblForgotMsg2.Text = "รหัสผ่านและการยืนยันรหัสผ่านไม่ตรงกัน";
                txtForgotConfirmPass.Focus();
                return;
            }

            string err;
            if (userManager.VerifyOtpAndResetPassword(forgotTargetUser, txtForgotOtp.Text.Trim(), txtForgotNewPass.Text, out err)) {
                MessageBox.Show(this, "รีเซ็ตรหัสผ่านสำเร็จเรียบร้อยแล้ว!\nยินดีต้อนรับเข้าสู่ระบบ", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblForgotMsg2.Text = err;
                txtForgotOtp.Focus();
            }
        }

        private void DoResetWithWardPin() {
            lblPinMsg.Text = "";
            if (userManager == null) return;
            if (string.IsNullOrEmpty(txtPinUser.Text.Trim())) {
                lblPinMsg.Text = "กรุณากรอกชื่อผู้ใช้งาน (Username)";
                txtPinUser.Focus();
                return;
            }
            if (string.IsNullOrEmpty(txtPinCode.Text.Trim())) {
                lblPinMsg.Text = "กรุณากรอกรหัสผ่านสำรองวอร์ด (Ward Master PIN)";
                txtPinCode.Focus();
                return;
            }
            if (txtPinNewPass.Text != txtPinConfirmPass.Text) {
                lblPinMsg.Text = "รหัสผ่านและการยืนยันรหัสผ่านไม่ตรงกัน";
                txtPinConfirmPass.Focus();
                return;
            }

            string masterPass = (context != null) ? context.AdminPassword : "9844";
            string err;
            if (userManager.ResetPasswordWithWardPin(txtPinUser.Text.Trim(), txtPinCode.Text.Trim(), txtPinNewPass.Text, masterPass, out err)) {
                MessageBox.Show(this, "รีเซ็ตรหัสผ่านด้วย Ward Master PIN สำเร็จ!\nยินดีต้อนรับเข้าสู่ระบบ", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblPinMsg.Text = err;
                txtPinCode.Focus();
            }
        }

        private void DoLogin() {
            lblLoginError.Text = "";
            if (userManager == null) {
                this.DialogResult = DialogResult.Cancel;
                return;
            }
            string err;
            if (userManager.Login(txtLoginUser.Text, txtLoginPass.Text, chkLoginRemember.Checked, out err)) {
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblLoginError.Text = err;
                txtLoginPass.SelectAll();
                txtLoginPass.Focus();
            }
        }

        private void DoRegister() {
            lblRegError.Text = "";
            if (userManager == null) {
                this.DialogResult = DialogResult.Cancel;
                return;
            }
            if (txtRegPass.Text != txtRegConfirm.Text) {
                lblRegError.Text = "รหัสผ่านและการยืนยันรหัสผ่านไม่ตรงกัน";
                txtRegConfirm.Focus();
                return;
            }
            string err;
            if (userManager.Register(txtRegUser.Text, txtRegDisplay.Text, txtRegEmail.Text, txtRegPass.Text, chkRegRemember.Checked, out err)) {
                MessageBox.Show(this, string.Format("ลงทะเบียนสำเร็จ!\nยินดีต้อนรับ {0} เข้าสู่ระบบ", userManager.CurrentUser.DisplayName), "ลงทะเบียนสำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblRegError.Text = err;
                txtRegUser.Focus();
            }
        }
    }

    public class UserLoginDialog : LoginRegisterDialog {
        public UserLoginDialog(ExpanderContext ctx, string alertNotice = null) : base(ctx, false, alertNotice) { }
    }

    public class UserManagementDialog : Form {
        private ExpanderContext context;
        private WardUserManager userManager;
        private ListView lvUsers;
        private Button btnAdd;
        private Button btnEdit;
        private Button btnToggleActive;
        private Button btnDelete;
        private Button btnSwitchToUser;
        private Button btnEmailConfig;
        private Button btnClose;

        public UserManagementDialog(ExpanderContext ctx) {
            context = ctx;
            userManager = ctx != null ? ctx.UserManager : null;
            InitializeUI();
            LoadUserList();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "👥 จัดการบัญชีผู้ใช้งานและสิทธิ์ (User Accounts Management)";
            this.Size = new Size(960, 520);
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimumSize = new Size(820, 420);
            this.Font = new Font("Leelawadee UI", 9.5f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            var pnlTop = new Panel {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = Color.FromArgb(15, 118, 110)
            };
            var lblTitle = new Label {
                Text = "👥 จัดการบัญชีผู้ใช้งานและสิทธิ์การเข้าถึง (Ward Users)",
                Font = new Font("Leelawadee UI", 12f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 15),
                AutoSize = true
            };
            pnlTop.Controls.Add(lblTitle);
            this.Controls.Add(pnlTop);

            var pnlToolbar = new Panel {
                Dock = DockStyle.Top,
                Height = 48,
                BackColor = Color.FromArgb(241, 245, 249),
                Padding = new Padding(10, 8, 10, 8)
            };

            btnAdd = new Button {
                Text = "➕ เพิ่มผู้ใช้ใหม่",
                Size = new Size(115, 32),
                Location = new Point(10, 8),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnAdd.FlatAppearance.BorderSize = 0;
            btnAdd.Click += (s, e) => AddUser();
            pnlToolbar.Controls.Add(btnAdd);

            btnEdit = new Button {
                Text = "✏️ แก้ไข / รหัสผ่าน",
                Size = new Size(130, 32),
                Location = new Point(130, 8),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnEdit.FlatAppearance.BorderSize = 0;
            btnEdit.Click += (s, e) => EditSelectedUser();
            pnlToolbar.Controls.Add(btnEdit);

            btnToggleActive = new Button {
                Text = "⛔ ระงับ / เปิดใช้งาน",
                Size = new Size(135, 32),
                Location = new Point(265, 8),
                BackColor = Color.FromArgb(71, 85, 105),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnToggleActive.FlatAppearance.BorderSize = 0;
            btnToggleActive.Click += (s, e) => ToggleSelectedUserActive();
            pnlToolbar.Controls.Add(btnToggleActive);

            btnDelete = new Button {
                Text = "🗑️ ลบผู้ใช้",
                Size = new Size(90, 32),
                Location = new Point(405, 8),
                BackColor = Color.FromArgb(239, 68, 68),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnDelete.FlatAppearance.BorderSize = 0;
            btnDelete.Click += (s, e) => DeleteSelectedUser();
            pnlToolbar.Controls.Add(btnDelete);

            btnSwitchToUser = new Button {
                Text = "👁️ ดูเตียงของผู้ใช้นี้",
                Size = new Size(140, 32),
                Location = new Point(500, 8),
                BackColor = Color.FromArgb(245, 158, 11),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSwitchToUser.FlatAppearance.BorderSize = 0;
            btnSwitchToUser.Click += (s, e) => SwitchToSelectedUser();
            pnlToolbar.Controls.Add(btnSwitchToUser);

            btnEmailConfig = new Button {
                Text = "📧 ตั้งค่า Email API",
                Size = new Size(140, 32),
                Location = new Point(645, 8),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnEmailConfig.FlatAppearance.BorderSize = 0;
            btnEmailConfig.Click += (s, e) => OpenEmailConfig();
            pnlToolbar.Controls.Add(btnEmailConfig);

            this.Controls.Add(pnlToolbar);

            lvUsers = new ListView {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false,
                Font = new Font("Leelawadee UI", 9.5f)
            };
            lvUsers.Columns.Add("Username", 100);
            lvUsers.Columns.Add("ชื่อแสดง (Display Name)", 140);
            lvUsers.Columns.Add("อีเมล (Email)", 160);
            lvUsers.Columns.Add("สิทธิ์ (Role)", 100);
            lvUsers.Columns.Add("Slot ข้อมูลเตียง", 100);
            lvUsers.Columns.Add("สถานะ", 90);
            lvUsers.Columns.Add("วิธีสมัคร", 90);
            lvUsers.Columns.Add("เข้าใช้ล่าสุด", 120);
            lvUsers.Columns.Add("วันที่สร้าง", 110);
            lvUsers.DoubleClick += (s, e) => EditSelectedUser();
            this.Controls.Add(lvUsers);

            var pnlBottom = new Panel {
                Dock = DockStyle.Bottom,
                Height = 65,
                BackColor = Color.FromArgb(241, 245, 249)
            };
            int totalBedsCount = (context != null) ? context.TotalBeds : 30;
            var lblInfo = new Label {
                Text = string.Format("ℹ️ หมายเหตุ: ผู้ใช้แอดมิน (admin) ครอบครองข้อมูลเตียง 1-{0} หลักของวอร์ด ส่วนผู้ใช้อื่นจะมีเตียง 1-{0} แยกของตนเอง", totalBedsCount),
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(14, 10),
                AutoSize = true
            };
            btnClose = new Button {
                Text = "ปิดหน้าต่าง",
                Size = new Size(100, 32),
                Location = new Point(830, 18),
                Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(lblInfo);
            pnlBottom.Controls.Add(btnClose);
            this.Controls.Add(pnlBottom);

            pnlTop.SendToBack();
            pnlToolbar.SendToBack();
            pnlBottom.SendToBack();
            lvUsers.BringToFront();
        }

        private void LoadUserList() {
            lvUsers.Items.Clear();
            if (userManager == null) return;
            var list = userManager.GetAllUsers();
            foreach (var u in list) {
                var lvi = new ListViewItem(u.Username);
                lvi.SubItems.Add(u.DisplayName);
                lvi.SubItems.Add(string.IsNullOrEmpty(u.Email) ? "-" : u.Email);
                lvi.SubItems.Add(u.Role == "admin" ? "👑 ผู้ดูแลระบบ" : "👩‍⚕️ พยาบาล/ผู้ใช้");
                int totalBedsCount = (context != null) ? context.TotalBeds : 30;
                lvi.SubItems.Add(u.UserSlot == 0 ? string.Format("เตียง 1-{0} (หลัก)", totalBedsCount) : string.Format("ชุด {0} (เตียง 1-{1})", u.UserSlot, totalBedsCount));
                lvi.SubItems.Add(u.IsActive ? "🟢 ใช้งานได้" : "🔴 ปิดการใช้งาน");
                lvi.SubItems.Add(u.RegisteredVia == "admin" ? "🛠️ แอดมินสร้าง" : "📝 ลงทะเบียนเอง");
                string lastLogin = "-";
                DateTime dtLogin;
                if (!string.IsNullOrEmpty(u.LastLoginAt) && DateTime.TryParse(u.LastLoginAt, out dtLogin)) {
                    lastLogin = dtLogin.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                }
                lvi.SubItems.Add(lastLogin);
                string cDate = "";
                DateTime dt;
                if (DateTime.TryParse(u.CreatedAt, out dt)) cDate = dt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                lvi.SubItems.Add(cDate);
                lvi.Tag = u;
                lvUsers.Items.Add(lvi);
            }
        }

        private void AddUser() {
            var dlg = new AddEditUserDialog(null);
            if (dlg.ShowDialog(this) == DialogResult.OK) {
                string err;
                if (!userManager.SaveUser(dlg.UserItem, dlg.NewPassword, out err)) {
                    MessageBox.Show(this, "ไม่สามารถบันทึกผู้ใช้ได้: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } else {
                    LoadUserList();
                }
            }
        }

        private void EditSelectedUser() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            var dlg = new AddEditUserDialog(user);
            if (dlg.ShowDialog(this) == DialogResult.OK) {
                string err;
                if (!userManager.SaveUser(dlg.UserItem, dlg.NewPassword, out err)) {
                    MessageBox.Show(this, "ไม่สามารถบันทึกผู้ใช้ได้: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } else {
                    LoadUserList();
                }
            }
        }

        private void ToggleSelectedUserActive() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            if (user.UserSlot == 0 || user.Id == "u_admin") {
                MessageBox.Show(this, "ไม่สามารถระงับบัญชีผู้ดูแลระบบหลักของวอร์ด (Admin Slot 0) ได้", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string err;
            if (!userManager.ToggleUserActive(user.Username, out err)) {
                MessageBox.Show(this, "เกิดข้อผิดพลาด: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            } else {
                LoadUserList();
            }
        }

        private void DeleteSelectedUser() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            if (user.UserSlot == 0 || user.Id == "u_admin") {
                MessageBox.Show(this, "ไม่สามารถลบบัญชีผู้ดูแลระบบหลักของวอร์ด (Admin Slot 0) ได้", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var confirmRes = MessageBox.Show(this, string.Format("คุณต้องการลบบัญชีผู้ใช้ \"{0}\" ({1}) หรือไม่?\n\nกด Yes: ลบบัญชีและล้างเตียงบน Cloud\nกด No: ลบบัญชีแต่เก็บข้อมูลเตียงไว้\nกด Cancel: ยกเลิก", user.DisplayName, user.Username), "ยืนยันการลบ", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (confirmRes == DialogResult.Yes || confirmRes == DialogResult.No) {
                bool clearBeds = (confirmRes == DialogResult.Yes);
                string err;
                if (!userManager.DeleteUser(user.Username, clearBeds, out err)) {
                    MessageBox.Show(this, "ไม่สามารถลบได้: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } else {
                    LoadUserList();
                }
            }
        }

        private void SwitchToSelectedUser() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            if (userManager != null) {
                userManager.SwitchWorkspace(user.Username);
                this.Close();
            }
        }

        private void OpenEmailConfig() {
            using (var dlg = new EmailApiSettingsDialog(context)) {
                dlg.ShowDialog(this);
            }
        }
    }

    public class EmailApiSettingsDialog : Form {
        private ExpanderContext context;
        private TextBox txtApiKey;
        private TextBox txtSender;
        private TextBox txtTestEmail;
        private Label lblStatus;
        private Button btnTest;
        private Button btnSave;

        public EmailApiSettingsDialog(ExpanderContext ctx) {
            context = ctx;
            if (context != null) {
                context.LoadSettings();
                if (context.UserManager != null) {
                    context.UserManager.LoadCatalog();
                }
            }
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "📧 ตั้งค่า Email API สำหรับส่งรหัส OTP (Resend / Brevo)";
            this.Size = new Size(540, 500);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Leelawadee UI", 9.5f);

            var pnlTop = new Panel {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = Color.FromArgb(13, 148, 136)
            };
            var lblTitle = new Label {
                Text = "📧 ตั้งค่าบริการส่งอีเมล OTP (Resend / Brevo API)",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 12),
                AutoSize = true
            };
            var lblSub = new Label {
                Text = "ระบบจะซิงค์การตั้งค่านี้ขึ้น Cloud (Row 101) และใช้งานร่วมกันทั้ง Desktop และ Web",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(204, 251, 241),
                Location = new Point(18, 34),
                AutoSize = true
            };
            pnlTop.Controls.Add(lblTitle);
            pnlTop.Controls.Add(lblSub);
            this.Controls.Add(pnlTop);

            int y = 75;
            var lblKey = new Label {
                Text = "API Key (Resend: re_... หรือ Brevo: xkeysib-...):",
                Location = new Point(20, y),
                AutoSize = true,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold)
            };
            this.Controls.Add(lblKey);
            y += 24;

            txtApiKey = new TextBox {
                Location = new Point(20, y),
                Size = new Size(410, 26),
                Font = new Font("Segoe UI", 9.5f),
                UseSystemPasswordChar = true,
                Text = context != null ? context.EmailApiKey : ""
            };
            this.Controls.Add(txtApiKey);

            var btnShowKey = new Button {
                Text = "👁️",
                Location = new Point(438, y - 1),
                Size = new Size(65, 29),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnShowKey.Click += (s, e) => {
                txtApiKey.UseSystemPasswordChar = !txtApiKey.UseSystemPasswordChar;
            };
            this.Controls.Add(btnShowKey);
            y += 36;

            var lblSnd = new Label {
                Text = "อีเมลผู้ส่ง (Sender Email - Resend: onboarding@resend.dev หรือ Brevo: อีเมลที่ยืนยันแล้ว):",
                Location = new Point(20, y),
                AutoSize = true,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold)
            };
            this.Controls.Add(lblSnd);
            y += 24;

            txtSender = new TextBox {
                Location = new Point(20, y),
                Size = new Size(484, 26),
                Font = new Font("Segoe UI", 9.5f),
                Text = context != null ? context.EmailSender : ""
            };
            if (string.IsNullOrEmpty(txtSender.Text)) {
                txtSender.Text = "Medical Text Expander <generalorthopedics.tuh@gmail.com>";
            }
            this.Controls.Add(txtSender);
            y += 36;

            var grpTest = new GroupBox {
                Text = " 🧪 ทดสอบส่งอีเมล (Test Email) ",
                Location = new Point(20, y),
                Size = new Size(484, 120),
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 118, 110)
            };
            var lblT = new Label {
                Text = "ส่งไปที่อีเมล:",
                Location = new Point(14, 28),
                AutoSize = true,
                ForeColor = Color.FromArgb(30, 41, 59)
            };
            grpTest.Controls.Add(lblT);

            txtTestEmail = new TextBox {
                Location = new Point(95, 25),
                Size = new Size(250, 25),
                Font = new Font("Segoe UI", 9.5f)
            };
            grpTest.Controls.Add(txtTestEmail);

            btnTest = new Button {
                Text = "⚡ ส่งทดสอบ",
                Location = new Point(355, 24),
                Size = new Size(115, 27),
                BackColor = Color.FromArgb(240, 253, 244),
                ForeColor = Color.FromArgb(22, 101, 52),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnTest.Click += (s, e) => {
                string to = txtTestEmail.Text.Trim();
                if (string.IsNullOrEmpty(to) || !to.Contains("@")) {
                    MessageBox.Show(this, "กรุณาระบุที่อยู่อีเมลสำหรับรับการทดสอบ", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                btnTest.Enabled = false;
                btnTest.Text = "กำลังส่ง...";
                lblStatus.Text = "กำลังส่งอีเมลทดสอบ...";
                lblStatus.ForeColor = Color.FromArgb(71, 85, 105);
                string key = txtApiKey.Text.Trim();
                string snd = txtSender.Text.Trim();
                ThreadPool.QueueUserWorkItem(_ => {
                    string err;
                    bool ok = EmailOtpService.SendOtpEmail(key, snd, to, "ผู้ดูแลระบบ (ทดสอบ)", "888999", out err);
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnTest.Enabled = true;
                            btnTest.Text = "⚡ ส่งทดสอบ";
                            if (ok) {
                                lblStatus.Text = "✅ ส่งอีเมลทดสอบสำเร็จ! ตรวจสอบกล่องจดหมายของคุณ";
                                lblStatus.ForeColor = Color.FromArgb(22, 101, 52);
                            } else {
                                lblStatus.Text = "❌ " + err;
                                lblStatus.ForeColor = Color.FromArgb(220, 38, 38);
                            }
                        }));
                    }
                });
            };
            grpTest.Controls.Add(btnTest);

            lblStatus = new Label {
                Text = "สถานะ: พร้อมทดสอบ",
                Location = new Point(14, 65),
                Size = new Size(455, 45),
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139)
            };
            grpTest.Controls.Add(lblStatus);
            this.Controls.Add(grpTest);
            y += 135;

            btnSave = new Button {
                Text = "💾 บันทึกการตั้งค่าและซิงค์ Cloud",
                Location = new Point(20, y),
                Size = new Size(345, 40),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) => {
                string k = txtApiKey.Text.Trim();
                string snd = txtSender.Text.Trim();
                if (context != null) {
                    context.EmailApiKey = k;
                    context.EmailSender = snd;
                    if (context.UserManager != null) {
                        context.UserManager.EmailApiKey = k;
                        context.UserManager.EmailSender = snd;
                        context.UserManager.SaveCatalogInternal();
                    }
                }
                MessageBox.Show(this, "บันทึกการตั้งค่า Email API เรียบร้อยแล้ว!\nระบบได้ซิงค์ขึ้น Cloud (Row 101) และพร้อมส่ง OTP ทันที", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            var btnClose = new Button {
                Text = "ปิด",
                Location = new Point(375, y),
                Size = new Size(128, 40),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);
        }
    }

    public class AddEditUserDialog : Form {
        public WardUserItem UserItem { get; private set; }
        public string NewPassword { get; private set; }
        private bool isEditMode = false;

        private TextBox txtUsername;
        private TextBox txtDisplayName;
        private TextBox txtEmail;
        private ComboBox cboRole;
        private TextBox txtPassword;
        private CheckBox chkIsActive;
        private CheckBox chkShowPassword;

        public AddEditUserDialog(WardUserItem existingUser) {
            isEditMode = (existingUser != null);
            if (existingUser != null) {
                UserItem = new WardUserItem {
                    Id = existingUser.Id,
                    Username = existingUser.Username,
                    PasswordHash = existingUser.PasswordHash,
                    DisplayName = existingUser.DisplayName,
                    Email = existingUser.Email,
                    Role = existingUser.Role,
                    UserSlot = existingUser.UserSlot,
                    IsActive = existingUser.IsActive,
                    CreatedAt = existingUser.CreatedAt
                };
            } else {
                UserItem = new WardUserItem();
            }
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = isEditMode ? "✏️ แก้ไขข้อมูลผู้ใช้" : "➕ เพิ่มผู้ใช้ใหม่";
            this.Size = new Size(420, 470);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Leelawadee UI", 9.5f);

            var pnlHeader = new Panel {
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = isEditMode ? Color.FromArgb(37, 99, 235) : Color.FromArgb(16, 185, 129)
            };
            var lblTitle = new Label {
                Text = isEditMode ? "✏️ แก้ไขข้อมูลและสิทธิ์ผู้ใช้" : "➕ สร้างบัญชีผู้ใช้งานใหม่",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(14, 14),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblTitle);
            this.Controls.Add(pnlHeader);

            int y = 60;
            var lblU = new Label { Text = "ชื่อผู้ใช้งาน (Username):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblU);
            y += 22;

            txtUsername = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                Text = UserItem.Username,
                Enabled = true
            };
            this.Controls.Add(txtUsername);
            y += 32;

            var lblD = new Label { Text = "ชื่อแสดง / ตำแหน่ง (Display Name):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblD);
            y += 22;

            txtDisplayName = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                Text = UserItem.DisplayName
            };
            this.Controls.Add(txtDisplayName);
            y += 32;

            var lblE = new Label { Text = "อีเมลสำหรับกู้คืนรหัสผ่าน (Email):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblE);
            y += 22;

            txtEmail = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                Text = UserItem.Email ?? ""
            };
            this.Controls.Add(txtEmail);
            y += 32;

            var lblR = new Label { Text = "บทบาท / สิทธิ์ (Role):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblR);
            y += 22;

            cboRole = new ComboBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cboRole.Items.Add("👩‍⚕️ พยาบาล / ผู้ใช้งานทั่วไป (User)");
            cboRole.Items.Add("👑 ผู้ดูแลระบบ (Admin)");
            cboRole.SelectedIndex = (UserItem.Role == "admin") ? 1 : 0;
            bool isPrimaryAdmin = isEditMode && (UserItem.UserSlot == 0 || UserItem.Id == "u_admin");
            cboRole.Enabled = !isPrimaryAdmin;
            this.Controls.Add(cboRole);
            y += 32;

            var lblP = new Label {
                Text = isEditMode ? "รหัสผ่านใหม่ (ปล่อยว่างถ้าไม่เปลี่ยน):" : "รหัสผ่าน (Password):",
                Location = new Point(24, y),
                AutoSize = true,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold)
            };
            this.Controls.Add(lblP);
            y += 22;

            txtPassword = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                UseSystemPasswordChar = true
            };
            this.Controls.Add(txtPassword);
            y += 28;

            chkShowPassword = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkShowPassword.CheckedChanged += (s, e) => {
                txtPassword.UseSystemPasswordChar = !chkShowPassword.Checked;
            };
            this.Controls.Add(chkShowPassword);

            chkIsActive = new CheckBox {
                Text = "เปิดใช้งานบัญชีนี้ (Active)",
                Location = new Point(170, y),
                AutoSize = true,
                Checked = UserItem.IsActive,
                Cursor = Cursors.Hand
            };
            if (isEditMode && (UserItem.UserSlot == 0 || UserItem.Id == "u_admin")) chkIsActive.Enabled = false;
            this.Controls.Add(chkIsActive);
            y += 36;

            var btnOk = new Button {
                Text = "บันทึกข้อมูล",
                Location = new Point(160, y),
                Size = new Size(110, 34),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Click += (s, e) => SaveAndClose();
            this.Controls.Add(btnOk);

            var btnCancel = new Button {
                Text = "ยกเลิก",
                Location = new Point(280, y),
                Size = new Size(99, 34),
                BackColor = Color.FromArgb(241, 245, 249),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnCancel.Click += (s, e) => this.Close();
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        private void SaveAndClose() {
            string u = txtUsername.Text.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(u)) {
                MessageBox.Show(this, "กรุณาระบุชื่อผู้ใช้งาน", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtUsername.Focus();
                return;
            }
            if (!isEditMode && string.IsNullOrEmpty(txtPassword.Text)) {
                MessageBox.Show(this, "กรุณากำหนดรหัสผ่านสำหรับผู้ใช้ใหม่", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtPassword.Focus();
                return;
            }

            UserItem.Username = u;
            UserItem.DisplayName = string.IsNullOrEmpty(txtDisplayName.Text.Trim()) ? u : txtDisplayName.Text.Trim();
            UserItem.Email = txtEmail.Text.Trim();
            UserItem.Role = (cboRole.SelectedIndex == 1) ? "admin" : "user";
            UserItem.IsActive = chkIsActive.Checked;
            NewPassword = txtPassword.Text;

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }

    // =========================================================================
    // หน้าต่างยืนยันรหัสผ่านผู้ดูแลระบบ (Admin Password Security Dialog)
    // =========================================================================
    public class AdminPasswordDialog : Form {
        private ExpanderContext context;
        private string correctPassword;
        private string customPromptText;
        private TextBox txtPassword;
        private Label lblError;
        private Button btnOk;
        private Button btnCancel;
        private Button btnTogglePass;

        public AdminPasswordDialog(ExpanderContext ctx, string promptText = null) {
            context = ctx;
            customPromptText = promptText;
            if (ctx != null) correctPassword = ctx.AdminPassword;
            InitializeUI();
        }

        public AdminPasswordDialog(string targetPassword, string promptText = null) {
            correctPassword = targetPassword;
            customPromptText = promptText;
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "🔒 ยืนยันสิทธิ์ผู้ดูแลระบบ (Admin Security)";
            this.Size = new Size(420, 240);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Regular);

            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 52;
            pnlHeader.BackColor = Color.FromArgb(15, 23, 42);

            Label lblTitle = new Label();
            lblTitle.Text = "🔒 ความปลอดภัยของระบบ (Access Control)";
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblTitle.Location = new Point(14, 14);
            lblTitle.AutoSize = true;
            pnlHeader.Controls.Add(lblTitle);
            this.Controls.Add(pnlHeader);

            Label lblPrompt = new Label();
            lblPrompt.Text = string.IsNullOrEmpty(customPromptText) ? "กรุณากรอกรหัสผ่านเพื่อเข้าสู่การตั้งค่าโปรแกรม:" : customPromptText;
            lblPrompt.Location = new Point(20, 65);
            lblPrompt.AutoSize = true;
            lblPrompt.ForeColor = Color.FromArgb(51, 65, 85);
            this.Controls.Add(lblPrompt);

            txtPassword = new TextBox();
            txtPassword.Location = new Point(24, 92);
            txtPassword.Size = new Size(295, 32);
            txtPassword.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            txtPassword.PasswordChar = '●';
            txtPassword.TextAlign = HorizontalAlignment.Center;
            this.Controls.Add(txtPassword);

            btnTogglePass = new Button();
            btnTogglePass.Text = "👁️";
            btnTogglePass.Location = new Point(325, 92);
            btnTogglePass.Size = new Size(45, 30);
            btnTogglePass.Font = new Font("Segoe UI", 10f);
            btnTogglePass.Cursor = Cursors.Hand;
            btnTogglePass.Click += (s, e) => {
                txtPassword.PasswordChar = (txtPassword.PasswordChar == '●') ? '\0' : '●';
            };
            this.Controls.Add(btnTogglePass);

            lblError = new Label();
            lblError.Location = new Point(24, 127);
            lblError.Size = new Size(356, 20);
            lblError.ForeColor = Color.FromArgb(225, 29, 72);
            lblError.Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold);
            lblError.TextAlign = ContentAlignment.MiddleCenter;
            lblError.Visible = false;
            this.Controls.Add(lblError);

            btnOk = new Button();
            btnOk.Text = "ยืนยันรหัสผ่าน (OK)";
            btnOk.Location = new Point(155, 155);
            btnOk.Size = new Size(140, 34);
            btnOk.BackColor = Color.FromArgb(13, 148, 136);
            btnOk.ForeColor = Color.White;
            btnOk.FlatStyle = FlatStyle.Flat;
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnOk.Cursor = Cursors.Hand;
            btnOk.Click += (s, e) => ValidatePassword();
            this.Controls.Add(btnOk);

            btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(302, 155);
            btnCancel.Size = new Size(80, 34);
            btnCancel.BackColor = Color.FromArgb(226, 232, 240);
            btnCancel.ForeColor = Color.FromArgb(71, 85, 105);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Font = new Font("Leelawadee UI", 9f);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;

            this.Shown += (s, e) => {
                txtPassword.Focus();
            };
        }

        private void ValidatePassword() {
            string entered = txtPassword.Text.Trim();
            bool valid = false;
            if (context != null) {
                valid = context.VerifyAdminPassword(entered);
            } else if (!string.IsNullOrEmpty(correctPassword)) {
                valid = (entered == correctPassword || WardUserManager.HashPassword(entered).Equals(correctPassword, StringComparison.OrdinalIgnoreCase));
            }
            if (valid) {
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                try { System.Media.SystemSounds.Hand.Play(); } catch {}
                lblError.Text = "❌ รหัสผ่านไม่ถูกต้อง! กรุณาลองใหม่อีกครั้ง";
                lblError.Visible = true;
                txtPassword.SelectAll();
                txtPassword.Focus();
            }
        }
    }
}
