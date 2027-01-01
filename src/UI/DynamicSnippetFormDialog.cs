using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MedicalTextExpander {
    // =========================================================================
    // Espanso-Style Dynamic Snippet Form Filler (Smart Forms + Auto "..." Parser)
    // =========================================================================
    public class DynamicSnippetFormDialog : Form {
        private class BlankField {
            public int StartIndex;
            public int Length;
            public string Label;
            public TextBox Input;
        }

        private readonly ExpanderContext context;
        private int targetBed = 1;
        private TabControl tabs;
        private ComboBox cmbTargetBed;
        private TextBox txtPreview;
        private Button btnAppendToBed;
        private Button btnCopy;

        // Tab 1: Smart Clinical Forms
        private ComboBox cmbQuickForm;
        private FlowLayoutPanel pnlQuickFields;
        private Dictionary<string, Control> quickInputs = new Dictionary<string, Control>();
        private CheckBox chkPainRemind30;

        // Tab 2: Universal Template "..." Filler
        private TextBox txtTplSearch;
        private ComboBox cmbTemplates;
        private FlowLayoutPanel pnlTemplateFields;
        private List<TemplateItem> filteredTemplates = new List<TemplateItem>();
        private TemplateItem activeTemplate;
        private readonly List<BlankField> activeBlanks = new List<BlankField>();

        private static readonly Regex RxEllipsis = new Regex(@"\.{3,}|…", RegexOptions.Compiled);

        public DynamicSnippetFormDialog(ExpanderContext ctx, int bedNum = 1, TemplateItem preselectTemplate = null) {
            context = ctx;
            targetBed = Math.Max(1, Math.Min((ctx != null ? ctx.TotalBeds : 30), bedNum));
            InitializeUI();
            if (preselectTemplate != null) {
                tabs.SelectedIndex = 1;
                SelectTemplate(preselectTemplate);
            } else {
                LoadQuickForm(0);
            }
        }

        private void InitializeUI() {
            this.Text = "📝 ฟอร์มกรอกข้อมูลด่วนอัตโนมัติ (Dynamic Snippet Forms — แบบ Espanso)";
            this.Size = new Size(920, 620);
            this.MinimumSize = new Size(760, 500);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            try { this.Icon = Program.GetAppIcon(); } catch {}

            // Header
            Panel pnlHeader = new Panel {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = Color.FromArgb(15, 118, 110)
            };
            pnlHeader.Controls.Add(new Label {
                Text = "📝 ฟอร์มกรอกช่องว่างอัตโนมัติ (Dynamic Snippet Form Filler)",
                Font = new Font("Leelawadee UI", 12f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 8),
                AutoSize = true
            });
            pnlHeader.Controls.Add(new Label {
                Text = "กรอกเฉพาะค่าจริงแล้วระบบประกอบข้อความ DAR ให้อัตโนมัติ ไม่ต้องคอยลบจุด ... ทีละช่อง • แทรกแบบต่อท้ายเตียง 100%",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(204, 251, 241),
                Location = new Point(18, 32),
                AutoSize = true
            });

            // Bottom Action Bar
            Panel pnlBottom = new Panel {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = Color.FromArgb(241, 245, 249)
            };
            pnlBottom.Controls.Add(new Label {
                Text = "ปลายทาง:",
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Location = new Point(14, 16),
                AutoSize = true
            });
            cmbTargetBed = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(82, 12),
                Size = new Size(105, 28),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold)
            };
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= maxBeds; i++) cmbTargetBed.Items.Add(string.Format("เตียง {0:D2}", i));
            if (targetBed - 1 < cmbTargetBed.Items.Count) cmbTargetBed.SelectedIndex = targetBed - 1;
            cmbTargetBed.SelectedIndexChanged += (s, e) => {
                targetBed = cmbTargetBed.SelectedIndex + 1;
                btnAppendToBed.Text = string.Format("➕ ต่อท้ายเตียง {0:D2}", targetBed);
            };
            pnlBottom.Controls.Add(cmbTargetBed);

            btnAppendToBed = new Button {
                Text = string.Format("➕ ต่อท้ายเตียง {0:D2}", targetBed),
                Location = new Point(196, 9),
                Size = new Size(175, 36),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnAppendToBed.FlatAppearance.BorderSize = 0;
            btnAppendToBed.Click += (s, e) => AppendPreviewToBed();
            pnlBottom.Controls.Add(btnAppendToBed);

            btnCopy = new Button {
                Text = "📋 คัดลอก (e-PHIS)",
                Location = new Point(380, 9),
                Size = new Size(150, 36),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) => {
                if (!string.IsNullOrWhiteSpace(txtPreview.Text)) {
                    try { Clipboard.SetDataObject(BedNotesManager.NormalizeNewlines(txtPreview.Text), true, 5, 50); } catch {}
                    if (context != null) context.ShowNotification("คัดลอกข้อความจากฟอร์มลงคลิปบอร์ดเรียบร้อยแล้ว");
                }
            };
            pnlBottom.Controls.Add(btnCopy);

            Button btnClose = new Button {
                Text = "ปิด (Esc)",
                Size = new Size(92, 36),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(this.ClientSize.Width - 106, 9),
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(btnClose);
            pnlBottom.Resize += (s, e) => btnClose.Location = new Point(pnlBottom.ClientSize.Width - btnClose.Width - 14, 9);

            // Center Layout: Left (Tabs/Fields) + Splitter + Right (Live Preview)
            Panel pnlLeft = new Panel { Dock = DockStyle.Left, Width = 455, Padding = new Padding(10) };
            Splitter splitter = new Splitter { Dock = DockStyle.Left, Width = 5, BackColor = Color.FromArgb(203, 213, 225) };
            Panel pnlRight = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };

            Label lblPrev = new Label {
                Text = "📄 ตัวอย่างข้อความพร้อมบันทึก (แก้ไขเพิ่มเติมได้ทันที):",
                Dock = DockStyle.Top,
                Height = 26,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 23, 42)
            };
            txtPreview = new TextBox {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Leelawadee UI", 10.5f),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            pnlRight.Controls.Add(txtPreview);
            pnlRight.Controls.Add(lblPrev);

            tabs = new TabControl { Dock = DockStyle.Fill };
            tabs.SelectedIndexChanged += (s, e) => {
                if (tabs.SelectedIndex == 0) UpdateQuickFormPreview();
                else UpdateTemplatePreview();
            };

            // Tab 1: Smart Clinical Forms
            TabPage tpQuick = new TabPage("⚡ ฟอร์มคลินิกสำเร็จรูป (4 แบบ)");
            tpQuick.BackColor = Color.White;
            tpQuick.Padding = new Padding(8);

            cmbQuickForm = new ComboBox {
                Dock = DockStyle.Top,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold)
            };
            cmbQuickForm.Items.AddRange(new object[] {
                "🩺 1. สัญญาณชีพ & ออกซิเจน (V/S & O2)",
                "😣 2. ประเมินความปวด & ให้ยาแก้ปวด (Pain DAR)",
                "🦶 3. ประเมิน CMS / 5Ps (Ortho Neuro-Vascular)",
                "🩸 4. สังเกตแผลผ่าตัด & สายระบาย (Wound & Drain)"
            });
            cmbQuickForm.SelectedIndex = 0;
            cmbQuickForm.SelectedIndexChanged += (s, e) => LoadQuickForm(cmbQuickForm.SelectedIndex);

            pnlQuickFields = new FlowLayoutPanel {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(2, 8, 2, 8)
            };
            tpQuick.Controls.Add(pnlQuickFields);
            tpQuick.Controls.Add(cmbQuickForm);

            // Tab 2: Auto "..." Filler for Any of 142 Templates
            TabPage tpTpl = new TabPage("📚 เติมช่อง ... จากคลัง 142 เทมเพลต");
            tpTpl.BackColor = Color.White;
            tpTpl.Padding = new Padding(8);

            Panel pnlTplTop = new Panel { Dock = DockStyle.Top, Height = 64 };
            txtTplSearch = new TextBox {
                Location = new Point(0, 2),
                Width = 415,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Leelawadee UI", 9.25f)
            };
            txtTplSearch.TextChanged += (s, e) => PopulateTemplateCombo(txtTplSearch.Text);
            pnlTplTop.Controls.Add(txtTplSearch);

            cmbTemplates = new ComboBox {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new Point(0, 32),
                Width = 415,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Leelawadee UI", 9f)
            };
            cmbTemplates.SelectedIndexChanged += (s, e) => {
                if (cmbTemplates.SelectedIndex >= 0 && cmbTemplates.SelectedIndex < filteredTemplates.Count) {
                    BuildTemplateFields(filteredTemplates[cmbTemplates.SelectedIndex]);
                }
            };
            pnlTplTop.Controls.Add(cmbTemplates);

            pnlTemplateFields = new FlowLayoutPanel {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(2, 6, 2, 8)
            };
            tpTpl.Controls.Add(pnlTemplateFields);
            tpTpl.Controls.Add(pnlTplTop);

            tabs.TabPages.Add(tpQuick);
            tabs.TabPages.Add(tpTpl);
            pnlLeft.Controls.Add(tabs);

            this.Controls.Add(pnlRight);
            this.Controls.Add(splitter);
            this.Controls.Add(pnlLeft);
            this.Controls.Add(pnlBottom);
            this.Controls.Add(pnlHeader);

            PopulateTemplateCombo("");

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) this.Close();
                else if (e.Control && e.KeyCode == Keys.Enter) {
                    AppendPreviewToBed();
                    e.Handled = true;
                }
            };
        }

        private void AddQuickTextField(string key, string label, string defaultValue = "") {
            Panel row = new Panel { Width = 395, Height = 50, Margin = new Padding(0, 0, 0, 4) };
            row.Controls.Add(new Label { Text = label, Location = new Point(2, 0), AutoSize = true, Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold), ForeColor = Color.FromArgb(51, 65, 85) });
            TextBox tb = new TextBox { Location = new Point(2, 20), Width = 385, Text = defaultValue, Font = new Font("Leelawadee UI", 9.5f) };
            tb.TextChanged += (s, e) => UpdateQuickFormPreview();
            row.Controls.Add(tb);
            pnlQuickFields.Controls.Add(row);
            quickInputs[key] = tb;
        }

        private void AddQuickComboField(string key, string label, string[] options, int defaultIdx = 0) {
            Panel row = new Panel { Width = 395, Height = 50, Margin = new Padding(0, 0, 0, 4) };
            row.Controls.Add(new Label { Text = label, Location = new Point(2, 0), AutoSize = true, Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold), ForeColor = Color.FromArgb(51, 65, 85) });
            ComboBox cb = new ComboBox { Location = new Point(2, 20), Width = 385, DropDownStyle = ComboBoxStyle.DropDown, Font = new Font("Leelawadee UI", 9.5f) };
            cb.Items.AddRange(options);
            if (options.Length > defaultIdx) cb.SelectedIndex = defaultIdx;
            cb.TextChanged += (s, e) => UpdateQuickFormPreview();
            cb.SelectedIndexChanged += (s, e) => UpdateQuickFormPreview();
            row.Controls.Add(cb);
            pnlQuickFields.Controls.Add(row);
            quickInputs[key] = cb;
        }

        private string GetVal(string key, string fallback = "...") {
            Control c;
            if (quickInputs.TryGetValue(key, out c) && c != null) {
                string t = (c.Text ?? "").Trim();
                if (!string.IsNullOrEmpty(t)) return t;
            }
            return fallback;
        }

        private void LoadQuickForm(int idx) {
            pnlQuickFields.SuspendLayout();
            pnlQuickFields.Controls.Clear();
            quickInputs.Clear();
            chkPainRemind30 = null;

            if (idx == 0) {
                AddQuickTextField("T", "อุณหภูมิ T (°C)", "36.8");
                AddQuickTextField("BP", "ความดันโลหิต BP (mmHg)", "120/80");
                AddQuickTextField("PR", "ชีพจร PR (/min)", "80");
                AddQuickTextField("RR", "การหายใจ RR (/min)", "20");
                AddQuickTextField("SpO2", "ออกซิเจนปลายนิ้ว SpO2 (%)", "99");
                AddQuickComboField("O2", "การให้ออกซิเจน", new string[] { "Room air", "O2 cannula 2 LPM", "O2 cannula 3 LPM", "O2 cannula 5 LPM", "O2 mask with bag 10 LPM" }, 0);
                AddQuickComboField("Conscious", "ระดับความรู้สึกตัว", new string[] { "รู้สึกตัวดี ถามตอบรู้เรื่อง (Alert)", "ซึมเล็กน้อย ปลุกตื่น (Drowsy)", "สับสนเป็นพักๆ" }, 0);
            } else if (idx == 1) {
                AddQuickTextField("Site", "ตำแหน่งที่ปวด", "แผลผ่าตัดเข่าขวา");
                AddQuickComboField("Score", "ระดับความปวด (Pain Score /10)", new string[] { "3", "4", "5", "6", "7", "8", "9", "10" }, 3);
                AddQuickComboField("Med", "ยาบรรเทาปวดที่ให้ตามแผนการรักษา", new string[] { "Morphine 3 mg IV", "Tramadol 50 mg IV", "Paracetamol (500) 1 tab oral", "Parecoxib 40 mg IV", "ไม่ได้ให้ยา (ดูแลแบบไม่ใช้ยา)" }, 0);
                AddQuickTextField("ReScore", "Pain Score หลังให้ยา 30 นาที (เว้นว่างไว้เติมทีหลังได้)", "");
                chkPainRemind30 = new CheckBox {
                    Text = "⏰ ตั้งเตือนประเมิน Pain Score ซ้ำในอีก 30 นาทีอัตโนมัติ",
                    Checked = true,
                    AutoSize = true,
                    ForeColor = Color.FromArgb(180, 83, 9),
                    Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                    Margin = new Padding(4, 6, 4, 4)
                };
                pnlQuickFields.Controls.Add(chkPainRemind30);
            } else if (idx == 2) {
                AddQuickComboField("Limb", "รยางค์ที่ประเมิน", new string[] { "ขาขวา", "ขาซ้าย", "แขนขวา", "แขนซ้าย" }, 0);
                AddQuickComboField("ColorTemp", "สีผิวและอุณหภูมิปลายนิ้ว", new string[] { "ปลายนิ้วอุ่น สีชมพูดี", "ปลายนิ้วเย็นเล็กน้อย สีชมพู", "ปลายนิ้วซีด/เขียวคล้ำ (ผิดปกติ)" }, 0);
                AddQuickComboField("CRT", "Capillary Refill Time (CRT)", new string[] { "< 2 วินาที", "2-3 วินาที", "> 3 วินาที (ช้าผิดปกติ)" }, 0);
                AddQuickComboField("Pulse", "ชีพจรส่วนปลาย (Dorsalis pedis / Radial)", new string[] { "คลำได้ชัดเจน (2+)", "คลำได้เบา (1+)", "คลำไม่ได้ (0) — รายงานแพทย์" }, 0);
                AddQuickComboField("MotionSens", "การขยับและความรู้สึก (Motion & Sensation)", new string[] { "กระดิกนิ้วได้ดี รับความรู้สึกปกติ ไม่มีชา", "ขยับได้เล็กน้อยเนื่องจากปวดตึง ไม่มีชา", "มีอาการชาปลายนิ้ว — รายงานแพทย์" }, 0);
            } else {
                AddQuickTextField("WoundSite", "ตำแหน่งแผลผ่าตัด", "แผลผ่าตัดเข่าขวา");
                AddQuickComboField("Dressing", "สภาพผ้าปิดแผล (สังเกตและประเมิน)", new string[] { "ผ้าปิดแผลสะอาด แห้ง แนบสนิท ไม่มีเลือด/สารคัดหลั่งซึม", "มีเลือดเก่าซึมเปื้อนเล็กน้อย ไม่ขยายวง", "มีเลือดสดซึมชุ่ม — รายงานแพทย์" }, 0);
                AddQuickComboField("DrainType", "ชนิดสายระบาย", new string[] { "Redivac drain", "Hemovac drain", "Jackson-Pratt drain", "ไม่มีสายระบาย" }, 0);
                AddQuickTextField("DrainVol", "ปริมาณสารคัดหลั่งสายระบาย (ml)", "");
                AddQuickComboField("DrainColor", "ลักษณะสีสารคัดหลั่ง", new string[] { "serosanguinous", "sanguinous", "serous", "ไม่มี" }, 0);
            }

            pnlQuickFields.ResumeLayout(true);
            UpdateQuickFormPreview();
        }

        private void UpdateQuickFormPreview() {
            int idx = cmbQuickForm.SelectedIndex;
            DateTime now = DateTime.Now;
            string ts = string.Format("{0:D2}/{1:D2}/{2} {3:D2}:{4:D2} น.", now.Day, now.Month, now.Year + 543, now.Hour, now.Minute);

            if (idx == 0) {
                txtPreview.Text = string.Format(
                    "[{0}] V/S: T {1} °C, BP {2} mmHg, PR {3} /min, RR {4} /min, SpO2 {5}% ({6}) | {7}",
                    ts, GetVal("T"), GetVal("BP"), GetVal("PR"), GetVal("RR"), GetVal("SpO2"), GetVal("O2"), GetVal("Conscious"));
            } else if (idx == 1) {
                string reScore = GetVal("ReScore", "...");
                txtPreview.Text = BedNotesManager.NormalizeNewlines(string.Format(
                    "Focus: ปวด{0}เนื่องจากเนื้อเยื่อได้รับบาดเจ็บ\r\n" +
                    "Goal: ผู้ป่วยสุขสบายขึ้น ระดับความปวดลดลง Pain score <= 3/10 และพักผ่อนได้\r\n" +
                    "Data: [{1}] ผู้ป่วยบ่นปวดบริเวณ{0} Pain score = {2}/10\r\n" +
                    "Action:\r\n" +
                    "- ประเมินตำแหน่ง ลักษณะ และระดับความรุนแรงของความปวด\r\n" +
                    "- ดูแลให้ยาบรรเทาปวด {3} ตามแผนการรักษา และเฝ้าระวังผลข้างเคียง\r\n" +
                    "- จัดท่านอนให้ผ่อนคลาย หนุนหมอนรองรับ และแนะนำเทคนิคหายใจลึกๆ ผ่อนคลาย\r\n" +
                    "Response: หลังให้การพยาบาลและให้ยาบรรเทาปวด 30 นาที ผู้ป่วยบอกอาการปวดทุเลาลง Pain score เหลือ {4}/10 สีหน้าผ่อนคลาย พักผ่อนได้ ไม่พบผลข้างเคียงจากยา",
                    GetVal("Site"), ts, GetVal("Score"), GetVal("Med"), reScore));
            } else if (idx == 2) {
                txtPreview.Text = BedNotesManager.NormalizeNewlines(string.Format(
                    "Focus: เฝ้าระวังภาวะการไหลเวียนเลือดและประสาทส่วนปลายผิดปกติ (CMS Check)\r\n" +
                    "Goal: การไหลเวียนเลือดและประสาทส่วนปลายปกติ ไม่เกิดภาวะ Compartment syndrome\r\n" +
                    "Data: [{0}] ประเมิน CMS รยางค์{1}: {2}, CRT {3}, ชีพจรส่วนปลาย{4}, {5}\r\n" +
                    "Action:\r\n" +
                    "- ประเมินอาการ 5Ps (Pain, Pallor, Pulselessness, Paresthesia, Paralysis) และ CRT\r\n" +
                    "- จัดยก{1}สูงระดับหัวใจด้วยหมอนหนุนเพื่อลดบวม และกระตุ้นให้ขยับปลายนิ้วบ่อยๆ\r\n" +
                    "Response: การไหลเวียนโลหิตและประสาทรับรู้ส่วนปลาย{1}อยู่ในเกณฑ์ปกติ ({2}, CRT {3}, ชีพจร{4}, {5}) ไม่พบภาวะ Compartment syndrome",
                    ts, GetVal("Limb"), GetVal("ColorTemp"), GetVal("CRT"), GetVal("Pulse"), GetVal("MotionSens")));
            } else {
                string dType = GetVal("DrainType");
                bool hasDrain = dType != "ไม่มีสายระบาย";
                string drainData = hasDrain ? string.Format(", มีสายระบาย {0} ออก {1} ml ลักษณะ {2}", dType, GetVal("DrainVol"), GetVal("DrainColor")) : "";
                string drainAction = hasDrain ? "\r\n- ตรวจระบบสุญญากาศของสายระบายและบันทึกปริมาณ สี ลักษณะสารคัดหลั่ง ดูแลไม่ให้สายหักพับงอหรือดึงรั้ง" : "";
                string drainResp = hasDrain ? string.Format(" สายระบาย {0} ไหลสะดวกดี มีสารคัดหลั่งออก {1} ml ลักษณะ {2}", dType, GetVal("DrainVol"), GetVal("DrainColor")) : "";
                txtPreview.Text = BedNotesManager.NormalizeNewlines(string.Format(
                    "Focus: เฝ้าระวังการติดเชื้อและภาวะแทรกซ้อนบริเวณแผลผ่าตัด\r\n" +
                    "Goal: แผลผ่าตัดแห้งสะอาด ไม่มีเลือดซึมผิดปกติ และไม่เกิดการติดเชื้อ\r\n" +
                    "Data: [{0}] {1}: {2}{3}\r\n" +
                    "Action:\r\n" +
                    "- สังเกตและประเมินสภาพผ้าปิดแผลและบริเวณรอบแผลผ่าตัด (เลือด/สารคัดหลั่งซึม อาการปวด บวม แดง ร้อน) และรายงานแพทย์หากพบความผิดปกติ\r\n" +
                    "- แนะนำผู้ป่วยระวังไม่ให้ผ้าปิดแผลเปียกน้ำและไม่แกะเกาผ้าปิดแผล{4}\r\n" +
                    "Response: ผ้าปิดแผล{1}เรียบร้อยดี ({2}) ไม่พบสัญญาณการติดเชื้อ{5}",
                    ts, GetVal("WoundSite"), GetVal("Dressing"), drainData, drainAction, drainResp));
            }
        }

        private void PopulateTemplateCombo(string query) {
            string q = (query ?? "").Trim().ToLowerInvariant();
            filteredTemplates.Clear();
            cmbTemplates.Items.Clear();

            List<TemplateItem> all = context != null ? context.GetTemplates() : null;
            if (all == null) return;

            foreach (var item in all) {
                if (string.IsNullOrEmpty(q) ||
                    (item.Shortcut ?? "").ToLowerInvariant().Contains(q) ||
                    (item.Title ?? "").ToLowerInvariant().Contains(q) ||
                    (item.Category ?? "").ToLowerInvariant().Contains(q)) {
                    filteredTemplates.Add(item);
                    int blankCount = RxEllipsis.Matches(item.Content ?? "").Count;
                    cmbTemplates.Items.Add(string.Format("[{0}] {1} ({2} ช่องว่าง)", item.Shortcut, item.Title, blankCount));
                }
            }
            if (cmbTemplates.Items.Count > 0) cmbTemplates.SelectedIndex = 0;
        }

        private void SelectTemplate(TemplateItem item) {
            if (item == null) return;
            for (int i = 0; i < filteredTemplates.Count; i++) {
                if (string.Equals(filteredTemplates[i].Shortcut, item.Shortcut, StringComparison.OrdinalIgnoreCase)) {
                    cmbTemplates.SelectedIndex = i;
                    return;
                }
            }
            BuildTemplateFields(item);
        }

        private void BuildTemplateFields(TemplateItem item) {
            activeTemplate = item;
            activeBlanks.Clear();
            pnlTemplateFields.SuspendLayout();
            pnlTemplateFields.Controls.Clear();

            string content = BedNotesManager.NormalizeNewlines(item != null ? item.Content : "");
            MatchCollection matches = RxEllipsis.Matches(content);

            if (matches.Count == 0) {
                pnlTemplateFields.Controls.Add(new Label {
                    Text = "✅ เทมเพลตนี้ไม่มีช่องว่าง (...) พร้อมนำไปต่อท้ายเตียงได้ทันที",
                    AutoSize = true,
                    ForeColor = Color.FromArgb(21, 128, 61),
                    Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                    Margin = new Padding(4, 12, 4, 8)
                });
            } else {
                int idx = 1;
                foreach (Match m in matches) {
                    int ctxStart = Math.Max(0, m.Index - 32);
                    string before = content.Substring(ctxStart, m.Index - ctxStart);
                    int nl = before.LastIndexOf('\n');
                    if (nl >= 0) before = before.Substring(nl + 1);
                    before = before.Trim();
                    int afterEnd = Math.Min(content.Length, m.Index + m.Length + 16);
                    string after = content.Substring(m.Index + m.Length, afterEnd - (m.Index + m.Length));
                    int nl2 = after.IndexOfAny(new char[] { '\r', '\n', ',' });
                    if (nl2 >= 0) after = after.Substring(0, nl2);
                    after = after.Trim();

                    string fieldLabel = string.Format("ช่องที่ {0}: {1} [___] {2}", idx, before, after).Trim();
                    Panel row = new Panel { Width = 395, Height = 50, Margin = new Padding(0, 0, 0, 4) };
                    row.Controls.Add(new Label {
                        Text = fieldLabel,
                        Location = new Point(2, 0),
                        Width = 390,
                        Height = 18,
                        AutoEllipsis = true,
                        Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold),
                        ForeColor = Color.FromArgb(51, 65, 85)
                    });
                    TextBox tb = new TextBox {
                        Location = new Point(2, 20),
                        Width = 385,
                        Font = new Font("Leelawadee UI", 9.5f)
                    };
                    tb.TextChanged += (s, e) => UpdateTemplatePreview();
                    row.Controls.Add(tb);
                    pnlTemplateFields.Controls.Add(row);

                    activeBlanks.Add(new BlankField {
                        StartIndex = m.Index,
                        Length = m.Length,
                        Label = fieldLabel,
                        Input = tb
                    });
                    idx++;
                }
            }

            pnlTemplateFields.ResumeLayout(true);
            UpdateTemplatePreview();
        }

        private void UpdateTemplatePreview() {
            if (activeTemplate == null) return;
            string content = BedNotesManager.NormalizeNewlines(activeTemplate.Content ?? "");
            if (activeBlanks.Count == 0) {
                txtPreview.Text = content;
                return;
            }
            StringBuilder sb = new StringBuilder(content.Length + 64);
            int cursor = 0;
            for (int i = 0; i < activeBlanks.Count; i++) {
                BlankField bf = activeBlanks[i];
                if (bf.StartIndex >= cursor) {
                    sb.Append(content, cursor, bf.StartIndex - cursor);
                    string val = (bf.Input != null && !string.IsNullOrWhiteSpace(bf.Input.Text)) ? bf.Input.Text.Trim() : "...";
                    sb.Append(val);
                    cursor = bf.StartIndex + bf.Length;
                }
            }
            if (cursor < content.Length) sb.Append(content, cursor, content.Length - cursor);
            txtPreview.Text = sb.ToString();
        }

        private void AppendPreviewToBed() {
            string text = (txtPreview.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) return;

            if (tabs.SelectedIndex == 0 && cmbQuickForm.SelectedIndex == 1 && chkPainRemind30 != null && chkPainRemind30.Checked) {
                if (context != null && context.ReminderManager != null) {
                    context.ReminderManager.Add(targetBed, "ประเมิน Pain Score ซ้ำหลังให้ยาแก้ปวด (30 นาที)", DateTime.Now.AddMinutes(30));
                }
            }

            if (context != null) {
                context.InsertToBedNote(
                    targetBed,
                    BedNotesManager.NormalizeNewlines(text),
                    string.Format("ต่อท้ายข้อความจากฟอร์มกรอกด่วนลงเตียง {0:D2} เรียบร้อยแล้ว", targetBed),
                    "📝 สำรองก่อนแทรกจากฟอร์มกรอกด่วน (ต่อท้าย)"
                );
            }
            this.Close();
        }
    }
}
