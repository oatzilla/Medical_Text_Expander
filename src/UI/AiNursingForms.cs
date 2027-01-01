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
    public class GeminiApiSettingsDialog : Form {
        private ExpanderContext context;
        private TextBox txtApiKey;
        private CheckBox chkShowKey;
        private ComboBox cmbModel;
        private Label lblTestStatus;
        private Button btnTest;
        private Button btnSave;

        public GeminiApiSettingsDialog(ExpanderContext ctx) {
            this.context = ctx;
            this.Text = "⚙️ ตั้งค่า Google Gemini API (ใช้งานเฉพาะเครื่องนี้)";
            this.Size = new Size(560, 350);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            this.Icon = Program.GetAppIcon();

            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 56;
            pnlHeader.BackColor = Color.FromArgb(91, 33, 182);

            Label lblHead = new Label();
            lblHead.Text = "🤖 ตั้งค่า Google Gemini API (เฉพาะเครื่องนี้)";
            lblHead.Font = new Font("Leelawadee UI", 12f, FontStyle.Bold);
            lblHead.ForeColor = Color.White;
            lblHead.Location = new Point(16, 8);
            lblHead.AutoSize = true;
            pnlHeader.Controls.Add(lblHead);

            Label lblSub = new Label();
            lblSub.Text = "☁️ บันทึกบนเครื่องและซิงค์ Supabase Cloud (Row 103 เฉพาะโปรแกรม Desktop — ไม่แสดงบนเว็บ)";
            lblSub.Font = new Font("Leelawadee UI", 8.5f);
            lblSub.ForeColor = Color.FromArgb(221, 214, 254);
            lblSub.Location = new Point(18, 33);
            lblSub.AutoSize = true;
            pnlHeader.Controls.Add(lblSub);
            this.Controls.Add(pnlHeader);

            Label lblKey = new Label();
            lblKey.Text = "Google Gemini API Key (ขึ้นต้นด้วย AQ. หรือ AIza...):";
            lblKey.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblKey.ForeColor = Color.FromArgb(30, 41, 59);
            lblKey.Location = new Point(20, 72);
            lblKey.AutoSize = true;
            this.Controls.Add(lblKey);

            txtApiKey = new TextBox();
            txtApiKey.Location = new Point(20, 96);
            txtApiKey.Size = new Size(500, 28);
            txtApiKey.Font = new Font("Consolas", 10f);
            txtApiKey.UseSystemPasswordChar = true;
            txtApiKey.Text = (context != null) ? context.GeminiApiKey : "";
            this.Controls.Add(txtApiKey);

            chkShowKey = new CheckBox();
            chkShowKey.Text = "แสดงรหัส API Key";
            chkShowKey.Location = new Point(20, 129);
            chkShowKey.AutoSize = true;
            chkShowKey.ForeColor = Color.FromArgb(71, 85, 105);
            chkShowKey.CheckedChanged += (s, e) => {
                txtApiKey.UseSystemPasswordChar = !chkShowKey.Checked;
            };
            this.Controls.Add(chkShowKey);

            LinkLabel lnkGetKey = new LinkLabel();
            lnkGetKey.Text = "🔗 ขอคีย์ฟรีที่ Google AI Studio (aistudio.google.com)";
            lnkGetKey.Location = new Point(215, 130);
            lnkGetKey.AutoSize = true;
            lnkGetKey.LinkColor = Color.FromArgb(79, 70, 229);
            lnkGetKey.LinkClicked += (s, e) => {
                try { Process.Start(new ProcessStartInfo("https://aistudio.google.com/apikey") { UseShellExecute = true }); } catch {}
            };
            this.Controls.Add(lnkGetKey);

            Label lblModel = new Label();
            lblModel.Text = "โมเดล Gemini ที่ใช้งาน (แนะนำ gemini-3.5-flash-lite):";
            lblModel.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblModel.ForeColor = Color.FromArgb(30, 41, 59);
            lblModel.Location = new Point(20, 162);
            lblModel.AutoSize = true;
            this.Controls.Add(lblModel);

            cmbModel = new ComboBox();
            cmbModel.DropDownStyle = ComboBoxStyle.DropDown;
            cmbModel.Location = new Point(20, 186);
            cmbModel.Size = new Size(340, 28);
            cmbModel.Font = new Font("Segoe UI", 9.5f);
            cmbModel.Items.AddRange(GeminiNursingService.PresetModels);
            string curModel = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            cmbModel.Text = curModel;
            this.Controls.Add(cmbModel);

            btnTest = new Button();
            btnTest.Text = "🧪 ทดสอบเชื่อมต่อ";
            btnTest.Location = new Point(372, 185);
            btnTest.Size = new Size(148, 29);
            btnTest.BackColor = Color.FromArgb(224, 231, 255);
            btnTest.ForeColor = Color.FromArgb(55, 48, 163);
            btnTest.FlatStyle = FlatStyle.Flat;
            btnTest.FlatAppearance.BorderColor = Color.FromArgb(165, 180, 252);
            btnTest.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnTest.Cursor = Cursors.Hand;
            btnTest.Click += (s, e) => RunConnectionTest();
            this.Controls.Add(btnTest);

            lblTestStatus = new Label();
            lblTestStatus.Text = "พร้อมบันทึกค่า — กด 'ทดสอบเชื่อมต่อ' เพื่อตรวจสอบคีย์ก่อนใช้งานได้ทันที";
            lblTestStatus.Location = new Point(20, 224);
            lblTestStatus.Size = new Size(500, 36);
            lblTestStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblTestStatus.Font = new Font("Leelawadee UI", 8.5f);
            this.Controls.Add(lblTestStatus);

            Button btnPullCloud = new Button();
            btnPullCloud.Text = "☁️ ดึงคีย์จาก Cloud";
            btnPullCloud.Location = new Point(20, 268);
            btnPullCloud.Size = new Size(142, 34);
            btnPullCloud.BackColor = Color.FromArgb(240, 253, 250);
            btnPullCloud.ForeColor = Color.FromArgb(15, 118, 110);
            btnPullCloud.FlatStyle = FlatStyle.Flat;
            btnPullCloud.FlatAppearance.BorderColor = Color.FromArgb(153, 246, 228);
            btnPullCloud.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnPullCloud.Cursor = Cursors.Hand;
            btnPullCloud.Click += (s, e) => {
                if (context == null) return;
                lblTestStatus.ForeColor = Color.FromArgb(30, 64, 175);
                lblTestStatus.Text = "⏳ กำลังดึงคีย์จาก Supabase Cloud (Row 103)...";
                context.SyncAiConfigFromCloudAsync(() => {
                    if (!this.IsDisposed && this.IsHandleCreated) {
                        try {
                            this.BeginInvoke(new MethodInvoker(() => {
                                if (this.IsDisposed) return;
                                txtApiKey.Text = context.GeminiApiKey;
                                cmbModel.Text = context.GeminiModel;
                                if (!string.IsNullOrWhiteSpace(context.GeminiApiKey)) {
                                    lblTestStatus.ForeColor = Color.FromArgb(4, 120, 87);
                                    lblTestStatus.Text = "✅ ดึง Gemini API Key จาก Supabase Cloud เรียบร้อยแล้ว";
                                } else {
                                    lblTestStatus.ForeColor = Color.FromArgb(180, 83, 9);
                                    lblTestStatus.Text = "⚠️ ยังไม่พบคีย์บน Supabase Cloud (Row 103)";
                                }
                            }));
                        } catch {}
                    }
                });
            };
            this.Controls.Add(btnPullCloud);

            btnSave = new Button();
            btnSave.Text = "💾 บันทึก & ซิงค์ Cloud";
            btnSave.Location = new Point(248, 268);
            btnSave.Size = new Size(176, 34);
            btnSave.BackColor = Color.FromArgb(91, 33, 182);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnSave.Cursor = Cursors.Hand;
            btnSave.Click += (s, e) => {
                if (context != null) {
                    string keyVal = txtApiKey.Text.Trim();
                    string mdl = cmbModel.Text.Trim();
                    if (string.IsNullOrEmpty(mdl)) mdl = GeminiNursingService.DefaultModel;
                    bool synced = context.SaveAiConfigToCloud(keyVal, mdl);
                    if (synced) {
                        context.ShowNotification("บันทึกและซิงค์ Gemini API Key ขึ้น Supabase Cloud (Row 103) เรียบร้อยแล้ว");
                    }
                }
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            Button btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(432, 268);
            btnCancel.Size = new Size(88, 34);
            btnCancel.BackColor = Color.White;
            btnCancel.ForeColor = Color.FromArgb(51, 65, 85);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnCancel.Font = new Font("Leelawadee UI", 9.5f);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(btnCancel);
        }

        private void RunConnectionTest() {
            string key = txtApiKey.Text.Trim();
            string mdl = string.IsNullOrWhiteSpace(cmbModel.Text) ? GeminiNursingService.DefaultModel : cmbModel.Text.Trim();
            if (string.IsNullOrEmpty(key)) {
                lblTestStatus.ForeColor = Color.FromArgb(185, 28, 28);
                lblTestStatus.Text = "⚠️ กรุณากรอก Google Gemini API Key ก่อนทดสอบครับ";
                return;
            }
            btnTest.Enabled = false;
            lblTestStatus.ForeColor = Color.FromArgb(30, 64, 175);
            lblTestStatus.Text = "⏳ กำลังทดสอบเชื่อมต่อกับ Google Gemini (" + mdl + ")...";

            ThreadPool.QueueUserWorkItem(_ => {
                GeminiResult res = GeminiNursingService.TestConnection(key, mdl);
                if (!this.IsDisposed && this.IsHandleCreated) {
                    try {
                        this.BeginInvoke(new MethodInvoker(() => {
                            if (this.IsDisposed) return;
                            btnTest.Enabled = true;
                            if (res.Success) {
                                lblTestStatus.ForeColor = Color.FromArgb(4, 120, 87);
                                lblTestStatus.Text = string.Format("✅ เชื่อมต่อสำเร็จ! โมเดล {0} พร้อมใช้งาน ({1:0.0} วินาที)", mdl, res.ElapsedMs / 1000.0);
                            } else {
                                lblTestStatus.ForeColor = Color.FromArgb(185, 28, 28);
                                lblTestStatus.Text = "❌ " + res.ErrorMessage;
                            }
                        }));
                    } catch {}
                }
            });
        }
    }

    public class AiNursingAssistantForm : Form {
        private ExpanderContext context;
        private int currentBed = 1;
        private volatile bool isGenerating = false;

        private Label lblKeyStatus;
        private Button btnConfigKey;
        private TextBox txtProblem;
        private ComboBox cmbFormat;
        private ComboBox cmbDiagCount;
        private ComboBox cmbDetail;
        private Button btnGenerate;
        private Label lblResultStatus;
        private TextBox txtResult;
        private ComboBox cmbBedSelector;
        private Button btnInsertBed;
        private Button btnCopy;
        private Panel pnlInputWrap;

        public AiNursingAssistantForm(ExpanderContext ctx) {
            this.context = ctx;
            InitializeUI();
            RefreshApiKeyStatus();
        }

        private void InitializeUI() {
            this.SuspendLayout();
            this.Text = "🤖 ผู้ช่วย AI สร้างแผนการพยาบาล (Google Gemini — เฉพาะเครื่องนี้)";
            Rectangle wa = (Screen.PrimaryScreen != null) ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1280, 720);
            int initW = Math.Min(960, Math.Max(760, wa.Width - 40));
            int initH = Math.Min(700, Math.Max(540, wa.Height - 40));
            this.Size = new Size(initW, initH);
            this.MinimumSize = new Size(Math.Min(760, initW), Math.Min(520, initH));
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            this.Icon = Program.GetAppIcon();

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    this.Hide();
                }
            };

            // 1. Header Banner
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 64;
            pnlHeader.BackColor = Color.FromArgb(91, 33, 182);

            Label lblTitle = new Label();
            lblTitle.Text = "🤖 ผู้ช่วย AI สร้างข้อวินิจฉัย กิจกรรม และประเมินผลการพยาบาล";
            lblTitle.Font = new Font("Leelawadee UI", 13f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(16, 9);
            lblTitle.AutoSize = true;
            pnlHeader.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "Powered by Google Gemini API (ทำงานเฉพาะบนเครื่องนี้เท่านั้น ไม่แสดงบนเว็บ) • กด Ctrl+Enter เพื่อสั่งสร้างทันที";
            lblSub.Font = new Font("Leelawadee UI", 8.75f);
            lblSub.ForeColor = Color.FromArgb(221, 214, 254);
            lblSub.Location = new Point(18, 37);
            lblSub.AutoSize = true;
            pnlHeader.Controls.Add(lblSub);

            btnConfigKey = new Button();
            btnConfigKey.Text = "⚙️ ตั้งค่า API Key";
            btnConfigKey.Size = new Size(135, 34);
            btnConfigKey.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnConfigKey.Location = new Point(pnlHeader.Width - 150, 15);
            btnConfigKey.BackColor = Color.FromArgb(124, 58, 237);
            btnConfigKey.ForeColor = Color.White;
            btnConfigKey.FlatStyle = FlatStyle.Flat;
            btnConfigKey.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);
            btnConfigKey.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnConfigKey.Cursor = Cursors.Hand;
            btnConfigKey.Click += (s, e) => OpenApiSettings();
            pnlHeader.Controls.Add(btnConfigKey);

            lblKeyStatus = new Label();
            lblKeyStatus.AutoSize = true;
            lblKeyStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblKeyStatus.Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold);
            lblKeyStatus.ForeColor = Color.FromArgb(254, 240, 138);
            lblKeyStatus.Location = new Point(pnlHeader.Width - 335, 24);
            pnlHeader.Controls.Add(lblKeyStatus);

            pnlHeader.Resize += (s, e) => {
                btnConfigKey.Location = new Point(pnlHeader.ClientSize.Width - btnConfigKey.Width - 14, 15);
                lblKeyStatus.Location = new Point(btnConfigKey.Left - lblKeyStatus.Width - 12, 24);
            };

            // 2. PDPA Warning Banner
            Panel pnlPdpa = new Panel();
            pnlPdpa.Dock = DockStyle.Top;
            pnlPdpa.Height = 30;
            pnlPdpa.BackColor = Color.FromArgb(254, 243, 199);

            Label lblPdpa = new Label();
            lblPdpa.Text = "🛡️ ความปลอดภัยข้อมูลผู้ป่วย (PDPA): กรุณาระบุเฉพาะอาการ โรค สัญญาณชีพ หรือปัญหาผู้ป่วย — ห้ามระบุชื่อ-นามสกุล, HN หรือเลขบัตรประชาชน";
            lblPdpa.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblPdpa.ForeColor = Color.FromArgb(146, 64, 14);
            lblPdpa.Location = new Point(16, 6);
            lblPdpa.AutoSize = true;
            pnlPdpa.Controls.Add(lblPdpa);

            // 3. Bottom Action Bar
            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 56;
            pnlBottom.BackColor = Color.FromArgb(241, 245, 249);
            pnlBottom.Padding = new Padding(14, 10, 14, 10);

            Label lblBedPrompt = new Label();
            lblBedPrompt.Text = "ปลายทาง:";
            lblBedPrompt.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblBedPrompt.ForeColor = Color.FromArgb(51, 65, 85);
            lblBedPrompt.Location = new Point(12, 17);
            lblBedPrompt.AutoSize = true;
            pnlBottom.Controls.Add(lblBedPrompt);

            cmbBedSelector = new ComboBox();
            cmbBedSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBedSelector.Location = new Point(76, 13);
            cmbBedSelector.Size = new Size(96, 28);
            cmbBedSelector.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= maxBeds; i++) {
                cmbBedSelector.Items.Add(string.Format("เตียง {0:D2}", i));
            }
            if (cmbBedSelector.Items.Count > 0) cmbBedSelector.SelectedIndex = 0;
            cmbBedSelector.SelectedIndexChanged += (s, e) => {
                currentBed = cmbBedSelector.SelectedIndex + 1;
                UpdateInsertButtonText();
            };
            pnlBottom.Controls.Add(cmbBedSelector);

            btnInsertBed = new Button();
            btnInsertBed.Text = "➕ ต่อท้ายเตียง 01";
            btnInsertBed.Location = new Point(178, 10);
            btnInsertBed.Size = new Size(162, 36);
            btnInsertBed.BackColor = Color.FromArgb(13, 148, 136);
            btnInsertBed.ForeColor = Color.White;
            btnInsertBed.FlatStyle = FlatStyle.Flat;
            btnInsertBed.FlatAppearance.BorderSize = 0;
            btnInsertBed.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnInsertBed.Cursor = Cursors.Hand;
            btnInsertBed.Click += (s, e) => InsertResultToBed();
            pnlBottom.Controls.Add(btnInsertBed);

            btnCopy = new Button();
            btnCopy.Text = "📋 คัดลอก (e-PHIS)";
            btnCopy.Location = new Point(346, 10);
            btnCopy.Size = new Size(136, 36);
            btnCopy.BackColor = Color.FromArgb(37, 99, 235);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Font = new Font("Leelawadee UI", 9.25f, FontStyle.Bold);
            btnCopy.Cursor = Cursors.Hand;
            btnCopy.Click += (s, e) => CopyResultToClipboard();
            pnlBottom.Controls.Add(btnCopy);

            Button btnHistoryBed = new Button();
            btnHistoryBed.Text = "📜 ประวัติเตียง";
            btnHistoryBed.Location = new Point(488, 10);
            btnHistoryBed.Size = new Size(102, 36);
            btnHistoryBed.BackColor = Color.White;
            btnHistoryBed.ForeColor = Color.FromArgb(15, 118, 110);
            btnHistoryBed.FlatStyle = FlatStyle.Flat;
            btnHistoryBed.FlatAppearance.BorderColor = Color.FromArgb(153, 246, 228);
            btnHistoryBed.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnHistoryBed.Cursor = Cursors.Hand;
            btnHistoryBed.Click += (s, e) => {
                if (context != null) context.ShowBedHistory(currentBed);
            };
            pnlBottom.Controls.Add(btnHistoryBed);

            Button btnClearAll = new Button();
            btnClearAll.Text = "🧹 ล้าง";
            btnClearAll.Location = new Point(596, 10);
            btnClearAll.Size = new Size(72, 36);
            btnClearAll.BackColor = Color.White;
            btnClearAll.ForeColor = Color.FromArgb(71, 85, 105);
            btnClearAll.FlatStyle = FlatStyle.Flat;
            btnClearAll.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClearAll.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnClearAll.Cursor = Cursors.Hand;
            btnClearAll.Click += (s, e) => {
                txtProblem.Clear();
                txtResult.Clear();
                lblResultStatus.Text = "ผลลัพธ์จาก AI จะแสดงที่นี่ — กรุณาตรวจทานและปรับให้ตรงกับผู้ป่วยจริงก่อนบันทึก";
                txtProblem.Focus();
            };
            pnlBottom.Controls.Add(btnClearAll);

            Button btnClose = new Button();
            btnClose.Text = "ปิด";
            btnClose.Size = new Size(64, 36);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Location = new Point(pnlBottom.Width - 76, 10);
            btnClose.BackColor = Color.White;
            btnClose.ForeColor = Color.FromArgb(51, 65, 85);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClose.Font = new Font("Leelawadee UI", 9f);
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Hide();
            pnlBottom.Controls.Add(btnClose);

            pnlBottom.Resize += (s, e) => {
                btnClose.Location = new Point(pnlBottom.ClientSize.Width - btnClose.Width - 14, 10);
            };

            // 4. Top Input Panel + Draggable Splitter + Bottom Result Panel (no SplitContainer to prevent .NET 4.8 DPI/SplitterDistance crash)
            pnlInputWrap = new Panel();
            pnlInputWrap.Dock = DockStyle.Top;
            pnlInputWrap.Height = Math.Max(225, Math.Min(260, (int)(initH * 0.37)));
            pnlInputWrap.BackColor = Color.FromArgb(248, 250, 252);
            pnlInputWrap.Padding = new Padding(14, 8, 14, 8);

            FlowLayoutPanel pnlExamples = new FlowLayoutPanel();
            pnlExamples.Dock = DockStyle.Top;
            pnlExamples.AutoSize = true;
            pnlExamples.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pnlExamples.WrapContents = true;
            pnlExamples.Padding = new Padding(0, 0, 0, 4);

            Label lblInputHead = new Label();
            lblInputHead.Text = "1) พิมพ์ปัญหา/อาการผู้ป่วย:";
            lblInputHead.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblInputHead.ForeColor = Color.FromArgb(30, 41, 59);
            lblInputHead.AutoSize = true;
            lblInputHead.Margin = new Padding(0, 4, 8, 2);
            pnlExamples.Controls.Add(lblInputHead);

            Button btnPullBedCtx = new Button();
            btnPullBedCtx.Text = "📥 ดึงบริบทเตียงนี้ (ตัดชื่อ/HN ตาม PDPA)";
            btnPullBedCtx.Font = new Font("Leelawadee UI", 8.25f, FontStyle.Bold);
            btnPullBedCtx.BackColor = Color.FromArgb(204, 251, 241);
            btnPullBedCtx.ForeColor = Color.FromArgb(15, 118, 110);
            btnPullBedCtx.FlatStyle = FlatStyle.Flat;
            btnPullBedCtx.FlatAppearance.BorderColor = Color.FromArgb(94, 234, 212);
            btnPullBedCtx.AutoSize = true;
            btnPullBedCtx.Height = 24;
            btnPullBedCtx.Margin = new Padding(2, 1, 6, 2);
            btnPullBedCtx.Cursor = Cursors.Hand;
            btnPullBedCtx.Click += (s, e) => PullCurrentBedContextForAi();
            pnlExamples.Controls.Add(btnPullBedCtx);

            AddExampleChip(pnlExamples, "ตัวอย่าง: ปวดหลังผ่าตัด TKA", "ผู้ป่วยหลังผ่าตัด TKA วันที่ 1 บ่นปวดเข่ามาก Pain score 7/10 เข่าบวมตึงเล็กน้อย ยังไม่กล้างอเข่าหรือลงน้ำหนัก ไม่มีเลือดซึมผ้าก๊อซ");
            AddExampleChip(pnlExamples, "ตัวอย่าง: ไข้สูง/สงสัยติดเชื้อ", "ผู้ป่วยมีไข้สูงหนาวสั่น T 38.9 °C, PR 112 /min, RR 24 /min, BP 96/60 mmHg อ่อนเพลีย ปัสสาวะออกน้อย");
            AddExampleChip(pnlExamples, "ตัวอย่าง: ฟอกเลือด/น้ำเกิน", "ผู้ป่วย CKD ระยะสุดท้าย รอฟอกเลือด มีอาการเหนื่อยหอบ นอนราบไม่ได้ SpO2 93% ขาบวม 2+ มีเส้น AVF แขนซ้าย");
            AddExampleChip(pnlExamples, "ตัวอย่าง: ฟื้นฟู Stroke", "ผู้ป่วยหลังเป็น Ischemic stroke อ่อนแรงซีกขวา เกร็งเล็กน้อย กลืนน้ำแล้วไอสำลัก ต้องการฝึกฟื้นฟูและป้องกันแผลกดทับ");

            Panel pnlControls = new Panel();
            pnlControls.Dock = DockStyle.Bottom;
            pnlControls.Height = 76;
            pnlControls.Padding = new Padding(0, 6, 0, 0);

            Label lblFmt = new Label();
            lblFmt.Text = "รูปแบบ:";
            lblFmt.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblFmt.ForeColor = Color.FromArgb(51, 65, 85);
            lblFmt.Location = new Point(0, 10);
            lblFmt.AutoSize = true;
            pnlControls.Controls.Add(lblFmt);

            cmbFormat = new ComboBox();
            cmbFormat.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFormat.Location = new Point(46, 6);
            cmbFormat.Size = new Size(195, 26);
            cmbFormat.Font = new Font("Leelawadee UI", 8.75f);
            cmbFormat.Items.AddRange(new object[] {
                "Focus Charting (DAR) — รวม 1 ชุด",
                "Focus Charting (DAR) — แยก 3 เวร",
                "แผนการพยาบาล NANDA-I / NIC / NOC",
                "สรุปส่งเวร SBAR (จากบริบทเตียง)"
            });
            cmbFormat.SelectedIndex = 0;
            pnlControls.Controls.Add(cmbFormat);

            Label lblCount = new Label();
            lblCount.Text = "จำนวนข้อ:";
            lblCount.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblCount.ForeColor = Color.FromArgb(51, 65, 85);
            lblCount.Location = new Point(249, 10);
            lblCount.AutoSize = true;
            pnlControls.Controls.Add(lblCount);

            cmbDiagCount = new ComboBox();
            cmbDiagCount.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDiagCount.Location = new Point(307, 6);
            cmbDiagCount.Size = new Size(200, 26);
            cmbDiagCount.Font = new Font("Leelawadee UI", 8.75f);
            cmbDiagCount.Items.AddRange(new object[] {
                "ครอบคลุมทุกปัญหา (3-5 ข้อ — แนะนำ)",
                "เฉพาะ 1 ข้อหลัก (สำคัญที่สุด)",
                "2-3 ข้อวินิจฉัยสำคัญ",
                "ครอบคลุมทั้งหมด + ภาวะเสี่ยง (4-6 ข้อ)"
            });
            cmbDiagCount.SelectedIndex = 0;
            pnlControls.Controls.Add(cmbDiagCount);

            Label lblDet = new Label();
            lblDet.Text = "ความละเอียด:";
            lblDet.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblDet.ForeColor = Color.FromArgb(51, 65, 85);
            lblDet.Location = new Point(515, 10);
            lblDet.AutoSize = true;
            pnlControls.Controls.Add(lblDet);

            cmbDetail = new ComboBox();
            cmbDetail.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDetail.Location = new Point(585, 6);
            cmbDetail.Size = new Size(120, 26);
            cmbDetail.Font = new Font("Leelawadee UI", 8.75f);
            cmbDetail.Items.AddRange(new object[] {
                "มาตรฐาน (แนะนำ)",
                "กระชับสั้น (e-PHIS)",
                "ละเอียดครบถ้วน"
            });
            cmbDetail.SelectedIndex = 0;
            pnlControls.Controls.Add(cmbDetail);

            Label lblCtrlHint = new Label();
            lblCtrlHint.Text = "💡 พิมพ์ได้หลายอาการ/โรคพร้อมกัน AI จะแยกข้อวินิจฉัยครบทุกปัญหาตามลำดับความเร่งด่วน (Ctrl+Enter)";
            lblCtrlHint.Font = new Font("Leelawadee UI", 8.25f);
            lblCtrlHint.ForeColor = Color.FromArgb(100, 116, 139);
            lblCtrlHint.Location = new Point(0, 48);
            lblCtrlHint.AutoSize = true;
            pnlControls.Controls.Add(lblCtrlHint);

            btnGenerate = new Button();
            btnGenerate.Text = "✨ ให้ AI สร้างแผนการพยาบาล";
            btnGenerate.Size = new Size(220, 34);
            btnGenerate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnGenerate.Location = new Point(pnlControls.Width - 220, 39);
            btnGenerate.BackColor = Color.FromArgb(109, 40, 217);
            btnGenerate.ForeColor = Color.White;
            btnGenerate.FlatStyle = FlatStyle.Flat;
            btnGenerate.FlatAppearance.BorderSize = 0;
            btnGenerate.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnGenerate.Cursor = Cursors.Hand;
            btnGenerate.Click += (s, e) => TriggerGenerate();
            pnlControls.Controls.Add(btnGenerate);

            pnlControls.Resize += (s, e) => {
                btnGenerate.Location = new Point(Math.Max(0, pnlControls.ClientSize.Width - btnGenerate.Width), 39);
            };

            txtProblem = new TextBox();
            txtProblem.Dock = DockStyle.Fill;
            txtProblem.Multiline = true;
            txtProblem.ScrollBars = ScrollBars.Vertical;
            txtProblem.HideSelection = false;
            txtProblem.Font = new Font("Leelawadee UI", 10.5f);
            txtProblem.BackColor = Color.White;
            txtProblem.ForeColor = Color.FromArgb(15, 23, 42);
            txtProblem.KeyDown += (s, e) => {
                if (e.Control && e.KeyCode == Keys.Enter) {
                    e.SuppressKeyPress = true;
                    TriggerGenerate();
                }
            };

            pnlInputWrap.Controls.Add(txtProblem);
            pnlInputWrap.Controls.Add(pnlControls);
            pnlInputWrap.Controls.Add(pnlExamples);
            pnlExamples.SendToBack();
            pnlControls.SendToBack();
            txtProblem.BringToFront();

            Splitter splitterMain = new Splitter();
            splitterMain.Dock = DockStyle.Top;
            splitterMain.Height = 6;
            splitterMain.MinSize = 140;
            splitterMain.MinExtra = 140;
            splitterMain.BackColor = Color.FromArgb(203, 213, 225);

            // --- Panel 2: AI Output Preview (Editable) ---
            Panel pnlResultWrap = new Panel();
            pnlResultWrap.Dock = DockStyle.Fill;
            pnlResultWrap.BackColor = Color.White;
            pnlResultWrap.Padding = new Padding(14, 8, 14, 10);

            Panel pnlResHead = new Panel();
            pnlResHead.Dock = DockStyle.Top;
            pnlResHead.Height = 28;

            Label lblResTitle = new Label();
            lblResTitle.Text = "2) ผลลัพธ์จาก AI (แก้ไขได้โดยตรงก่อนบันทึก):";
            lblResTitle.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblResTitle.ForeColor = Color.FromArgb(91, 33, 182);
            lblResTitle.Location = new Point(0, 4);
            lblResTitle.AutoSize = true;
            pnlResHead.Controls.Add(lblResTitle);

            lblResultStatus = new Label();
            lblResultStatus.Text = "ผลลัพธ์จาก AI จะแสดงที่นี่ — กรุณาตรวจทานและปรับให้ตรงกับผู้ป่วยจริงก่อนบันทึก";
            lblResultStatus.Font = new Font("Leelawadee UI", 8.5f);
            lblResultStatus.ForeColor = Color.FromArgb(100, 116, 139);
            lblResultStatus.Location = new Point(285, 5);
            lblResultStatus.AutoSize = true;
            pnlResHead.Controls.Add(lblResultStatus);

            txtResult = new TextBox();
            txtResult.Dock = DockStyle.Fill;
            txtResult.Multiline = true;
            txtResult.ScrollBars = ScrollBars.Vertical;
            txtResult.HideSelection = false;
            txtResult.Font = new Font("Leelawadee UI", 10.5f);
            txtResult.BackColor = Color.FromArgb(250, 250, 255);
            txtResult.ForeColor = Color.FromArgb(15, 23, 42);

            pnlResultWrap.Controls.Add(txtResult);
            pnlResultWrap.Controls.Add(pnlResHead);
            pnlResHead.SendToBack();
            txtResult.BringToFront();

            // Docking order (reverse Z-order: highest index docks first)
            this.Controls.Add(pnlResultWrap);
            this.Controls.Add(splitterMain);
            this.Controls.Add(pnlInputWrap);
            this.Controls.Add(pnlBottom);
            this.Controls.Add(pnlPdpa);
            this.Controls.Add(pnlHeader);

            this.Resize += (s, e) => {
                if (this.WindowState != FormWindowState.Minimized && pnlInputWrap != null) {
                    int available = this.ClientSize.Height - 64 - 30 - 56 - 6;
                    if (available > 280) {
                        int maxInputH = available - 140;
                        if (pnlInputWrap.Height > maxInputH) {
                            pnlInputWrap.Height = maxInputH;
                        }
                    }
                }
            };

            this.ResumeLayout(true);
        }

        private void AddExampleChip(FlowLayoutPanel parent, string label, string sampleText) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Leelawadee UI", 8.25f);
            btn.BackColor = Color.FromArgb(237, 233, 254);
            btn.ForeColor = Color.FromArgb(91, 33, 182);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);
            btn.AutoSize = true;
            btn.Height = 24;
            btn.Margin = new Padding(2, 1, 2, 2);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                txtProblem.Text = sampleText;
                txtProblem.Focus();
                txtProblem.SelectionStart = txtProblem.Text.Length;
            };
            parent.Controls.Add(btn);
        }

        private void RefreshApiKeyStatus() {
            bool hasKey = (context != null && !string.IsNullOrWhiteSpace(context.GeminiApiKey));
            string mdl = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            if (hasKey) {
                lblKeyStatus.ForeColor = Color.FromArgb(167, 243, 208);
                lblKeyStatus.Text = "✅ พร้อมใช้ (" + mdl + ")";
            } else {
                lblKeyStatus.ForeColor = Color.FromArgb(254, 240, 138);
                lblKeyStatus.Text = "⚠️ ยังไม่ได้ใส่ Gemini API Key";
            }
            if (btnConfigKey != null) {
                lblKeyStatus.Location = new Point(btnConfigKey.Left - lblKeyStatus.Width - 12, 24);
            }
        }

        private void OpenApiSettings() {
            using (GeminiApiSettingsDialog dlg = new GeminiApiSettingsDialog(context)) {
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    RefreshApiKeyStatus();
                }
            }
        }

        private void PullCurrentBedContextForAi() {
            if (context == null || context.BedNotesManagerInstance == null) return;
            string rawNote = context.BedNotesManagerInstance.GetBedNote(currentBed);
            if (string.IsNullOrWhiteSpace(rawNote)) {
                MessageBox.Show(string.Format("เตียง {0:D2} ยังไม่มีบันทึกข้อความให้ดึงบริบทครับ", currentBed), "เตียงว่าง", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string safeNote = GeminiNursingService.StripPossiblePhi(rawNote);
            txtProblem.Text = safeNote;
            txtProblem.SelectionStart = txtProblem.TextLength;
            txtProblem.Focus();
            lblResultStatus.ForeColor = Color.FromArgb(15, 118, 110);
            lblResultStatus.Text = string.Format("📥 ดึงบริบทจากเตียง {0:D2} และตัดข้อมูลระบุตัวตน (PDPA) ออกให้แล้ว — กด 'ให้ AI สร้าง' ได้เลย", currentBed);
        }

        private void UpdateInsertButtonText() {
            if (btnInsertBed != null) {
                btnInsertBed.Text = string.Format("➕ ต่อท้ายเตียง {0:D2}", currentBed);
            }
        }

        private void TriggerGenerate() {
            if (isGenerating) return;

            string apiKey = (context != null) ? context.GeminiApiKey : "";
            string model = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            if (string.IsNullOrWhiteSpace(apiKey)) {
                DialogResult dr = MessageBox.Show(
                    "ยังไม่ได้ตั้งค่า Google Gemini API Key บนเครื่องนี้ครับ\n\nต้องการเปิดหน้าต่างตั้งค่าเพื่อใส่ API Key ตอนนี้เลยหรือไม่?",
                    "ต้องตั้งค่า Gemini API Key",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information
                );
                if (dr == DialogResult.Yes) {
                    OpenApiSettings();
                }
                return;
            }

            string problem = (txtProblem.Text ?? "").Trim();
            if (string.IsNullOrEmpty(problem)) {
                MessageBox.Show("กรุณาพิมพ์อาการหรือปัญหาของผู้ป่วยก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtProblem.Focus();
                return;
            }

            // PDPA / PII guard check
            string phiWarning = GeminiNursingService.DetectPossiblePhiWarning(problem);
            if (!string.IsNullOrEmpty(phiWarning)) {
                DialogResult phiDr = MessageBox.Show(
                    "ตรวจพบข้อมูลที่อาจระบุตัวตนผู้ป่วย: " + phiWarning + "\n\n" +
                    "เพื่อความปลอดภัยตาม PDPA ไม่ควรส่งชื่อผู้ป่วย, HN หรือเลขบัตรประชาชนไปยัง AI\n\n" +
                    "• กด [Yes] เพื่อให้ระบบตัดข้อมูลระบุตัวตนออกอัตโนมัติแล้วส่งต่อ\n" +
                    "• กด [No] เพื่อกลับไปแก้ไขข้อความเอง",
                    "คำเตือนความปลอดภัยข้อมูลผู้ป่วย (PDPA)",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning
                );
                if (phiDr == DialogResult.Yes) {
                    problem = GeminiNursingService.StripPossiblePhi(problem);
                    txtProblem.Text = problem;
                } else {
                    txtProblem.Focus();
                    return;
                }
            }

            int formatIdx = cmbFormat.SelectedIndex >= 0 ? cmbFormat.SelectedIndex : 0;
            int diagCountIdx = (cmbDiagCount != null && cmbDiagCount.SelectedIndex >= 0) ? cmbDiagCount.SelectedIndex : 0;
            int detailIdx = cmbDetail.SelectedIndex >= 0 ? cmbDetail.SelectedIndex : 0;

            isGenerating = true;
            btnGenerate.Enabled = false;
            btnGenerate.Text = "⏳ กำลังวิเคราะห์...";
            lblResultStatus.ForeColor = Color.FromArgb(79, 70, 229);
            lblResultStatus.Text = "⏳ กำลังส่งข้อมูลให้ Google Gemini (" + model + ") วิเคราะห์และร่างข้อวินิจฉัยทางการพยาบาล...";

            ThreadPool.QueueUserWorkItem(_ => {
                GeminiResult res = GeminiNursingService.GenerateNursingPlan(apiKey, model, problem, formatIdx, detailIdx, diagCountIdx);
                if (!this.IsDisposed && this.IsHandleCreated) {
                    try {
                        this.BeginInvoke(new MethodInvoker(() => {
                            if (this.IsDisposed) return;
                            isGenerating = false;
                            btnGenerate.Enabled = true;
                            btnGenerate.Text = "✨ ให้ AI สร้างแผนการพยาบาล";

                            if (res.Success) {
                                txtResult.Text = res.Text;
                                txtResult.SelectionStart = 0;
                                txtResult.ScrollToCaret();
                                int diagCount = CountGeneratedDiagnoses(res.Text);
                                lblResultStatus.ForeColor = Color.FromArgb(4, 120, 87);
                                if (diagCount > 0) {
                                    lblResultStatus.Text = string.Format("✅ สร้างเรียบร้อย {0} ข้อวินิจฉัย ด้วย {1} ({2:0.1} วินาที) — กรุณาตรวจทานก่อนบันทึก", diagCount, model, res.ElapsedMs / 1000.0);
                                } else {
                                    lblResultStatus.Text = string.Format("✅ สร้างเรียบร้อยด้วย {0} ({1:0.1} วินาที) — กรุณาตรวจทานก่อนบันทึก", model, res.ElapsedMs / 1000.0);
                                }
                            } else {
                                lblResultStatus.ForeColor = Color.FromArgb(185, 28, 28);
                                lblResultStatus.Text = "❌ สร้างไม่สำเร็จ (ดูรายละเอียดในหน้าต่างแจ้งเตือน)";
                                MessageBox.Show(res.ErrorMessage, "Google Gemini API", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                    } catch {}
                }
            });
        }

        private static int CountGeneratedDiagnoses(string text) {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = Regex.Matches(text, @"(?m)^\[ข้อวินิจฉัยที่\s*\d+\]").Count;
            if (count > 0) return count;
            count = Regex.Matches(text, @"(?m)^Focus\s*:").Count;
            if (count > 0) return count;
            count = Regex.Matches(text, @"(?m)^ข้อวินิจฉัยทางการพยาบาล").Count;
            return count;
        }

        private void InsertResultToBed() {
            string text = (txtResult.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) {
                MessageBox.Show("ยังไม่มีข้อความผลลัพธ์จาก AI ให้แทรกลงเตียงครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (context != null) {
                context.InsertToBedNote(
                    currentBed,
                    BedNotesManager.NormalizeNewlines(text),
                    string.Format("ต่อท้ายแผนการพยาบาลจาก AI ลงเตียง {0:D2} เรียบร้อยแล้ว (คงข้อมูลเดิมครบถ้วน)", currentBed),
                    "🤖 สำรองก่อนแทรกแผนการพยาบาลจาก AI (ต่อท้าย)"
                );
            }
            this.Hide();
        }

        private void CopyResultToClipboard() {
            string text = (txtResult.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) {
                MessageBox.Show("ยังไม่มีข้อความผลลัพธ์จาก AI ให้คัดลอกครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try {
                Clipboard.SetDataObject(BedNotesManager.NormalizeNewlines(text), true, 5, 50);
                if (context != null) {
                    context.ShowNotification("คัดลอกแผนการพยาบาลจาก AI ลงคลิปบอร์ดเรียบร้อยแล้ว");
                }
            } catch {}
        }

        public void ShowAndFocus(int bedNum = 1) {
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            if (cmbBedSelector != null && cmbBedSelector.Items.Count != maxBeds) {
                cmbBedSelector.Items.Clear();
                for (int i = 1; i <= maxBeds; i++) {
                    cmbBedSelector.Items.Add(string.Format("เตียง {0:D2}", i));
                }
            }
            if (bedNum < 1 || bedNum > maxBeds) bedNum = 1;
            currentBed = bedNum;
            if (cmbBedSelector != null && bedNum - 1 < cmbBedSelector.Items.Count && cmbBedSelector.SelectedIndex != bedNum - 1) {
                cmbBedSelector.SelectedIndex = bedNum - 1;
            }
            UpdateInsertButtonText();
            RefreshApiKeyStatus();

            if (context != null) {
                context.SyncAiConfigFromCloudAsync(() => {
                    if (!this.IsDisposed && this.IsHandleCreated) {
                        try {
                            this.BeginInvoke(new MethodInvoker(() => {
                                if (!this.IsDisposed) RefreshApiKeyStatus();
                            }));
                        } catch {}
                    }
                });
            }

            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
            if (txtProblem != null) txtProblem.Focus();
        }
    }
}
