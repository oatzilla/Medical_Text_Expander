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
    public class WardDocItem {
        public int Order { get; set; }
        public string DocVersion { get; set; }
        public string Id { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        public string FileName { get; set; }
        public string DownloadName { get; set; }
        public string FileType { get; set; }
        public long Size { get; set; }
        public string UpdatedAt { get; set; }
        public string UpdatedBy { get; set; }
        public string Base64 { get; set; }
        public string LocalPath { get; set; }
        public bool ExistsLocally {
            get { return !string.IsNullOrEmpty(LocalPath) && File.Exists(LocalPath); }
        }
    }

    public class EditWardDocDialog : Form {
        public int NewOrder { get; private set; }
        public string NewVersion { get; private set; }
        public string NewTitle { get; private set; }
        public string NewCategory { get; private set; }
        public string UploaderName { get; private set; }

        private NumericUpDown numOrder;
        private TextBox txtVersion;
        private TextBox txtTitle;
        private ComboBox cboCategory;
        private TextBox txtUploader;

        public EditWardDocDialog(WardDocItem item, string defaultUploader) {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "✏️ แก้ไขข้อมูลและเวอร์ชันเอกสาร - Medical Text Expander";
            this.Size = new Size(540, 360);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Segoe UI", 9.5f);

            Panel pnlTop = new Panel {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = Color.FromArgb(37, 99, 235)
            };
            Label lblH = new Label {
                Text = "✏️ แก้ไขข้อมูลและเวอร์ชันเอกสารประจำวอร์ด",
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Location = new Point(14, 11),
                AutoSize = true
            };
            pnlTop.Controls.Add(lblH);
            this.Controls.Add(pnlTop);

            Label lblFile = new Label {
                Text = "ชื่อไฟล์: " + (item.FileName ?? "--"),
                Location = new Point(20, 54),
                Size = new Size(480, 20),
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(5, 150, 105)
            };
            this.Controls.Add(lblFile);

            Label lblOrd = new Label { Text = "ลำดับที่:", Location = new Point(20, 84), Size = new Size(100, 24), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblOrd);
            numOrder = new NumericUpDown {
                Location = new Point(130, 81),
                Size = new Size(110, 27),
                Minimum = 1,
                Maximum = 999,
                Value = (item.Order > 0 && item.Order <= 999) ? item.Order : 1
            };
            this.Controls.Add(numOrder);

            Label lblVer = new Label { Text = "เลขเวอร์ชัน:", Location = new Point(260, 84), Size = new Size(80, 24), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblVer);
            txtVersion = new TextBox {
                Text = !string.IsNullOrEmpty(item.DocVersion) ? item.DocVersion : "v1.0",
                Location = new Point(350, 81),
                Size = new Size(150, 27)
            };
            this.Controls.Add(txtVersion);

            Label lblT = new Label { Text = "ชื่อเอกสาร:", Location = new Point(20, 122), Size = new Size(100, 24), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblT);
            txtTitle = new TextBox { Text = item.Title ?? item.FileName, Location = new Point(130, 119), Size = new Size(370, 27) };
            this.Controls.Add(txtTitle);

            Label lblC = new Label { Text = "หมวดหมู่:", Location = new Point(20, 160), Size = new Size(100, 24), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblC);
            cboCategory = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(130, 157),
                Size = new Size(370, 28)
            };
            cboCategory.Items.AddRange(new object[] {
                "แบบฟอร์มบันทึกทางการพยาบาล",
                "แบบประเมินทางการพยาบาล",
                "แนวทาง CPG / หัตถการ",
                "เอกสารและแบบฟอร์มทั่วไป"
            });
            int catIdx = cboCategory.Items.IndexOf(item.Category);
            cboCategory.SelectedIndex = catIdx >= 0 ? catIdx : 0;
            this.Controls.Add(cboCategory);

            Label lblU = new Label { Text = "ผู้แก้ไข:", Location = new Point(20, 198), Size = new Size(100, 24), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblU);
            txtUploader = new TextBox { Text = string.IsNullOrEmpty(defaultUploader) ? Environment.MachineName : defaultUploader, Location = new Point(130, 195), Size = new Size(370, 27) };
            this.Controls.Add(txtUploader);

            Button btnSave = new Button {
                Text = "💾 บันทึกการแก้ไข",
                Location = new Point(130, 250),
                Size = new Size(160, 38),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSave.Click += (s, e) => {
                if (string.IsNullOrEmpty(txtTitle.Text.Trim())) {
                    MessageBox.Show("กรุณาระบุชื่อเอกสารครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                NewOrder = (int)numOrder.Value;
                NewVersion = string.IsNullOrEmpty(txtVersion.Text.Trim()) ? "v1.0" : txtVersion.Text.Trim();
                NewTitle = txtTitle.Text.Trim();
                NewCategory = cboCategory.SelectedItem != null ? cboCategory.SelectedItem.ToString() : item.Category;
                UploaderName = txtUploader.Text.Trim();
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            Button btnCancel = new Button {
                Text = "ยกเลิก",
                Location = new Point(300, 250),
                Size = new Size(110, 38),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnCancel.Click += (s, e) => {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };
            this.Controls.Add(btnCancel);
        }
    }

    public class WardDocumentCenterDialog : Form {
        private ExpanderContext context;
        private List<WardDocItem> allDocuments = new List<WardDocItem>();
        private List<WardDocItem> filteredDocuments = new List<WardDocItem>();
        private WardDocItem selectedDoc = null;
        private bool isAdminUnlocked = false;

        // UI Controls
        private TextBox txtSearch;
        private ComboBox cboCategoryFilter;
        private Button btnRefresh;
        private Button btnSyncFromCloudTop;

        private ListView lvDocuments;
        private Label lblDocDetailTitle;
        private Label lblDocDetailMeta;
        private Button btnOpenDoc;
        private Button btnSaveAs;

        // Admin Controls
        private GroupBox grpAdmin;
        private Panel pnlAdminGate;
        private TextBox txtAdminPass;
        private Button btnUnlockAdmin;

        private Panel pnlAdminUnlocked;
        private Button btnEditDoc;
        private Button btnReplaceFile;
        private Button btnDeleteDoc;

        private Button btnChooseNewFiles;
        private Label lblNewFiles;
        private ComboBox cboNewCategory;
        private TextBox txtUploaderName;
        private Button btnUploadNew;

        private List<string> chosenNewFilePaths = new List<string>();

        public WardDocumentCenterDialog(ExpanderContext ctx) {
            context = ctx;
            InitializeUI();
            LoadDocuments();
        }

        public static string BumpVersionString(string currentVer) {
            if (string.IsNullOrEmpty(currentVer)) return "v1.0";
            string s = currentVer.Trim();
            Match m = Regex.Match(s, @"^(v?)(\d+)(?:\.(\d+))?$", RegexOptions.IgnoreCase);
            if (m.Success) {
                string prefix = !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : "v";
                int major = 1;
                int.TryParse(m.Groups[2].Value, out major);
                int minor = 0;
                if (m.Groups[3].Success) {
                    int.TryParse(m.Groups[3].Value, out minor);
                    return string.Format("{0}{1}.{2}", prefix, major, minor + 1);
                } else {
                    return string.Format("{0}{1}.1", prefix, major);
                }
            }
            return s.EndsWith(".0") ? s.Substring(0, s.Length - 2) + ".1" : s + ".1";
        }

        public static string ExtractOrGenerateVersion(string fileName, WardDocItem existingDoc) {
            if (existingDoc != null && !string.IsNullOrEmpty(existingDoc.DocVersion)) {
                return BumpVersionString(existingDoc.DocVersion);
            }
            if (!string.IsNullOrEmpty(fileName)) {
                Match m = Regex.Match(fileName, @"[_\-\s]v?(\d+\.\d+)", RegexOptions.IgnoreCase);
                if (m.Success) {
                    return "v" + m.Groups[1].Value;
                }
            }
            return "v1.0";
        }

        public int GetNextDocOrder() {
            int maxOrder = 0;
            for (int i = 0; i < allDocuments.Count; i++) {
                var doc = allDocuments[i];
                if (doc.Order <= 0) {
                    Match mNum = Regex.Match(doc.Title ?? "", @"^(\d+)[\.\-_]");
                    if (mNum.Success) {
                        int parsed;
                        if (int.TryParse(mNum.Groups[1].Value, out parsed)) doc.Order = parsed;
                    }
                    if (doc.Order <= 0) doc.Order = i + 1;
                }
                if (doc.Order > maxOrder) maxOrder = doc.Order;
            }
            return maxOrder + 1;
        }

        private string GetTemplatesDirectory() {
            string baseDir = context.AppBaseDir;
            string templatesDir = Path.Combine(baseDir, "templates");
            if (!Directory.Exists(templatesDir)) {
                try { Directory.CreateDirectory(templatesDir); } catch {}
            }
            return templatesDir;
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "📁 ศูนย์รวมเอกสารและแบบฟอร์มประจำวอร์ด - Medical Text Expander";
            this.Size = new Size(880, 720);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Segoe UI", 9.5f);

            // Header Banner
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 64;
            pnlHeader.BackColor = Color.FromArgb(16, 185, 129); // Emerald Green

            Label lblHeaderTitle = new Label();
            lblHeaderTitle.Text = "📁 ศูนย์รวมเอกสารและแบบฟอร์มประจำวอร์ด (Ward Documents & Forms)";
            lblHeaderTitle.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblHeaderTitle.ForeColor = Color.White;
            lblHeaderTitle.Location = new Point(16, 10);
            lblHeaderTitle.AutoSize = true;
            pnlHeader.Controls.Add(lblHeaderTitle);

            Label lblHeaderSub = new Label();
            lblHeaderSub.Text = "เปิดใช้งานแบบฟอร์ม บันทึก I/O และเอกสารทางการพยาบาล หรือจัดการ แก้ไขชื่อ ลบ และอัปโหลดขึ้น Cloud";
            lblHeaderSub.Font = new Font("Segoe UI", 9f);
            lblHeaderSub.ForeColor = Color.FromArgb(209, 250, 229);
            lblHeaderSub.Location = new Point(18, 36);
            lblHeaderSub.AutoSize = true;
            pnlHeader.Controls.Add(lblHeaderSub);

            this.Controls.Add(pnlHeader);

            // Filter Bar
            Panel pnlFilter = new Panel();
            pnlFilter.Location = new Point(18, 72);
            pnlFilter.Size = new Size(830, 32);

            Label lblSearchPrompt = new Label();
            lblSearchPrompt.Text = "🔍 ค้นหา:";
            lblSearchPrompt.Location = new Point(0, 6);
            lblSearchPrompt.Size = new Size(60, 22);
            lblSearchPrompt.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSearchPrompt.ForeColor = Color.FromArgb(71, 85, 105);
            pnlFilter.Controls.Add(lblSearchPrompt);

            txtSearch = new TextBox();
            txtSearch.Location = new Point(64, 3);
            txtSearch.Size = new Size(240, 27);
            txtSearch.TextChanged += (s, e) => ApplyFilter();
            pnlFilter.Controls.Add(txtSearch);

            Label lblCatPrompt = new Label();
            lblCatPrompt.Text = "หมวดหมู่:";
            lblCatPrompt.Location = new Point(318, 6);
            lblCatPrompt.Size = new Size(65, 22);
            lblCatPrompt.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblCatPrompt.ForeColor = Color.FromArgb(71, 85, 105);
            pnlFilter.Controls.Add(lblCatPrompt);

            cboCategoryFilter = new ComboBox();
            cboCategoryFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCategoryFilter.Location = new Point(386, 3);
            cboCategoryFilter.Size = new Size(240, 28);
            cboCategoryFilter.Items.AddRange(new object[] {
                "ทั้งหมด (All)",
                "แบบฟอร์มบันทึกทางการพยาบาล",
                "แบบประเมินทางการพยาบาล",
                "แนวทาง CPG / หัตถการ",
                "เอกสารและแบบฟอร์มทั่วไป"
            });
            cboCategoryFilter.SelectedIndex = 0;
            cboCategoryFilter.SelectedIndexChanged += (s, e) => ApplyFilter();
            pnlFilter.Controls.Add(cboCategoryFilter);

            btnRefresh = new Button();
            btnRefresh.Text = "🔄 รีเฟรช";
            btnRefresh.Location = new Point(634, 2);
            btnRefresh.Size = new Size(85, 29);
            btnRefresh.FlatStyle = FlatStyle.Flat;
            btnRefresh.Cursor = Cursors.Hand;
            btnRefresh.Click += (s, e) => LoadDocuments();
            pnlFilter.Controls.Add(btnRefresh);

            btnSyncFromCloudTop = new Button();
            btnSyncFromCloudTop.Text = "☁️ ซิงค์ Cloud";
            btnSyncFromCloudTop.Location = new Point(725, 2);
            btnSyncFromCloudTop.Size = new Size(105, 29);
            btnSyncFromCloudTop.BackColor = Color.FromArgb(238, 242, 255);
            btnSyncFromCloudTop.ForeColor = Color.FromArgb(79, 70, 229);
            btnSyncFromCloudTop.FlatStyle = FlatStyle.Flat;
            btnSyncFromCloudTop.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnSyncFromCloudTop.Cursor = Cursors.Hand;
            btnSyncFromCloudTop.Click += (s, e) => SyncDocumentsFromCloudManual();
            pnlFilter.Controls.Add(btnSyncFromCloudTop);

            this.Controls.Add(pnlFilter);

            // ListView of Documents
            lvDocuments = new ListView();
            UiPerfHelper.EnableDoubleBuffering(lvDocuments);
            lvDocuments.Location = new Point(18, 110);
            lvDocuments.Size = new Size(830, 185);
            lvDocuments.View = View.Details;
            lvDocuments.FullRowSelect = true;
            lvDocuments.GridLines = true;
            lvDocuments.HideSelection = false;
            lvDocuments.MultiSelect = false;
            lvDocuments.Columns.Add("ลำดับ", 55, HorizontalAlignment.Center);
            lvDocuments.Columns.Add("ชื่อเอกสาร", 240);
            lvDocuments.Columns.Add("เวอร์ชัน", 70, HorizontalAlignment.Center);
            lvDocuments.Columns.Add("หมวดหมู่", 155);
            lvDocuments.Columns.Add("ชื่อไฟล์", 155);
            lvDocuments.Columns.Add("ขนาด", 70);
            lvDocuments.Columns.Add("อัปเดตล่าสุด", 120);
            lvDocuments.SelectedIndexChanged += (s, e) => OnListViewSelectionChanged();
            lvDocuments.DoubleClick += (s, e) => OpenSelectedDocument();
            this.Controls.Add(lvDocuments);

            // Selected Document Details & Action Bar
            Panel pnlDetails = new Panel();
            pnlDetails.Location = new Point(18, 302);
            pnlDetails.Size = new Size(830, 56);
            pnlDetails.BackColor = Color.FromArgb(241, 245, 249);
            pnlDetails.BorderStyle = BorderStyle.FixedSingle;

            lblDocDetailTitle = new Label();
            lblDocDetailTitle.Text = "📄 เอกสารที่เลือก: (ยังไม่ได้เลือก)";
            lblDocDetailTitle.Location = new Point(12, 8);
            lblDocDetailTitle.Size = new Size(520, 20);
            lblDocDetailTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblDocDetailTitle.ForeColor = Color.FromArgb(15, 23, 42);
            pnlDetails.Controls.Add(lblDocDetailTitle);

            lblDocDetailMeta = new Label();
            lblDocDetailMeta.Text = "คลิกเลือกเอกสารในตารางด้านบนเพื่อเปิดใช้งาน บันทึกสำเนา แก้ไข หรือลบ";
            lblDocDetailMeta.Location = new Point(12, 30);
            lblDocDetailMeta.Size = new Size(520, 18);
            lblDocDetailMeta.Font = new Font("Segoe UI", 8.5f);
            lblDocDetailMeta.ForeColor = Color.FromArgb(100, 116, 139);
            pnlDetails.Controls.Add(lblDocDetailMeta);

            btnOpenDoc = new Button();
            btnOpenDoc.Text = "📂 เปิดใช้งานทันที";
            btnOpenDoc.Location = new Point(540, 9);
            btnOpenDoc.Size = new Size(140, 36);
            btnOpenDoc.BackColor = Color.FromArgb(16, 185, 129);
            btnOpenDoc.ForeColor = Color.White;
            btnOpenDoc.FlatStyle = FlatStyle.Flat;
            btnOpenDoc.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnOpenDoc.Cursor = Cursors.Hand;
            btnOpenDoc.Enabled = false;
            btnOpenDoc.Click += (s, e) => OpenSelectedDocument();
            pnlDetails.Controls.Add(btnOpenDoc);

            btnSaveAs = new Button();
            btnSaveAs.Text = "💾 บันทึกสำเนา";
            btnSaveAs.Location = new Point(688, 9);
            btnSaveAs.Size = new Size(130, 36);
            btnSaveAs.BackColor = Color.White;
            btnSaveAs.ForeColor = Color.FromArgb(51, 65, 85);
            btnSaveAs.FlatStyle = FlatStyle.Flat;
            btnSaveAs.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnSaveAs.Cursor = Cursors.Hand;
            btnSaveAs.Enabled = false;
            btnSaveAs.Click += (s, e) => SaveCopyAs();
            pnlDetails.Controls.Add(btnSaveAs);

            this.Controls.Add(pnlDetails);

            // Card: Admin Management Section
            grpAdmin = new GroupBox();
            grpAdmin.Text = " 🔒 สำหรับ Admin / หัวหน้าเวร: จัดการ แก้ไขชื่อ ลบ และอัปโหลดเอกสารใหม่ ";
            grpAdmin.Location = new Point(18, 366);
            grpAdmin.Size = new Size(830, 254);
            grpAdmin.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            grpAdmin.ForeColor = Color.FromArgb(79, 70, 229);

            // Admin Gate Panel (Locked)
            pnlAdminGate = new Panel();
            pnlAdminGate.Location = new Point(14, 25);
            pnlAdminGate.Size = new Size(802, 218);

            Label lblGateDesc = new Label();
            lblGateDesc.Text = "กรุณาใส่รหัสผ่านผู้ดูแลระบบ เพื่อแก้ไขชื่อ, หมวดหมู่, ลบเอกสาร หรืออัปโหลดไฟล์ใหม่ขึ้น Cloud:";
            lblGateDesc.Location = new Point(6, 25);
            lblGateDesc.Size = new Size(780, 24);
            lblGateDesc.Font = new Font("Segoe UI", 9.5f);
            lblGateDesc.ForeColor = Color.FromArgb(51, 65, 85);
            pnlAdminGate.Controls.Add(lblGateDesc);

            txtAdminPass = new TextBox();
            txtAdminPass.Location = new Point(10, 60);
            txtAdminPass.Size = new Size(240, 27);
            txtAdminPass.PasswordChar = '*';
            txtAdminPass.Font = new Font("Segoe UI", 10f);
            txtAdminPass.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) UnlockAdmin(); };
            pnlAdminGate.Controls.Add(txtAdminPass);

            btnUnlockAdmin = new Button();
            btnUnlockAdmin.Text = "🔓 ปลดล็อกสิทธิ์ Admin";
            btnUnlockAdmin.Location = new Point(260, 58);
            btnUnlockAdmin.Size = new Size(180, 31);
            btnUnlockAdmin.BackColor = Color.FromArgb(79, 70, 229);
            btnUnlockAdmin.ForeColor = Color.White;
            btnUnlockAdmin.FlatStyle = FlatStyle.Flat;
            btnUnlockAdmin.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnUnlockAdmin.Cursor = Cursors.Hand;
            btnUnlockAdmin.Click += (s, e) => UnlockAdmin();
            pnlAdminGate.Controls.Add(btnUnlockAdmin);

            grpAdmin.Controls.Add(pnlAdminGate);

            // Admin Unlocked Panel
            pnlAdminUnlocked = new Panel();
            pnlAdminUnlocked.Location = new Point(14, 25);
            pnlAdminUnlocked.Size = new Size(802, 218);
            pnlAdminUnlocked.Visible = false;

            Label lblAdminBadge = new Label();
            lblAdminBadge.Text = "✅ ได้รับสิทธิ์ผู้ดูแลระบบเรียบร้อย (Admin Mode) - สามารถจัดการเอกสารได้ทันที";
            lblAdminBadge.Location = new Point(8, 4);
            lblAdminBadge.Size = new Size(780, 22);
            lblAdminBadge.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblAdminBadge.ForeColor = Color.FromArgb(16, 185, 129);
            pnlAdminUnlocked.Controls.Add(lblAdminBadge);

            // Row 1: Manage Selected Document Buttons
            Panel pnlSelectedActions = new Panel();
            pnlSelectedActions.Location = new Point(6, 28);
            pnlSelectedActions.Size = new Size(790, 48);
            pnlSelectedActions.BackColor = Color.FromArgb(243, 244, 246);
            pnlSelectedActions.BorderStyle = BorderStyle.FixedSingle;

            Label lblSelActPrompt = new Label();
            lblSelActPrompt.Text = "จัดการเอกสารที่เลือก:";
            lblSelActPrompt.Location = new Point(10, 14);
            lblSelActPrompt.Size = new Size(150, 22);
            lblSelActPrompt.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSelActPrompt.ForeColor = Color.FromArgb(30, 41, 59);
            pnlSelectedActions.Controls.Add(lblSelActPrompt);

            btnEditDoc = new Button();
            btnEditDoc.Text = "✏️ แก้ไขชื่อ & หมวดหมู่";
            btnEditDoc.Location = new Point(170, 8);
            btnEditDoc.Size = new Size(185, 32);
            btnEditDoc.BackColor = Color.FromArgb(37, 99, 235); // Blue
            btnEditDoc.ForeColor = Color.White;
            btnEditDoc.FlatStyle = FlatStyle.Flat;
            btnEditDoc.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnEditDoc.Cursor = Cursors.Hand;
            btnEditDoc.Enabled = false;
            btnEditDoc.Click += (s, e) => EditSelectedDocument();
            pnlSelectedActions.Controls.Add(btnEditDoc);

            btnReplaceFile = new Button();
            btnReplaceFile.Text = "🔄 เปลี่ยน/แทนที่ไฟล์เดิม";
            btnReplaceFile.Location = new Point(365, 8);
            btnReplaceFile.Size = new Size(185, 32);
            btnReplaceFile.BackColor = Color.FromArgb(217, 119, 6); // Amber
            btnReplaceFile.ForeColor = Color.White;
            btnReplaceFile.FlatStyle = FlatStyle.Flat;
            btnReplaceFile.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnReplaceFile.Cursor = Cursors.Hand;
            btnReplaceFile.Enabled = false;
            btnReplaceFile.Click += (s, e) => ReplaceSelectedDocumentFile();
            pnlSelectedActions.Controls.Add(btnReplaceFile);

            btnDeleteDoc = new Button();
            btnDeleteDoc.Text = "🗑️ ลบเอกสารออกจากระบบ";
            btnDeleteDoc.Location = new Point(560, 8);
            btnDeleteDoc.Size = new Size(215, 32);
            btnDeleteDoc.BackColor = Color.FromArgb(220, 38, 38); // Red
            btnDeleteDoc.ForeColor = Color.White;
            btnDeleteDoc.FlatStyle = FlatStyle.Flat;
            btnDeleteDoc.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnDeleteDoc.Cursor = Cursors.Hand;
            btnDeleteDoc.Enabled = false;
            btnDeleteDoc.Click += (s, e) => DeleteSelectedDocument();
            pnlSelectedActions.Controls.Add(btnDeleteDoc);

            pnlAdminUnlocked.Controls.Add(pnlSelectedActions);

            // Row 2: Upload New Documents Section
            Label lblUploadHeader = new Label();
            lblUploadHeader.Text = "➕ อัปโหลดเอกสารใหม่ขึ้น Cloud:";
            lblUploadHeader.Location = new Point(8, 84);
            lblUploadHeader.Size = new Size(250, 20);
            lblUploadHeader.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblUploadHeader.ForeColor = Color.FromArgb(13, 148, 136);
            pnlAdminUnlocked.Controls.Add(lblUploadHeader);

            btnChooseNewFiles = new Button();
            btnChooseNewFiles.Text = "📂 เลือกไฟล์ใหม่ (.xlsx, .docx, .pdf)...";
            btnChooseNewFiles.Location = new Point(8, 108);
            btnChooseNewFiles.Size = new Size(270, 32);
            btnChooseNewFiles.BackColor = Color.FromArgb(240, 253, 244);
            btnChooseNewFiles.ForeColor = Color.FromArgb(22, 101, 52);
            btnChooseNewFiles.FlatStyle = FlatStyle.Flat;
            btnChooseNewFiles.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnChooseNewFiles.Cursor = Cursors.Hand;
            btnChooseNewFiles.Click += (s, e) => ChooseNewFiles();
            pnlAdminUnlocked.Controls.Add(btnChooseNewFiles);

            lblNewFiles = new Label();
            lblNewFiles.Text = "(ยังไม่ได้เลือกไฟล์ใหม่)";
            lblNewFiles.Location = new Point(290, 114);
            lblNewFiles.Size = new Size(495, 22);
            lblNewFiles.Font = new Font("Segoe UI", 9f);
            lblNewFiles.ForeColor = Color.FromArgb(100, 116, 139);
            pnlAdminUnlocked.Controls.Add(lblNewFiles);

            Label lblNewCat = new Label();
            lblNewCat.Text = "หมวดหมู่เริ่มต้น:";
            lblNewCat.Location = new Point(8, 149);
            lblNewCat.Size = new Size(110, 22);
            lblNewCat.Font = new Font("Segoe UI", 9f);
            lblNewCat.ForeColor = Color.FromArgb(51, 65, 85);
            pnlAdminUnlocked.Controls.Add(lblNewCat);

            cboNewCategory = new ComboBox();
            cboNewCategory.DropDownStyle = ComboBoxStyle.DropDownList;
            cboNewCategory.Items.AddRange(new object[] {
                "แบบฟอร์มบันทึกทางการพยาบาล",
                "แบบประเมินทางการพยาบาล",
                "แนวทาง CPG / หัตถการ",
                "เอกสารและแบบฟอร์มทั่วไป"
            });
            cboNewCategory.SelectedIndex = 0;
            cboNewCategory.Location = new Point(122, 146);
            cboNewCategory.Size = new Size(230, 28);
            pnlAdminUnlocked.Controls.Add(cboNewCategory);

            Label lblUploader = new Label();
            lblUploader.Text = "ชื่อผู้แก้ไข/หัวหน้าเวร:";
            lblUploader.Location = new Point(365, 149);
            lblUploader.Size = new Size(140, 22);
            lblUploader.Font = new Font("Segoe UI", 9f);
            lblUploader.ForeColor = Color.FromArgb(51, 65, 85);
            pnlAdminUnlocked.Controls.Add(lblUploader);

            txtUploaderName = new TextBox();
            txtUploaderName.Location = new Point(510, 146);
            txtUploaderName.Size = new Size(270, 27);
            txtUploaderName.Text = Environment.MachineName;
            pnlAdminUnlocked.Controls.Add(txtUploaderName);

            btnUploadNew = new Button();
            btnUploadNew.Text = "☁️ บันทึกและอัปโหลดเอกสารใหม่สู่ Cloud";
            btnUploadNew.Location = new Point(8, 180);
            btnUploadNew.Size = new Size(344, 34);
            btnUploadNew.BackColor = Color.FromArgb(13, 148, 136); // Teal
            btnUploadNew.ForeColor = Color.White;
            btnUploadNew.FlatStyle = FlatStyle.Flat;
            btnUploadNew.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnUploadNew.Cursor = Cursors.Hand;
            btnUploadNew.Enabled = false;
            btnUploadNew.Click += (s, e) => UploadNewDocuments();
            pnlAdminUnlocked.Controls.Add(btnUploadNew);

            grpAdmin.Controls.Add(pnlAdminUnlocked);
            this.Controls.Add(grpAdmin);

            // Bottom Close Button
            Button btnClose = new Button();
            btnClose.Text = "ปิดหน้าต่าง";
            btnClose.Location = new Point(375, 630);
            btnClose.Size = new Size(130, 36);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);
        }

        private void UnlockAdmin() {
            string pass = (txtAdminPass.Text ?? "").Trim();
            if (context != null && context.VerifyAdminPassword(pass)) {
                isAdminUnlocked = true;
                pnlAdminGate.Visible = false;
                pnlAdminUnlocked.Visible = true;
                txtAdminPass.Text = "";
                UpdateSelectedDocUI();
            } else {
                MessageBox.Show("รหัสผ่านผู้ดูแลระบบไม่ถูกต้อง กรุณาลองใหม่อีกครั้ง", "รหัสผ่านไม่ถูกต้อง", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtAdminPass.Focus();
                txtAdminPass.SelectAll();
            }
        }

        private void OnListViewSelectionChanged() {
            if (lvDocuments.SelectedItems.Count > 0) {
                selectedDoc = (WardDocItem)lvDocuments.SelectedItems[0].Tag;
            } else {
                selectedDoc = null;
            }
            UpdateSelectedDocUI();
        }

        private void UpdateSelectedDocUI() {
            if (selectedDoc != null) {
                string verStr = string.IsNullOrEmpty(selectedDoc.DocVersion) ? "v1.0" : selectedDoc.DocVersion;
                lblDocDetailTitle.Text = string.Format("📄 #{0} {1} ({2})",
                    selectedDoc.Order, selectedDoc.Title ?? selectedDoc.FileName, verStr);
                string status = selectedDoc.ExistsLocally ? "พร้อมใช้งานในเครื่อง" : "อยู่บน Cloud (คลิกเพื่อโหลด)";
                lblDocDetailMeta.Text = string.Format("ลำดับ: #{0} | เวอร์ชัน: {1} | ไฟล์: {2} | หมวดหมู่: {3} | ขนาด: {4:N1} KB | สถานะ: {5}",
                    selectedDoc.Order, verStr, selectedDoc.FileName, selectedDoc.Category, selectedDoc.Size / 1024.0, status);

                btnOpenDoc.Enabled = true;
                btnSaveAs.Enabled = true;
                btnEditDoc.Enabled = isAdminUnlocked;
                btnReplaceFile.Enabled = isAdminUnlocked;
                btnDeleteDoc.Enabled = isAdminUnlocked;
            } else {
                lblDocDetailTitle.Text = "📄 เอกสารที่เลือก: (ยังไม่ได้เลือกเอกสาร)";
                lblDocDetailMeta.Text = "คลิกเลือกเอกสารในตารางด้านบนเพื่อเปิดใช้งาน บันทึกสำเนา แก้ไข หรือลบ";
                btnOpenDoc.Enabled = false;
                btnSaveAs.Enabled = false;
                btnEditDoc.Enabled = false;
                btnReplaceFile.Enabled = false;
                btnDeleteDoc.Enabled = false;
            }
        }

        private void LoadDocuments() {
            allDocuments.Clear();
            string templatesDir = GetTemplatesDirectory();
            string catalogPath = Path.Combine(templatesDir, "catalog.json");

            // 1. Try reading catalog.json
            if (File.Exists(catalogPath)) {
                try {
                    string json = File.ReadAllText(catalogPath, Encoding.UTF8);
                    allDocuments = ParseDocumentsCatalog(json);
                } catch (Exception ex) {
                    Debug.WriteLine("Read catalog.json error: " + ex.Message);
                }
            }

            // 2. Scan physical files in templates directory
            if (Directory.Exists(templatesDir)) {
                var files = Directory.GetFiles(templatesDir, "*.*");
                foreach (var f in files) {
                    FileInfo fi = new FileInfo(f);
                    string ext = fi.Extension.ToLower();
                    if (ext == ".json") continue;
                    if (ext == ".xlsx" || ext == ".xls" || ext == ".docx" || ext == ".doc" || ext == ".pdf" || ext == ".txt" || ext == ".csv" || ext == ".html" || ext == ".htm") {
                        var existing = allDocuments.Find(d => d.FileName.Equals(fi.Name, StringComparison.OrdinalIgnoreCase));
                        if (existing != null) {
                            existing.LocalPath = f;
                            if (existing.Size <= 0) existing.Size = fi.Length;
                        } else {
                            var item = new WardDocItem();
                            item.Id = "doc_local_" + Math.Abs(fi.Name.GetHashCode());
                            item.Order = GetNextDocOrder();
                            item.DocVersion = ExtractOrGenerateVersion(fi.Name, null);
                            item.FileName = fi.Name;
                            item.DownloadName = fi.Name;
                            item.Title = Path.GetFileNameWithoutExtension(fi.Name);
                            item.Category = GetDefaultCategoryForFile(fi.Name);
                            item.FileType = ext.TrimStart('.');
                            item.Size = fi.Length;
                            item.UpdatedAt = fi.LastWriteTimeUtc.ToString("o");
                            item.UpdatedBy = "Local";
                            item.LocalPath = f;
                            allDocuments.Add(item);
                        }
                    }
                }
            }

            // Also check root IO template
            string rootIo = Path.Combine(context.AppBaseDir, "แบบฟอร์ม IO.xlsx");
            if (File.Exists(rootIo) && !allDocuments.Exists(d => d.FileName.Equals("แบบฟอร์ม IO.xlsx", StringComparison.OrdinalIgnoreCase))) {
                FileInfo fi = new FileInfo(rootIo);
                var item = new WardDocItem();
                item.Id = "doc_root_io";
                item.Order = GetNextDocOrder();
                item.DocVersion = "v1.0";
                item.FileName = "แบบฟอร์ม IO.xlsx";
                item.DownloadName = "แบบฟอร์ม IO.xlsx";
                item.Title = "แบบฟอร์มบันทึก I/O ประจำวอร์ด";
                item.Category = "แบบฟอร์มบันทึกทางการพยาบาล";
                item.FileType = "xlsx";
                item.Size = fi.Length;
                item.UpdatedAt = fi.LastWriteTimeUtc.ToString("o");
                item.UpdatedBy = "Local";
                item.LocalPath = rootIo;
                allDocuments.Add(item);
            }

            // Sort by Order ascending
            allDocuments.Sort((a, b) => {
                int cmp = a.Order.CompareTo(b.Order);
                return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
            });

            // Save refreshed catalog locally
            SaveCatalogLocally();
            ApplyFilter();
        }

        private static string GetDefaultCategoryForFile(string fn) {
            string l = (fn ?? "").ToLower();
            if (l.Contains("io") || l.Contains("i_o") || l.Contains("บันทึก") || l.Contains("record"))
                return "แบบฟอร์มบันทึกทางการพยาบาล";
            if (l.Contains("ประเมิน") || l.Contains("assessment") || l.Contains("score") || l.Contains("mews"))
                return "แบบประเมินทางการพยาบาล";
            if (l.Contains("cpg") || l.Contains("guideline") || l.Contains("แนวทาง") || l.Contains("flow"))
                return "แนวทาง CPG / หัตถการ";
            return "เอกสารและแบบฟอร์มทั่วไป";
        }

        private void ApplyFilter() {
            string q = (txtSearch.Text ?? "").Trim().ToLower();
            string cat = cboCategoryFilter.SelectedItem != null ? cboCategoryFilter.SelectedItem.ToString() : "ทั้งหมด (All)";

            lvDocuments.BeginUpdate();
            lvDocuments.Items.Clear();
            filteredDocuments.Clear();

            foreach (var doc in allDocuments) {
                if (cat != "ทั้งหมด (All)" && !doc.Category.Equals(cat, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }
                if (!string.IsNullOrEmpty(q)) {
                    bool mTitle = (doc.Title ?? "").ToLower().Contains(q);
                    bool mFile = (doc.FileName ?? "").ToLower().Contains(q);
                    bool mCat = (doc.Category ?? "").ToLower().Contains(q);
                    if (!mTitle && !mFile && !mCat) continue;
                }

                filteredDocuments.Add(doc);

                ListViewItem lvi = new ListViewItem(doc.Order > 0 ? doc.Order.ToString() : "-");
                lvi.SubItems.Add(doc.Title ?? doc.FileName);
                lvi.SubItems.Add(string.IsNullOrEmpty(doc.DocVersion) ? "v1.0" : doc.DocVersion);
                lvi.SubItems.Add(doc.Category ?? "ทั่วไป");
                lvi.SubItems.Add(doc.FileName ?? "");
                lvi.SubItems.Add(string.Format("{0:N1} KB", doc.Size / 1024.0));

                DateTime dt;
                string timeStr = DateTime.TryParse(doc.UpdatedAt, out dt) ? dt.ToLocalTime().ToString("d/M/yyyy HH:mm") : "-";
                lvi.SubItems.Add(timeStr);

                lvi.Tag = doc;

                if (doc.ExistsLocally) {
                    lvi.ForeColor = Color.FromArgb(15, 23, 42);
                } else {
                    lvi.ForeColor = Color.FromArgb(100, 116, 139); // Cloud only
                }

                lvDocuments.Items.Add(lvi);
            }

            lvDocuments.EndUpdate();

            if (lvDocuments.Items.Count > 0) {
                int reselectIdx = 0;
                if (selectedDoc != null) {
                    for (int i = 0; i < lvDocuments.Items.Count; i++) {
                        if (((WardDocItem)lvDocuments.Items[i].Tag).FileName == selectedDoc.FileName) {
                            reselectIdx = i;
                            break;
                        }
                    }
                }
                lvDocuments.Items[reselectIdx].Selected = true;
            } else {
                selectedDoc = null;
                UpdateSelectedDocUI();
            }
        }

        private void EditSelectedDocument() {
            if (selectedDoc == null) {
                MessageBox.Show("กรุณาเลือกเอกสารที่ต้องการแก้ไขก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string defaultUploader = (txtUploaderName.Text ?? "").Trim();
            using (var dlg = new EditWardDocDialog(selectedDoc, defaultUploader)) {
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    string oldTitle = selectedDoc.Title;
                    string oldVer = selectedDoc.DocVersion;
                    int oldOrd = selectedDoc.Order;

                    selectedDoc.Order = dlg.NewOrder;
                    selectedDoc.DocVersion = dlg.NewVersion;
                    selectedDoc.Title = dlg.NewTitle;
                    selectedDoc.Category = dlg.NewCategory;
                    selectedDoc.UpdatedAt = DateTime.UtcNow.ToString("o");
                    selectedDoc.UpdatedBy = dlg.UploaderName;

                    allDocuments.Sort((a, b) => {
                        int cmp = a.Order.CompareTo(b.Order);
                        return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
                    });
                    EnsureAllDocsHaveBase64();
                    SaveCatalogLocally();

                    if (context.GetSupabaseEnabled()) {
                        try {
                            var client = new SupabaseSyncClient(context.GetSupabaseUrl(), context.GetSupabaseKey(), context.TotalBeds);
                            string payload = SerializeDocumentsCatalog(allDocuments);
                            bool ok = client.SaveRow100DocsJson(payload, dlg.UploaderName);
                            if (ok) {
                                client.SaveHistory(100, "แก้ไขเอกสาร: #" + selectedDoc.Order + " " + selectedDoc.Title + " (" + selectedDoc.DocVersion + ")", "เดิม: #" + oldOrd + " " + oldTitle + " (" + oldVer + ") โดย " + dlg.UploaderName);
                            }
                        } catch (Exception ex) {
                            Debug.WriteLine("Edit doc cloud save error: " + ex.Message);
                        }
                    }

                    ApplyFilter();
                    MessageBox.Show("✅ บันทึกการแก้ไขข้อมูลและเวอร์ชันเอกสารเรียบร้อยแล้ว!", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private static readonly HashSet<string> AllowedDocExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            ".xlsx", ".xls", ".docx", ".doc", ".pdf", ".txt", ".csv", ".png", ".jpg", ".jpeg", ".html", ".htm"
        };

        private static string GetSafeDocPath(string templatesDir, string rawFileName) {
            if (string.IsNullOrEmpty(templatesDir) || string.IsNullOrEmpty(rawFileName)) return null;
            string safeName = Path.GetFileName(rawFileName.Trim());
            if (string.IsNullOrEmpty(safeName) || safeName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string ext = Path.GetExtension(safeName);
            if (string.IsNullOrEmpty(ext) || !AllowedDocExtensions.Contains(ext)) return null;
            try {
                string fullDir = Path.GetFullPath(templatesDir);
                if (!fullDir.EndsWith(Path.DirectorySeparatorChar.ToString())) {
                    fullDir += Path.DirectorySeparatorChar;
                }
                string fullDest = Path.GetFullPath(Path.Combine(fullDir, safeName));
                if (!fullDest.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase)) return null;
                return fullDest;
            } catch {
                return null;
            }
        }

        private void EnsureAllDocsHaveBase64() {
            string templatesDir = GetTemplatesDirectory();
            foreach (var doc in allDocuments) {
                if (doc == null || !string.IsNullOrEmpty(doc.Base64)) continue;
                try {
                    string path = doc.LocalPath;
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) {
                        path = GetSafeDocPath(templatesDir, doc.FileName);
                    }
                    if (!string.IsNullOrEmpty(path) && File.Exists(path)) {
                        byte[] bytes = File.ReadAllBytes(path);
                        doc.Base64 = Convert.ToBase64String(bytes);
                        doc.Size = bytes.Length;
                        doc.LocalPath = path;
                    }
                } catch {}
            }
        }

        private void ReplaceSelectedDocumentFile() {
            if (selectedDoc == null) {
                MessageBox.Show("กรุณาเลือกเอกสารที่ต้องการเปลี่ยนไฟล์ก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (OpenFileDialog ofd = new OpenFileDialog()) {
                ofd.Filter = "Ward Documents (*.xlsx;*.xls;*.docx;*.doc;*.pdf;*.txt;*.csv;*.html;*.htm;*.png;*.jpg;*.jpeg)|*.xlsx;*.xls;*.docx;*.doc;*.pdf;*.txt;*.csv;*.html;*.htm;*.png;*.jpg;*.jpeg|All Files (*.*)|*.*";
                ofd.Title = "เลือกไฟล์ใหม่ที่จะนำมาแทนที่เอกสาร: " + selectedDoc.Title;
                if (ofd.ShowDialog(this) == DialogResult.OK) {
                    try {
                        FileInfo fi = new FileInfo(ofd.FileName);
                        string templatesDir = GetTemplatesDirectory();
                        string dest = GetSafeDocPath(templatesDir, fi.Name);
                        if (string.IsNullOrEmpty(dest)) {
                            MessageBox.Show("ชนิดไฟล์ไม่ได้รับอนุญาต (รองรับ .xlsx, .xls, .docx, .doc, .pdf, .txt, .csv, .html, .htm, .png, .jpg, .jpeg เท่านั้น)", "ไฟล์ไม่รองรับ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }

                        byte[] bytes = File.ReadAllBytes(ofd.FileName);
                        File.WriteAllBytes(dest, bytes);

                        string uploader = (txtUploaderName.Text ?? "").Trim();
                        if (string.IsNullOrEmpty(uploader)) uploader = Environment.MachineName;

                        string safeName = Path.GetFileName(dest);
                        selectedDoc.DocVersion = BumpVersionString(selectedDoc.DocVersion);
                        selectedDoc.FileName = safeName;
                        selectedDoc.DownloadName = safeName;
                        selectedDoc.FileType = fi.Extension.TrimStart('.').ToLower();
                        selectedDoc.Size = bytes.Length;
                        selectedDoc.Base64 = Convert.ToBase64String(bytes);
                        selectedDoc.UpdatedAt = DateTime.UtcNow.ToString("o");
                        selectedDoc.UpdatedBy = uploader;
                        selectedDoc.LocalPath = dest;

                        EnsureAllDocsHaveBase64();
                        SaveCatalogLocally();

                        if (context.GetSupabaseEnabled()) {
                            try {
                                var client = new SupabaseSyncClient(context.GetSupabaseUrl(), context.GetSupabaseKey(), context.TotalBeds);
                                string payload = SerializeDocumentsCatalog(allDocuments);
                                bool ok = client.SaveRow100DocsJson(payload, uploader);
                                if (ok) {
                                    client.SaveHistory(100, "แทนที่ไฟล์เอกสาร (" + selectedDoc.DocVersion + "): " + selectedDoc.Title, "ไฟล์ใหม่: " + safeName + " โดย " + uploader);
                                }
                            } catch (Exception ex) {
                                Debug.WriteLine("Replace file cloud save error: " + ex.Message);
                            }
                        }

                        ApplyFilter();
                        MessageBox.Show("✅ อัปเดตและแทนที่ไฟล์เอกสารเรียบร้อยแล้ว!", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    } catch (Exception ex) {
                        MessageBox.Show("เกิดข้อผิดพลาดในการเปลี่ยนไฟล์: " + ex.Message, "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void DeleteSelectedDocument() {
            if (selectedDoc == null) {
                MessageBox.Show("กรุณาเลือกเอกสารที่ต้องการลบก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string msg = string.Format("คุณแน่ใจหรือไม่ว่าต้องการลบเอกสารนี้ออกจากระบบและ Cloud?\n\n" +
                                       "• ชื่อเอกสาร: {0}\n" +
                                       "• ชื่อไฟล์: {1}\n" +
                                       "• หมวดหมู่: {2}\n\n" +
                                       "* คำเตือน: ไฟล์ในเครื่องและบน Cloud จะถูกลบออกทันที",
                                       selectedDoc.Title, selectedDoc.FileName, selectedDoc.Category);

            var dr = MessageBox.Show(msg, "ยืนยันการลบเอกสาร", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (dr != DialogResult.Yes) return;

            string delTitle = selectedDoc.Title;
            string delFile = selectedDoc.FileName;
            string uploader = (txtUploaderName.Text ?? "").Trim();
            if (string.IsNullOrEmpty(uploader)) uploader = Environment.MachineName;

            // Delete physical local file safely within templatesDir
            try {
                string safeLocal = GetSafeDocPath(GetTemplatesDirectory(), delFile);
                if (!string.IsNullOrEmpty(safeLocal) && File.Exists(safeLocal)) {
                    File.Delete(safeLocal);
                }
            } catch (Exception ex) {
                Debug.WriteLine("Delete physical file error: " + ex.Message);
            }

            allDocuments.Remove(selectedDoc);
            selectedDoc = null;

            EnsureAllDocsHaveBase64();
            SaveCatalogLocally();

            if (context.GetSupabaseEnabled()) {
                try {
                    var client = new SupabaseSyncClient(context.GetSupabaseUrl(), context.GetSupabaseKey(), context.TotalBeds);
                    string payload = SerializeDocumentsCatalog(allDocuments);
                    bool ok = client.SaveRow100DocsJson(payload, uploader);
                    if (ok) {
                        client.SaveHistory(100, "ลบเอกสารวอร์ด: " + delTitle, "ไฟล์: " + delFile + " โดย " + uploader);
                    }
                } catch (Exception ex) {
                    Debug.WriteLine("Delete doc cloud save error: " + ex.Message);
                }
            }

            ApplyFilter();
            MessageBox.Show(string.Format("🗑️ ลบเอกสาร [{0}] ออกจากระบบเรียบร้อยแล้ว", delTitle), "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ChooseNewFiles() {
            using (OpenFileDialog ofd = new OpenFileDialog()) {
                ofd.Filter = "Ward Documents (*.xlsx;*.xls;*.docx;*.doc;*.pdf;*.txt;*.csv;*.html;*.htm;*.png;*.jpg;*.jpeg)|*.xlsx;*.xls;*.docx;*.doc;*.pdf;*.txt;*.csv;*.html;*.htm;*.png;*.jpg;*.jpeg|All Files (*.*)|*.*";
                ofd.Title = "เลือกไฟล์เอกสารหรือแบบฟอร์มประจำวอร์ด (เลือกได้หลายไฟล์พร้อมกัน)";
                ofd.Multiselect = true;
                if (ofd.ShowDialog(this) == DialogResult.OK) {
                    chosenNewFilePaths.Clear();
                    chosenNewFilePaths.AddRange(ofd.FileNames);
                    if (chosenNewFilePaths.Count == 1) {
                        FileInfo fi = new FileInfo(chosenNewFilePaths[0]);
                        lblNewFiles.Text = fi.Name + string.Format(" ({0:N1} KB)", fi.Length / 1024.0);
                    } else {
                        lblNewFiles.Text = string.Format("เลือก {0} ไฟล์พร้อมกันสำหรับอัปโหลด", chosenNewFilePaths.Count);
                    }
                    lblNewFiles.ForeColor = Color.DarkGreen;
                    btnUploadNew.Enabled = true;
                }
            }
        }

        private void UploadNewDocuments() {
            if (chosenNewFilePaths == null || chosenNewFilePaths.Count == 0) {
                MessageBox.Show("กรุณาเลือกไฟล์เอกสารก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            btnUploadNew.Enabled = false;
            btnUploadNew.Text = "กำลังอัปโหลด...";

            try {
                string templatesDir = GetTemplatesDirectory();
                string category = cboNewCategory.SelectedItem != null ? cboNewCategory.SelectedItem.ToString() : "แบบฟอร์มบันทึกทางการพยาบาล";
                string uploader = txtUploaderName.Text.Trim();
                if (string.IsNullOrEmpty(uploader)) uploader = Environment.MachineName;

                int nextOrder = GetNextDocOrder();
                List<string> processedTitles = new List<string>();
                List<string> skippedUnsupported = new List<string>();

                for (int i = 0; i < chosenNewFilePaths.Count; i++) {
                    string filePath = chosenNewFilePaths[i];
                    if (!File.Exists(filePath)) continue;

                    FileInfo fi = new FileInfo(filePath);
                    string destFile = GetSafeDocPath(templatesDir, fi.Name);
                    if (string.IsNullOrEmpty(destFile)) {
                        skippedUnsupported.Add(fi.Name);
                        continue;
                    }

                    byte[] fileBytes = File.ReadAllBytes(filePath);
                    string safeName = Path.GetFileName(destFile);
                    string itemTitle = Path.GetFileNameWithoutExtension(safeName);

                    File.WriteAllBytes(destFile, fileBytes);

                    if (safeName.IndexOf("IO", StringComparison.OrdinalIgnoreCase) >= 0 &&
                        (fi.Extension.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) || fi.Extension.Equals(".xls", StringComparison.OrdinalIgnoreCase))) {
                        try {
                            File.WriteAllBytes(Path.Combine(templatesDir, "แบบฟอร์ม_IO.xlsx"), fileBytes);
                            File.WriteAllBytes(Path.Combine(templatesDir, "IO_Template.xlsx"), fileBytes);
                        } catch {}
                    }

                    string b64 = Convert.ToBase64String(fileBytes);
                    string ext = fi.Extension.TrimStart('.').ToLower();
                    string nowIso = DateTime.UtcNow.ToString("o");

                    var existing = allDocuments.Find(d => d.FileName.Equals(safeName, StringComparison.OrdinalIgnoreCase));
                    if (existing != null) {
                        existing.Title = itemTitle;
                        existing.Category = category;
                        existing.Size = fileBytes.Length;
                        existing.FileType = ext;
                        existing.Base64 = b64;
                        existing.UpdatedAt = nowIso;
                        existing.UpdatedBy = uploader;
                        existing.LocalPath = destFile;
                        existing.DocVersion = BumpVersionString(existing.DocVersion);
                        if (existing.Order <= 0) existing.Order = nextOrder++;
                    } else {
                        var newDoc = new WardDocItem();
                        newDoc.Id = "doc_" + DateTime.UtcNow.Ticks + "_" + i;
                        newDoc.Order = nextOrder++;
                        newDoc.DocVersion = ExtractOrGenerateVersion(safeName, null);
                        newDoc.Title = itemTitle;
                        newDoc.Category = category;
                        newDoc.FileName = safeName;
                        newDoc.DownloadName = safeName;
                        newDoc.FileType = ext;
                        newDoc.Size = fileBytes.Length;
                        newDoc.Base64 = b64;
                        newDoc.UpdatedAt = nowIso;
                        newDoc.UpdatedBy = uploader;
                        newDoc.LocalPath = destFile;
                        allDocuments.Add(newDoc);
                    }

                    processedTitles.Add(string.Format("#{0} {1} ({2})",
                        existing != null ? existing.Order : (nextOrder - 1),
                        itemTitle,
                        existing != null ? existing.DocVersion : (allDocuments[allDocuments.Count - 1].DocVersion)));
                }

                if (processedTitles.Count == 0) {
                    btnUploadNew.Enabled = true;
                    btnUploadNew.Text = "☁️ บันทึกและอัปโหลดเอกสารใหม่สู่ Cloud";
                    MessageBox.Show("ไม่มีไฟล์ที่รองรับสำหรับอัปโหลด (อนุญาตเฉพาะ .xlsx, .xls, .docx, .doc, .pdf, .txt, .csv, .png, .jpg, .jpeg)", "ไฟล์ไม่รองรับ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                allDocuments.Sort((a, b) => {
                    int cmp = a.Order.CompareTo(b.Order);
                    return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
                });

                EnsureAllDocsHaveBase64();
                SaveCatalogLocally();

                bool supabaseOk = false;
                if (context.GetSupabaseEnabled()) {
                    try {
                        var client = new SupabaseSyncClient(context.GetSupabaseUrl(), context.GetSupabaseKey(), context.TotalBeds);
                        string catalogPayload = SerializeDocumentsCatalog(allDocuments);
                        supabaseOk = client.SaveRow100DocsJson(catalogPayload, uploader);
                        if (supabaseOk) {
                            string sumTitle = string.Join(", ", processedTitles);
                            client.SaveHistory(100, "อัปโหลดเอกสารวอร์ด (" + processedTitles.Count + " ไฟล์) โดย " + uploader, "รายการ: " + sumTitle);
                        }
                    } catch (Exception ex) {
                        Debug.WriteLine("Cloud upload error: " + ex.Message);
                    }
                }

                ApplyFilter();
                btnUploadNew.Text = "☁️ บันทึกและอัปโหลดเอกสารใหม่สู่ Cloud";
                btnUploadNew.Enabled = false;
                lblNewFiles.Text = "(อัปโหลดเรียบร้อยแล้ว)";
                chosenNewFilePaths.Clear();

                string skippedNote = skippedUnsupported.Count > 0 ? ("\n- ข้ามไฟล์ที่ชนิดไม่รองรับ: " + string.Join(", ", skippedUnsupported)) : "";
                string msg = string.Format("✅ บันทึกเอกสาร {0} รายการเรียบร้อยแล้ว!\n" +
                             "- บันทึกลงเครื่องและเทมเพลตประจำโปรแกรมแล้ว\n" +
                             (supabaseOk ? "- ซิงค์ขึ้น Supabase Cloud สำเร็จ (เว็บ/มือถือจะได้รับเอกสารนี้ทันที)" : "- (Supabase ไม่ได้เปิดใช้งาน)") + skippedNote, processedTitles.Count);
                MessageBox.Show(msg, "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);

            } catch (Exception ex) {
                btnUploadNew.Enabled = true;
                btnUploadNew.Text = "☁️ บันทึกและอัปโหลดเอกสารใหม่สู่ Cloud";
                MessageBox.Show("เกิดข้อผิดพลาดในการอัปโหลด: " + ex.Message, "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenSelectedDocument() {
            if (selectedDoc == null) {
                MessageBox.Show("กรุณาเลือกเอกสารที่ต้องการเปิดก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string safeDest = GetSafeDocPath(GetTemplatesDirectory(), selectedDoc.FileName);
            if (string.IsNullOrEmpty(safeDest)) {
                MessageBox.Show("ไม่สามารถเปิดไฟล์นี้ได้เนื่องจากชื่อไฟล์หรือชนิดไฟล์ไม่อยู่ในรายการที่อนุญาตเพื่อความปลอดภัย", "ความปลอดภัยเอกสาร", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!selectedDoc.ExistsLocally) {
                if (!string.IsNullOrEmpty(selectedDoc.Base64)) {
                    try {
                        byte[] bytes = Convert.FromBase64String(selectedDoc.Base64);
                        File.WriteAllBytes(safeDest, bytes);
                        selectedDoc.LocalPath = safeDest;
                    } catch {}
                } else {
                    if (!SyncDocumentsFromCloudManual()) {
                        MessageBox.Show("ยังไม่พบไฟล์เอกสารในเครื่อง กรุณากดปุ่ม 'ซิงค์ Cloud' เพื่อดึงไฟล์ลงมาครับ", "ไม่พบไฟล์", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
            }

            try {
                string pathToOpen = GetSafeDocPath(GetTemplatesDirectory(), selectedDoc.FileName);
                if (!string.IsNullOrEmpty(pathToOpen) && File.Exists(pathToOpen)) {
                    using (Process p = Process.Start(pathToOpen)) { }
                } else if (!string.IsNullOrEmpty(selectedDoc.LocalPath) && File.Exists(selectedDoc.LocalPath) &&
                           AllowedDocExtensions.Contains(Path.GetExtension(selectedDoc.LocalPath))) {
                    using (Process p = Process.Start(selectedDoc.LocalPath)) { }
                } else {
                    MessageBox.Show("ไม่พบไฟล์เอกสารในเครื่อง: " + selectedDoc.FileName, "ไม่พบไฟล์", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถเปิดไฟล์ได้: " + ex.Message, "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SaveCopyAs() {
            if (selectedDoc == null) {
                MessageBox.Show("กรุณาเลือกเอกสารที่ต้องการบันทึกสำเนาก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string safeDest = GetSafeDocPath(GetTemplatesDirectory(), selectedDoc.FileName);
            if (string.IsNullOrEmpty(safeDest)) {
                MessageBox.Show("ชื่อไฟล์หรือชนิดไฟล์ไม่อยู่ในรายการที่อนุญาต", "ความปลอดภัยเอกสาร", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!selectedDoc.ExistsLocally && !string.IsNullOrEmpty(selectedDoc.Base64)) {
                try {
                    byte[] bytes = Convert.FromBase64String(selectedDoc.Base64);
                    File.WriteAllBytes(safeDest, bytes);
                    selectedDoc.LocalPath = safeDest;
                } catch {}
            }

            if (!selectedDoc.ExistsLocally) {
                MessageBox.Show("ไม่พบไฟล์ต้นฉบับในเครื่อง กรุณากดซิงค์ Cloud ก่อนครับ", "ไม่พบไฟล์", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string fn = Path.GetFileName(safeDest);
            string ext = Path.GetExtension(fn).ToLower();
            string filter = "All Files (*.*)|*.*";
            if (ext == ".xlsx" || ext == ".xls") filter = "Excel Files (*.xlsx;*.xls)|*.xlsx;*.xls|All Files (*.*)|*.*";
            else if (ext == ".docx" || ext == ".doc") filter = "Word Documents (*.docx;*.doc)|*.docx;*.doc|All Files (*.*)|*.*";
            else if (ext == ".pdf") filter = "PDF Documents (*.pdf)|*.pdf|All Files (*.*)|*.*";
            else if (ext == ".html" || ext == ".htm") filter = "HTML Forms (*.html;*.htm)|*.html;*.htm|All Files (*.*)|*.*";

            using (SaveFileDialog sfd = new SaveFileDialog()) {
                sfd.Filter = filter;
                sfd.FileName = fn;
                sfd.Title = "บันทึกสำเนาเอกสารประจำวอร์ด";
                if (sfd.ShowDialog(this) == DialogResult.OK) {
                    try {
                        File.Copy(selectedDoc.LocalPath, sfd.FileName, true);
                        MessageBox.Show("บันทึกสำเนาสำเร็จที่:\n" + sfd.FileName, "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    } catch (Exception ex) {
                        MessageBox.Show("บันทึกล้มเหลว: " + ex.Message, "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private bool SyncDocumentsFromCloudManual() {
            if (!context.GetSupabaseEnabled()) {
                MessageBox.Show("ระบบ Supabase Cloud ยังไม่ได้เปิดใช้งานในโปรแกรมนี้", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            try {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string fullUrl = context.GetSupabaseUrl().TrimEnd('/') + "/rest/v1/bed_notes?bed_number=eq.100&select=content,updated_at,updated_by";
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(fullUrl);
                req.Headers["apikey"] = context.GetSupabaseKey();
                req.Headers["Authorization"] = "Bearer " + context.GetSupabaseKey();
                req.Timeout = 10000;

                string jsonMeta = null;
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    jsonMeta = reader.ReadToEnd();
                }

                if (string.IsNullOrEmpty(jsonMeta) || !jsonMeta.Contains("\"documents\"")) {
                    MessageBox.Show("ไม่พบข้อมูลเอกสารบน Cloud", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return false;
                }

                Match mContent = Regex.Match(jsonMeta, @"""content""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
                string catalogJson = mContent.Success ? SupabaseSyncClient.UnescapeJson(mContent.Groups[1].Value) : jsonMeta;

                var cloudDocs = ParseDocumentsCatalog(catalogJson);
                if (cloudDocs.Count == 0) {
                    MessageBox.Show("ไม่พบเอกสารในคลัง Cloud", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return false;
                }

                string templatesDir = GetTemplatesDirectory();

                int filesSynced = 0;
                foreach (var doc in cloudDocs) {
                    string safeDest = GetSafeDocPath(templatesDir, doc.FileName);
                    if (string.IsNullOrEmpty(safeDest)) continue;
                    doc.FileName = Path.GetFileName(safeDest);
                    doc.DownloadName = doc.FileName;

                    if (!string.IsNullOrEmpty(doc.Base64)) {
                        try {
                            byte[] bytes = Convert.FromBase64String(doc.Base64);
                            File.WriteAllBytes(safeDest, bytes);
                            doc.LocalPath = safeDest;
                            doc.Size = bytes.Length;

                            string ext = Path.GetExtension(safeDest);
                            if (doc.FileName.IndexOf("IO", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                (ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".xls", StringComparison.OrdinalIgnoreCase))) {
                                File.WriteAllBytes(Path.Combine(templatesDir, "แบบฟอร์ม_IO.xlsx"), bytes);
                                File.WriteAllBytes(Path.Combine(templatesDir, "IO_Template.xlsx"), bytes);
                            }
                            filesSynced++;
                        } catch {}
                    }

                    var existing = allDocuments.Find(d => d.FileName.Equals(doc.FileName, StringComparison.OrdinalIgnoreCase));
                    if (existing != null) {
                        existing.Order = doc.Order > 0 ? doc.Order : existing.Order;
                        existing.DocVersion = !string.IsNullOrEmpty(doc.DocVersion) ? doc.DocVersion : existing.DocVersion;
                        existing.Title = doc.Title;
                        existing.Category = doc.Category;
                        existing.Size = doc.Size;
                        existing.UpdatedAt = doc.UpdatedAt;
                        existing.UpdatedBy = doc.UpdatedBy;
                        existing.Base64 = doc.Base64;
                        existing.LocalPath = doc.LocalPath;
                    } else {
                        if (doc.Order <= 0) doc.Order = GetNextDocOrder();
                        if (string.IsNullOrEmpty(doc.DocVersion)) doc.DocVersion = "v1.0";
                        allDocuments.Add(doc);
                    }
                }

                allDocuments.Sort((a, b) => {
                    int cmp = a.Order.CompareTo(b.Order);
                    return cmp != 0 ? cmp : string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase);
                });

                SaveCatalogLocally();
                ApplyFilter();
                MessageBox.Show(string.Format("✅ ซิงค์เอกสารและแบบฟอร์มจาก Cloud เรียบร้อยแล้ว ({0} ไฟล์)!", filesSynced), "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถเชื่อมต่อ Cloud ได้: " + ex.Message, "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            return false;
        }

        private void SaveCatalogLocally() {
            try {
                string dir = GetTemplatesDirectory();
                string catPath = Path.Combine(dir, "catalog.json");
                string json = SerializeDocumentsCatalog(allDocuments);
                File.WriteAllText(catPath, json, Encoding.UTF8);
            } catch (Exception ex) {
                Debug.WriteLine("SaveCatalogLocally warning: " + ex.Message);
            }
        }

        public static List<WardDocItem> ParseDocumentsCatalog(string json) {
            var list = new List<WardDocItem>();
            if (string.IsNullOrEmpty(json)) return list;

            Match mDocs = Regex.Match(json, @"""documents""\s*:\s*\[(?<arr>.*)\]", RegexOptions.Singleline);
            if (!mDocs.Success) return list;

            string arr = mDocs.Groups["arr"].Value;
            var matches = Regex.Matches(arr, @"\{[^{}]*(?:\{[^{}]*\}[^{}]*)*\}");
            for (int i = 0; i < matches.Count; i++) {
                Match m = matches[i];
                string objStr = m.Value;
                string fn = ExtractJsonProp(objStr, "filename");
                string title = ExtractJsonProp(objStr, "title");
                if (string.IsNullOrEmpty(fn) && string.IsNullOrEmpty(title)) continue;

                var item = new WardDocItem();
                item.Id = ExtractJsonProp(objStr, "id");
                item.Title = !string.IsNullOrEmpty(title) ? title : fn;
                item.Category = ExtractJsonProp(objStr, "category");
                if (string.IsNullOrEmpty(item.Category)) item.Category = "แบบฟอร์มบันทึกทางการพยาบาล";
                item.FileName = Path.GetFileName(fn ?? "");
                item.DownloadName = Path.GetFileName(ExtractJsonProp(objStr, "download_name") ?? "");
                if (string.IsNullOrEmpty(item.DownloadName)) item.DownloadName = item.FileName;
                item.FileType = ExtractJsonProp(objStr, "file_type");
                item.UpdatedAt = ExtractJsonProp(objStr, "updated_at");
                item.UpdatedBy = ExtractJsonProp(objStr, "updated_by");
                item.Base64 = ExtractJsonProp(objStr, "base64");

                // Parse order / seq
                string ordStr = ExtractJsonProp(objStr, "order");
                if (string.IsNullOrEmpty(ordStr)) ordStr = ExtractJsonProp(objStr, "seq");
                int parsedOrd = 0;
                if (!string.IsNullOrEmpty(ordStr) && int.TryParse(ordStr, out parsedOrd)) {
                    item.Order = parsedOrd;
                } else {
                    Match mNum = Regex.Match(item.Title ?? "", @"^(\d+)[\.\-_]");
                    if (mNum.Success && int.TryParse(mNum.Groups[1].Value, out parsedOrd)) {
                        item.Order = parsedOrd;
                    } else {
                        item.Order = i + 1;
                    }
                }

                // Parse doc_version / version
                string verStr = ExtractJsonProp(objStr, "doc_version");
                if (string.IsNullOrEmpty(verStr)) verStr = ExtractJsonProp(objStr, "version");
                item.DocVersion = !string.IsNullOrEmpty(verStr) ? verStr : "v1.0";

                long sz = 0;
                long.TryParse(ExtractJsonProp(objStr, "size"), out sz);
                item.Size = sz;

                list.Add(item);
            }
            return list;
        }

        private static string ExtractJsonProp(string objJson, string propName) {
            if (string.IsNullOrEmpty(objJson)) return "";
            Match m = Regex.Match(objJson, @"""" + Regex.Escape(propName) + @"""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
            if (m.Success) {
                return SupabaseSyncClient.UnescapeJson(m.Groups[1].Value);
            }
            Match mNum = Regex.Match(objJson, @"""" + Regex.Escape(propName) + @"""\s*:\s*([0-9]+)", RegexOptions.Singleline);
            if (mNum.Success) {
                return mNum.Groups[1].Value;
            }
            return "";
        }

        public static string SerializeDocumentsCatalog(List<WardDocItem> docs) {
            var sb = new StringBuilder();
            sb.Append("{\"version\":2,\"documents\":[");
            for (int i = 0; i < docs.Count; i++) {
                if (i > 0) sb.Append(",");
                var d = docs[i];
                sb.Append("{");
                sb.AppendFormat("\"id\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.Id ?? ("doc_" + DateTime.UtcNow.Ticks + "_" + i)));
                sb.AppendFormat("\"order\":{0},", d.Order > 0 ? d.Order : (i + 1));
                sb.AppendFormat("\"seq\":{0},", d.Order > 0 ? d.Order : (i + 1));
                sb.AppendFormat("\"doc_version\":\"{0}\",", SupabaseSyncClient.EscapeJson(string.IsNullOrEmpty(d.DocVersion) ? "v1.0" : d.DocVersion));
                sb.AppendFormat("\"version\":\"{0}\",", SupabaseSyncClient.EscapeJson(string.IsNullOrEmpty(d.DocVersion) ? "v1.0" : d.DocVersion));
                sb.AppendFormat("\"title\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.Title ?? ""));
                sb.AppendFormat("\"category\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.Category ?? "แบบฟอร์มบันทึกทางการพยาบาล"));
                sb.AppendFormat("\"filename\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.FileName ?? ""));
                sb.AppendFormat("\"download_name\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.DownloadName ?? d.FileName ?? ""));
                sb.AppendFormat("\"file_type\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.FileType ?? ""));
                sb.AppendFormat("\"size\":{0},", d.Size);
                sb.AppendFormat("\"updated_at\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.UpdatedAt ?? DateTime.UtcNow.ToString("o")));
                sb.AppendFormat("\"updated_by\":\"{0}\",", SupabaseSyncClient.EscapeJson(d.UpdatedBy ?? "Admin"));
                sb.AppendFormat("\"base64\":\"{0}\"", d.Base64 ?? "");
                sb.Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }
    }

    public class IoTemplateManagerDialog : WardDocumentCenterDialog {
        public IoTemplateManagerDialog(ExpanderContext ctx) : base(ctx) { }
    }
}
