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
    // ==========================================
    // Mobile & Web Portal QR Code Dialog
    // ==========================================
    public class MobilePortalDialog : Form {
        public MobilePortalDialog() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "📱 ใช้งานบนมือถือ & แท็บเล็ต (Mobile & Web Portal)";
            this.Size = new Size(460, 520);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Segoe UI", 9.5f);

            string portalUrl = "https://oatzilla.github.io/Medical_Text_Expander/";

            Label lblTitle = new Label();
            lblTitle.Text = "สแกน QR Code เพื่อเปิดดูบนมือถือ";
            lblTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(15, 23, 42);
            lblTitle.Location = new Point(20, 16);
            lblTitle.Size = new Size(400, 28);
            lblTitle.TextAlign = ContentAlignment.MiddleCenter;
            this.Controls.Add(lblTitle);

            Label lblDesc = new Label();
            int bedsCount = (Program.CurrentContext != null) ? Program.CurrentContext.TotalBeds : 30;
            lblDesc.Text = string.Format("แพทย์และพยาบาลสามารถเปิดกล้องมือถือสแกนรูปด้านล่าง\nเพื่อดูและลงบันทึกเตียง 1-{0} จากที่บ้านหรือนอก รพ. ได้ทันที", bedsCount);
            lblDesc.Font = new Font("Segoe UI", 9f);
            lblDesc.ForeColor = Color.FromArgb(100, 116, 139);
            lblDesc.Location = new Point(20, 48);
            lblDesc.Size = new Size(400, 40);
            lblDesc.TextAlign = ContentAlignment.MiddleCenter;
            this.Controls.Add(lblDesc);

            PictureBox picQr = new PictureBox();
            picQr.Location = new Point(130, 96);
            picQr.Size = new Size(180, 180);
            picQr.SizeMode = PictureBoxSizeMode.Zoom;
            picQr.BorderStyle = BorderStyle.FixedSingle;
            this.Controls.Add(picQr);

            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string qrApi = "https://api.qrserver.com/v1/create-qr-code/?size=180x180&data=" + Uri.EscapeDataString(portalUrl);
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(qrApi);
                    req.Timeout = 6000;
                    using (var resp = req.GetResponse())
                    using (var stream = resp.GetResponseStream())
                    using (Image tmpImg = Image.FromStream(stream)) {
                        Bitmap bmp = new Bitmap(tmpImg);
                        if (this.IsHandleCreated && !this.IsDisposed) {
                            this.BeginInvoke(new Action(() => {
                                if (!this.IsDisposed) {
                                    Image old = picQr.Image;
                                    picQr.Image = bmp;
                                    if (old != null) old.Dispose();
                                } else {
                                    bmp.Dispose();
                                }
                            }));
                        } else {
                            bmp.Dispose();
                        }
                    }
                } catch {}
            });

            TextBox txtUrl = new TextBox();
            txtUrl.Text = portalUrl;
            txtUrl.ReadOnly = true;
            txtUrl.Location = new Point(35, 295);
            txtUrl.Size = new Size(375, 27);
            txtUrl.Font = new Font("Segoe UI", 9.5f);
            txtUrl.TextAlign = HorizontalAlignment.Center;
            this.Controls.Add(txtUrl);

            Button btnCopyLink = new Button();
            btnCopyLink.Text = "📋 คัดลอกลิงก์";
            btnCopyLink.Location = new Point(45, 340);
            btnCopyLink.Size = new Size(160, 38);
            btnCopyLink.BackColor = Color.FromArgb(241, 245, 249);
            btnCopyLink.FlatStyle = FlatStyle.Flat;
            btnCopyLink.Cursor = Cursors.Hand;
            btnCopyLink.Click += (s, e) => {
                try {
                    Clipboard.SetText(portalUrl);
                    MessageBox.Show("คัดลอกลิงก์เรียบร้อยแล้ว ส่งต่อใน LINE กลุ่มวอร์ดได้ทันทีครับ", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                } catch {}
            };
            this.Controls.Add(btnCopyLink);

            Button btnOpenBrowser = new Button();
            btnOpenBrowser.Text = "🌐 เปิดบนเบราว์เซอร์";
            btnOpenBrowser.Location = new Point(225, 340);
            btnOpenBrowser.Size = new Size(185, 38);
            btnOpenBrowser.BackColor = Color.FromArgb(13, 148, 136);
            btnOpenBrowser.ForeColor = Color.White;
            btnOpenBrowser.FlatStyle = FlatStyle.Flat;
            btnOpenBrowser.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnOpenBrowser.Cursor = Cursors.Hand;
            btnOpenBrowser.Click += (s, e) => {
                try { System.Diagnostics.Process.Start(portalUrl); } catch {}
            };
            this.Controls.Add(btnOpenBrowser);

            Button btnClose = new Button();
            btnClose.Text = "ปิดหน้าต่าง";
            btnClose.Location = new Point(165, 410);
            btnClose.Size = new Size(120, 36);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);
        }
    }

    [Serializable]
    public class BedDragDropData {
        public int SourceBed { get; set; }
        public BedDragDropData(int sourceBed) {
            SourceBed = sourceBed;
        }
    }

    // =========================================================================
    // หน้าต่างสลับเตียงและย้ายเตียงผู้ป่วย (Bed Swap & Transfer Dialog)
    // =========================================================================
    public class BedSwapDialog : Form {
        private int sourceBed;
        private BedNotesManager manager;
        private ExpanderContext context;

        private ComboBox cmbTargetBed;
        private Label lblSourceInfo;
        private TextBox txtSourcePreview;
        private Label lblTargetStatus;
        private RadioButton rbSwap;
        private RadioButton rbMove;
        private CheckBox chkSyncReminders;
        private Button btnConfirm;
        private Button btnCancel;

        public int TargetBed {
            get {
                if (cmbTargetBed != null && cmbTargetBed.SelectedItem is BedComboItem) {
                    return ((BedComboItem)cmbTargetBed.SelectedItem).BedNumber;
                }
                return 0;
            }
        }

        public bool IsSwap {
            get {
                return rbSwap != null && rbSwap.Checked;
            }
        }

        private class BedComboItem {
            public int BedNumber { get; set; }
            public string DisplayText { get; set; }
            public bool HasData { get; set; }
            public override string ToString() { return DisplayText; }
        }

        private int defaultTargetBed = 0;

        public BedSwapDialog(int fromBed, BedNotesManager bedMgr, ExpanderContext ctx, int defaultTarget = 0) {
            sourceBed = fromBed;
            manager = bedMgr;
            context = ctx;
            defaultTargetBed = defaultTarget;

            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "🔄 สลับหรือย้ายเตียงผู้ป่วย";
            this.Size = new Size(540, 485);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Segoe UI", 9.25f);

            InitializeComponents();
        }

        private void InitializeComponents() {
            // Header Panel
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 65;
            pnlHeader.BackColor = Color.FromArgb(67, 56, 202);
            pnlHeader.Padding = new Padding(16, 10, 16, 10);

            Label lblTitle = new Label();
            lblTitle.Text = "🔄 ระบบสลับเตียงและย้ายเตียงผู้ป่วย";
            lblTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(14, 10);
            pnlHeader.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "สลับข้อมูลระหว่าง 2 เตียง หรือย้ายผู้ป่วยไปยังเตียงว่าง พร้อมสำรองประวัติอัตโนมัติ";
            lblSub.Font = new Font("Segoe UI", 8.5f);
            lblSub.ForeColor = Color.FromArgb(224, 231, 255);
            lblSub.AutoSize = true;
            lblSub.Location = new Point(16, 36);
            pnlHeader.Controls.Add(lblSub);

            this.Controls.Add(pnlHeader);

            // Body
            Panel pnlBody = new Panel();
            pnlBody.Dock = DockStyle.Fill;
            pnlBody.Padding = new Padding(20, 14, 20, 14);

            string srcContent = manager.GetBedNote(sourceBed);
            bool srcHasData = !string.IsNullOrEmpty(srcContent) && !string.IsNullOrEmpty(srcContent.Trim());

            lblSourceInfo = new Label();
            lblSourceInfo.Text = string.Format("🛏️ เตียงต้นทาง: เตียง {0:D2} ({1})", 
                sourceBed, 
                srcHasData ? string.Format("มีข้อมูลผู้ป่วย {0} ตัวอักษร", srcContent.Length) : "เตียงว่าง");
            lblSourceInfo.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSourceInfo.ForeColor = Color.FromArgb(15, 23, 42);
            lblSourceInfo.Location = new Point(20, 12);
            lblSourceInfo.AutoSize = true;
            pnlBody.Controls.Add(lblSourceInfo);

            txtSourcePreview = new TextBox();
            txtSourcePreview.Multiline = true;
            txtSourcePreview.ReadOnly = true;
            txtSourcePreview.ScrollBars = ScrollBars.Vertical;
            txtSourcePreview.Text = srcHasData ? srcContent : "(เตียงนี้ยังไม่มีข้อมูลผู้ป่วย)";
            txtSourcePreview.Location = new Point(22, 36);
            txtSourcePreview.Size = new Size(480, 58);
            txtSourcePreview.BackColor = Color.FromArgb(241, 245, 249);
            txtSourcePreview.ForeColor = srcHasData ? Color.FromArgb(30, 41, 59) : Color.FromArgb(148, 163, 184);
            txtSourcePreview.Font = new Font("Segoe UI", 8.5f);
            pnlBody.Controls.Add(txtSourcePreview);

            int maxBeds = (context != null) ? context.TotalBeds : (manager != null ? manager.TotalBeds : 30);
            Label lblTargetPrompt = new Label();
            lblTargetPrompt.Text = string.Format("🎯 เลือกเตียงปลายทาง (1 - {0}):", maxBeds);
            lblTargetPrompt.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTargetPrompt.ForeColor = Color.FromArgb(15, 23, 42);
            lblTargetPrompt.Location = new Point(20, 104);
            lblTargetPrompt.AutoSize = true;
            pnlBody.Controls.Add(lblTargetPrompt);

            cmbTargetBed = new ComboBox();
            cmbTargetBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTargetBed.Location = new Point(22, 128);
            cmbTargetBed.Size = new Size(480, 26);
            cmbTargetBed.Font = new Font("Segoe UI", 9.5f);

            int firstSelectIdx = 0;
            int curIdx = 0;
            for (int i = 1; i <= maxBeds; i++) {
                if (i == sourceBed) continue;
                string note = manager.GetBedNote(i);
                bool hasData = !string.IsNullOrEmpty(note) && !string.IsNullOrEmpty(note.Trim());
                string txt = string.Format("เตียง {0:D2} {1}", i, hasData ? string.Format("[มีข้อมูล {0} ตัวอักษร]", note.Length) : "[เตียงว่าง ✨]");
                cmbTargetBed.Items.Add(new BedComboItem {
                    BedNumber = i,
                    DisplayText = txt,
                    HasData = hasData
                });
                if (defaultTargetBed > 0 && i == defaultTargetBed) {
                    firstSelectIdx = curIdx;
                } else if (defaultTargetBed == 0 && firstSelectIdx == 0 && !hasData && srcHasData) {
                    firstSelectIdx = curIdx;
                }
                curIdx++;
            }
            if (cmbTargetBed.Items.Count > 0) cmbTargetBed.SelectedIndex = firstSelectIdx;
            cmbTargetBed.SelectedIndexChanged += (s, e) => UpdateTargetStatus();
            pnlBody.Controls.Add(cmbTargetBed);

            lblTargetStatus = new Label();
            lblTargetStatus.Location = new Point(22, 162);
            lblTargetStatus.Size = new Size(480, 36);
            lblTargetStatus.Font = new Font("Segoe UI", 8.75f, FontStyle.Italic);
            pnlBody.Controls.Add(lblTargetStatus);

            // GroupBox for Action Mode
            GroupBox grpAction = new GroupBox();
            grpAction.Text = "รูปแบบการดำเนินการ";
            grpAction.Location = new Point(22, 202);
            grpAction.Size = new Size(480, 95);
            grpAction.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);

            rbSwap = new RadioButton();
            rbSwap.Text = "🔄 สลับเตียงกัน (Swap) — แลกเปลี่ยนข้อมูลระหว่าง 2 เตียง";
            rbSwap.Font = new Font("Segoe UI", 9f);
            rbSwap.Location = new Point(16, 24);
            rbSwap.Size = new Size(450, 24);
            rbSwap.Cursor = Cursors.Hand;
            grpAction.Controls.Add(rbSwap);

            rbMove = new RadioButton();
            rbMove.Text = "➡️ ย้ายเตียง (Move / Transfer) — ย้ายข้อมูลไปเตียงปลายทาง (เตียงต้นทางจะว่างลง)";
            rbMove.Font = new Font("Segoe UI", 9f);
            rbMove.Location = new Point(16, 54);
            rbMove.Size = new Size(450, 24);
            rbMove.Cursor = Cursors.Hand;
            grpAction.Controls.Add(rbMove);

            pnlBody.Controls.Add(grpAction);

            chkSyncReminders = new CheckBox();
            chkSyncReminders.Text = "⏰ ย้าย/สลับรายการแจ้งเตือนหัตถการ (Ward Reminders) ของเตียงไปด้วย";
            chkSyncReminders.Checked = true;
            chkSyncReminders.Location = new Point(22, 308);
            chkSyncReminders.Size = new Size(480, 24);
            chkSyncReminders.Font = new Font("Segoe UI", 9f);
            chkSyncReminders.Cursor = Cursors.Hand;
            pnlBody.Controls.Add(chkSyncReminders);

            // Bottom Buttons
            Panel pnlDlgBottom = new Panel();
            pnlDlgBottom.Dock = DockStyle.Bottom;
            pnlDlgBottom.Height = 56;
            pnlDlgBottom.BackColor = Color.FromArgb(241, 245, 249);

            btnConfirm = new Button();
            btnConfirm.Text = "🔄 ยืนยันดำเนินการ";
            btnConfirm.Size = new Size(150, 36);
            btnConfirm.Location = new Point(245, 10);
            btnConfirm.BackColor = Color.FromArgb(67, 56, 202);
            btnConfirm.ForeColor = Color.White;
            btnConfirm.FlatStyle = FlatStyle.Flat;
            btnConfirm.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnConfirm.Cursor = Cursors.Hand;
            btnConfirm.Click += BtnConfirm_Click;
            pnlDlgBottom.Controls.Add(btnConfirm);

            btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Size = new Size(95, 36);
            btnCancel.Location = new Point(405, 10);
            btnCancel.BackColor = Color.FromArgb(226, 232, 240);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.Font = new Font("Segoe UI", 9f);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            pnlDlgBottom.Controls.Add(btnCancel);

            this.Controls.Add(pnlBody);
            this.Controls.Add(pnlDlgBottom);

            pnlHeader.SendToBack();
            pnlDlgBottom.SendToBack();
            pnlBody.BringToFront();

            UpdateTargetStatus();
        }

        private void UpdateTargetStatus() {
            BedComboItem item = cmbTargetBed.SelectedItem as BedComboItem;
            if (item == null) return;

            if (item.HasData) {
                rbSwap.Enabled = true;
                rbSwap.Checked = true;
                lblTargetStatus.Text = string.Format("⚠️ เตียง {0:D2} มีข้อมูลอยู่แล้ว: สามารถเลือก 'สลับเตียง' หรือ 'ย้ายทับ' (ระบบสำรองประวัติให้อัตโนมัติ)", item.BedNumber);
                lblTargetStatus.ForeColor = Color.FromArgb(180, 83, 9);
            } else {
                rbSwap.Enabled = false;
                rbMove.Checked = true;
                lblTargetStatus.Text = string.Format("✨ เตียง {0:D2} เป็นเตียงว่าง: ระบบจะย้ายข้อมูลทั้งหมดไป และเตียงต้นทางจะว่างเปล่า", item.BedNumber);
                lblTargetStatus.ForeColor = Color.FromArgb(15, 118, 110);
            }
        }

        private void BtnConfirm_Click(object sender, EventArgs e) {
            BedComboItem item = cmbTargetBed.SelectedItem as BedComboItem;
            if (item == null) return;
            int targetBed = item.BedNumber;
            bool isSwap = rbSwap.Checked;

            string confirmMsg = isSwap 
                ? string.Format("ยืนยันการ 'สลับเตียง' ระหว่าง เตียง {0} และ เตียง {1} ใช่หรือไม่?\n\n💡 ระบบจะแลกเปลี่ยนข้อมูลของทั้งสองเตียง และสำรองประวัติย้อนหลังให้อัตโนมัติ", sourceBed, targetBed)
                : string.Format("ยืนยันการ 'ย้ายข้อมูล' จาก เตียง {0} ไปยัง เตียง {1} ใช่หรือไม่?\n\n💡 ข้อมูลเดิมจะถูกย้ายไปเตียง {1} และเตียง {0} จะกลายเป็นเตียงว่าง", sourceBed, targetBed);

            if (MessageBox.Show(this, confirmMsg, "ยืนยันการสลับ/ย้ายเตียง", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) {
                return;
            }

            string resultMsg;
            bool ok = manager.MoveOrSwapBed(sourceBed, targetBed, isSwap, out resultMsg);
            if (!ok) {
                MessageBox.Show(this, resultMsg, "ไม่สามารถดำเนินการได้", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (chkSyncReminders.Checked && context != null && context.ReminderManager != null) {
                try {
                    context.ReminderManager.MoveOrSwapBedReminders(sourceBed, targetBed, isSwap);
                } catch {}
            }

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }

    // =========================================================================
    // ประวัติเตียงย้อนหลัง (Bed History Viewer & Recovery)
    // =========================================================================
    public class BedHistoryViewerForm : Form {
        private ExpanderContext context;
        private BedNotesManager manager;
        private int currentBed = 1;
        private ComboBox cmbBed;
        private ListBox lstSnapshots;
        private TextBox txtPreview;
        private Label lblDetails;
        private Label lblStatus;
        private CheckBox chkDeletedOnly;
        private Button btnRestore;
        private Button btnAppendRestore;
        private Button btnCopy;
        private Button btnClose;
        private List<BedHistoryItem> allSnapshots = new List<BedHistoryItem>();
        private List<BedHistoryItem> currentList = new List<BedHistoryItem>();

        public BedHistoryViewerForm(ExpanderContext ctx, BedNotesManager mgr) {
            context = ctx;
            manager = mgr;
            InitializeUI();
        }

        private void InitializeUI() {
            this.Text = "📜 ประวัติข้อมูลเตียงย้อนหลังและการกู้คืน (Bed History & Recovery)";
            this.Size = new Size(940, 620);
            this.MinimumSize = new Size(780, 500);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 9.5f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            // Top Panel
            Panel pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 56;
            pnlTop.BackColor = Color.FromArgb(15, 118, 110); // Teal dark

            Label lblTitle = new Label();
            lblTitle.Text = "📜 ประวัติข้อมูลผู้ป่วยย้อนหลัง (ป้องกันข้อมูลสูญหาย 100%)";
            lblTitle.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(14, 8);
            lblTitle.AutoSize = true;
            pnlTop.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "เลือกเตียงเพื่อดูเวอร์ชันที่เคยบันทึกไว้ หรือกู้คืนข้อมูลที่เผลอล้าง/ลบผิดกลับมาได้ทันที";
            lblSub.Font = new Font("Segoe UI", 8.5f);
            lblSub.ForeColor = Color.FromArgb(204, 251, 241);
            lblSub.Location = new Point(16, 31);
            lblSub.AutoSize = true;
            pnlTop.Controls.Add(lblSub);

            Label lblBedSelect = new Label();
            lblBedSelect.Text = "เลือกเตียง:";
            lblBedSelect.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblBedSelect.ForeColor = Color.White;
            lblBedSelect.Location = new Point(560, 16);
            lblBedSelect.AutoSize = true;
            lblBedSelect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            pnlTop.Controls.Add(lblBedSelect);

            cmbBed = new ComboBox();
            cmbBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBed.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= maxBeds; i++) {
                cmbBed.Items.Add(string.Format("เตียง {0}", i));
            }
            cmbBed.Location = new Point(635, 13);
            cmbBed.Size = new Size(110, 28);
            cmbBed.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cmbBed.SelectedIndexChanged += (s, e) => {
                LoadHistoryForBed(cmbBed.SelectedIndex + 1);
            };
            pnlTop.Controls.Add(cmbBed);

            Button btnRefresh = new Button();
            btnRefresh.Text = "🔄 โหลดใหม่";
            btnRefresh.Size = new Size(85, 30);
            btnRefresh.Location = new Point(755, 12);
            btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRefresh.BackColor = Color.FromArgb(204, 251, 241);
            btnRefresh.ForeColor = Color.FromArgb(15, 118, 110);
            btnRefresh.FlatStyle = FlatStyle.Flat;
            btnRefresh.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnRefresh.Click += (s, e) => LoadHistoryForBed(currentBed);
            pnlTop.Controls.Add(btnRefresh);

            this.Controls.Add(pnlTop);

            // Bottom Status + Action Panel
            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 76;
            pnlBottom.BackColor = Color.FromArgb(241, 245, 249);
            pnlBottom.Padding = new Padding(12, 6, 12, 8);

            lblStatus = new Label();
            lblStatus.Text = "พร้อมใช้งาน";
            lblStatus.Font = new Font("Segoe UI", 8.75f);
            lblStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblStatus.Location = new Point(14, 5);
            lblStatus.Size = new Size(890, 20);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.AutoEllipsis = true;
            pnlBottom.Controls.Add(lblStatus);

            btnRestore = new Button();
            btnRestore.Text = "📥 กู้คืนแทนที่ทั้งเตียง";
            btnRestore.Size = new Size(175, 36);
            btnRestore.BackColor = Color.FromArgb(13, 148, 136);
            btnRestore.ForeColor = Color.White;
            btnRestore.FlatStyle = FlatStyle.Flat;
            btnRestore.FlatAppearance.BorderSize = 0;
            btnRestore.Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
            btnRestore.Cursor = Cursors.Hand;
            btnRestore.Click += (s, e) => RestoreSelectedSnapshot(false);
            pnlBottom.Controls.Add(btnRestore);

            btnAppendRestore = new Button();
            btnAppendRestore.Text = "➕ นำมาต่อท้ายเตียงปัจจุบัน";
            btnAppendRestore.Size = new Size(190, 36);
            btnAppendRestore.BackColor = Color.FromArgb(37, 99, 235);
            btnAppendRestore.ForeColor = Color.White;
            btnAppendRestore.FlatStyle = FlatStyle.Flat;
            btnAppendRestore.FlatAppearance.BorderSize = 0;
            btnAppendRestore.Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
            btnAppendRestore.Cursor = Cursors.Hand;
            btnAppendRestore.Click += (s, e) => RestoreSelectedSnapshot(true);
            pnlBottom.Controls.Add(btnAppendRestore);

            btnCopy = new Button();
            btnCopy.Text = "📋 คัดลอกข้อความ";
            btnCopy.Size = new Size(135, 36);
            btnCopy.BackColor = Color.FromArgb(226, 232, 240);
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Font = new Font("Segoe UI", 9f);
            btnCopy.Cursor = Cursors.Hand;
            btnCopy.Click += (s, e) => CopySelectedSnapshot();
            pnlBottom.Controls.Add(btnCopy);

            btnClose = new Button();
            btnClose.Text = "ปิด (Esc)";
            btnClose.Size = new Size(88, 36);
            btnClose.BackColor = Color.FromArgb(226, 232, 240);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Font = new Font("Segoe UI", 9f);
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(btnClose);

            Action layoutBottomButtons = () => {
                int rx = pnlBottom.ClientSize.Width - 12;
                btnClose.Location = new Point(rx - btnClose.Width, 30);
                rx -= (btnClose.Width + 8);
                btnCopy.Location = new Point(rx - btnCopy.Width, 30);
                rx -= (btnCopy.Width + 8);
                btnAppendRestore.Location = new Point(rx - btnAppendRestore.Width, 30);
                rx -= (btnAppendRestore.Width + 8);
                btnRestore.Location = new Point(Math.Max(12, rx - btnRestore.Width), 30);
            };
            pnlBottom.Resize += (s, e) => layoutBottomButtons();
            layoutBottomButtons();

            this.Controls.Add(pnlBottom);

            // Split Center
            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.Panel1MinSize = 100;
            split.Panel2MinSize = 120;

            // Panel 1: List of snapshots
            Panel pnlListHeader = new Panel();
            pnlListHeader.Dock = DockStyle.Top;
            pnlListHeader.Height = 56;
            pnlListHeader.BackColor = Color.FromArgb(226, 232, 240);

            Label lblListHeader = new Label();
            lblListHeader.Text = "🕒 ประวัติและเวอร์ชันย้อนหลัง (ใหม่สุดอยู่บน):";
            lblListHeader.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblListHeader.ForeColor = Color.FromArgb(30, 41, 59);
            lblListHeader.Location = new Point(8, 6);
            lblListHeader.AutoSize = true;
            pnlListHeader.Controls.Add(lblListHeader);

            chkDeletedOnly = new CheckBox();
            chkDeletedOnly.Text = "🗑️ เฉพาะรายการที่ถูกลบ / ล้าง / ก่อนแทรก";
            chkDeletedOnly.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            chkDeletedOnly.ForeColor = Color.FromArgb(185, 28, 28);
            chkDeletedOnly.Location = new Point(8, 28);
            chkDeletedOnly.AutoSize = true;
            chkDeletedOnly.CheckedChanged += (s, e) => ApplyHistoryFilter();
            pnlListHeader.Controls.Add(chkDeletedOnly);

            lstSnapshots = new ListBox();
            lstSnapshots.Dock = DockStyle.Fill;
            lstSnapshots.Font = new Font("Segoe UI", 9f);
            lstSnapshots.ItemHeight = 22;
            lstSnapshots.SelectedIndexChanged += (s, e) => ShowSelectedSnapshot();

            split.Panel1.Controls.Add(lstSnapshots);
            split.Panel1.Controls.Add(pnlListHeader);

            // Panel 2: Preview
            Panel pnlPreviewHeader = new Panel();
            pnlPreviewHeader.Dock = DockStyle.Top;
            pnlPreviewHeader.Height = 44;
            pnlPreviewHeader.BackColor = Color.FromArgb(241, 245, 249);
            pnlPreviewHeader.Padding = new Padding(8, 6, 8, 4);

            lblDetails = new Label();
            lblDetails.Text = "คลิกเลือกรายการทางซ้ายเพื่อดูเนื้อหาข้อความ";
            lblDetails.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblDetails.ForeColor = Color.FromArgb(15, 23, 42);
            lblDetails.Dock = DockStyle.Fill;
            pnlPreviewHeader.Controls.Add(lblDetails);

            txtPreview = new TextBox();
            txtPreview.Dock = DockStyle.Fill;
            txtPreview.Multiline = true;
            txtPreview.ScrollBars = ScrollBars.Vertical;
            txtPreview.ReadOnly = true;
            txtPreview.BackColor = Color.White;
            txtPreview.ForeColor = Color.FromArgb(15, 23, 42);
            txtPreview.Font = new Font("Segoe UI", 10.5f);

            split.Panel2.Controls.Add(txtPreview);
            split.Panel2.Controls.Add(pnlPreviewHeader);

            this.Controls.Add(split);

            Action setSafePaletteSplit = () => {
                if (split == null) return;
                try {
                    int h = split.ClientSize.Height;
                    if (h > 180) {
                        int dist = 270;
                        int max = h - split.Panel2MinSize - 5;
                        int min = split.Panel1MinSize + 5;
                        if (max > min) {
                            if (dist > max) dist = max;
                            if (dist < min) dist = min;
                            split.SplitterDistance = dist;
                        }
                    }
                } catch {}
            };
            this.Shown += (s, e) => setSafePaletteSplit();
            this.Resize += (s, e) => setSafePaletteSplit();
            setSafePaletteSplit();
            split.BringToFront();

            Action setSafeSplit = () => {
                if (split == null) return;
                try {
                    int w = split.ClientSize.Width;
                    if (w > 260) {
                        int dist = 320;
                        int max = w - split.Panel2MinSize - 5;
                        int min = split.Panel1MinSize + 5;
                        if (max > min) {
                            if (dist > max) dist = max;
                            if (dist < min) dist = min;
                            split.SplitterDistance = dist;
                        }
                    }
                } catch {}
            };

            this.Shown += (s, e) => setSafeSplit();
            this.Resize += (s, e) => setSafeSplit();
            setSafeSplit();

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) this.Close();
            };
        }

        public void ShowAndFocus(int bedNum = 1) {
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            if (cmbBed != null && cmbBed.Items.Count != maxBeds) {
                cmbBed.Items.Clear();
                for (int i = 1; i <= maxBeds; i++) {
                    cmbBed.Items.Add(string.Format("เตียง {0}", i));
                }
            }
            if (bedNum < 1 || bedNum > maxBeds) bedNum = 1;
            currentBed = bedNum;
            if (cmbBed != null && currentBed - 1 < cmbBed.Items.Count) {
                cmbBed.SelectedIndex = currentBed - 1;
            }
            LoadHistoryForBed(currentBed);
            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
        }

        private void LoadHistoryForBed(int bedNum) {
            currentBed = bedNum;
            lblDetails.Text = string.Format("ประวัติของ เตียง {0}:", currentBed);
            if (manager == null) return;
            allSnapshots = manager.GetBedHistory(bedNum);
            ApplyHistoryFilter();
        }

        private void ApplyHistoryFilter() {
            lstSnapshots.Items.Clear();
            txtPreview.Text = "";
            bool onlyDeleted = (chkDeletedOnly != null && chkDeletedOnly.Checked);
            currentList = new List<BedHistoryItem>();
            foreach (var item in allSnapshots) {
                if (!onlyDeleted) {
                    currentList.Add(item);
                } else {
                    string r = item.Reason ?? "";
                    if (r.Contains("ลบ") || r.Contains("ล้าง") || r.Contains("Clear") || r.Contains("ก่อน") || r.Contains("สำรอง") || r.Contains("ย้าย") || r.Contains("สลับ")) {
                        currentList.Add(item);
                    }
                }
            }

            if (currentList.Count == 0) {
                lstSnapshots.Items.Add(onlyDeleted ? "(ไม่พบรายการที่ถูกลบ/ล้างของเตียงนี้)" : "(ยังไม่มีประวัติย้อนหลังของเตียงนี้)");
                lblStatus.Text = string.Format("เตียง {0}: ไม่พบประวัติสำรอง (ระบบจะสำรองอัตโนมัติทันทีเมื่อมีการลบข้อความ ล้างเตียง หรือแทรกข้อมูล)", currentBed);
                lblStatus.ForeColor = Color.FromArgb(100, 116, 139);
                btnRestore.Enabled = false;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = false;
                btnCopy.Enabled = false;
            } else {
                foreach (BedHistoryItem item in currentList) {
                    lstSnapshots.Items.Add(item.DisplayText);
                }
                lstSnapshots.SelectedIndex = 0;
                lblStatus.Text = string.Format("เตียง {0}: พบประวัติย้อนหลัง {1} รายการ (ทั้งหมด {2} รายการ)", currentBed, currentList.Count, allSnapshots.Count);
                lblStatus.ForeColor = Color.FromArgb(15, 118, 110);
                btnRestore.Enabled = true;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = true;
                btnCopy.Enabled = true;
            }
        }

        private void ShowSelectedSnapshot() {
            int idx = lstSnapshots.SelectedIndex;
            if (idx >= 0 && idx < currentList.Count) {
                BedHistoryItem item = currentList[idx];
                txtPreview.Text = item.Content;
                lblDetails.Text = string.Format("📌 บันทึกเมื่อ: {0:dd/MM/yyyy HH:mm:ss} | สาเหตุ: {1} | ขนาด: {2} ตัวอักษร", 
                    item.Timestamp, item.Reason, item.CharCount);
                btnRestore.Enabled = true;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = true;
                btnCopy.Enabled = true;
            } else {
                txtPreview.Text = "";
                btnRestore.Enabled = false;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = false;
                btnCopy.Enabled = false;
            }
        }

        private void RestoreSelectedSnapshot(bool appendMode) {
            int idx = lstSnapshots.SelectedIndex;
            if (idx < 0 || idx >= currentList.Count) return;

            BedHistoryItem item = currentList[idx];
            string promptMsg = appendMode
                ? string.Format("ต้องการนำข้อมูลเวอร์ชัน '{0}'\nไปต่อท้ายข้อมูลปัจจุบันของ 'เตียง {1}' หรือไม่?\n\n(ข้อมูลปัจจุบันจะยังคงอยู่ครบทั้งหมด)",
                    item.Timestamp.ToString("dd/MM/yyyy HH:mm:ss"), currentBed)
                : string.Format("ต้องการกู้คืนข้อมูลเวอร์ชัน '{0}'\nกลับมาแทนที่ข้อมูลปัจจุบันของ 'เตียง {1}' หรือไม่?\n\n(ข้อมูลปัจจุบันจะถูกบันทึกสำรองไว้ในประวัติก่อนกู้คืน เพื่อป้องกันข้อมูลสูญหาย)",
                    item.Timestamp.ToString("dd/MM/yyyy HH:mm:ss"), currentBed);

            DialogResult dr = MessageBox.Show(
                promptMsg,
                appendMode ? "ยืนยันการนำประวัติมาต่อท้ายเตียง" : "ยืนยันการกู้คืนข้อมูล",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (dr == DialogResult.Yes) {
                string currentNote = manager.GetBedNote(currentBed);
                if (!string.IsNullOrEmpty(currentNote)) {
                    manager.SaveHistorySnapshot(currentBed, appendMode ? "ก่อนนำข้อมูลประวัติมาต่อท้าย" : "ก่อนกู้คืนข้อมูลย้อนหลัง", currentNote);
                }

                string finalContent = appendMode && !string.IsNullOrWhiteSpace(currentNote)
                    ? currentNote.TrimEnd() + "\r\n\r\n" + item.Content
                    : item.Content;

                manager.SaveBedNote(currentBed, finalContent);
                context.RefreshBedNotesView(currentBed);
                context.ShowNotification(appendMode
                    ? string.Format("นำข้อมูลประวัติมาต่อท้ายเตียง {0} เรียบร้อยแล้ว", currentBed)
                    : string.Format("กู้คืนข้อมูลเตียง {0} สำเร็จเรียบร้อยแล้ว", currentBed));
                LoadHistoryForBed(currentBed);
            }
        }

        private void CopySelectedSnapshot() {
            int idx = lstSnapshots.SelectedIndex;
            if (idx < 0 || idx >= currentList.Count) return;

            BedHistoryItem item = currentList[idx];
            try {
                Clipboard.SetDataObject(item.Content, true, 5, 50);
                context.ShowNotification(string.Format("คัดลอกข้อมูลประวัติเตียง {0} เรียบร้อยแล้ว", currentBed));
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถคัดลอกได้: " + ex.Message);
            }
        }
    }
}
