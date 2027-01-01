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
    public class NicNocSelectorForm : Form {
        private ExpanderContext context;
        private int currentBed = 1;
        private IntPtr lastActiveWindow = IntPtr.Zero;

        // UI Header Controls
        private ComboBox cmbBedSelector;
        private TextBox txtSearch;
        private ComboBox cmbDomain;
        private ListView lvDiagnoses;
        private Label lblCountBadge;

        // Banner Controls
        private Label lblActiveCode;
        private Label lblActiveDomain;
        private Label lblActiveTitle;
        private Label lblActiveRelated;

        // Form Fields
        private SplitContainer splitMain;
        private SplitContainer splitRight;
        private TextBox txtSubj;
        private TextBox txtObj;
        private TextBox txtGoal;
        private TextBox txtResp;
        private TextBox txtPreview;

        // Shift selector
        private string activeShift = "all";
        private Button btnShiftAll;
        private Button btnShiftMorning;
        private Button btnShiftAfternoon;
        private Button btnShiftNight;
        private FlowLayoutPanel pnlActivities;
        private List<CheckBox> activityCheckboxes = new List<CheckBox>();

        // Current item
        private NicNocDiagnosisItem activeItem;

        // Bottom Actions
        private Button btnInsert;
        private Button btnCopy;
        private Button btnClose;

        public NicNocSelectorForm(ExpanderContext ctx) {
            context = ctx;
            InitializeUI();
        }

        private void InitializeUI() {
            this.Text = "🩺 ระบบแผนการพยาบาลมาตรฐานสากล NANDA-I, NIC, NOC - Focus Charting (DAR) v" + AppUpdater.CurrentVersion;
            this.Size = new Size(1020, 720);
            this.MinimumSize = new Size(880, 580);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Icon = Program.GetAppIcon();
            this.Font = new Font("Segoe UI", 9f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            // 1. Top Indigo Header Panel
            Panel pnlHeader = new Panel {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = Color.FromArgb(49, 46, 129) // Deep Indigo
            };

            Label lblTitle = new Label {
                Text = "🩺 ระบบแผนการพยาบาลมาตรฐานสากล NANDA-I, NIC, NOC",
                ForeColor = Color.White,
                Font = new Font("Leelawadee UI", 12f, FontStyle.Bold),
                Location = new Point(14, 10),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblTitle);

            Label lblSub = new Label {
                Text = "Focus Charting (DAR) Generator เชื่อมโยงปัญหา ผลลัพธ์ที่คาดหวัง และกิจกรรมการพยาบาลตามเวร",
                ForeColor = Color.FromArgb(199, 210, 254),
                Font = new Font("Leelawadee UI", 8.5f),
                Location = new Point(16, 36),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblSub);

            Label lblBed = new Label {
                Text = "🛏️ เตียงเป้าหมาย:",
                ForeColor = Color.FromArgb(224, 231, 255),
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(780, 18),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblBed);

            cmbBedSelector = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Size = new Size(105, 28),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(895, 15)
            };
            int maxBeds = (context != null) ? context.TotalBeds : (Program.CurrentContext != null ? Program.CurrentContext.TotalBeds : 30);
            for (int i = 1; i <= maxBeds; i++) {
                cmbBedSelector.Items.Add(string.Format("เตียง {0:D2}", i));
            }
            cmbBedSelector.SelectedIndex = 0;
            cmbBedSelector.SelectedIndexChanged += (s, e) => {
                currentBed = cmbBedSelector.SelectedIndex + 1;
                UpdateBottomButtons();
            };
            pnlHeader.Controls.Add(cmbBedSelector);

            this.Controls.Add(pnlHeader);

            // 2. Bottom Action Panel
            Panel pnlBottom = new Panel {
                Dock = DockStyle.Bottom,
                Height = 52,
                BackColor = Color.FromArgb(241, 245, 249),
                Padding = new Padding(12, 8, 12, 8)
            };

            btnInsert = new Button {
                Text = "🛏️ แทรกลงเตียง 01",
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Size = new Size(160, 36),
                Location = new Point(14, 8),
                Cursor = Cursors.Hand
            };
            btnInsert.FlatAppearance.BorderSize = 0;
            btnInsert.Click += (s, e) => InsertDarToBed();
            pnlBottom.Controls.Add(btnInsert);

            btnCopy = new Button {
                Text = "📋 คัดลอก DAR ไปยังคลิปบอร์ด",
                BackColor = Color.FromArgb(79, 70, 229),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Size = new Size(220, 36),
                Location = new Point(184, 8),
                Cursor = Cursors.Hand
            };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) => CopyDarToClipboard();
            pnlBottom.Controls.Add(btnCopy);

            btnClose = new Button {
                Text = "ปิดหน้าต่าง",
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f),
                Size = new Size(95, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(pnlBottom.Width - 110, 8),
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(btnClose);

            this.Controls.Add(pnlBottom);

            // 3. Main SplitContainer (Left: Diagnoses List, Right: Interactive Builder)
            splitMain = new SplitContainer {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Vertical,
                SplitterWidth = 5,
                BackColor = Color.FromArgb(226, 232, 240)
            };

            // --- LEFT PANEL: Search, Category & ListView ---
            Panel pnlLeftTop = new Panel {
                Dock = DockStyle.Top,
                Height = 84,
                BackColor = Color.FromArgb(248, 250, 252),
                Padding = new Padding(8, 6, 8, 6)
            };

            txtSearch = new TextBox {
                Location = new Point(8, 8),
                Width = 310,
                Font = new Font("Segoe UI", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtSearch.TextChanged += (s, e) => FilterDiagnoses();
            pnlLeftTop.Controls.Add(txtSearch);

            cmbDomain = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Leelawadee UI", 8.5f),
                Location = new Point(8, 38),
                Width = 220,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            var allNicNoc = NicNocCatalog.GetAll();
            cmbDomain.Items.Add("ทั้งหมด (ทุกหมวดหมู่)");
            var seenCats = new HashSet<string>();
            foreach (var diag in allNicNoc) {
                if (!string.IsNullOrEmpty(diag.Category) && seenCats.Add(diag.Category)) {
                    cmbDomain.Items.Add(diag.Category);
                }
            }
            cmbDomain.SelectedIndex = 0;
            cmbDomain.SelectedIndexChanged += (s, e) => FilterDiagnoses();
            pnlLeftTop.Controls.Add(cmbDomain);

            lblCountBadge = new Label {
                Text = string.Format("{0} รายการ", allNicNoc.Count),
                ForeColor = Color.FromArgb(79, 70, 229),
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                Location = new Point(234, 42),
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            pnlLeftTop.Controls.Add(lblCountBadge);

            lvDiagnoses = new ListView {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                Font = new Font("Segoe UI", 9f),
                BorderStyle = BorderStyle.None
            };
            lvDiagnoses.Columns.Add("ข้อวินิจฉัย NANDA-I", 200);
            lvDiagnoses.Columns.Add("หมวดหมู่", 115);
            lvDiagnoses.SelectedIndexChanged += (s, e) => {
                if (lvDiagnoses.SelectedItems.Count > 0) {
                    var tag = lvDiagnoses.SelectedItems[0].Tag as NicNocDiagnosisItem;
                    if (tag != null) SelectDiagnosis(tag);
                }
            };

            splitMain.Panel1.Controls.Add(pnlLeftTop);
            splitMain.Panel1.Controls.Add(lvDiagnoses);
            lvDiagnoses.SendToBack();
            pnlLeftTop.BringToFront();

            // --- RIGHT PANEL: Interactive Builder ---
            // Banner Top
            Panel pnlBanner = new Panel {
                Dock = DockStyle.Top,
                Height = 72,
                BackColor = Color.White,
                Padding = new Padding(12, 8, 12, 6)
            };

            lblActiveCode = new Label {
                Text = "NANDA-I: 00132",
                Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.FromArgb(79, 70, 229),
                Padding = new Padding(4, 2, 4, 2),
                Location = new Point(12, 8),
                AutoSize = true
            };
            pnlBanner.Controls.Add(lblActiveCode);

            lblActiveDomain = new Label {
                Text = "12. Comfort",
                Font = new Font("Segoe UI", 8.25f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(130, 9),
                AutoSize = true
            };
            pnlBanner.Controls.Add(lblActiveDomain);

            lblActiveTitle = new Label {
                Text = "ปวดเฉียบพลัน (Acute Pain)",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42),
                Location = new Point(12, 30),
                AutoSize = true
            };
            pnlBanner.Controls.Add(lblActiveTitle);

            lblActiveRelated = new Label {
                Text = "ปัจจัยที่เกี่ยวข้อง: การบาดเจ็บของเนื้อเยื่อจากการผ่าตัด",
                Font = new Font("Leelawadee UI", 8.25f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(13, 52),
                AutoSize = true
            };
            pnlBanner.Controls.Add(lblActiveRelated);

            // SplitRight: Fields on Top, DAR Preview on Bottom
            splitRight = new SplitContainer {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 5,
                BackColor = Color.FromArgb(226, 232, 240)
            };

            // Panel Fields (Scrollable)
            Panel pnlFields = new Panel {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.White,
                Padding = new Padding(12, 8, 14, 8)
            };

            int fy = 6;

            // [D] ข้อมูลสนับสนุน
            Label lblHData = new Label {
                Text = "📋 [D] ข้อมูลสนับสนุน (Supporting Data):",
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(79, 70, 229),
                Location = new Point(10, fy),
                AutoSize = true
            };
            pnlFields.Controls.Add(lblHData);
            fy += 22;

            Label lblSubjH = new Label { Text = "• ข้อมูลบอกเล่า (Subjective):", Location = new Point(10, fy), AutoSize = true, Font = new Font("Leelawadee UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(71, 85, 105) };
            pnlFields.Controls.Add(lblSubjH);
            fy += 18;

            txtSubj = new TextBox {
                Location = new Point(10, fy),
                Width = 580,
                Font = new Font("Segoe UI", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtSubj.TextChanged += (s, e) => UpdateDarPreview();
            pnlFields.Controls.Add(txtSubj);
            fy += 28;

            Label lblObjH = new Label { Text = "• ข้อมูลตรวจพบ / สัญญาณชีพ (Objective):", Location = new Point(10, fy), AutoSize = true, Font = new Font("Leelawadee UI", 8f, FontStyle.Bold), ForeColor = Color.FromArgb(71, 85, 105) };
            pnlFields.Controls.Add(lblObjH);
            fy += 18;

            txtObj = new TextBox {
                Location = new Point(10, fy),
                Width = 580,
                Font = new Font("Segoe UI", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtObj.TextChanged += (s, e) => UpdateDarPreview();
            pnlFields.Controls.Add(txtObj);
            fy += 32;

            // [G] ผลลัพธ์และเป้าหมาย (NOC)
            Label lblHGoal = new Label {
                Text = "🎯 [G] ผลลัพธ์และเป้าหมาย (NOC / Expected Outcomes):",
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(79, 70, 229),
                Location = new Point(10, fy),
                AutoSize = true
            };
            pnlFields.Controls.Add(lblHGoal);
            fy += 22;

            txtGoal = new TextBox {
                Location = new Point(10, fy),
                Width = 580,
                Font = new Font("Segoe UI", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtGoal.TextChanged += (s, e) => UpdateDarPreview();
            pnlFields.Controls.Add(txtGoal);
            fy += 32;

            // [A] กิจกรรมการพยาบาล (NIC)
            Label lblHAction = new Label {
                Text = "👩‍⚕️ [A] กิจกรรมการพยาบาล (NIC / Interventions):",
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(79, 70, 229),
                Location = new Point(10, fy),
                AutoSize = true
            };
            pnlFields.Controls.Add(lblHAction);

            // Shift buttons
            int bx = 285;
            btnShiftAll = CreateShiftButton("ทั้งหมด", "all", ref bx, fy, true);
            btnShiftMorning = CreateShiftButton("☀️ เช้า", "morning", ref bx, fy, false);
            btnShiftAfternoon = CreateShiftButton("⛅ บ่าย", "afternoon", ref bx, fy, false);
            btnShiftNight = CreateShiftButton("🌙 ดึก", "night", ref bx, fy, false);

            pnlFields.Controls.Add(btnShiftAll);
            pnlFields.Controls.Add(btnShiftMorning);
            pnlFields.Controls.Add(btnShiftAfternoon);
            pnlFields.Controls.Add(btnShiftNight);
            fy += 26;

            pnlActivities = new FlowLayoutPanel {
                Location = new Point(10, fy),
                Width = 580,
                Height = 135,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Color.FromArgb(248, 250, 252),
                BorderStyle = BorderStyle.FixedSingle,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            pnlFields.Controls.Add(pnlActivities);
            fy += 142;

            // [R] การประเมินผลลัพธ์ (Response)
            Label lblHResp = new Label {
                Text = "📊 [R] การประเมินผลลัพธ์ (NOC Evaluation / Response):",
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(79, 70, 229),
                Location = new Point(10, fy),
                AutoSize = true
            };
            pnlFields.Controls.Add(lblHResp);
            fy += 22;

            txtResp = new TextBox {
                Location = new Point(10, fy),
                Width = 580,
                Font = new Font("Segoe UI", 9f),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            txtResp.TextChanged += (s, e) => UpdateDarPreview();
            pnlFields.Controls.Add(txtResp);

            splitRight.Panel1.Controls.Add(pnlFields);

            // Panel 2: Real-time DAR Preview
            Panel pnlPreview = new Panel {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(248, 250, 252),
                Padding = new Padding(12, 6, 12, 8)
            };

            Label lblPrevH = new Label {
                Text = "📄 ตัวอย่างบันทึก Focus Charting (DAR) ที่จะนำไปใช้:",
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(51, 65, 85),
                Location = new Point(12, 6),
                AutoSize = true
            };
            pnlPreview.Controls.Add(lblPrevH);

            txtPreview = new TextBox {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                WordWrap = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Segoe UI", 9.5f),
                Margin = new Padding(0, 24, 0, 0)
            };
            pnlPreview.Controls.Add(txtPreview);
            txtPreview.BringToFront();

            splitRight.Panel2.Controls.Add(pnlPreview);

            splitMain.Panel2.Controls.Add(pnlBanner);
            splitMain.Panel2.Controls.Add(splitRight);
            splitRight.SendToBack();
            pnlBanner.BringToFront();

            this.Controls.Add(splitMain);

            // In WinForms docking: DockStyle.Fill must be sent to back so Top and Bottom panels dock properly
            splitMain.SendToBack();

            this.Shown += (s, e) => SetSafeSplitters();
            this.Resize += (s, e) => SetSafeSplitters();

            // Populate initial diagnoses
            FilterDiagnoses();
            if (lvDiagnoses.Items.Count > 0) {
                lvDiagnoses.Items[0].Selected = true;
            }
        }

        private void SetSafeSplitters() {
            try {
                if (splitMain != null && splitMain.ClientSize.Width > 200) {
                    int maxMain = splitMain.ClientSize.Width - 100;
                    int minMain = 120;
                    int targetMain = 330;
                    if (targetMain > maxMain) targetMain = Math.Max(minMain, maxMain);
                    if (targetMain >= minMain) splitMain.SplitterDistance = targetMain;
                }
            } catch {}

            try {
                if (splitRight != null && splitRight.ClientSize.Height > 150) {
                    int maxR = splitRight.ClientSize.Height - 80;
                    int minR = 100;
                    int targetR = Math.Max(minR, splitRight.ClientSize.Height - 160);
                    if (targetR > maxR) targetR = maxR;
                    if (targetR >= minR) splitRight.SplitterDistance = targetR;
                }
            } catch {}
        }

        private Button CreateShiftButton(string text, string shift, ref int bx, int fy, bool isActive) {
            Button btn = new Button {
                Text = text,
                Font = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                Size = new Size(54, 22),
                Location = new Point(bx, fy),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                BackColor = isActive ? Color.FromArgb(79, 70, 229) : Color.FromArgb(241, 245, 249),
                ForeColor = isActive ? Color.White : Color.FromArgb(71, 85, 105)
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += (s, e) => {
                activeShift = shift;
                btnShiftAll.BackColor = (shift == "all") ? Color.FromArgb(79, 70, 229) : Color.FromArgb(241, 245, 249);
                btnShiftAll.ForeColor = (shift == "all") ? Color.White : Color.FromArgb(71, 85, 105);
                btnShiftMorning.BackColor = (shift == "morning") ? Color.FromArgb(79, 70, 229) : Color.FromArgb(241, 245, 249);
                btnShiftMorning.ForeColor = (shift == "morning") ? Color.White : Color.FromArgb(71, 85, 105);
                btnShiftAfternoon.BackColor = (shift == "afternoon") ? Color.FromArgb(79, 70, 229) : Color.FromArgb(241, 245, 249);
                btnShiftAfternoon.ForeColor = (shift == "afternoon") ? Color.White : Color.FromArgb(71, 85, 105);
                btnShiftNight.BackColor = (shift == "night") ? Color.FromArgb(79, 70, 229) : Color.FromArgb(241, 245, 249);
                btnShiftNight.ForeColor = (shift == "night") ? Color.White : Color.FromArgb(71, 85, 105);
                RenderActivities();
                UpdateDarPreview();
            };
            bx += btn.Width + 4;
            return btn;
        }

        private void FilterDiagnoses() {
            string term = txtSearch != null ? txtSearch.Text.Trim().ToLowerInvariant() : "";
            string selDomain = cmbDomain != null && cmbDomain.SelectedItem != null ? cmbDomain.SelectedItem.ToString() : "ทั้งหมด (ทุกหมวดหมู่)";

            lvDiagnoses.BeginUpdate();
            lvDiagnoses.Items.Clear();

            var all = NicNocCatalog.GetAll();
            foreach (var item in all) {
                bool matchDomain = (selDomain == "ทั้งหมด (ทุกหมวดหมู่)" || item.Category == selDomain);
                bool matchSearch = string.IsNullOrEmpty(term) ||
                                   item.Code.ToLowerInvariant().Contains(term) ||
                                   item.Name.ToLowerInvariant().Contains(term) ||
                                   item.Domain.ToLowerInvariant().Contains(term) ||
                                   item.RelatedTo.ToLowerInvariant().Contains(term);

                if (matchDomain && matchSearch) {
                    var lvi = new ListViewItem(string.Format("[{0}] {1}", item.Code, item.Name));
                    lvi.SubItems.Add(item.Category);
                    lvi.Tag = item;
                    lvDiagnoses.Items.Add(lvi);
                }
            }

            lvDiagnoses.EndUpdate();
            if (lblCountBadge != null) {
                lblCountBadge.Text = string.Format("{0} รายการ", lvDiagnoses.Items.Count);
            }

            if (lvDiagnoses.Items.Count > 0 && lvDiagnoses.SelectedItems.Count == 0) {
                lvDiagnoses.Items[0].Selected = true;
            }
        }

        private void SelectDiagnosis(NicNocDiagnosisItem orig) {
            // Deep copy to allow editing fields
            activeItem = new NicNocDiagnosisItem(
                orig.Code, orig.Name, orig.Domain, orig.Category, orig.RelatedTo,
                orig.DefaultSubjective, orig.DefaultObjective, orig.DefaultGoal,
                new List<NicNocActivityItem>(), orig.DefaultResponse
            );
            foreach (var a in orig.Interventions) {
                activeItem.Interventions.Add(new NicNocActivityItem(a.Text, a.Shift, a.IsChecked));
            }

            lblActiveCode.Text = "NANDA-I: " + activeItem.Code;
            lblActiveDomain.Text = activeItem.Domain;
            lblActiveTitle.Text = activeItem.Name;
            lblActiveRelated.Text = "ปัจจัยที่เกี่ยวข้อง: " + activeItem.RelatedTo;

            txtSubj.Text = activeItem.DefaultSubjective;
            txtObj.Text = activeItem.DefaultObjective;
            txtGoal.Text = activeItem.DefaultGoal;
            txtResp.Text = activeItem.DefaultResponse;

            RenderActivities();
            UpdateDarPreview();
        }

        private void RenderActivities() {
            pnlActivities.SuspendLayout();
            var oldChks = new List<Control>();
            foreach (Control c in pnlActivities.Controls) oldChks.Add(c);
            pnlActivities.Controls.Clear();
            foreach (Control c in oldChks) {
                try { c.Dispose(); } catch {}
            }
            activityCheckboxes.Clear();

            if (activeItem != null) {
                foreach (var act in activeItem.Interventions) {
                    if (activeShift != "all" && act.Shift != "all" && act.Shift != activeShift) {
                        continue;
                    }

                    string badge = "";
                    if (act.Shift == "morning") badge = "[เช้า] ";
                    else if (act.Shift == "afternoon") badge = "[บ่าย] ";
                    else if (act.Shift == "night") badge = "[ดึก] ";

                    CheckBox chk = new CheckBox {
                        Text = badge + act.Text,
                        Checked = act.IsChecked,
                        AutoSize = true,
                        Font = new Font("Segoe UI", 8.5f),
                        Margin = new Padding(4, 2, 4, 2),
                        Tag = act
                    };
                    chk.CheckedChanged += (s, e) => {
                        var item = chk.Tag as NicNocActivityItem;
                        if (item != null) item.IsChecked = chk.Checked;
                        UpdateDarPreview();
                    };
                    pnlActivities.Controls.Add(chk);
                    activityCheckboxes.Add(chk);
                }
            }

            pnlActivities.ResumeLayout(true);
        }

        private string BuildDarText() {
            if (activeItem == null) return "";

            string subj = txtSubj.Text.Trim();
            string obj = txtObj.Text.Trim();
            string goal = txtGoal.Text.Trim();
            string resp = txtResp.Text.Trim();

            var sb = new StringBuilder();
            sb.AppendFormat("[FOCUS]: {0} (NANDA-I: {1})\r\n", activeItem.Name, activeItem.Code);

            var dataParts = new List<string>();
            if (!string.IsNullOrEmpty(subj)) dataParts.Add(subj);
            if (!string.IsNullOrEmpty(obj)) dataParts.Add(obj);
            if (dataParts.Count > 0) {
                sb.AppendFormat("[D - DATA]: {0}\r\n", string.Join(" | ", dataParts.ToArray()));
            }

            if (!string.IsNullOrEmpty(goal)) {
                sb.AppendFormat("[G - GOAL / NOC]: {0}\r\n", goal);
            }

            sb.AppendLine("[A - ACTION / NIC]:");
            var selectedActs = activeItem.Interventions.FindAll(a => a.IsChecked && (activeShift == "all" || a.Shift == "all" || a.Shift == activeShift));
            if (selectedActs.Count > 0) {
                foreach (var a in selectedActs) {
                    sb.AppendFormat("- {0}\r\n", a.Text);
                }
            } else {
                sb.AppendLine("- ให้การดูแลทางการพยาบาลตามแผนการรักษาและเฝ้าระวังอาการอย่างใกล้ชิด");
            }

            if (!string.IsNullOrEmpty(resp)) {
                sb.AppendFormat("[R - RESPONSE / NOC]: {0}", resp);
            }

            return sb.ToString();
        }

        private void UpdateDarPreview() {
            if (txtPreview != null) {
                txtPreview.Text = BedNotesManager.NormalizeNewlines(BuildDarText());
            }
        }

        private void UpdateBottomButtons() {
            if (btnInsert != null) {
                btnInsert.Text = string.Format("🛏️ แทรกลงเตียง {0:D2}", currentBed);
            }
        }

        private void InsertDarToBed() {
            string text = txtPreview.Text;
            if (string.IsNullOrEmpty(text)) return;

            if (context != null) {
                context.InsertToBedNote(currentBed, text);
            }
            this.Close();
        }

        private void CopyDarToClipboard() {
            string text = txtPreview.Text;
            if (string.IsNullOrEmpty(text)) return;

            try {
                Clipboard.SetDataObject(text, true, 5, 50);
                if (context != null) {
                    context.ShowNotification("คัดลอกบันทึก Focus Charting (DAR) จากแผนการพยาบาลเรียบร้อยแล้ว");
                } else {
                    MessageBox.Show("คัดลอกข้อมูลเรียบร้อยแล้ว", "NIC / NOC", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            } catch {}
        }

        public void ShowAndFocus(int bedNum = 1) {
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != this.Handle) {
                lastActiveWindow = fg;
            }

            int maxBeds = (context != null) ? context.TotalBeds : (Program.CurrentContext != null ? Program.CurrentContext.TotalBeds : 30);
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
            UpdateBottomButtons();

            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
    }
}
