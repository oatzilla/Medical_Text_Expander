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
    public class SyncSettingsForm : Form {
        private ExpanderContext context;
        private CheckBox chkEnableSupabase;
        private TextBox txtSupabaseUrl;
        private TextBox txtSupabaseKey;
        private Label lblSupabaseStatus;
        private Button btnTestSupabase;

        private TextBox txtGitHubRepo;
        private TextBox txtAdminPassword;
        private Label lblStatus;
        private Button btnTest;
        private Button btnSave;
        private Button btnClear;

        public SyncSettingsForm(ExpanderContext ctx, string currentTemplatePath, string currentBedNotesPath) {
            context = ctx;
            InitializeUI(currentTemplatePath, currentBedNotesPath);
        }

        private void InitializeUI(string currentTemplatePath, string currentBedNotesPath) {
            this.Text = "การเชื่อมต่อข้อมูลส่วนกลางของวอร์ด (Cloud & Network Sync)";
            this.Size = new System.Drawing.Size(650, 750);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(246, 247, 250);
            this.Font = new Font("Segoe UI", 10f);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            // ----------------------------------------------------
            // Section 1: Supabase Cloud Realtime Sync (Recommended)
            // ----------------------------------------------------
            GroupBox grpSupabase = new GroupBox();
            grpSupabase.Text = " ☁️ ระบบซิงค์ข้อมูลผ่าน Supabase Cloud (แนะนำที่สุด - ทั่วโลก & นอก รพ.) ";
            grpSupabase.Location = new Point(16, 12);
            grpSupabase.Size = new Size(602, 230);
            grpSupabase.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            grpSupabase.ForeColor = Color.FromArgb(13, 148, 136);

            chkEnableSupabase = new CheckBox();
            chkEnableSupabase.Text = "เปิดใช้งานระบบซิงค์ Supabase Cloud (ทำงานได้ทั้งในวอร์ดและนอก รพ.)";
            chkEnableSupabase.Location = new Point(16, 26);
            chkEnableSupabase.Size = new Size(560, 26);
            chkEnableSupabase.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            chkEnableSupabase.ForeColor = Color.FromArgb(30, 41, 59);
            chkEnableSupabase.Checked = context.GetSupabaseEnabled();
            grpSupabase.Controls.Add(chkEnableSupabase);

            Label lblSupaUrl = new Label();
            lblSupaUrl.Text = "Project URL:";
            lblSupaUrl.Location = new Point(16, 58);
            lblSupaUrl.AutoSize = true;
            lblSupaUrl.Font = new Font("Segoe UI", 9f);
            lblSupaUrl.ForeColor = Color.FromArgb(71, 85, 105);
            grpSupabase.Controls.Add(lblSupaUrl);

            txtSupabaseUrl = new TextBox();
            txtSupabaseUrl.Location = new Point(16, 80);
            txtSupabaseUrl.Size = new Size(570, 27);
            txtSupabaseUrl.Font = new Font("Segoe UI", 9.5f);
            txtSupabaseUrl.Text = context.GetSupabaseUrl();
            grpSupabase.Controls.Add(txtSupabaseUrl);

            Label lblSupaKey = new Label();
            lblSupaKey.Text = "Anon Public API Key:";
            lblSupaKey.Location = new Point(16, 114);
            lblSupaKey.AutoSize = true;
            lblSupaKey.Font = new Font("Segoe UI", 9f);
            lblSupaKey.ForeColor = Color.FromArgb(71, 85, 105);
            grpSupabase.Controls.Add(lblSupaKey);

            txtSupabaseKey = new TextBox();
            txtSupabaseKey.Location = new Point(16, 136);
            txtSupabaseKey.Size = new Size(490, 27);
            txtSupabaseKey.Font = new Font("Segoe UI", 9.5f);
            txtSupabaseKey.PasswordChar = '●';
            txtSupabaseKey.Text = context.GetSupabaseKey();
            grpSupabase.Controls.Add(txtSupabaseKey);

            Button btnToggleSupaKey = new Button();
            btnToggleSupaKey.Text = "👁️ แสดง";
            btnToggleSupaKey.Location = new Point(512, 135);
            btnToggleSupaKey.Size = new Size(74, 29);
            btnToggleSupaKey.Font = new Font("Segoe UI", 8.5f);
            btnToggleSupaKey.Cursor = Cursors.Hand;
            btnToggleSupaKey.Click += (s, e) => {
                txtSupabaseKey.PasswordChar = (txtSupabaseKey.PasswordChar == '●') ? '\0' : '●';
            };
            grpSupabase.Controls.Add(btnToggleSupaKey);

            btnTestSupabase = new Button();
            btnTestSupabase.Text = "⚡ ทดสอบการเชื่อมต่อ Cloud";
            btnTestSupabase.Location = new Point(16, 175);
            btnTestSupabase.Size = new Size(210, 36);
            btnTestSupabase.BackColor = Color.FromArgb(240, 253, 244);
            btnTestSupabase.ForeColor = Color.FromArgb(22, 101, 52);
            btnTestSupabase.FlatStyle = FlatStyle.Flat;
            btnTestSupabase.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnTestSupabase.Cursor = Cursors.Hand;
            btnTestSupabase.Click += (s, e) => {
                btnTestSupabase.Enabled = false;
                lblSupabaseStatus.Text = "กำลังทดสอบการเชื่อมต่อ...";
                lblSupabaseStatus.ForeColor = Color.FromArgb(100, 100, 100);
                string url = txtSupabaseUrl.Text.Trim();
                string key = txtSupabaseKey.Text.Trim();
                ThreadPool.QueueUserWorkItem(_ => {
                    var client = new SupabaseSyncClient(url, key);
                    bool ok = client.TestConnection();
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnTestSupabase.Enabled = true;
                            if (ok) {
                                lblSupabaseStatus.Text = "✅ เชื่อมต่อกับ Supabase Cloud สำเร็จ 100%!";
                                lblSupabaseStatus.ForeColor = Color.DarkGreen;
                            } else {
                                lblSupabaseStatus.Text = "❌ ไม่สามารถเชื่อมต่อได้ กรุณาตรวจสอบ URL/Key";
                                lblSupabaseStatus.ForeColor = Color.Red;
                            }
                        }));
                    }
                });
            };
            grpSupabase.Controls.Add(btnTestSupabase);

            lblSupabaseStatus = new Label();
            lblSupabaseStatus.Location = new Point(236, 183);
            lblSupabaseStatus.Size = new Size(350, 24);
            lblSupabaseStatus.Text = "สถานะ: พร้อมเชื่อมต่อ";
            lblSupabaseStatus.Font = new Font("Segoe UI", 9f);
            lblSupabaseStatus.ForeColor = Color.FromArgb(100, 100, 100);
            grpSupabase.Controls.Add(lblSupabaseStatus);

            this.Controls.Add(grpSupabase);

            // ----------------------------------------------------
            // Section 2: Cloud Templates & Ward Data (Supabase & GitHub)
            // ----------------------------------------------------
            GroupBox grpCloudTpl = new GroupBox();
            grpCloudTpl.Text = " ☁️ คลังเทมเพลตและข้อมูลวอร์ดบน Cloud (ยกเลิกการแชร์ผ่าน SMB LAN แล้ว 100%) ";
            grpCloudTpl.Location = new Point(16, 252);
            grpCloudTpl.Size = new Size(602, 142);
            grpCloudTpl.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            grpCloudTpl.ForeColor = Color.FromArgb(30, 64, 175);

            Label lblCloudNotice = new Label();
            lblCloudNotice.Text = "ℹ️ ระบบได้ยกเลิกการแชร์ผ่านโฟลเดอร์วงแลน (\\192.168.134.1) แล้วอย่างถาวร\nเทมเพลต 142 หัวข้อและข้อมูลเตียงจะเชื่อมต่อผ่านระบบ Supabase Cloud ปลอดภัยและรวดเร็วกว่า";
            lblCloudNotice.Location = new Point(16, 24);
            lblCloudNotice.Size = new Size(570, 38);
            lblCloudNotice.Font = new Font("Segoe UI", 9f);
            lblCloudNotice.ForeColor = Color.FromArgb(71, 85, 105);
            grpCloudTpl.Controls.Add(lblCloudNotice);

            Button btnSyncTplNow = new Button();
            btnSyncTplNow.Text = "☁️ ซิงค์คลัง 142 เทมเพลตจาก Cloud ทันที";
            btnSyncTplNow.Location = new Point(16, 66);
            btnSyncTplNow.Size = new Size(320, 36);
            btnSyncTplNow.BackColor = Color.FromArgb(238, 242, 255);
            btnSyncTplNow.ForeColor = Color.FromArgb(67, 56, 202);
            btnSyncTplNow.FlatStyle = FlatStyle.Flat;
            btnSyncTplNow.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnSyncTplNow.Cursor = Cursors.Hand;
            btnSyncTplNow.Click += (s, e) => {
                btnSyncTplNow.Enabled = false;
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = context.SyncTemplatesFromCloudDirect(true);
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnSyncTplNow.Enabled = true;
                        }));
                    }
                });
            };
            grpCloudTpl.Controls.Add(btnSyncTplNow);

            Button btnUploadTplNow = new Button();
            btnUploadTplNow.Text = "⬆️ อัปโหลดขึ้น Cloud (Row 102)";
            btnUploadTplNow.Location = new Point(346, 66);
            btnUploadTplNow.Size = new Size(240, 36);
            btnUploadTplNow.BackColor = Color.FromArgb(240, 253, 244);
            btnUploadTplNow.ForeColor = Color.FromArgb(22, 101, 52);
            btnUploadTplNow.FlatStyle = FlatStyle.Flat;
            btnUploadTplNow.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnUploadTplNow.Cursor = Cursors.Hand;
            btnUploadTplNow.Click += (s, e) => {
                btnUploadTplNow.Enabled = false;
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = context.UploadTemplatesToCloud(true);
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnUploadTplNow.Enabled = true;
                        }));
                    }
                });
            };
            grpCloudTpl.Controls.Add(btnUploadTplNow);

            Label lblTplCount = new Label();
            lblTplCount.Text = "📊 สถานะปัจจุบันในเครื่องนี้: " + context.GetTemplates().Count + " เทมเพลต (24 หมวด: ฟื้นฟูสภาพ, ล้างไต, วิกฤต, มะเร็งกระดูก)";
            lblTplCount.Location = new Point(16, 110);
            lblTplCount.Size = new Size(570, 22);
            lblTplCount.Font = new Font("Segoe UI", 8.5f, FontStyle.Italic);
            lblTplCount.ForeColor = Color.FromArgb(100, 116, 139);
            grpCloudTpl.Controls.Add(lblTplCount);

            this.Controls.Add(grpCloudTpl);

            // 3. GitHub Auto-Update Repository
            Label lblGit = new Label();
            lblGit.Text = "3. ที่อยู่ GitHub Repository สำหรับตรวจอัปเดตอัตโนมัติ:";
            lblGit.Location = new Point(16, 408);
            lblGit.AutoSize = true;
            lblGit.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            this.Controls.Add(lblGit);

            txtGitHubRepo = new TextBox();
            txtGitHubRepo.Location = new Point(18, 433);
            txtGitHubRepo.Size = new Size(375, 29);
            txtGitHubRepo.Font = new Font("Segoe UI", 9.5f);
            txtGitHubRepo.Text = context.GetGitHubRepo();
            this.Controls.Add(txtGitHubRepo);

            Button btnCheckNow = new Button();
            btnCheckNow.Text = "🚀 ตรวจสอบอัปเดตเดี๋ยวนี้";
            btnCheckNow.Location = new Point(405, 431);
            btnCheckNow.Size = new Size(210, 32);
            btnCheckNow.BackColor = Color.FromArgb(224, 231, 255);
            btnCheckNow.ForeColor = Color.FromArgb(67, 56, 202);
            btnCheckNow.FlatStyle = FlatStyle.Flat;
            btnCheckNow.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnCheckNow.Cursor = Cursors.Hand;
            btnCheckNow.Click += (s, e) => {
                AppUpdater.CheckForUpdatesAsync(txtGitHubRepo.Text.Trim(), true, this, context.GetGitHubToken());
            };
            this.Controls.Add(btnCheckNow);

            // 4. Admin Security Password
            Label lblAdminPass = new Label();
            lblAdminPass.Text = "4. 🔒 ตั้งรหัสผ่าน Admin ใหม่ (เว้นว่างไว้หากไม่เปลี่ยน):";
            lblAdminPass.Location = new Point(16, 472);
            lblAdminPass.AutoSize = true;
            lblAdminPass.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblAdminPass.ForeColor = Color.FromArgb(15, 118, 110);
            this.Controls.Add(lblAdminPass);

            txtAdminPassword = new TextBox();
            txtAdminPassword.Location = new Point(18, 497);
            txtAdminPassword.Size = new Size(200, 29);
            txtAdminPassword.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            txtAdminPassword.PasswordChar = '●';
            txtAdminPassword.Text = "";
            this.Controls.Add(txtAdminPassword);

            Button btnTogglePass = new Button();
            btnTogglePass.Text = "👁️ แสดง";
            btnTogglePass.Location = new Point(225, 496);
            btnTogglePass.Size = new Size(80, 30);
            btnTogglePass.Font = new Font("Segoe UI", 8.5f);
            btnTogglePass.Cursor = Cursors.Hand;
            btnTogglePass.Click += (s, e) => {
                txtAdminPassword.PasswordChar = (txtAdminPassword.PasswordChar == '●') ? '\0' : '●';
            };
            this.Controls.Add(btnTogglePass);

            // 5. Idle Session Timeout
            Label lblTimeout = new Label();
            lblTimeout.Text = "5. ⏱️ พักหน้าจออัตโนมัติ (Idle Timeout):";
            lblTimeout.Location = new Point(330, 472);
            lblTimeout.AutoSize = true;
            lblTimeout.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTimeout.ForeColor = Color.FromArgb(15, 118, 110);
            this.Controls.Add(lblTimeout);

            ComboBox cboIdleTimeout = new ComboBox();
            cboIdleTimeout.Location = new Point(330, 497);
            cboIdleTimeout.Size = new Size(285, 29);
            cboIdleTimeout.Font = new Font("Segoe UI", 9.5f);
            cboIdleTimeout.DropDownStyle = ComboBoxStyle.DropDownList;
            cboIdleTimeout.Items.Add("5 นาที");
            cboIdleTimeout.Items.Add("10 นาที");
            cboIdleTimeout.Items.Add("15 นาที (แนะนำ)");
            cboIdleTimeout.Items.Add("30 นาที");
            cboIdleTimeout.Items.Add("60 นาที (1 ชั่วโมง)");
            cboIdleTimeout.Items.Add("ปิดการใช้งาน (ไม่ตัดเซสชัน)");

            int curTo = context.IdleTimeoutMinutes;
            int customTimeoutVal = curTo;
            if (curTo == 5) cboIdleTimeout.SelectedIndex = 0;
            else if (curTo == 10) cboIdleTimeout.SelectedIndex = 1;
            else if (curTo == 15) cboIdleTimeout.SelectedIndex = 2;
            else if (curTo == 30) cboIdleTimeout.SelectedIndex = 3;
            else if (curTo == 60) cboIdleTimeout.SelectedIndex = 4;
            else if (curTo == 0) cboIdleTimeout.SelectedIndex = 5;
            else {
                cboIdleTimeout.Items.Add(curTo + " นาที");
                cboIdleTimeout.SelectedIndex = cboIdleTimeout.Items.Count - 1;
            }
            this.Controls.Add(cboIdleTimeout);

            // 6. Ward Bed Count
            Label lblTotalBeds = new Label();
            lblTotalBeds.Text = "6. 🛏️ จำนวนเตียงผู้ป่วยในวอร์ด (Ward Beds 1 - 60):";
            lblTotalBeds.Location = new Point(16, 535);
            lblTotalBeds.AutoSize = true;
            lblTotalBeds.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTotalBeds.ForeColor = Color.FromArgb(15, 118, 110);
            this.Controls.Add(lblTotalBeds);

            NumericUpDown numTotalBeds = new NumericUpDown();
            numTotalBeds.Location = new Point(18, 560);
            numTotalBeds.Size = new Size(110, 29);
            numTotalBeds.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            numTotalBeds.Minimum = 1;
            numTotalBeds.Maximum = 60;
            numTotalBeds.Value = (context.TotalBeds >= 1 && context.TotalBeds <= 60) ? context.TotalBeds : 30;
            this.Controls.Add(numTotalBeds);

            Label lblTotalBedsHint = new Label();
            lblTotalBedsHint.Text = "ปรับเพิ่ม/ลดเตียงตามความจุจริงของวอร์ด (ค่าเริ่มต้นคือ 30 เตียง รองรับสูงสุด 60 เตียง)";
            lblTotalBedsHint.Location = new Point(138, 562);
            lblTotalBedsHint.Size = new Size(475, 26);
            lblTotalBedsHint.Font = new Font("Segoe UI", 8.5f, FontStyle.Italic);
            lblTotalBedsHint.ForeColor = Color.FromArgb(100, 116, 139);
            this.Controls.Add(lblTotalBedsHint);

            lblStatus = new Label();
            lblStatus.Location = new Point(18, 595);
            lblStatus.Size = new Size(600, 36);
            lblStatus.Text = context.GetSupabaseEnabled() 
                ? "สถานะ Cloud: ระบบเชื่อมต่อ Supabase Cloud เรียบร้อยแล้ว (ออนไลน์ 24 ชม.)" 
                : "สถานะ Cloud: ยังไม่ได้เปิดใช้งาน Cloud (โหมดข้อมูลในเครื่อง)";
            lblStatus.ForeColor = Color.FromArgb(100, 100, 100);
            this.Controls.Add(lblStatus);

            btnTest = new Button();
            btnTest.Text = "🔍 ทดสอบเชื่อมต่อ Cloud";
            btnTest.Location = new System.Drawing.Point(18, 640);
            btnTest.Size = new Size(180, 40);
            btnTest.Font = new Font("Segoe UI", 9.5f);
            btnTest.Click += (s, e) => {
                if (!chkEnableSupabase.Checked) {
                    lblStatus.Text = "⚠️ ระบบทำงานในโหมดข้อมูลในเครื่อง (ไม่ได้เปิดใช้งาน Supabase Cloud)";
                    lblStatus.ForeColor = Color.FromArgb(200, 100, 0);
                    return;
                }
                btnTest.Enabled = false;
                lblStatus.Text = "⏳ กำลังทดสอบการเชื่อมต่อ Supabase Cloud จริง...";
                lblStatus.ForeColor = Color.FromArgb(100, 100, 100);
                string testUrl = txtSupabaseUrl.Text.Trim();
                string testKey = txtSupabaseKey.Text.Trim();
                int testBeds = (int)numTotalBeds.Value;
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = false;
                    try {
                        var client = new SupabaseSyncClient(testUrl, testKey, testBeds);
                        ok = client.TestConnection();
                    } catch {}
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            if (this.IsDisposed) return;
                            btnTest.Enabled = true;
                            if (ok) {
                                lblStatus.Text = "✅ เชื่อมต่อ Supabase Cloud สำเร็จ! ข้อมูลเตียงและเทมเพลตพร้อมซิงค์";
                                lblStatus.ForeColor = Color.DarkGreen;
                            } else {
                                lblStatus.Text = "❌ ไม่สามารถเชื่อมต่อ Supabase Cloud ได้ กรุณาตรวจสอบ URL / API Key หรืออินเทอร์เน็ต";
                                lblStatus.ForeColor = Color.Red;
                            }
                        }));
                    }
                });
            };
            this.Controls.Add(btnTest);

            btnSave = new Button();
            btnSave.Text = "💾 บันทึกการตั้งค่าทั้งหมด";
            btnSave.Location = new System.Drawing.Point(210, 640);
            btnSave.Size = new Size(220, 40);
            btnSave.BackColor = Color.FromArgb(13, 148, 136);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnSave.Click += (s, e) => {
                if (!string.IsNullOrEmpty(txtAdminPassword.Text.Trim())) {
                    context.AdminPassword = txtAdminPassword.Text.Trim();
                }
                int selectedTo = 15;
                if (cboIdleTimeout.SelectedIndex == 0) selectedTo = 5;
                else if (cboIdleTimeout.SelectedIndex == 1) selectedTo = 10;
                else if (cboIdleTimeout.SelectedIndex == 2) selectedTo = 15;
                else if (cboIdleTimeout.SelectedIndex == 3) selectedTo = 30;
                else if (cboIdleTimeout.SelectedIndex == 4) selectedTo = 60;
                else if (cboIdleTimeout.SelectedIndex == 5) selectedTo = 0;
                else if (cboIdleTimeout.SelectedIndex == 6) selectedTo = customTimeoutVal;
                context.IdleTimeoutMinutes = selectedTo;

                context.SaveSettings("", "");
                context.SetGitHubRepo(txtGitHubRepo.Text.Trim());
                // 1. Update Supabase config FIRST (preserves TotalBeds & updates UserManager client)
                context.SetSupabaseConfig(txtSupabaseUrl.Text.Trim(), txtSupabaseKey.Text.Trim(), chkEnableSupabase.Checked);

                // 2. Apply & Cloud-sync Ward Bed Count change (Row 101 + immediate pull for new beds)
                int newBeds = (int)numTotalBeds.Value;
                if (newBeds >= 1 && newBeds <= 60 && newBeds != context.TotalBeds) {
                    if (context.UserManager != null) {
                        context.UserManager.LoadCatalog(false); // pull latest users without reverting newBeds
                    }
                    context.TotalBeds = newBeds;
                    if (context.BedNotesFormInstance != null && !context.BedNotesFormInstance.IsDisposed) {
                        context.BedNotesFormInstance.ReloadBedButtons();
                    }
                    if (context.UserManager != null) {
                        context.UserManager.SaveCatalogInternal(); // push ward_config.total_beds to Row 101
                    }
                    if (context.BedNotesManager != null) {
                        context.BedNotesManager.TriggerCloudPollAsync(); // pull any existing cloud data for new beds
                    }
                }

                MessageBox.Show("บันทึกการตั้งค่าเรียบร้อยแล้ว! ระบบความปลอดภัย จำนวนเตียง และ Cloud พร้อมทำงานทันที", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.Close();
            };
            this.Controls.Add(btnSave);

            btnClear = new Button();
            btnClear.Text = "ใช้ในเครื่องนี้เท่านั้น";
            btnClear.Location = new System.Drawing.Point(442, 640);
            btnClear.Size = new Size(175, 40);
            btnClear.Font = new Font("Segoe UI", 9.5f);
            btnClear.Click += (s, e) => {
                chkEnableSupabase.Checked = false;
                context.SaveSettings("", "");
                context.SetSupabaseConfig("", "", false);
                MessageBox.Show("ยกเลิกการเชื่อมต่อ Cloud แล้ว ระบบจะกลับมาใช้ข้อมูลเฉพาะในเครื่องนี้", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.Close();
            };
            this.Controls.Add(btnClear);
        }
    }
}
