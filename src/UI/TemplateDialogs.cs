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
    // =========================================================================
    // หน้าต่างพรีวิวและเลือกคัดลอกด่วน (Quick Snippet & Shift Action Selector)
    // =========================================================================
    public class QuickSnippetSelectorDialog : Form {
        public string ResultTextToInsert { get; private set; }

        private string buttonTitle;
        private string shortcut;
        private string templateTitle;
        private string rawContent;
        private int bedNumber;
        private string currentShift = "morning";

        private Panel pnlHeader;
        private Label lblBadge;
        private Label lblTitle;
        private Label lblBedBadge;

        private FlowLayoutPanel pnlShifts;
        private Label lblShiftPrompt;
        private Button btnShiftMorning;
        private Button btnShiftAfternoon;
        private Button btnShiftNight;
        private Button btnShiftAll;

        private TextBox txtPreview;

        private Panel pnlBottom;
        private FlowLayoutPanel pnlActions;
        private Button btnCopySelected;
        private Button btnCopyAll;
        private Button btnInsertSelected;
        private Button btnInsertAll;
        private Button btnClose;
        private Label lblStatus;

        public QuickSnippetSelectorDialog(string btnTitle, string sc, string tplTitle, string content, int bed) {
            buttonTitle = btnTitle ?? "";
            shortcut = sc ?? "";
            templateTitle = tplTitle ?? "";
            rawContent = BedNotesManager.NormalizeNewlines(content ?? "");
            bedNumber = bed;

            if (ShiftHelper.HasShiftTags(rawContent)) {
                currentShift = ShiftHelper.GetCurrentShift();
            } else {
                currentShift = "all";
            }

            InitializeUI();
            UpdateShiftSelection();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = string.Format("คีย์ด่วน: {0} ({1}) - เตียง {2:D2}", buttonTitle, shortcut, bedNumber);
            this.Size = new Size(820, 600);
            this.MinimumSize = new Size(640, 440);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) {
                    this.Close();
                }
            };

            // 1. Header Panel
            pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 52;
            pnlHeader.BackColor = Color.FromArgb(13, 148, 136); // Teal 600

            lblBadge = new Label();
            lblBadge.Text = shortcut;
            lblBadge.BackColor = Color.FromArgb(15, 118, 110);
            lblBadge.ForeColor = Color.FromArgb(204, 251, 241);
            lblBadge.Font = new Font("Consolas", 10.5f, FontStyle.Bold);
            lblBadge.Padding = new Padding(6, 4, 6, 4);
            lblBadge.Location = new Point(12, 11);
            lblBadge.AutoSize = true;
            pnlHeader.Controls.Add(lblBadge);

            lblTitle = new Label();
            lblTitle.Text = string.Format("{0} - {1}", buttonTitle, templateTitle);
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblTitle.Location = new Point(lblBadge.Right + 12, 13);
            lblTitle.AutoSize = true;
            lblTitle.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            pnlHeader.Controls.Add(lblTitle);

            if (bedNumber > 0) {
                lblBedBadge = new Label();
                lblBedBadge.Text = string.Format("เตียง {0:D2}", bedNumber);
                lblBedBadge.ForeColor = Color.FromArgb(254, 240, 138);
                lblBedBadge.BackColor = Color.FromArgb(15, 118, 110);
                lblBedBadge.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                lblBedBadge.Padding = new Padding(6, 3, 6, 3);
                lblBedBadge.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                lblBedBadge.Location = new Point(pnlHeader.Width - 95, 12);
                lblBedBadge.AutoSize = true;
                pnlHeader.Controls.Add(lblBedBadge);
            }

            this.Controls.Add(pnlHeader);

            // 2. Shifts Filter Panel (Top)
            pnlShifts = new FlowLayoutPanel();
            pnlShifts.Dock = DockStyle.Top;
            pnlShifts.Height = 44;
            pnlShifts.BackColor = Color.FromArgb(241, 245, 249);
            pnlShifts.Padding = new Padding(12, 6, 12, 6);
            pnlShifts.WrapContents = false;

            lblShiftPrompt = new Label();
            lblShiftPrompt.Text = "🕒 กิจกรรมการพยาบาลตามเวร:";
            lblShiftPrompt.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblShiftPrompt.ForeColor = Color.FromArgb(51, 65, 85);
            lblShiftPrompt.Margin = new Padding(0, 5, 8, 0);
            lblShiftPrompt.AutoSize = true;
            pnlShifts.Controls.Add(lblShiftPrompt);

            btnShiftMorning = CreateShiftButton("☀️ เวรเช้า (08:00-16:00)", "morning");
            btnShiftAfternoon = CreateShiftButton("⛅ เวรบ่าย (16:00-24:00)", "afternoon");
            btnShiftNight = CreateShiftButton("🌙 เวรดึก (24:00-08:00)", "night");
            btnShiftAll = CreateShiftButton("📋 รวมทุกเวร (All)", "all");

            pnlShifts.Controls.Add(btnShiftMorning);
            pnlShifts.Controls.Add(btnShiftAfternoon);
            pnlShifts.Controls.Add(btnShiftNight);
            pnlShifts.Controls.Add(btnShiftAll);

            this.Controls.Add(pnlShifts);

            // 3. Bottom Actions Panel
            pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 56;
            pnlBottom.BackColor = Color.FromArgb(244, 246, 250);
            pnlBottom.BorderStyle = BorderStyle.FixedSingle;

            pnlActions = new FlowLayoutPanel();
            pnlActions.Dock = DockStyle.Fill;
            pnlActions.Padding = new Padding(10, 10, 10, 10);
            pnlActions.WrapContents = false;

            btnCopySelected = new Button();
            btnCopySelected.Text = "📋 คัดลอกส่วนที่เลือก (Ctrl+C)";
            btnCopySelected.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnCopySelected.BackColor = Color.FromArgb(2, 132, 199); // Sky blue
            btnCopySelected.ForeColor = Color.White;
            btnCopySelected.FlatStyle = FlatStyle.Flat;
            btnCopySelected.FlatAppearance.BorderSize = 0;
            btnCopySelected.AutoSize = true;
            btnCopySelected.Height = 34;
            btnCopySelected.Cursor = Cursors.Hand;
            btnCopySelected.Click += (s, e) => CopySelectedText();
            pnlActions.Controls.Add(btnCopySelected);

            btnCopyAll = new Button();
            btnCopyAll.Text = "📑 คัดลอกทั้งหมด";
            btnCopyAll.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnCopyAll.BackColor = Color.White;
            btnCopyAll.ForeColor = Color.FromArgb(51, 65, 85);
            btnCopyAll.FlatStyle = FlatStyle.Flat;
            btnCopyAll.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnCopyAll.AutoSize = true;
            btnCopyAll.Height = 34;
            btnCopyAll.Cursor = Cursors.Hand;
            btnCopyAll.Click += (s, e) => CopyAllText();
            pnlActions.Controls.Add(btnCopyAll);

            if (bedNumber > 0) {
                btnInsertSelected = new Button();
                btnInsertSelected.Text = string.Format("📥 แทรกส่วนที่เลือกลงเตียง {0:D2}", bedNumber);
                btnInsertSelected.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                btnInsertSelected.BackColor = Color.FromArgb(13, 148, 136); // Teal
                btnInsertSelected.ForeColor = Color.White;
                btnInsertSelected.FlatStyle = FlatStyle.Flat;
                btnInsertSelected.FlatAppearance.BorderSize = 0;
                btnInsertSelected.AutoSize = true;
                btnInsertSelected.Height = 34;
                btnInsertSelected.Cursor = Cursors.Hand;
                btnInsertSelected.Click += (s, e) => InsertSelectedToBed();
                pnlActions.Controls.Add(btnInsertSelected);

                btnInsertAll = new Button();
                btnInsertAll.Text = string.Format("➕ แทรกทั้งหมดลงเตียง {0:D2}", bedNumber);
                btnInsertAll.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                btnInsertAll.BackColor = Color.FromArgb(217, 119, 6); // Amber
                btnInsertAll.ForeColor = Color.White;
                btnInsertAll.FlatStyle = FlatStyle.Flat;
                btnInsertAll.FlatAppearance.BorderSize = 0;
                btnInsertAll.AutoSize = true;
                btnInsertAll.Height = 34;
                btnInsertAll.Cursor = Cursors.Hand;
                btnInsertAll.Click += (s, e) => InsertAllToBed();
                pnlActions.Controls.Add(btnInsertAll);
            }

            lblStatus = new Label();
            lblStatus.Text = "";
            lblStatus.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblStatus.ForeColor = Color.FromArgb(5, 150, 105);
            lblStatus.Margin = new Padding(10, 8, 4, 0);
            lblStatus.AutoSize = true;
            pnlActions.Controls.Add(lblStatus);

            btnClose = new Button();
            btnClose.Text = "ปิด (Esc)";
            btnClose.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            btnClose.Size = new Size(80, 34);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Location = new Point(pnlBottom.Width - 95, 10);
            btnClose.BackColor = Color.FromArgb(226, 232, 240);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(btnClose);
            pnlBottom.Controls.Add(pnlActions);
            pnlBottom.Resize += (s, e) => {
                btnClose.Location = new Point(pnlBottom.Width - 95, 10);
            };

            this.Controls.Add(pnlBottom);

            // 4. Center Preview Box
            txtPreview = new TextBox();
            txtPreview.Multiline = true;
            txtPreview.ScrollBars = ScrollBars.Vertical;
            txtPreview.Dock = DockStyle.Fill;
            Font fBody;
            try {
                fBody = new Font("Leelawadee UI", 11f, FontStyle.Regular);
            } catch {
                fBody = new Font("Segoe UI", 11f, FontStyle.Regular);
            }
            txtPreview.Font = fBody;
            txtPreview.BackColor = Color.White;
            txtPreview.ForeColor = Color.FromArgb(15, 23, 42);
            txtPreview.HideSelection = false; // CRITICAL: Blue selection stays visible!
            txtPreview.KeyDown += (s, e) => {
                if (e.Control && e.KeyCode == Keys.A) {
                    txtPreview.SelectAll();
                    e.Handled = true;
                } else if (e.Control && e.KeyCode == Keys.C) {
                    CopySelectedText();
                    e.Handled = true;
                }
            };

            ContextMenuStrip cms = new ContextMenuStrip();
            ToolStripMenuItem miCopySel = new ToolStripMenuItem("คัดลอกส่วนที่เลือก (Ctrl+C)");
            miCopySel.Click += (s, e) => CopySelectedText();
            ToolStripMenuItem miCopyAll = new ToolStripMenuItem("คัดลอกทั้งหมด");
            miCopyAll.Click += (s, e) => CopyAllText();
            ToolStripMenuItem miSelAll = new ToolStripMenuItem("เลือกทั้งหมด (Ctrl+A)");
            miSelAll.Click += (s, e) => txtPreview.SelectAll();
            cms.Items.Add(miCopySel);
            cms.Items.Add(miCopyAll);
            cms.Items.Add(new ToolStripSeparator());
            cms.Items.Add(miSelAll);
            txtPreview.ContextMenuStrip = cms;

            this.Controls.Add(txtPreview);
            txtPreview.BringToFront();
        }

        private Button CreateShiftButton(string text, string shiftKey) {
            Button btn = new Button();
            btn.Text = text;
            btn.Tag = shiftKey;
            btn.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            btn.Height = 28;
            btn.AutoSize = true;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Cursor = Cursors.Hand;
            btn.Margin = new Padding(2, 2, 4, 2);
            btn.Click += (s, e) => {
                currentShift = shiftKey;
                UpdateShiftSelection();
            };
            return btn;
        }

        private void UpdateShiftSelection() {
            Button[] btns = new Button[] { btnShiftMorning, btnShiftAfternoon, btnShiftNight, btnShiftAll };
            foreach (Button b in btns) {
                if (b == null) continue;
                bool active = (string)b.Tag == currentShift;
                b.BackColor = active ? Color.FromArgb(13, 148, 136) : Color.White;
                b.ForeColor = active ? Color.White : Color.FromArgb(51, 65, 85);
                b.Font = new Font("Segoe UI", 8.5f, active ? FontStyle.Bold : FontStyle.Regular);
                b.FlatAppearance.BorderColor = active ? Color.FromArgb(13, 148, 136) : Color.FromArgb(203, 213, 225);
            }

            string filtered = ShiftHelper.FilterContentByShift(rawContent, currentShift);
            txtPreview.Text = filtered;
            txtPreview.SelectionStart = 0;
            txtPreview.SelectionLength = 0;
        }

        private void CopySelectedText() {
            string text = (txtPreview.SelectionLength > 0 && !string.IsNullOrEmpty(txtPreview.SelectedText)) 
                ? txtPreview.SelectedText 
                : txtPreview.Text;

            if (string.IsNullOrEmpty(text)) return;
            try {
                Clipboard.SetDataObject(text, true, 5, 50);
                ShowStatusFeedback(txtPreview.SelectionLength > 0 ? "คัดลอกส่วนที่เลือกแล้ว! ✓" : "คัดลอกทั้งหมดแล้ว! ✓");
            } catch {}
        }

        private void CopyAllText() {
            string text = txtPreview.Text;
            if (string.IsNullOrEmpty(text)) return;
            try {
                Clipboard.SetDataObject(text, true, 5, 50);
                ShowStatusFeedback("คัดลอกทั้งหมดแล้ว! ✓");
            } catch {}
        }

        private void InsertSelectedToBed() {
            string text = (txtPreview.SelectionLength > 0 && !string.IsNullOrEmpty(txtPreview.SelectedText)) 
                ? txtPreview.SelectedText 
                : txtPreview.Text;

            if (string.IsNullOrEmpty(text)) return;
            ResultTextToInsert = text;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void InsertAllToBed() {
            string text = txtPreview.Text;
            if (string.IsNullOrEmpty(text)) return;
            ResultTextToInsert = text;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void ShowStatusFeedback(string msg) {
            lblStatus.Text = msg;
            var t = new System.Windows.Forms.Timer();
            t.Interval = 1500;
            t.Tick += (s, e) => {
                lblStatus.Text = "";
                t.Stop();
                t.Dispose();
            };
            t.Start();
        }
    }

    public class PaletteForm : Form {
        private ExpanderContext context;
        private int targetBed = -1;
        private TextBox txtSearch;
        private Label lblSearchCount;
        private Label lblTargetBedTop;
        private FlowLayoutPanel pnlCategories;
        private string currentCategoryFilter = "all";
        private List<Button> categoryButtons = new List<Button>();
        private ListView lstTemplates;
        private SplitContainer split;
        
        // Right Panel Controls (2-Tier Header)
        private Panel pnlRight;
        private Panel pnlPreviewHeader;
        private Panel pnlTitleRow;
        private FlowLayoutPanel pnlActionToolbar;
        private Label lblBadgeShortcut;
        private Label lblPreviewTitle;
        private ComboBox cboTargetBed;
        private Button btnCopy;
        private Button btnInsertToBed;
        private Button btnReplaceBed;
        private Button btnPasteEPhis;
        private Button btnSaveTemplate;
        
        // View Tabs & Shift Controls
        private Panel pnlViewTabs;
        private Button btnTabDar;
        private Button btnTabRaw;
        private FlowLayoutPanel pnlPalShifts;
        private Label lblPalShiftTitle;
        private Button btnPalShiftMorning;
        private Button btnPalShiftAfternoon;
        private Button btnPalShiftNight;
        private Button btnPalShiftAll;
        private string palCurrentShift = "morning";
        private Panel pnlContentContainer;
        private RichTextBox rtbDar;
        private TextBox txtRaw;

        // Bottom Controls
        private Button btnPasteBottom;
        private Button btnEdit;
        private Button btnSync;
        private Button btnCalc;
        private Button btnClose;
        private Button btnZoomIn;
        private Button btnZoomOut;
        private Button btnBedNotes;
        private Label lblFontSize;
        private float currentFontSize = 13.0f;
        private IntPtr lastActiveWindow = IntPtr.Zero;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public PaletteForm(ExpanderContext ctx) {
            context = ctx;
            InitializeUI();
        }

        private void InitializeUI() {
            this.Text = "คลังข้อวินิจฉัยและกิจกรรมการพยาบาล (Template Catalog & DAR Picker) v" + AppUpdater.CurrentVersion + " - กด F8";
            this.Size = new Size(1160, 720);
            this.MinimumSize = new Size(880, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Font = new Font("Segoe UI", 10f, FontStyle.Regular);
            this.BackColor = Color.FromArgb(246, 248, 252);

            currentFontSize = context.CurrentFontSize;

            try { this.Icon = Program.GetAppIcon(); } catch {}

            // ==========================================
            // Top Bar: Teal Header with Search & Font Zoom
            // ==========================================
            Panel pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 56;
            pnlTop.BackColor = Color.FromArgb(13, 148, 136);

            Label lblSearchIcon = new Label();
            lblSearchIcon.Text = "ค้นหา:";
            lblSearchIcon.ForeColor = Color.White;
            lblSearchIcon.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            lblSearchIcon.Location = new Point(14, 15);
            lblSearchIcon.AutoSize = true;
            pnlTop.Controls.Add(lblSearchIcon);

            txtSearch = new TextBox();
            txtSearch.Location = new Point(80, 12);
            txtSearch.Size = new Size(470, 31);
            txtSearch.Font = new Font("Segoe UI", 11.5f);
            txtSearch.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtSearch.TextChanged += (s, e) => RefreshList(txtSearch.Text);
            txtSearch.KeyDown += TxtSearch_KeyDown;
            pnlTop.Controls.Add(txtSearch);

            lblSearchCount = new Label();
            lblSearchCount.Text = string.Format("{0} เทมเพลต", (context != null && context.GetTemplates() != null) ? context.GetTemplates().Count : 142);
            lblSearchCount.ForeColor = Color.FromArgb(204, 251, 241);
            lblSearchCount.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSearchCount.AutoSize = true;
            lblSearchCount.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblSearchCount.Location = new Point(565, 18);
            pnlTop.Controls.Add(lblSearchCount);

            lblTargetBedTop = new Label();
            lblTargetBedTop.Text = "เตียง 01";
            lblTargetBedTop.ForeColor = Color.FromArgb(254, 240, 138);
            lblTargetBedTop.BackColor = Color.FromArgb(15, 118, 110);
            lblTargetBedTop.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTargetBedTop.Padding = new Padding(6, 3, 6, 3);
            lblTargetBedTop.AutoSize = true;
            lblTargetBedTop.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblTargetBedTop.Location = new Point(665, 14);
            lblTargetBedTop.Visible = false;
            pnlTop.Controls.Add(lblTargetBedTop);

            lblFontSize = new Label();
            lblFontSize.Text = string.Format("ขนาด: {0:0} pt", currentFontSize);
            lblFontSize.ForeColor = Color.White;
            lblFontSize.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblFontSize.AutoSize = true;
            lblFontSize.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblFontSize.Location = new Point(785, 18);
            pnlTop.Controls.Add(lblFontSize);

            btnZoomOut = new Button();
            btnZoomOut.Text = "A -";
            btnZoomOut.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnZoomOut.Size = new Size(40, 32);
            btnZoomOut.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnZoomOut.Location = new Point(885, 12);
            btnZoomOut.BackColor = Color.FromArgb(240, 240, 240);
            btnZoomOut.FlatStyle = FlatStyle.Flat;
            btnZoomOut.Cursor = Cursors.Hand;
            btnZoomOut.Click += (s, e) => AdjustFontSize(-1.5f);
            pnlTop.Controls.Add(btnZoomOut);

            btnZoomIn = new Button();
            btnZoomIn.Text = "A +";
            btnZoomIn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnZoomIn.Size = new Size(40, 32);
            btnZoomIn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnZoomIn.Location = new Point(930, 12);
            btnZoomIn.BackColor = Color.FromArgb(240, 240, 240);
            btnZoomIn.FlatStyle = FlatStyle.Flat;
            btnZoomIn.Cursor = Cursors.Hand;
            btnZoomIn.Click += (s, e) => AdjustFontSize(1.5f);
            pnlTop.Controls.Add(btnZoomIn);

            // ==========================================
            // Category Filter Bar (Clean Universal Labels)
            // ==========================================
            pnlCategories = new FlowLayoutPanel();
            pnlCategories.Dock = DockStyle.Top;
            pnlCategories.AutoSize = true;
            pnlCategories.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pnlCategories.WrapContents = true;
            pnlCategories.BackColor = Color.FromArgb(241, 245, 249);
            pnlCategories.Padding = new Padding(10, 5, 10, 5);

            AddCategoryButton("all", string.Format("ทั้งหมด ({0})", (context != null && context.GetTemplates() != null && context.GetTemplates().Count > 0) ? context.GetTemplates().Count : 142));
            AddCategoryButton("rehab", "[เวชศาสตร์ฟื้นฟู] Rehab / กลืน / SCI");
            AddCategoryButton("dialysis", "[ล้างไต/โรคไต] HD / CAPD / IDH");
            AddCategoryButton("contrast", "[สารทึบแสง/รังสี] Contrast / Rad");
            AddCategoryButton("boneca", "[มะเร็ง/ฉายแสง] Bone Ca / RT");
            AddCategoryButton("palliative", "[ระยะสุดท้าย] Palliative / Comfort");
            AddCategoryButton("neuro", "[ระบบประสาท] Stroke / ICP / Seizure");
            AddCategoryButton("vent", "[เครื่องช่วยหายใจ] ETT / Tracheo / Wean");
            AddCategoryButton("icu", "[วิกฤต/กู้ชีพ] CPR / Blood / CVC / ICD");
            AddCategoryButton("knee", "[ข้อเข่า] TKA / UKA");
            AddCategoryButton("hip", "[ข้อสะโพก] THA / BHA");
            AddCategoryButton("spine", "[สันหลัง] Laminectomy / PLIF");
            AddCategoryButton("fracture", "[กระดูกหัก] ORIF / Cast");
            AddCategoryButton("surgery", "[ศัลยกรรม] ผ่าตัดเฉพาะทาง");
            AddCategoryButton("electrolyte", "[เกลือแร่] K / Na / Ca / Mg");
            AddCategoryButton("lab", "[ค่าเลือดผิดปกติ] Anemia / Labs");
            AddCategoryButton("med", "[อายุรกรรม] Sepsis / Stroke");
            AddCategoryButton("pain", "[จัดการปวด] Acute / DAR");
            AddCategoryButton("safe", "[ป้องกันแทรกซ้อน] Fall / DVT");
            AddCategoryButton("fluid", "[สารน้ำ] IV / Foley");
            AddCategoryButton("shift", "[ส่งเวร] รับใหม่ / จำหน่าย");
            AddCategoryButton("shortcut", "[คีย์ลัดย่อด่วน]");

            // ==========================================
            // Bottom Action Bar
            // ==========================================
            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 52;
            pnlBottom.BackColor = Color.FromArgb(238, 240, 246);

            btnPasteBottom = new Button();
            btnPasteBottom.Text = "วางลง e-PHIS (Enter)";
            btnPasteBottom.Location = new Point(14, 8);
            btnPasteBottom.Size = new Size(185, 36);
            btnPasteBottom.BackColor = Color.FromArgb(13, 148, 136);
            btnPasteBottom.ForeColor = Color.White;
            btnPasteBottom.FlatStyle = FlatStyle.Flat;
            btnPasteBottom.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnPasteBottom.Cursor = Cursors.Hand;
            btnPasteBottom.Click += (s, e) => PasteSelected();
            pnlBottom.Controls.Add(btnPasteBottom);

            btnBedNotes = new Button();
            btnBedNotes.Text = "ข้อมูลรายเตียง (F7)";
            btnBedNotes.Location = new Point(206, 8);
            btnBedNotes.Size = new Size(150, 36);
            btnBedNotes.BackColor = Color.FromArgb(15, 118, 110);
            btnBedNotes.ForeColor = Color.White;
            btnBedNotes.FlatStyle = FlatStyle.Flat;
            btnBedNotes.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnBedNotes.Cursor = Cursors.Hand;
            btnBedNotes.Click += (s, e) => {
                this.Hide();
                context.ShowBedNotes(targetBed > 0 ? targetBed : -1);
            };
            pnlBottom.Controls.Add(btnBedNotes);

            btnCalc = new Button();
            btnCalc.Text = "คำนวณ SOS/ยา";
            btnCalc.Location = new Point(363, 8);
            btnCalc.Size = new Size(135, 36);
            btnCalc.BackColor = Color.FromArgb(254, 243, 199);
            btnCalc.ForeColor = Color.FromArgb(180, 83, 9);
            btnCalc.FlatStyle = FlatStyle.Flat;
            btnCalc.FlatAppearance.BorderColor = Color.FromArgb(251, 191, 36);
            btnCalc.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnCalc.Cursor = Cursors.Hand;
            btnCalc.Click += (s, e) => {
                this.Hide();
                context.ShowCalculator(targetBed > 0 ? targetBed : 1);
            };
            pnlBottom.Controls.Add(btnCalc);

            btnEdit = new Button();
            btnEdit.Text = "แก้ไขเทมเพลต";
            btnEdit.Location = new Point(505, 8);
            btnEdit.Size = new Size(120, 36);
            btnEdit.BackColor = Color.FromArgb(225, 228, 238);
            btnEdit.FlatStyle = FlatStyle.Flat;
            btnEdit.Font = new Font("Segoe UI", 9.5f);
            btnEdit.Cursor = Cursors.Hand;
            btnEdit.Click += (s, e) => context.EditTemplates();
            pnlBottom.Controls.Add(btnEdit);

            btnSync = new Button();
            btnSync.Text = "⚙️ Cloud Sync";
            btnSync.Location = new Point(632, 8);
            btnSync.Size = new Size(110, 36);
            btnSync.BackColor = Color.FromArgb(225, 228, 238);
            btnSync.FlatStyle = FlatStyle.Flat;
            btnSync.Font = new Font("Segoe UI", 9.5f);
            btnSync.Cursor = Cursors.Hand;
            btnSync.Visible = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            btnSync.Click += (s, e) => context.ShowSyncSettings(this);
            pnlBottom.Controls.Add(btnSync);

            btnClose = new Button();
            btnClose.Text = "ปิด (Esc)";
            btnClose.Location = new Point(1030, 8);
            btnClose.Size = new Size(85, 36);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.BackColor = Color.FromArgb(225, 228, 238);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Font = new Font("Segoe UI", 9.5f);
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Hide();
            pnlBottom.Controls.Add(btnClose);

            // ==========================================
            // Main Vertical Split Container
            // ==========================================
            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.Panel1MinSize = 80;
            split.Panel2MinSize = 120;

            // Panel 1 (Left: Templates List)
            lstTemplates = new ListView();
            UiPerfHelper.EnableDoubleBuffering(lstTemplates);
            lstTemplates.Dock = DockStyle.Fill;
            lstTemplates.View = View.Details;
            lstTemplates.FullRowSelect = true;
            lstTemplates.GridLines = true;
            lstTemplates.Columns.Add("คีย์ลัด", 85);
            lstTemplates.Columns.Add("หมวดหมู่", 115);
            lstTemplates.Columns.Add("ข้อวินิจฉัย / หัตถการ", 220);
            lstTemplates.SelectedIndexChanged += LstTemplates_SelectedIndexChanged;
            lstTemplates.DoubleClick += (s, e) => {
                if (targetBed > 0) {
                    InsertToBed(false);
                } else {
                    PasteSelected();
                }
            };
            split.Panel1.Controls.Add(lstTemplates);

            // Panel 2 (Right: Reading Canvas & Actions)
            pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.BackColor = Color.White;

            // ==========================================
            // 2-Tier Preview Header (Zero Overlap!)
            // ==========================================
            pnlPreviewHeader = new Panel();
            pnlPreviewHeader.Dock = DockStyle.Top;
            pnlPreviewHeader.Height = 84;
            pnlPreviewHeader.BackColor = Color.FromArgb(250, 250, 252);
            pnlPreviewHeader.BorderStyle = BorderStyle.FixedSingle;

            // Tier 1: Title Row
            pnlTitleRow = new Panel();
            pnlTitleRow.Dock = DockStyle.Top;
            pnlTitleRow.Height = 40;
            pnlTitleRow.Padding = new Padding(10, 6, 10, 4);

            lblBadgeShortcut = new Label();
            lblBadgeShortcut.Text = ".tka";
            lblBadgeShortcut.BackColor = Color.FromArgb(13, 148, 136);
            lblBadgeShortcut.ForeColor = Color.White;
            lblBadgeShortcut.Font = new Font("Consolas", 10.5f, FontStyle.Bold);
            lblBadgeShortcut.Padding = new Padding(6, 3, 6, 3);
            lblBadgeShortcut.Location = new Point(10, 6);
            lblBadgeShortcut.AutoSize = true;
            pnlTitleRow.Controls.Add(lblBadgeShortcut);

            lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "ผ่าตัดเปลี่ยนข้อเข่าเทียม (TKA)";
            lblPreviewTitle.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            lblPreviewTitle.ForeColor = Color.FromArgb(15, 23, 42);
            lblPreviewTitle.Location = new Point(80, 8);
            lblPreviewTitle.AutoSize = true;
            pnlTitleRow.Controls.Add(lblPreviewTitle);

            pnlPreviewHeader.Controls.Add(pnlTitleRow);

            // Tier 2: Dedicated Action Toolbar (Never Collides With Title!)
            pnlActionToolbar = new FlowLayoutPanel();
            pnlActionToolbar.Dock = DockStyle.Bottom;
            pnlActionToolbar.Height = 42;
            pnlActionToolbar.BackColor = Color.FromArgb(244, 246, 250);
            pnlActionToolbar.Padding = new Padding(10, 4, 10, 4);
            pnlActionToolbar.WrapContents = false;

            Label lblBedDesc = new Label();
            lblBedDesc.Text = "ใส่เตียง:";
            lblBedDesc.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblBedDesc.ForeColor = Color.FromArgb(71, 85, 105);
            lblBedDesc.Margin = new Padding(0, 6, 2, 0);
            lblBedDesc.AutoSize = true;
            pnlActionToolbar.Controls.Add(lblBedDesc);

            cboTargetBed = new ComboBox();
            cboTargetBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cboTargetBed.Width = 85;
            cboTargetBed.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            int maxBedsPal = (context != null) ? context.TotalBeds : 30;
            for (int b = 1; b <= maxBedsPal; b++) {
                cboTargetBed.Items.Add(string.Format("เตียง {0:D2}", b));
            }
            cboTargetBed.SelectedIndex = 0;
            pnlActionToolbar.Controls.Add(cboTargetBed);

            btnInsertToBed = new Button();
            btnInsertToBed.Text = "แทรกลงเตียง (ต่อท้าย)";
            btnInsertToBed.Size = new Size(150, 30);
            btnInsertToBed.BackColor = Color.FromArgb(13, 148, 136);
            btnInsertToBed.ForeColor = Color.White;
            btnInsertToBed.FlatStyle = FlatStyle.Flat;
            btnInsertToBed.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnInsertToBed.Cursor = Cursors.Hand;
            btnInsertToBed.Click += (s, e) => InsertToBed(false);
            pnlActionToolbar.Controls.Add(btnInsertToBed);

            Button btnFillForm = new Button();
            btnFillForm.Text = "📝 กรอกช่องว่าง (...)";
            btnFillForm.Size = new Size(132, 30);
            btnFillForm.BackColor = Color.FromArgb(37, 99, 235);
            btnFillForm.ForeColor = Color.White;
            btnFillForm.FlatStyle = FlatStyle.Flat;
            btnFillForm.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnFillForm.Cursor = Cursors.Hand;
            btnFillForm.Click += (s, e) => {
                if (lstTemplates.SelectedItems.Count == 0) return;
                TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
                if (item != null && context != null) {
                    int bNum = GetSelectedBedNumber();
                    this.Hide();
                    context.ShowDynamicSnippetForm(item, bNum);
                }
            };
            pnlActionToolbar.Controls.Add(btnFillForm);

            btnReplaceBed = new Button();
            btnReplaceBed.Text = "แทนที่เตียง";
            btnReplaceBed.Size = new Size(95, 30);
            btnReplaceBed.BackColor = Color.FromArgb(217, 119, 6);
            btnReplaceBed.ForeColor = Color.White;
            btnReplaceBed.FlatStyle = FlatStyle.Flat;
            btnReplaceBed.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnReplaceBed.Cursor = Cursors.Hand;
            btnReplaceBed.Click += (s, e) => InsertToBed(true);
            pnlActionToolbar.Controls.Add(btnReplaceBed);

            btnPasteEPhis = new Button();
            btnPasteEPhis.Text = "วางลง e-PHIS";
            btnPasteEPhis.Size = new Size(110, 30);
            btnPasteEPhis.BackColor = Color.FromArgb(15, 118, 110);
            btnPasteEPhis.ForeColor = Color.White;
            btnPasteEPhis.FlatStyle = FlatStyle.Flat;
            btnPasteEPhis.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnPasteEPhis.Cursor = Cursors.Hand;
            btnPasteEPhis.Click += (s, e) => PasteSelected();
            pnlActionToolbar.Controls.Add(btnPasteEPhis);

            btnCopy = new Button();
            btnCopy.Text = "คัดลอก (Ctrl+C)";
            btnCopy.Size = new Size(125, 30);
            btnCopy.BackColor = Color.FromArgb(241, 245, 249);
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnCopy.Cursor = Cursors.Hand;
            btnCopy.Click += (s, e) => CopySelected();
            pnlActionToolbar.Controls.Add(btnCopy);

            btnSaveTemplate = new Button();
            btnSaveTemplate.Text = "💾 บันทึกทับเทมเพลต";
            btnSaveTemplate.Size = new Size(140, 30);
            btnSaveTemplate.BackColor = Color.FromArgb(79, 70, 229);
            btnSaveTemplate.ForeColor = Color.White;
            btnSaveTemplate.FlatStyle = FlatStyle.Flat;
            btnSaveTemplate.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnSaveTemplate.Cursor = Cursors.Hand;
            btnSaveTemplate.Click += (s, e) => SaveCurrentTemplateEdit();
            pnlActionToolbar.Controls.Add(btnSaveTemplate);

            pnlPreviewHeader.Controls.Add(pnlActionToolbar);

            // View Tabs & Shifts
            pnlViewTabs = new Panel();
            pnlViewTabs.Dock = DockStyle.Top;
            pnlViewTabs.Height = 34;
            pnlViewTabs.BackColor = Color.FromArgb(248, 250, 252);
            pnlViewTabs.Padding = new Padding(12, 3, 12, 3);

            btnTabDar = new Button();
            btnTabDar.Text = "มุมมองจัดหน้า DAR สวยงาม";
            btnTabDar.Size = new Size(185, 27);
            btnTabDar.BackColor = Color.White;
            btnTabDar.ForeColor = Color.FromArgb(13, 148, 136);
            btnTabDar.FlatStyle = FlatStyle.Flat;
            btnTabDar.FlatAppearance.BorderColor = Color.FromArgb(13, 148, 136);
            btnTabDar.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnTabDar.Cursor = Cursors.Hand;
            btnTabDar.Click += (s, e) => SwitchPreviewView(true);
            pnlViewTabs.Controls.Add(btnTabDar);

            btnTabRaw = new Button();
            btnTabRaw.Text = "✏️ พิมพ์แก้ไข / ข้อความดิบ (Raw Text)";
            btnTabRaw.Size = new Size(225, 27);
            btnTabRaw.Location = new Point(200, 3);
            btnTabRaw.BackColor = Color.FromArgb(241, 245, 249);
            btnTabRaw.ForeColor = Color.FromArgb(100, 116, 139);
            btnTabRaw.FlatStyle = FlatStyle.Flat;
            btnTabRaw.FlatAppearance.BorderColor = Color.FromArgb(226, 232, 240);
            btnTabRaw.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            btnTabRaw.Cursor = Cursors.Hand;
            btnTabRaw.Click += (s, e) => SwitchPreviewView(false);
            pnlViewTabs.Controls.Add(btnTabRaw);

            pnlPalShifts = new FlowLayoutPanel();
            pnlPalShifts.Dock = DockStyle.Right;
            pnlPalShifts.AutoSize = true;
            pnlPalShifts.WrapContents = false;
            pnlPalShifts.BackColor = Color.Transparent;
            pnlPalShifts.Padding = new Padding(0, 0, 4, 0);

            lblPalShiftTitle = new Label();
            lblPalShiftTitle.Text = "เวร:";
            lblPalShiftTitle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblPalShiftTitle.ForeColor = Color.FromArgb(71, 85, 105);
            lblPalShiftTitle.Margin = new Padding(0, 5, 4, 0);
            lblPalShiftTitle.AutoSize = true;
            pnlPalShifts.Controls.Add(lblPalShiftTitle);

            btnPalShiftMorning = CreatePalShiftButton("☀️ เช้า", "morning");
            btnPalShiftAfternoon = CreatePalShiftButton("⛅ บ่าย", "afternoon");
            btnPalShiftNight = CreatePalShiftButton("🌙 ดึก", "night");
            btnPalShiftAll = CreatePalShiftButton("📋 ทุกเวร", "all");

            pnlPalShifts.Controls.Add(btnPalShiftMorning);
            pnlPalShifts.Controls.Add(btnPalShiftAfternoon);
            pnlPalShifts.Controls.Add(btnPalShiftNight);
            pnlPalShifts.Controls.Add(btnPalShiftAll);

            pnlViewTabs.Controls.Add(pnlPalShifts);

            // Content Container
            pnlContentContainer = new Panel();
            pnlContentContainer.Dock = DockStyle.Fill;

            rtbDar = new RichTextBox();
            rtbDar.Dock = DockStyle.Fill;
            rtbDar.ReadOnly = true;
            rtbDar.BackColor = Color.White;
            rtbDar.BorderStyle = BorderStyle.None;
            rtbDar.Padding = new Padding(14);
            rtbDar.HideSelection = false;
            pnlContentContainer.Controls.Add(rtbDar);

            txtRaw = new TextBox();
            txtRaw.Dock = DockStyle.Fill;
            txtRaw.Multiline = true;
            txtRaw.ReadOnly = false;
            txtRaw.ScrollBars = ScrollBars.Vertical;
            txtRaw.BackColor = Color.White;
            txtRaw.Visible = false;
            txtRaw.HideSelection = false;
            pnlContentContainer.Controls.Add(txtRaw);

            ContextMenuStrip ctxPreview = new ContextMenuStrip();
            ToolStripMenuItem mnuCopySel = new ToolStripMenuItem("📋 คัดลอกส่วนที่เลือก (Copy Selection)");
            mnuCopySel.Click += (s, e) => CopySelected(false);
            ToolStripMenuItem mnuCopyAll = new ToolStripMenuItem("📑 คัดลอกเทมเพลตทั้งหมด (Copy All)");
            mnuCopyAll.Click += (s, e) => CopySelected(true);
            ToolStripMenuItem mnuPasteEPhis = new ToolStripMenuItem("⚡ วางลง e-PHIS");
            mnuPasteEPhis.Click += (s, e) => PasteSelected();
            ToolStripMenuItem mnuInsertBed = new ToolStripMenuItem("➕ แทรกไปยังเตียงที่เลือก");
            mnuInsertBed.Click += (s, e) => InsertToBed(false);
            ToolStripMenuItem mnuSelectAll = new ToolStripMenuItem("🔍 เลือกข้อความทั้งหมด (Select All)");
            mnuSelectAll.Click += (s, e) => {
                if (rtbDar != null && rtbDar.Visible) rtbDar.SelectAll();
                else if (txtRaw != null && txtRaw.Visible) txtRaw.SelectAll();
            };

            ctxPreview.Opening += (s, e) => {
                string sel = GetSelectedPreviewText(false);
                bool hasSel = !string.IsNullOrEmpty(sel);
                mnuCopySel.Enabled = hasSel;
                mnuCopySel.Text = hasSel ? string.Format("📋 คัดลอกส่วนที่เลือก ({0} ตัวอักษร)", sel.Length) : "📋 คัดลอกส่วนที่เลือก";
            };

            ctxPreview.Items.Add(mnuCopySel);
            ctxPreview.Items.Add(mnuCopyAll);
            ctxPreview.Items.Add(new ToolStripSeparator());
            ctxPreview.Items.Add(mnuPasteEPhis);
            ctxPreview.Items.Add(mnuInsertBed);
            ctxPreview.Items.Add(new ToolStripSeparator());
            ctxPreview.Items.Add(mnuSelectAll);

            rtbDar.ContextMenuStrip = ctxPreview;
            txtRaw.ContextMenuStrip = ctxPreview;

            pnlRight.Controls.Add(pnlContentContainer);
            pnlRight.Controls.Add(pnlViewTabs);
            pnlRight.Controls.Add(pnlPreviewHeader);

            split.Panel2.Controls.Add(pnlRight);

            ApplyFontSize();

            this.Controls.Add(split);
            this.Controls.Add(pnlCategories);
            this.Controls.Add(pnlBottom);
            this.Controls.Add(pnlTop);

            pnlTop.SendToBack();
            pnlCategories.SendToBack();
            pnlBottom.SendToBack();
            split.BringToFront();

            this.Shown += (s, e) => SetSafeSplitterDistance(370);
            this.Resize += (s, e) => SetSafeSplitterDistance(370);

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) {
                    this.Hide();
                } else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) {
                    AdjustFontSize(1.0f);
                    e.Handled = true;
                } else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) {
                    AdjustFontSize(-1.0f);
                    e.Handled = true;
                } else if (e.Control && e.KeyCode == Keys.C) {
                    CopySelected(false);
                    e.Handled = true;
                } else if (e.Control && e.KeyCode == Keys.A) {
                    if (rtbDar != null && rtbDar.Visible && rtbDar.Focused) {
                        rtbDar.SelectAll();
                        e.Handled = true;
                    } else if (txtRaw != null && txtRaw.Visible && txtRaw.Focused) {
                        txtRaw.SelectAll();
                        e.Handled = true;
                    }
                }
            };
        }

        private void SetSafeSplitterDistance(int dist) {
            if (split == null) return;
            try {
                int w = split.ClientSize.Width;
                if (w > 250) {
                    int max = w - split.Panel2MinSize - 10;
                    int min = split.Panel1MinSize + 10;
                    if (max > min) {
                        if (dist > max) dist = max;
                        if (dist < min) dist = min;
                        split.SplitterDistance = dist;
                    }
                }
            } catch {}
        }

        private void AddCategoryButton(string catKey, string label) {
            Button btn = new Button();
            btn.Text = label;
            btn.Tag = catKey;
            btn.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
            btn.AutoSize = true;
            btn.Height = 27;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Cursor = Cursors.Hand;
            btn.Margin = new Padding(2, 2, 2, 2);

            if (catKey == currentCategoryFilter) {
                btn.BackColor = Color.FromArgb(13, 148, 136);
                btn.ForeColor = Color.White;
                btn.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            } else {
                btn.BackColor = Color.White;
                btn.ForeColor = Color.FromArgb(71, 85, 105);
            }

            btn.Click += (s, e) => {
                currentCategoryFilter = (string)btn.Tag;
                foreach (Button b in categoryButtons) {
                    bool isActive = (string)b.Tag == currentCategoryFilter;
                    b.BackColor = isActive ? Color.FromArgb(13, 148, 136) : Color.White;
                    b.ForeColor = isActive ? Color.White : Color.FromArgb(71, 85, 105);
                    b.Font = new Font("Segoe UI", 8.5f, isActive ? FontStyle.Bold : FontStyle.Regular);
                }
                RefreshList(txtSearch.Text);
            };

            categoryButtons.Add(btn);
            pnlCategories.Controls.Add(btn);
        }

        private Button CreatePalShiftButton(string text, string shiftKey) {
            Button btn = new Button();
            btn.Text = text;
            btn.Tag = shiftKey;
            btn.Font = new Font("Segoe UI", 8f, FontStyle.Regular);
            btn.Height = 27;
            btn.AutoSize = true;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Cursor = Cursors.Hand;
            btn.Margin = new Padding(2, 0, 2, 0);
            btn.Click += (s, e) => {
                palCurrentShift = shiftKey;
                UpdatePalShiftSelection();
                RefreshCurrentPreview();
            };
            return btn;
        }

        private void UpdatePalShiftSelection() {
            Button[] btns = new Button[] { btnPalShiftMorning, btnPalShiftAfternoon, btnPalShiftNight, btnPalShiftAll };
            foreach (Button b in btns) {
                if (b == null) continue;
                bool active = (string)b.Tag == palCurrentShift;
                b.BackColor = active ? Color.FromArgb(13, 148, 136) : Color.White;
                b.ForeColor = active ? Color.White : Color.FromArgb(51, 65, 85);
                b.Font = new Font("Segoe UI", 8f, active ? FontStyle.Bold : FontStyle.Regular);
                b.FlatAppearance.BorderColor = active ? Color.FromArgb(13, 148, 136) : Color.FromArgb(203, 213, 225);
            }
        }

        private string GetEffectiveContent(TemplateItem item) {
            if (item == null || string.IsNullOrEmpty(item.Content)) return "";
            if (ShiftHelper.HasShiftTags(item.Content) && palCurrentShift != "all") {
                return ShiftHelper.FilterContentByShift(item.Content, palCurrentShift);
            }
            return item.Content;
        }

        private void RefreshCurrentPreview() {
            if (lstTemplates.SelectedItems.Count > 0) {
                TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
                if (item != null) {
                    bool hasShifts = ShiftHelper.HasShiftTags(item.Content);
                    pnlPalShifts.Visible = hasShifts;
                    string effective = GetEffectiveContent(item);
                    txtRaw.Text = effective;
                    RenderDarToRichTextBox(rtbDar, effective, currentFontSize);
                }
            }
        }

        private void SwitchPreviewView(bool showDar) {
            if (showDar) {
                btnTabDar.BackColor = Color.White;
                btnTabDar.ForeColor = Color.FromArgb(13, 148, 136);
                btnTabDar.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                btnTabRaw.BackColor = Color.FromArgb(241, 245, 249);
                btnTabRaw.ForeColor = Color.FromArgb(100, 116, 139);
                btnTabRaw.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
                rtbDar.Visible = true;
                txtRaw.Visible = false;
            } else {
                btnTabRaw.BackColor = Color.White;
                btnTabRaw.ForeColor = Color.FromArgb(13, 148, 136);
                btnTabRaw.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                btnTabDar.BackColor = Color.FromArgb(241, 245, 249);
                btnTabDar.ForeColor = Color.FromArgb(100, 116, 139);
                btnTabDar.Font = new Font("Segoe UI", 8.5f, FontStyle.Regular);
                rtbDar.Visible = false;
                txtRaw.Visible = true;
            }
        }

        private void ApplyFontSize() {
            try {
                Font fList = new Font("Segoe UI", currentFontSize, FontStyle.Regular);
                lstTemplates.Font = fList;

                Font fBody;
                try {
                    fBody = new Font("Leelawadee UI", currentFontSize, FontStyle.Regular);
                } catch {
                    fBody = new Font("Segoe UI", currentFontSize, FontStyle.Regular);
                }
                txtRaw.Font = fBody;

                if (lblFontSize != null) {
                    lblFontSize.Text = string.Format("ขนาด: {0:0} pt", currentFontSize);
                }

                if (lstTemplates.SelectedItems.Count > 0) {
                    TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
                    if (item != null) {
                        RenderDarToRichTextBox(rtbDar, GetEffectiveContent(item), currentFontSize);
                    }
                }
            } catch {}
        }

        private void AdjustFontSize(float delta) {
            float newSize = currentFontSize + delta;
            if (newSize < 9.5f) newSize = 9.5f;
            if (newSize > 24.0f) newSize = 24.0f;
            currentFontSize = newSize;
            ApplyFontSize();
            context.SaveFontSize(currentFontSize);
        }

        public void ShowAndFocus(int bed = -1) {
            targetBed = bed;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != this.Handle) {
                lastActiveWindow = fg;
            }

            int maxBeds = (context != null) ? context.TotalBeds : 30;
            if (cboTargetBed != null && cboTargetBed.Items.Count != maxBeds) {
                cboTargetBed.Items.Clear();
                for (int b = 1; b <= maxBeds; b++) {
                    cboTargetBed.Items.Add(string.Format("เตียง {0:D2}", b));
                }
                if (cboTargetBed.Items.Count > 0) cboTargetBed.SelectedIndex = 0;
            }

            if (targetBed > 0) {
                if (targetBed > maxBeds) targetBed = 1;
                lblTargetBedTop.Text = string.Format("เตียง {0:D2}", targetBed);
                lblTargetBedTop.Visible = true;
                btnInsertToBed.Text = string.Format("แทรกเตียง {0:D2}", targetBed);
                btnReplaceBed.Text = string.Format("แทนที่เตียง {0:D2}", targetBed);
                if (cboTargetBed != null && targetBed >= 1 && targetBed <= maxBeds) {
                    cboTargetBed.SelectedIndex = targetBed - 1;
                }
            } else {
                lblTargetBedTop.Visible = false;
                btnInsertToBed.Text = "แทรกลงเตียง";
                btnReplaceBed.Text = "แทนที่เตียง";
            }

            palCurrentShift = ShiftHelper.GetCurrentShift();
            UpdatePalShiftSelection();
            RefreshList(txtSearch.Text);
            SwitchPreviewView(true);
            if (btnSync != null) {
                btnSync.Visible = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            }

            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
            txtSearch.Focus();
            txtSearch.SelectAll();
            SetSafeSplitterDistance(370);
        }

        private bool MatchesCategoryFilter(TemplateItem item, string catKey) {
            if (catKey == "all") return true;
            string c = item.Category.ToLower();
            string s = item.Shortcut.ToLower();

            if (catKey == "rehab") return c.Contains("22.") || c.Contains("rehab") || c.Contains("ฟื้นฟู") || s == ".scirehab" || s == ".dysphagia" || s == ".neurobladder" || s == ".spasticity" || s == ".cardiopulmrehab" || s == ".prosthrehab" || s == ".strokerehab";
            if (catKey == "dialysis") return c.Contains("23.") || c.Contains("dialysis") || c.Contains("ล้างไต") || c.Contains("ฟอกเลือด") || s == ".hdprepost" || s == ".vascaccess" || s == ".idh" || s == ".dds" || s == ".capd" || s == ".pdperitonitis" || s == ".uremia" || s == ".hd" || s == ".ckd" || s == ".aki";
            if (catKey == "contrast") return c.Contains("21.") || c.Contains("contrast") || c.Contains("สารทึบแสง") || s == ".contrastcare" || s == ".postradcare";
            if (catKey == "boneca") return c.Contains("20.") || c.Contains("bone cancer") || c.Contains("มะเร็งกระดูก") || c.Contains("ฉายแสง") || c.Contains("radiotherapy") || s == ".boneca" || s == ".pathofx" || s == ".hypercamal" || s == ".radiotherapy" || s == ".radskin" || s == ".painflare" || s == ".mscc" || s == ".radfatigue";
            if (catKey == "palliative") return c.Contains("16.") || c.Contains("palliative") || c.Contains("ระยะสุดท้าย") || c.Contains("ประคับประคอง") || s == ".palliative" || s == ".terminalpain" || s == ".deathrattle" || s == ".terminaldyspnea" || s == ".deliriumpalliative" || s == ".postmortem";
            if (catKey == "neuro") return c.Contains("17.") || c.Contains("neuro") || c.Contains("ระบบประสาท") || c.Contains("สมอง") || s == ".icp" || s == ".seizure" || s == ".gcsdrop" || s == ".tbi" || s == ".sci" || s == ".delirium" || s == ".stroke";
            if (catKey == "vent") return c.Contains("18.") || c.Contains("ventilator") || c.Contains("เครื่องช่วยหายใจ") || c.Contains("ทางเดินหายใจ") || s == ".vent" || s == ".suction" || s == ".ettcare" || s == ".tracheo" || s == ".wean" || s == ".extubate";
            if (catKey == "icu") return c.Contains("19.") || c.Contains("critical") || c.Contains("วิกฤต") || c.Contains("ช่วยชีวิต") || s == ".cpr" || s == ".transfusion" || s == ".cvcline" || s == ".aline" || s == ".chesttube" || s == ".hadrug";
            if (catKey == "knee") return c.Contains("9.") || c.Contains("knee") || c.Contains("ข้อเข่า") || s == ".tka" || s == ".uka" || s == ".tkarehab" || s == ".arthro";
            if (catKey == "hip") return c.Contains("10.") || c.Contains("hip") || c.Contains("ข้อสะโพก") || s == ".tha" || s == ".bha" || s == ".hipcare";
            if (catKey == "spine") return c.Contains("11.") || c.Contains("spine") || c.Contains("สันหลัง") || c.Contains("กระดูกสันหลัง") || s == ".laminectomy" || s == ".plif" || s == ".acdf" || s == ".csfleak" || s == ".discectomy" || s == ".spinerehab";
            if (catKey == "fracture") return c.Contains("12.") || c.Contains("trauma") || c.Contains("fracture") || c.Contains("กระดูกหัก") || s == ".orif" || s == ".cast" || s == ".traction" || s == ".exfix" || s == ".amputation";
            if (catKey == "surgery") return c.Contains("13.") || c.Contains("specialized") || c.Contains("ผ่าตัดเฉพาะทาง") || c.Contains("ศัลยกรรมเฉพาะทาง") || s == ".appendectomy" || s == ".lapchole" || s == ".mastectomy";
            if (catKey == "electrolyte") return c.Contains("14.") || c.Contains("electrolyte") || c.Contains("เกลือแร่") || s == ".hypok" || s == ".hyperk" || s == ".hypona" || s == ".hyperna" || s == ".hypoca" || s == ".hyperca" || s == ".hypomg" || s == ".hypermg" || s == ".hypop" || s == ".hyperp";
            if (catKey == "lab") return c.Contains("15.") || c.Contains("lab") || c.Contains("ค่าเลือด") || c.Contains("ผลตรวจ") || s == ".anemia" || s == ".thrombocyto" || s == ".pancytopenia" || s == ".leukocytosis" || s == ".neutropenia" || s == ".coagulopathy" || s == ".metacid" || s == ".metalk" || s == ".respacid" || s == ".aki" || s == ".hyperbili" || s == ".hepatitis" || s == ".hypogly" || s == ".hypergly";
            if (catKey == "med") return c.Contains("4.") || c.Contains("internal") || c.Contains("อายุรกรรม") || s == ".sepsis" || s == ".stroke" || s == ".dka" || s == ".chf" || s == ".pneumonia" || s == ".acs" || s == ".htn" || s == ".copd";
            if (catKey == "pain") return c.Contains("2.") || c.Contains("pain") || c.Contains("ปวด") || s.StartsWith(".pain");
            if (catKey == "safe") return c.Contains("5.") || c.Contains("ความปลอดภัย") || c.Contains("ป้องกัน") || s == ".fall" || s == ".pressure" || s == ".infection" || s == ".dvt";
            if (catKey == "fluid") return c.Contains("6.") || c.Contains("สารน้ำ") || c.Contains("ขับถ่าย") || s == ".iv" || s == ".foley" || s == ".constipation" || s == ".nausea";
            if (catKey == "shift") return c.Contains("7.") || c.Contains("รับใหม่") || c.Contains("ส่งเวร") || c.Contains("จำหน่าย") || s == ".nsadm" || s == ".shift" || s == ".transfer" || s == ".dc";
            if (catKey == "shortcut") return c.Contains("8.") || c.Contains("สัญลักษณ์") || c.Contains("คีย์ลัด") || s == ".vs" || s == ".order" || s == ".dt" || s == ".d";
            return true;
        }

        private void RefreshList(string filter) {
            lstTemplates.Items.Clear();
            List<TemplateItem> items = context.GetTemplates();
            string query = filter.Trim().ToLower();

            int matchedCount = 0;
            foreach (TemplateItem item in items) {
                if (!MatchesCategoryFilter(item, currentCategoryFilter)) continue;

                if (string.IsNullOrEmpty(query) || 
                    item.Shortcut.ToLower().Contains(query) || 
                    item.Title.ToLower().Contains(query) || 
                    item.Category.ToLower().Contains(query) ||
                    item.Content.ToLower().Contains(query)) {

                    string shortCat = item.Category.Replace("การพยาบาล", "").Trim();
                    if (shortCat.Length > 16) shortCat = shortCat.Substring(0, 14) + "..";

                    ListViewItem lvi = new ListViewItem(item.Shortcut);
                    lvi.SubItems.Add(shortCat);
                    lvi.SubItems.Add(item.Title);
                    lvi.Tag = item;
                    lstTemplates.Items.Add(lvi);
                    matchedCount++;
                }
            }

            lblSearchCount.Text = string.Format("{0} เทมเพลต", matchedCount);

            if (lstTemplates.Items.Count > 0) {
                lstTemplates.Items[0].Selected = true;
            } else {
                rtbDar.Clear();
                txtRaw.Text = "";
                lblBadgeShortcut.Text = "";
                lblPreviewTitle.Text = "ไม่พบข้อวินิจฉัยที่ค้นหา";
            }
        }

        private void TxtSearch_KeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Down) {
                if (lstTemplates.Items.Count > 0) {
                    lstTemplates.Focus();
                }
                e.Handled = true;
            } else if (e.KeyCode == Keys.Enter) {
                if (targetBed > 0) {
                    InsertToBed(false);
                } else {
                    PasteSelected();
                }
                e.Handled = true;
            }
        }

        private void LstTemplates_SelectedIndexChanged(object sender, EventArgs e) {
            if (lstTemplates.SelectedItems.Count > 0) {
                TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
                if (item != null) {
                    lblBadgeShortcut.Text = item.Shortcut;
                    lblPreviewTitle.Text = item.Title;
                    if (ShiftHelper.HasShiftTags(item.Content)) {
                        pnlPalShifts.Visible = true;
                        palCurrentShift = ShiftHelper.GetCurrentShift();
                    } else {
                        pnlPalShifts.Visible = false;
                        palCurrentShift = "all";
                    }
                    UpdatePalShiftSelection();
                    RefreshCurrentPreview();
                }
            }
        }

        private void RenderDarToRichTextBox(RichTextBox rtb, string content, float baseFontSize) {
            rtb.Clear();
            if (string.IsNullOrEmpty(content)) return;

            string[] lines = content.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            string curSection = "general";

            Font fHdr = new Font("Segoe UI", baseFontSize + 1.0f, FontStyle.Bold);
            Font fBody;
            Font fBold;
            try {
                fBody = new Font("Leelawadee UI", baseFontSize, FontStyle.Regular);
                fBold = new Font("Leelawadee UI", baseFontSize, FontStyle.Bold);
            } catch {
                fBody = new Font("Segoe UI", baseFontSize, FontStyle.Regular);
                fBold = new Font("Segoe UI", baseFontSize, FontStyle.Bold);
            }

            Color cFocus = Color.FromArgb(79, 70, 229);    // Indigo #4f46e5
            Color cGoal = Color.FromArgb(217, 119, 6);     // Amber 600 #d97706
            Color cData = Color.FromArgb(2, 132, 199);     // Sky Blue #0284c7
            Color cAction = Color.FromArgb(5, 150, 105);   // Emerald #059669
            Color cResp = Color.FromArgb(13, 148, 136);    // Teal #0d9488
            Color cText = Color.FromArgb(30, 41, 59);      // Slate 800

            bool hasDar = false;
            foreach (string l in lines) {
                if (l.Trim().StartsWith("Focus:") || l.Trim().StartsWith("Goal:") || l.Trim().StartsWith("Data:") || 
                    l.Trim().StartsWith("Action:") || l.Trim().StartsWith("Response:")) {
                    hasDar = true;
                    break;
                }
            }

            if (!hasDar) {
                rtb.SelectionFont = fBody;
                rtb.SelectionColor = cText;
                rtb.AppendText(content);
                return;
            }

            foreach (string line in lines) {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("Focus:")) {
                    curSection = "focus";
                    AppendSectionHeader(rtb, "[FOCUS] ข้อวินิจฉัย / ปัญหาทางการพยาบาล", cFocus, fHdr);
                    string val = trimmed.Substring("Focus:".Length).Trim();
                    if (!string.IsNullOrEmpty(val)) {
                        AppendSectionBody(rtb, val, cFocus, fBold);
                    }
                } else if (trimmed.StartsWith("Goal:")) {
                    curSection = "goal";
                    AppendSectionHeader(rtb, "[GOAL] เป้าหมายทางการพยาบาลและผลลัพธ์ที่คาดหวัง", cGoal, fHdr);
                    string val = trimmed.Substring("Goal:".Length).Trim();
                    if (!string.IsNullOrEmpty(val)) {
                        AppendSectionBody(rtb, val, cGoal, fBold);
                    }
                } else if (trimmed.StartsWith("Data:")) {
                    curSection = "data";
                    AppendSectionHeader(rtb, "[DATA] ข้อมูลผู้ป่วยและอาการแสดง (S & O)", cData, fHdr);
                    string val = trimmed.Substring("Data:".Length).Trim();
                    if (!string.IsNullOrEmpty(val)) {
                        AppendSectionBody(rtb, val, cText, fBody);
                    }
                } else if (trimmed.StartsWith("Action:")) {
                    curSection = "action";
                    AppendSectionHeader(rtb, "[ACTION] กิจกรรมการพยาบาลและข้อควรระวัง", cAction, fHdr);
                    string val = trimmed.Substring("Action:".Length).Trim();
                    if (!string.IsNullOrEmpty(val)) {
                        AppendSectionBody(rtb, val, cText, fBody);
                    }
                } else if (trimmed.StartsWith("Response:")) {
                    curSection = "response";
                    AppendSectionHeader(rtb, "[RESPONSE] การประเมินผลลัพธ์ทางการพยาบาล", cResp, fHdr);
                    string val = trimmed.Substring("Response:".Length).Trim();
                    if (!string.IsNullOrEmpty(val)) {
                        AppendSectionBody(rtb, val, cText, fBody);
                    }
                } else {
                    if (!string.IsNullOrEmpty(line)) {
                        Color col = curSection == "focus" ? cFocus : (curSection == "goal" ? cGoal : cText);
                        Font fnt = (curSection == "focus" || curSection == "goal" || line.Contains("ห้าม") || line.Contains("ระวัง") || line.Contains("เฝ้าระวัง") || line.Contains("**")) ? fBold : fBody;
                        string cleanLine = line.Replace("**", "");
                        AppendSectionBody(rtb, cleanLine, col, fnt);
                    } else {
                        rtb.AppendText("\n");
                    }
                }
            }

            rtb.SelectionStart = 0;
            rtb.ScrollToCaret();
        }

        private void AppendSectionHeader(RichTextBox rtb, string title, Color col, Font fnt) {
            if (rtb.TextLength > 0) rtb.AppendText("\n\n");
            rtb.SelectionFont = fnt;
            rtb.SelectionColor = col;
            rtb.AppendText(title + "\n");
            rtb.SelectionColor = Color.FromArgb(203, 213, 225);
            rtb.AppendText(new string('-', 65) + "\n"); // Safe ASCII hyphens, NEVER turns into tofu boxes!
        }

        private void AppendSectionBody(RichTextBox rtb, string text, Color col, Font fnt) {
            rtb.SelectionFont = fnt;
            rtb.SelectionColor = col;
            rtb.AppendText(text + "\n");
        }

        private string GetSelectedPreviewText(bool includeSearch = false) {
            try {
                if (includeSearch && txtSearch != null && txtSearch.Focused && txtSearch.SelectionLength > 0 && !string.IsNullOrEmpty(txtSearch.SelectedText)) {
                    return txtSearch.SelectedText;
                }
                if (rtbDar != null && rtbDar.Visible && rtbDar.SelectionLength > 0 && !string.IsNullOrEmpty(rtbDar.SelectedText)) {
                    return rtbDar.SelectedText;
                }
                if (txtRaw != null && txtRaw.Visible && txtRaw.SelectionLength > 0 && !string.IsNullOrEmpty(txtRaw.SelectedText)) {
                    return txtRaw.SelectedText;
                }
            } catch {}
            return null;
        }

        private void CopySelected(bool forceAll = false) {
            string selectedText = forceAll ? null : GetSelectedPreviewText(true);
            bool isPartial = !string.IsNullOrEmpty(selectedText);
            string textToCopy = selectedText;

            if (string.IsNullOrEmpty(textToCopy)) {
                if (txtRaw != null && txtRaw.Visible && !string.IsNullOrEmpty(txtRaw.Text)) {
                    textToCopy = txtRaw.Text;
                } else {
                    if (lstTemplates.SelectedItems.Count == 0) return;
                    TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
                    if (item == null) return;
                    textToCopy = GetEffectiveContent(item);
                }
            }

            if (string.IsNullOrEmpty(textToCopy)) return;

            try {
                Clipboard.SetDataObject(textToCopy, true, 5, 50);
                string origText = btnCopy.Text;
                btnCopy.Text = isPartial ? "คัดลอกส่วนที่เลือกแล้ว!" : "คัดลอกทั้งหมดแล้ว!";
                btnCopy.BackColor = Color.FromArgb(204, 251, 241);
                var t = new System.Windows.Forms.Timer();
                t.Interval = 1200;
                t.Tick += (s, e) => {
                    btnCopy.Text = origText;
                    btnCopy.BackColor = Color.FromArgb(241, 245, 249);
                    t.Stop();
                    t.Dispose();
                };
                t.Start();
            } catch {}
        }

        private int GetSelectedBedNumber() {
            if (targetBed > 0) return targetBed;
            if (cboTargetBed != null && cboTargetBed.SelectedIndex >= 0) {
                return cboTargetBed.SelectedIndex + 1;
            }
            return 1;
        }

        private void InsertToBed(bool replace) {
            if (lstTemplates.SelectedItems.Count == 0) return;
            TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
            if (item == null) return;

            string sel = GetSelectedPreviewText(false);
            string contentToUse;
            if (!string.IsNullOrEmpty(sel)) {
                contentToUse = sel;
            } else if (txtRaw != null && txtRaw.Visible && !string.IsNullOrEmpty(txtRaw.Text)) {
                contentToUse = txtRaw.Text;
            } else {
                contentToUse = GetEffectiveContent(item);
            }

            int bNum = GetSelectedBedNumber();
            context.InsertTemplateToBed(bNum, contentToUse, replace);
            this.Hide();
        }

        private void PasteSelected() {
            if (lstTemplates.SelectedItems.Count == 0) return;
            TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
            if (item == null) return;

            string sel = GetSelectedPreviewText(false);
            string content;
            if (!string.IsNullOrEmpty(sel)) {
                content = sel;
            } else if (txtRaw != null && txtRaw.Visible && !string.IsNullOrEmpty(txtRaw.Text)) {
                content = txtRaw.Text;
            } else {
                content = GetEffectiveContent(item);
            }
            this.Hide();

            System.Threading.ThreadPool.QueueUserWorkItem(state => {
                System.Threading.Thread.Sleep(80);
                if (lastActiveWindow != IntPtr.Zero) {
                    SetForegroundWindow(lastActiveWindow);
                    System.Threading.Thread.Sleep(50);
                }
                context.ExecutePaste(0, content);
            });
        }

        private void SaveCurrentTemplateEdit() {
            if (lstTemplates.SelectedItems.Count == 0) return;
            TemplateItem item = lstTemplates.SelectedItems[0].Tag as TemplateItem;
            if (item == null) return;

            string newContent = txtRaw != null ? txtRaw.Text : "";
            if (string.IsNullOrEmpty(newContent) || string.IsNullOrEmpty(newContent.Trim())) {
                MessageBox.Show(this, "เนื้อหาเทมเพลตต้องไม่ว่างเปล่า", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!context.PromptAdminPassword(this)) return;

            var confirm = MessageBox.Show(this,
                string.Format("คุณต้องการบันทึกการแก้ไขนี้ทับลงในคลังเทมเพลต:\n\n[{0}] {1}\n\nอย่างถาวรในไฟล์ medical_templates.txt หรือไม่?", item.Shortcut, item.Title),
                "ยืนยันการบันทึกเทมเพลต", MessageBoxButtons.YesNo, MessageBoxIcon.Question);

            if (confirm != DialogResult.Yes) return;

            if (context.UpdateTemplateInFile(item.Shortcut, newContent)) {
                item.Content = newContent.TrimEnd();
                RenderDarToRichTextBox(rtbDar, GetEffectiveContent(item), currentFontSize);
                MessageBox.Show(this, string.Format("บันทึกเทมเพลต [{0}] เรียบร้อยแล้วทั้งในเครื่องและบน Cloud!", item.Shortcut), "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
            } else {
                MessageBox.Show(this, "เกิดข้อผิดพลาดในการบันทึกไฟล์เทมเพลต", "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
