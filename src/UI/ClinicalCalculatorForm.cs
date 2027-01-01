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
    public class ClinicalCalculatorForm : Form {
        private ExpanderContext context;
        private int currentBed = 1;
        private IntPtr lastActiveWindow = IntPtr.Zero;

        // Top UI
        private ComboBox cmbBedSelector;
        private TabControl tabControl;

        // Tab 1: SOS Score
        private NumericUpDown numSosTemp;
        private NumericUpDown numSosSBP;
        private NumericUpDown numSosDBP;
        private NumericUpDown numSosHR;
        private NumericUpDown numSosRR;
        private NumericUpDown numSosSpO2;
        private ComboBox cmbSosAVPU;
        private ComboBox cmbSosUrine;
        private CheckBox chkSosO2;
        private Label lblSosScoreBig;
        private Label lblSosBadge;
        private Label lblSosBreakdown;
        private Label lblSosAdvice;
        private TextBox txtSosPreview;
        private Button btnSosInsert;

        // Tab 2: MAP & Shock Index
        private NumericUpDown numMapSBP;
        private NumericUpDown numMapDBP;
        private NumericUpDown numMapHR;
        private Label lblMapValueBig;
        private Label lblMapBadge;
        private Label lblMapAdvice;
        private Label lblSiValueBig;
        private Label lblPpValue;
        private TextBox txtMapPreview;
        private Button btnMapInsert;

        // Tab 3: IV Drop Rate
        private ComboBox cmbIvFluid;
        private NumericUpDown numIvVolume;
        private NumericUpDown numIvHours;
        private NumericUpDown numIvMinutes;
        private ComboBox cmbIvDropFactor;
        private Label lblIvRateBig;
        private Label lblIvDropsBig;
        private Label lblIvInterval;
        private Label lblIvFinishTime;
        private TextBox txtIvPreview;
        private Button btnIvInsert;

        // Tab 4: Inotrope & Drug Drip
        private bool isUpdatingDrip = false;
        private NumericUpDown numDripWeight;
        private ComboBox cmbDrugPreset;
        private Panel pnlCustomDrug;
        private NumericUpDown numCustomDrugMg;
        private NumericUpDown numCustomFluidMl;
        private RadioButton radModeDoseToRate;
        private RadioButton radModeRateToDose;
        private NumericUpDown numDose;
        private Label lblDoseUnit;
        private NumericUpDown numPumpRate;
        private Label lblDripResultBig;
        private Label lblDripSubtitle;
        private Label lblDripSafetyAdvice;
        private TextBox txtDripPreview;
        private Button btnDripInsert;

        // Tab 5: Renal Function (CrCl) & BMI
        private RadioButton radGenderMale;
        private RadioButton radGenderFemale;
        private NumericUpDown numRenalAge;
        private NumericUpDown numRenalWeight;
        private NumericUpDown numRenalHeight;
        private NumericUpDown numRenalCr;
        private Label lblCrClBig;
        private Label lblCkdStageBadge;
        private Label lblRenalAdvice;
        private Label lblBmiBig;
        private Label lblBmiBadge;
        private Label lblIbw;
        private TextBox txtRenalPreview;
        private Button btnRenalInsert;

        // Tab 6: Arterial Blood Gas (ABG) Interpreter
        private NumericUpDown numAbgPH;
        private NumericUpDown numAbgPaCO2;
        private NumericUpDown numAbgHCO3;
        private NumericUpDown numAbgPaO2;
        private NumericUpDown numAbgFiO2;
        private Label lblAbgDiagnosisBig;
        private Label lblAbgOxygenationBadge;
        private Label lblAbgExpectedComp;
        private Label lblAbgAdvice;
        private TextBox txtAbgPreview;
        private Button btnAbgInsert;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public ClinicalCalculatorForm(ExpanderContext ctx) {
            context = ctx;
            InitializeUI();
        }

        private void InitializeUI() {
            this.Text = "🧮 เครื่องมือคำนวณและแจ้งเตือนค่าวิกฤตทางการพยาบาล (Clinical Calculators & Early Warning) (Alt+C)";
            this.Size = new Size(960, 710);
            this.MinimumSize = new Size(880, 640);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            this.BackColor = Color.FromArgb(248, 250, 252);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            // --- Top Banner Panel ---
            Panel pnlTopBanner = new Panel();
            pnlTopBanner.Dock = DockStyle.Top;
            pnlTopBanner.Height = 60;
            pnlTopBanner.BackColor = Color.FromArgb(13, 148, 136); // Teal

            Label lblTitle = new Label();
            lblTitle.Text = "🧮 ระบบคำนวณและแจ้งเตือนค่าวิกฤตทางการพยาบาล (Clinical Calculators)";
            lblTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(14, 8);
            lblTitle.AutoSize = true;
            pnlTopBanner.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "ประเมินสัญญาณเตือนวิกฤต SOS, ความดันเฉลี่ย MAP, อัตราสารน้ำ IV, ยาดริปฉุกเฉิน และไต CrCl/BMI";
            lblSub.Font = new Font("Segoe UI", 9f);
            lblSub.ForeColor = Color.FromArgb(204, 251, 241);
            lblSub.Location = new Point(16, 33);
            lblSub.AutoSize = true;
            pnlTopBanner.Controls.Add(lblSub);

            Label lblTarget = new Label();
            lblTarget.Text = "เตียงเป้าหมาย:";
            lblTarget.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTarget.ForeColor = Color.White;
            lblTarget.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblTarget.Location = new Point(690, 18);
            lblTarget.AutoSize = true;
            pnlTopBanner.Controls.Add(lblTarget);

            cmbBedSelector = new ComboBox();
            cmbBedSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBedSelector.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            cmbBedSelector.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cmbBedSelector.Location = new Point(788, 14);
            cmbBedSelector.Size = new Size(138, 31);
            int maxBeds = (context != null) ? context.TotalBeds : (Program.CurrentContext != null ? Program.CurrentContext.TotalBeds : 30);
            for (int i = 1; i <= maxBeds; i++) {
                cmbBedSelector.Items.Add(string.Format("🛏️ เตียง {0}", i));
            }
            cmbBedSelector.SelectedIndex = 0;
            cmbBedSelector.SelectedIndexChanged += (s, e) => {
                ChangeTargetBed(cmbBedSelector.SelectedIndex + 1);
            };
            pnlTopBanner.Controls.Add(cmbBedSelector);

            this.Controls.Add(pnlTopBanner);

            // --- Main TabControl ---
            tabControl = new TabControl();
            tabControl.Dock = DockStyle.Fill;
            tabControl.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            tabControl.Padding = new Point(14, 8);

            TabPage tabSOS = new TabPage("🚨 SOS Score (วิกฤต/MEWS)");
            tabSOS.BackColor = Color.FromArgb(248, 250, 252);
            BuildSosTab(tabSOS);
            tabControl.TabPages.Add(tabSOS);

            TabPage tabMAP = new TabPage("💓 MAP & Shock Index");
            tabMAP.BackColor = Color.FromArgb(248, 250, 252);
            BuildMapTab(tabMAP);
            tabControl.TabPages.Add(tabMAP);

            TabPage tabIV = new TabPage("💧 IV Infusion & Drop Rate");
            tabIV.BackColor = Color.FromArgb(248, 250, 252);
            BuildIvTab(tabIV);
            tabControl.TabPages.Add(tabIV);

            TabPage tabDrips = new TabPage("💉 Inotrope & ยาดริปฉุกเฉิน");
            tabDrips.BackColor = Color.FromArgb(248, 250, 252);
            BuildDripsTab(tabDrips);
            tabControl.TabPages.Add(tabDrips);

            TabPage tabRenal = new TabPage("🫘 CrCl (ไต) & BMI");
            tabRenal.BackColor = Color.FromArgb(248, 250, 252);
            BuildRenalTab(tabRenal);
            tabControl.TabPages.Add(tabRenal);

            TabPage tabABG = new TabPage("🫁 แปลผลก๊าซในเลือด (ABG)");
            tabABG.BackColor = Color.FromArgb(248, 250, 252);
            BuildAbgTab(tabABG);
            tabControl.TabPages.Add(tabABG);

            this.Controls.Add(tabControl);
            tabControl.BringToFront();

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) {
                    this.Hide();
                }
            };

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    this.Hide();
                }
            };
        }

        private void ChangeTargetBed(int bedNum) {
            int maxBeds = (context != null) ? context.TotalBeds : (Program.CurrentContext != null ? Program.CurrentContext.TotalBeds : 30);
            if (bedNum < 1 || bedNum > maxBeds) return;
            currentBed = bedNum;
            string bedText = string.Format("🛏️ บันทึกลงเตียง {0}", currentBed);
            if (btnSosInsert != null) btnSosInsert.Text = bedText;
            if (btnMapInsert != null) btnMapInsert.Text = bedText;
            if (btnIvInsert != null) btnIvInsert.Text = bedText;
            if (btnDripInsert != null) btnDripInsert.Text = bedText;
            if (btnRenalInsert != null) btnRenalInsert.Text = bedText;
            if (btnAbgInsert != null) btnAbgInsert.Text = bedText;
        }

        private string GetTimestampHeader() {
            DateTime now = DateTime.Now;
            int thaiYear = now.Year + 543;
            return string.Format("{0:D2}/{1:D2}/{2} {3:D2}:{4:D2} น.", now.Day, now.Month, thaiYear, now.Hour, now.Minute);
        }

        // ==========================================
        // TAB 1: SOS SCORE (MEWS)
        // ==========================================
        private void BuildSosTab(TabPage page) {
            // Left Input Panel
            Panel pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 440;
            pnlLeft.Padding = new Padding(14);
            pnlLeft.AutoScroll = true;

            int y = 10;
            Label lblHeader = new Label();
            lblHeader.Text = "พารามิเตอร์สัญญาณชีพ (Vital Signs):";
            lblHeader.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblHeader.ForeColor = Color.FromArgb(15, 23, 42);
            lblHeader.Location = new Point(14, y);
            lblHeader.AutoSize = true;
            pnlLeft.Controls.Add(lblHeader);

            y += 32;
            pnlLeft.Controls.Add(CreateLbl("อุณหภูมิกาย BT (°C):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ปกติ 36.5 - 37.4)", 230, y, false));
            y += 24;
            numSosTemp = CreateNum(36.8m, 32.0m, 43.0m, 0.1m, 1, 14, y, 160, (s, e) => RecalcSos());
            pnlLeft.Controls.Add(numSosTemp);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ความดัน Systolic BP (mmHg):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ปกติ 101 - 180)", 230, y, false));
            y += 24;
            numSosSBP = CreateNum(120m, 40m, 260m, 1m, 0, 14, y, 160, (s, e) => RecalcSos());
            pnlLeft.Controls.Add(numSosSBP);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ความดัน Diastolic BP (mmHg):", 14, y, true));
            y += 24;
            numSosDBP = CreateNum(80m, 20m, 180m, 1m, 0, 14, y, 160, (s, e) => RecalcSos());
            pnlLeft.Controls.Add(numSosDBP);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ชีพจร Pulse Rate / HR (bpm):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ปกติ 51 - 100)", 230, y, false));
            y += 24;
            numSosHR = CreateNum(78m, 20m, 240m, 1m, 0, 14, y, 160, (s, e) => RecalcSos());
            pnlLeft.Controls.Add(numSosHR);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("อัตราการหายใจ RR (ครั้ง/นาที):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ปกติ 9 - 20)", 230, y, false));
            y += 24;
            numSosRR = CreateNum(18m, 4m, 60m, 1m, 0, 14, y, 160, (s, e) => RecalcSos());
            pnlLeft.Controls.Add(numSosRR);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ความอิ่มตัวออกซิเจน SpO2 (%):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ปกติ >= 95%)", 230, y, false));
            y += 24;
            numSosSpO2 = CreateNum(98m, 50m, 100m, 1m, 0, 14, y, 160, (s, e) => RecalcSos());
            pnlLeft.Controls.Add(numSosSpO2);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ระดับความรู้สึกตัว (AVPU Scale):", 14, y, true));
            y += 24;
            cmbSosAVPU = new ComboBox();
            cmbSosAVPU.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSosAVPU.Font = new Font("Segoe UI", 10f);
            cmbSosAVPU.Location = new Point(14, y);
            cmbSosAVPU.Size = new Size(390, 29);
            cmbSosAVPU.Items.Add("A - รู้สึกตัวดี ถามตอบรู้เรื่อง (Alert) [0 คะแนน]");
            cmbSosAVPU.Items.Add("V - ตอบสนองต่อเสียงเรียก (Voice) [1 คะแนน]");
            cmbSosAVPU.Items.Add("P - ตอบสนองต่อความเจ็บปวด (Pain) [2 คะแนน]");
            cmbSosAVPU.Items.Add("U - หมดสติ ไม่ตอบสนอง (Unresponsive) [3 คะแนน]");
            cmbSosAVPU.SelectedIndex = 0;
            cmbSosAVPU.SelectedIndexChanged += (s, e) => RecalcSos();
            pnlLeft.Controls.Add(cmbSosAVPU);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ปริมาณปัสสาวะ (Urine Output):", 14, y, true));
            y += 24;
            cmbSosUrine = new ComboBox();
            cmbSosUrine.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbSosUrine.Font = new Font("Segoe UI", 10f);
            cmbSosUrine.Location = new Point(14, y);
            cmbSosUrine.Size = new Size(390, 29);
            cmbSosUrine.Items.Add("ปกติ: ออกดี > 30 ml/hr [0 คะแนน]");
            cmbSosUrine.Items.Add("ลดลง: 20 - 30 ml/hr [1 คะแนน]");
            cmbSosUrine.Items.Add("วิกฤต: < 20 ml/hr หรือไม่ออก 2 ชม. [2 คะแนน]");
            cmbSosUrine.SelectedIndex = 0;
            cmbSosUrine.SelectedIndexChanged += (s, e) => RecalcSos();
            pnlLeft.Controls.Add(cmbSosUrine);

            y += 36;
            chkSosO2 = new CheckBox();
            chkSosO2.Text = "ผู้ป่วยได้รับการ On ออกซิเจน (Oxygen therapy)";
            chkSosO2.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            chkSosO2.Location = new Point(14, y);
            chkSosO2.Size = new Size(390, 26);
            chkSosO2.CheckedChanged += (s, e) => RecalcSos();
            pnlLeft.Controls.Add(chkSosO2);

            page.Controls.Add(pnlLeft);

            // Right Result & Preview Panel
            Panel pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.Padding = new Padding(12);
            pnlRight.BackColor = Color.White;

            // Result Card
            Panel pnlCard = new Panel();
            pnlCard.Dock = DockStyle.Top;
            pnlCard.Height = 160;
            pnlCard.BackColor = Color.FromArgb(240, 253, 250);
            pnlCard.BorderStyle = BorderStyle.FixedSingle;
            pnlCard.Padding = new Padding(12);

            lblSosScoreBig = new Label();
            lblSosScoreBig.Text = "SOS Score: 0";
            lblSosScoreBig.Font = new Font("Segoe UI", 22f, FontStyle.Bold);
            lblSosScoreBig.ForeColor = Color.FromArgb(15, 118, 110);
            lblSosScoreBig.Location = new Point(12, 10);
            lblSosScoreBig.AutoSize = true;
            pnlCard.Controls.Add(lblSosScoreBig);

            lblSosBadge = new Label();
            lblSosBadge.Text = "🟢 สัญญาณชีพปกติ / เสี่ยงต่ำ (Low Risk)";
            lblSosBadge.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            lblSosBadge.ForeColor = Color.FromArgb(22, 101, 52);
            lblSosBadge.Location = new Point(16, 52);
            lblSosBadge.AutoSize = true;
            pnlCard.Controls.Add(lblSosBadge);

            lblSosBreakdown = new Label();
            lblSosBreakdown.Text = "BT: 0 | SBP: 0 | HR: 0 | RR: 0 | SpO2: 0 | AVPU: 0 | Urine: 0";
            lblSosBreakdown.Font = new Font("Segoe UI", 9f);
            lblSosBreakdown.ForeColor = Color.FromArgb(71, 85, 105);
            lblSosBreakdown.Location = new Point(16, 78);
            lblSosBreakdown.AutoSize = true;
            pnlCard.Controls.Add(lblSosBreakdown);

            lblSosAdvice = new Label();
            lblSosAdvice.Text = "แนวทางการพยาบาล: ติดตามและบันทึกสัญญาณชีพตามรอบปกติทุก 4 ชั่วโมง";
            lblSosAdvice.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSosAdvice.ForeColor = Color.FromArgb(30, 41, 59);
            lblSosAdvice.Location = new Point(16, 104);
            lblSosAdvice.Size = new Size(460, 46);
            pnlCard.Controls.Add(lblSosAdvice);

            pnlRight.Controls.Add(pnlCard);

            // Action Buttons Panel
            Panel pnlActions = new Panel();
            pnlActions.Dock = DockStyle.Bottom;
            pnlActions.Height = 52;
            pnlActions.BackColor = Color.FromArgb(241, 245, 249);
            pnlActions.Padding = new Padding(6);

            btnSosInsert = CreateActionButton("🛏️ บันทึกลงเตียง 1", Color.FromArgb(13, 148, 136), Color.White, (s, e) => {
                context.InsertToBedNote(currentBed, txtSosPreview.Text);
            });
            pnlActions.Controls.Add(btnSosInsert);

            Button btnSosCopy = CreateActionButton("📋 คัดลอก (Copy)", Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), (s, e) => {
                CopyText(txtSosPreview.Text);
            });
            btnSosCopy.Left = btnSosInsert.Right + 8;
            pnlActions.Controls.Add(btnSosCopy);

            Button btnSosPaste = CreateActionButton("🚀 วางลง e-PHIS ทันที", Color.FromArgb(15, 118, 110), Color.White, (s, e) => {
                PasteDirectly(txtSosPreview.Text);
            });
            btnSosPaste.Left = btnSosCopy.Right + 8;
            pnlActions.Controls.Add(btnSosPaste);

            pnlRight.Controls.Add(pnlActions);

            // Preview Text Box
            Label lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "📝 ตัวอย่างข้อความบันทึก Nurse Note (แก้ไขก่อนแทรกได้):";
            lblPreviewTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPreviewTitle.Location = new Point(12, 172);
            lblPreviewTitle.AutoSize = true;
            pnlRight.Controls.Add(lblPreviewTitle);

            txtSosPreview = new TextBox();
            txtSosPreview.Multiline = true;
            txtSosPreview.ScrollBars = ScrollBars.Vertical;
            txtSosPreview.Font = new Font("Leelawadee UI", 9.5f);
            txtSosPreview.Location = new Point(12, 198);
            txtSosPreview.Size = new Size(pnlRight.Width - 24, 230);
            txtSosPreview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pnlRight.Controls.Add(txtSosPreview);

            page.Controls.Add(pnlRight);
            pnlRight.BringToFront();

            RecalcSos();
        }

        private void RecalcSos() {
            if (numSosTemp == null) return;

            decimal bt = numSosTemp.Value;
            decimal sbp = numSosSBP.Value;
            decimal dbp = numSosDBP.Value;
            decimal hr = numSosHR.Value;
            decimal rr = numSosRR.Value;
            decimal spo2 = numSosSpO2.Value;
            int avpuIdx = cmbSosAVPU != null ? cmbSosAVPU.SelectedIndex : 0;
            if (avpuIdx < 0) avpuIdx = 0;
            int urineIdx = cmbSosUrine != null ? cmbSosUrine.SelectedIndex : 0;
            if (urineIdx < 0) urineIdx = 0;
            bool onO2 = chkSosO2 != null && chkSosO2.Checked;

            int btScore = 0;
            if (bt < 35.0m) btScore = 3;
            else if (bt <= 36.0m) btScore = 1;
            else if (bt <= 38.0m) btScore = 0;
            else if (bt <= 38.4m) btScore = 1;
            else btScore = 2;

            int sbpScore = 0;
            if (sbp <= 80m) sbpScore = 3;
            else if (sbp <= 90m) sbpScore = 2;
            else if (sbp <= 100m) sbpScore = 1;
            else if (sbp <= 180m) sbpScore = 0;
            else if (sbp <= 199m) sbpScore = 1;
            else sbpScore = 2;

            int hrScore = 0;
            if (hr <= 40m) hrScore = 3;
            else if (hr <= 50m) hrScore = 1;
            else if (hr <= 100m) hrScore = 0;
            else if (hr <= 110m) hrScore = 1;
            else if (hr <= 129m) hrScore = 2;
            else hrScore = 3;

            int rrScore = 0;
            if (rr <= 8m) rrScore = 3;
            else if (rr <= 20m) rrScore = 0;
            else if (rr <= 25m) rrScore = 2;
            else rrScore = 3;

            int spo2Score = 0;
            if (spo2 >= 95m) spo2Score = 0;
            else if (spo2 >= 90m) spo2Score = 1;
            else if (spo2 >= 85m) spo2Score = 2;
            else spo2Score = 3;

            int avpuScore = avpuIdx;
            int urineScore = urineIdx;

            int totalScore = btScore + sbpScore + hrScore + rrScore + spo2Score + avpuScore + urineScore;
            bool hasItem3 = (btScore == 3 || sbpScore == 3 || hrScore == 3 || rrScore == 3 || spo2Score == 3 || avpuScore == 3);

            string riskTitle;
            Color badgeColor;
            string adviceText;

            if (totalScore >= 4 || hasItem3) {
                riskTitle = "🔴 วิกฤต / เสี่ยงสูงมาก (Code SOS / High Risk)";
                badgeColor = Color.FromArgb(220, 38, 38);
                adviceText = "แนวทางการพยาบาล: รายงานแพทย์ทันที (RRT Call), เตรียม Emergency Cart, Monitor V/S ทุก 15-30 นาที, เตรียม O2 และเปิดเส้น IV Fluid";
            } else if (totalScore >= 2) {
                riskTitle = "🟡 เฝ้าระวัง / เสี่ยงปานกลาง (Medium Risk)";
                badgeColor = Color.FromArgb(217, 119, 6);
                adviceText = "แนวทางการพยาบาล: วัด V/S ทุก 1-2 ชั่วโมง, ประเมินอาการซ้ำ, แจ้ง In-charge nurse, หากอาการไม่ดีขึ้นให้รายงานแพทย์";
            } else {
                riskTitle = "🟢 สัญญาณชีพปกติ / เสี่ยงต่ำ (Low Risk)";
                badgeColor = Color.FromArgb(22, 101, 52);
                adviceText = "แนวทางการพยาบาล: ติดตามและบันทึกสัญญาณชีพตามรอบปกติของหอผู้ป่วยทุก 4 ชั่วโมง";
            }

            lblSosScoreBig.Text = string.Format("SOS Score: {0} คะแนน", totalScore);
            lblSosScoreBig.ForeColor = badgeColor;
            lblSosBadge.Text = riskTitle;
            lblSosBadge.ForeColor = badgeColor;
            lblSosBreakdown.Text = string.Format("BT: {0} | SBP: {1} | HR: {2} | RR: {3} | SpO2: {4} | AVPU: {5} | ปัสสาวะ: {6}",
                btScore, sbpScore, hrScore, rrScore, spo2Score, avpuScore, urineScore);
            lblSosAdvice.Text = adviceText;

            string avpuDesc = avpuIdx == 0 ? "Alert (รู้สึกตัวดี)" : (avpuIdx == 1 ? "Voice (เรียกตอบ)" : (avpuIdx == 2 ? "Pain (เจ็บตอบ)" : "Unresponsive (หมดสติ)"));
            string urineDesc = urineIdx == 0 ? ">30 ml/hr (ปกติ)" : (urineIdx == 1 ? "20-30 ml/hr" : "<20 ml/hr (ออกน้อย/ไม่ออก)");

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[ประเมินสัญญาณเตือนวิกฤต SOS Score]");
            sb.AppendLine(string.Format("- เวลา: {0}", GetTimestampHeader()));
            sb.AppendLine(string.Format("- V/S: BT {0:F1}°C, BP {1}/{2} mmHg, PR {3} bpm, RR {4} /min, SpO2 {5}%{6}", 
                bt, sbp, dbp, hr, rr, spo2, onO2 ? " (On O2)" : " (Room air)"));
            sb.AppendLine(string.Format("- การประเมิน: AVPU: {0}, ปัสสาวะ: {1}", avpuDesc, urineDesc));
            sb.AppendLine(string.Format("- รวม SOS Score = {0} คะแนน [{1}]", totalScore, riskTitle));
            sb.AppendLine(string.Format("- การพยาบาล: {0}", adviceText.Replace("แนวทางการพยาบาล: ", "")));

            txtSosPreview.Text = sb.ToString();
        }

        // ==========================================
        // TAB 2: MAP & SHOCK INDEX
        // ==========================================
        private void BuildMapTab(TabPage page) {
            Panel pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 440;
            pnlLeft.Padding = new Padding(14);

            int y = 14;
            pnlLeft.Controls.Add(CreateLbl("ค่าความดันและสัญญาณชีพ:", 14, y, true));

            y += 32;
            pnlLeft.Controls.Add(CreateLbl("Systolic BP (ตัวบน, mmHg):", 14, y, true));
            y += 24;
            numMapSBP = CreateNum(110m, 40m, 260m, 1m, 0, 14, y, 160, (s, e) => RecalcMap());
            pnlLeft.Controls.Add(numMapSBP);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("Diastolic BP (ตัวล่าง, mmHg):", 14, y, true));
            y += 24;
            numMapDBP = CreateNum(70m, 20m, 180m, 1m, 0, 14, y, 160, (s, e) => RecalcMap());
            pnlLeft.Controls.Add(numMapDBP);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("Heart Rate / ชีพจร (bpm):", 14, y, true));
            y += 24;
            numMapHR = CreateNum(78m, 20m, 240m, 1m, 0, 14, y, 160, (s, e) => RecalcMap());
            pnlLeft.Controls.Add(numMapHR);

            y += 44;
            Label lblInfo = new Label();
            lblInfo.Text = "💡 เกณฑ์ทางคลินิกที่สำคัญ:\n" +
                           "• MAP < 65 mmHg: เลือดไปเลี้ยงอวัยวะสำคัญไม่พอ (เสี่ยงช็อก/ไตวาย)\n" +
                           "• Shock Index > 0.9: สงสัยภาวะช็อกแอบแฝง (Occult Shock)\n" +
                           "• Pulse Pressure < 30 mmHg: Narrow pulse pressure (Hypovolemia)";
            lblInfo.Font = new Font("Segoe UI", 9f);
            lblInfo.ForeColor = Color.FromArgb(71, 85, 105);
            lblInfo.Location = new Point(14, y);
            lblInfo.Size = new Size(410, 80);
            pnlLeft.Controls.Add(lblInfo);

            page.Controls.Add(pnlLeft);

            // Right Panel
            Panel pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.Padding = new Padding(12);
            pnlRight.BackColor = Color.White;

            Panel pnlCard = new Panel();
            pnlCard.Dock = DockStyle.Top;
            pnlCard.Height = 175;
            pnlCard.BackColor = Color.FromArgb(240, 253, 250);
            pnlCard.BorderStyle = BorderStyle.FixedSingle;
            pnlCard.Padding = new Padding(12);

            lblMapValueBig = new Label();
            lblMapValueBig.Text = "MAP = 83.3 mmHg";
            lblMapValueBig.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
            lblMapValueBig.ForeColor = Color.FromArgb(15, 118, 110);
            lblMapValueBig.Location = new Point(12, 10);
            lblMapValueBig.AutoSize = true;
            pnlCard.Controls.Add(lblMapValueBig);

            lblMapBadge = new Label();
            lblMapBadge.Text = "🟢 ปกติ: MAP >= 65 mmHg (เพียงพอต่อการกำซาบเลือด)";
            lblMapBadge.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblMapBadge.ForeColor = Color.FromArgb(22, 101, 52);
            lblMapBadge.Location = new Point(14, 52);
            lblMapBadge.AutoSize = true;
            pnlCard.Controls.Add(lblMapBadge);

            lblSiValueBig = new Label();
            lblSiValueBig.Text = "Shock Index: 0.71";
            lblSiValueBig.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblSiValueBig.ForeColor = Color.FromArgb(30, 41, 59);
            lblSiValueBig.Location = new Point(14, 78);
            lblSiValueBig.AutoSize = true;
            pnlCard.Controls.Add(lblSiValueBig);

            lblPpValue = new Label();
            lblPpValue.Text = "Pulse Pressure: 40 mmHg";
            lblPpValue.Font = new Font("Segoe UI", 9.5f);
            lblPpValue.ForeColor = Color.FromArgb(71, 85, 105);
            lblPpValue.Location = new Point(230, 78);
            lblPpValue.AutoSize = true;
            pnlCard.Controls.Add(lblPpValue);

            lblMapAdvice = new Label();
            lblMapAdvice.Text = "การพยาบาล: การไหลเวียนเลือดไปเลี้ยงสมอง ไต และหัวใจเพียงพอ ติดตาม V/S ตามปกติ";
            lblMapAdvice.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            lblMapAdvice.ForeColor = Color.FromArgb(30, 41, 59);
            lblMapAdvice.Location = new Point(14, 108);
            lblMapAdvice.Size = new Size(460, 56);
            pnlCard.Controls.Add(lblMapAdvice);

            pnlRight.Controls.Add(pnlCard);

            // Action Buttons
            Panel pnlActions = new Panel();
            pnlActions.Dock = DockStyle.Bottom;
            pnlActions.Height = 52;
            pnlActions.BackColor = Color.FromArgb(241, 245, 249);
            pnlActions.Padding = new Padding(6);

            btnMapInsert = CreateActionButton("🛏️ บันทึกลงเตียง 1", Color.FromArgb(13, 148, 136), Color.White, (s, e) => {
                context.InsertToBedNote(currentBed, txtMapPreview.Text);
            });
            pnlActions.Controls.Add(btnMapInsert);

            Button btnMapCopy = CreateActionButton("📋 คัดลอก (Copy)", Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), (s, e) => {
                CopyText(txtMapPreview.Text);
            });
            btnMapCopy.Left = btnMapInsert.Right + 8;
            pnlActions.Controls.Add(btnMapCopy);

            Button btnMapPaste = CreateActionButton("🚀 วางลง e-PHIS ทันที", Color.FromArgb(15, 118, 110), Color.White, (s, e) => {
                PasteDirectly(txtMapPreview.Text);
            });
            btnMapPaste.Left = btnMapCopy.Right + 8;
            pnlActions.Controls.Add(btnMapPaste);

            pnlRight.Controls.Add(pnlActions);

            Label lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "📝 ตัวอย่างข้อความบันทึก Nurse Note:";
            lblPreviewTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPreviewTitle.Location = new Point(12, 186);
            lblPreviewTitle.AutoSize = true;
            pnlRight.Controls.Add(lblPreviewTitle);

            txtMapPreview = new TextBox();
            txtMapPreview.Multiline = true;
            txtMapPreview.ScrollBars = ScrollBars.Vertical;
            txtMapPreview.Font = new Font("Leelawadee UI", 9.5f);
            txtMapPreview.Location = new Point(12, 212);
            txtMapPreview.Size = new Size(pnlRight.Width - 24, 215);
            txtMapPreview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pnlRight.Controls.Add(txtMapPreview);

            page.Controls.Add(pnlRight);
            pnlRight.BringToFront();

            RecalcMap();
        }

        private void RecalcMap() {
            if (numMapSBP == null) return;

            decimal sbp = numMapSBP.Value;
            decimal dbp = numMapDBP.Value;
            decimal hr = numMapHR.Value;

            decimal map = (sbp + 2.0m * dbp) / 3.0m;
            decimal pp = sbp - dbp;
            decimal si = sbp > 0 ? (hr / sbp) : 0m;

            string mapStatus;
            Color mapColor;
            string advice;

            if (map < 65.0m) {
                mapStatus = "🔴 วิกฤต: MAP < 65 mmHg (อวัยวะสำคัญขาดเลือด)";
                mapColor = Color.FromArgb(220, 38, 38);
                advice = "แนวทางการพยาบาล: ความดันเฉลี่ยไม่พอเลี้ยงอวัยวะสำคัญ เสี่ยงไตวายเฉียบพลัน/ช็อก รายงานแพทย์ทันที ให้สารน้ำ/ยากระตุ้นความดันตามแผนการรักษา";
            } else if (map > 105.0m) {
                mapStatus = "🟡 สูงกว่าปกติ (Hypertension)";
                mapColor = Color.FromArgb(217, 119, 6);
                advice = "แนวทางการพยาบาล: ความดันเฉลี่ยสูง เฝ้าระวังอาการปวดศีรษะ ตามัว คลื่นไส้ อาการทางสมอง";
            } else {
                mapStatus = "🟢 ปกติ: MAP 65 - 105 mmHg (การไหลเวียนเลือดเพียงพอ)";
                mapColor = Color.FromArgb(22, 101, 52);
                advice = "แนวทางการพยาบาล: การกำซาบเลือดของอวัยวะสำคัญอยู่ในเกณฑ์ปกติ ติดตามสัญญาณชีพตามรอบ";
            }

            string siStatus = si > 0.9m ? "🔴 วิกฤต (>0.9 เสี่ยงภาวะช็อกแอบแฝง)" : (si >= 0.7m ? "🟡 เฝ้าระวัง (0.7-0.9)" : "🟢 ปกติ (0.5-0.7)");

            lblMapValueBig.Text = string.Format("MAP = {0:F1} mmHg", map);
            lblMapValueBig.ForeColor = mapColor;
            lblMapBadge.Text = mapStatus;
            lblMapBadge.ForeColor = mapColor;
            lblSiValueBig.Text = string.Format("Shock Index: {0:F2} [{1}]", si, siStatus);
            lblPpValue.Text = string.Format("Pulse Pressure: {0} mmHg", pp);
            lblMapAdvice.Text = advice;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[ประเมิน MAP & Shock Index]");
            sb.AppendLine(string.Format("- เวลา: {0}", GetTimestampHeader()));
            sb.AppendLine(string.Format("- สัญญาณชีพ: BP {0}/{1} mmHg, PR {2} bpm", sbp, dbp, hr));
            sb.AppendLine(string.Format("- Mean Arterial Pressure (MAP) = {0:F1} mmHg [{1}]", map, mapStatus));
            sb.AppendLine(string.Format("- Pulse Pressure = {0} mmHg, Shock Index (HR/SBP) = {1:F2} [{2}]", pp, si, siStatus));
            sb.AppendLine(string.Format("- การพยาบาล: {0}", advice.Replace("แนวทางการพยาบาล: ", "")));

            txtMapPreview.Text = sb.ToString();
        }

        // ==========================================
        // TAB 3: IV INFUSION & DROP RATE
        // ==========================================
        private void BuildIvTab(TabPage page) {
            Panel pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 440;
            pnlLeft.Padding = new Padding(14);

            int y = 14;
            pnlLeft.Controls.Add(CreateLbl("คำนวณอัตราสารน้ำทางหลอดเลือดดำ:", 14, y, true));

            y += 32;
            pnlLeft.Controls.Add(CreateLbl("ชนิดสารน้ำ (IV Fluid):", 14, y, true));
            y += 24;
            cmbIvFluid = new ComboBox();
            cmbIvFluid.Font = new Font("Segoe UI", 10f);
            cmbIvFluid.Location = new Point(14, y);
            cmbIvFluid.Size = new Size(390, 29);
            cmbIvFluid.Items.Add("0.9% NSS (Normal Saline)");
            cmbIvFluid.Items.Add("5% D/NSS");
            cmbIvFluid.Items.Add("5% D/NSS/2");
            cmbIvFluid.Items.Add("Acetar (Acetated Ringer's)");
            cmbIvFluid.Items.Add("5% D/W");
            cmbIvFluid.Items.Add("Ringer's Lactate (LRS)");
            cmbIvFluid.Items.Add("10% D/W");
            cmbIvFluid.Items.Add("0.45% NSS");
            cmbIvFluid.SelectedIndex = 0;
            cmbIvFluid.SelectedIndexChanged += (s, e) => RecalcIv();
            cmbIvFluid.TextChanged += (s, e) => RecalcIv();
            pnlLeft.Controls.Add(cmbIvFluid);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ปริมาตรสารน้ำทั้งหมด (Total Volume, ml):", 14, y, true));
            y += 24;
            numIvVolume = CreateNum(1000m, 10m, 5000m, 50m, 0, 14, y, 160, (s, e) => RecalcIv());
            pnlLeft.Controls.Add(numIvVolume);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ระยะเวลาที่ต้องการให้หมด (ชั่วโมง : นาที):", 14, y, true));
            y += 24;
            numIvHours = CreateNum(8m, 0m, 72m, 1m, 0, 14, y, 110, (s, e) => RecalcIv());
            pnlLeft.Controls.Add(numIvHours);
            pnlLeft.Controls.Add(CreateLbl("ชั่วโมง", 130, y + 4, false));

            numIvMinutes = CreateNum(0m, 0m, 55m, 5m, 0, 190, y, 90, (s, e) => RecalcIv());
            pnlLeft.Controls.Add(numIvMinutes);
            pnlLeft.Controls.Add(CreateLbl("นาที", 286, y + 4, false));

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ขนาดชุดให้สารน้ำ (Drop Factor):", 14, y, true));
            y += 24;
            cmbIvDropFactor = new ComboBox();
            cmbIvDropFactor.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbIvDropFactor.Font = new Font("Segoe UI", 10f);
            cmbIvDropFactor.Location = new Point(14, y);
            cmbIvDropFactor.Size = new Size(390, 29);
            cmbIvDropFactor.Items.Add("20 gtt/ml (ชุด Macro ผู้ใหญ่มาตรฐาน)");
            cmbIvDropFactor.Items.Add("15 gtt/ml (ชุดให้เลือด / Macro 15)");
            cmbIvDropFactor.Items.Add("60 gtt/ml (ชุด Microdrip เด็ก/คุมละเอียด)");
            cmbIvDropFactor.Items.Add("10 gtt/ml (ชุดหยดใหญ่พิเศษ)");
            cmbIvDropFactor.SelectedIndex = 0;
            cmbIvDropFactor.SelectedIndexChanged += (s, e) => RecalcIv();
            pnlLeft.Controls.Add(cmbIvDropFactor);

            page.Controls.Add(pnlLeft);

            // Right Panel
            Panel pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.Padding = new Padding(12);
            pnlRight.BackColor = Color.White;

            Panel pnlCard = new Panel();
            pnlCard.Dock = DockStyle.Top;
            pnlCard.Height = 165;
            pnlCard.BackColor = Color.FromArgb(240, 253, 250);
            pnlCard.BorderStyle = BorderStyle.FixedSingle;
            pnlCard.Padding = new Padding(12);

            lblIvRateBig = new Label();
            lblIvRateBig.Text = "อัตราการให้: 125.0 ml/hr";
            lblIvRateBig.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
            lblIvRateBig.ForeColor = Color.FromArgb(15, 118, 110);
            lblIvRateBig.Location = new Point(12, 10);
            lblIvRateBig.AutoSize = true;
            pnlCard.Controls.Add(lblIvRateBig);

            lblIvDropsBig = new Label();
            lblIvDropsBig.Text = "💧 อัตราหยด: 42 หยด/นาที (gtt/min)";
            lblIvDropsBig.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblIvDropsBig.ForeColor = Color.FromArgb(14, 116, 144);
            lblIvDropsBig.Location = new Point(14, 52);
            lblIvDropsBig.AutoSize = true;
            pnlCard.Controls.Add(lblIvDropsBig);

            lblIvInterval = new Label();
            lblIvInterval.Text = "⏱️ ความเร็วหยด: 1 หยด ทุกๆ 1.4 วินาที";
            lblIvInterval.Font = new Font("Segoe UI", 10f);
            lblIvInterval.ForeColor = Color.FromArgb(71, 85, 105);
            lblIvInterval.Location = new Point(14, 82);
            lblIvInterval.AutoSize = true;
            pnlCard.Controls.Add(lblIvInterval);

            lblIvFinishTime = new Label();
            lblIvFinishTime.Text = "🕒 เวลาคาดว่าจะหมดถุง: 17:30 น. (อีก 8 ชม. 0 นาที)";
            lblIvFinishTime.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblIvFinishTime.ForeColor = Color.FromArgb(15, 23, 42);
            lblIvFinishTime.Location = new Point(14, 112);
            lblIvFinishTime.AutoSize = true;
            pnlCard.Controls.Add(lblIvFinishTime);

            pnlRight.Controls.Add(pnlCard);

            // Action Buttons
            Panel pnlActions = new Panel();
            pnlActions.Dock = DockStyle.Bottom;
            pnlActions.Height = 52;
            pnlActions.BackColor = Color.FromArgb(241, 245, 249);
            pnlActions.Padding = new Padding(6);

            btnIvInsert = CreateActionButton("🛏️ บันทึกลงเตียง 1", Color.FromArgb(13, 148, 136), Color.White, (s, e) => {
                context.InsertToBedNote(currentBed, txtIvPreview.Text);
            });
            pnlActions.Controls.Add(btnIvInsert);

            Button btnIvCopy = CreateActionButton("📋 คัดลอก (Copy)", Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), (s, e) => {
                CopyText(txtIvPreview.Text);
            });
            btnIvCopy.Left = btnIvInsert.Right + 8;
            pnlActions.Controls.Add(btnIvCopy);

            Button btnIvPaste = CreateActionButton("🚀 วางลง e-PHIS ทันที", Color.FromArgb(15, 118, 110), Color.White, (s, e) => {
                PasteDirectly(txtIvPreview.Text);
            });
            btnIvPaste.Left = btnIvCopy.Right + 8;
            pnlActions.Controls.Add(btnIvPaste);

            pnlRight.Controls.Add(pnlActions);

            Label lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "📝 ตัวอย่างข้อความบันทึก Nurse Note:";
            lblPreviewTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPreviewTitle.Location = new Point(12, 180);
            lblPreviewTitle.AutoSize = true;
            pnlRight.Controls.Add(lblPreviewTitle);

            txtIvPreview = new TextBox();
            txtIvPreview.Multiline = true;
            txtIvPreview.ScrollBars = ScrollBars.Vertical;
            txtIvPreview.Font = new Font("Leelawadee UI", 9.5f);
            txtIvPreview.Location = new Point(12, 206);
            txtIvPreview.Size = new Size(pnlRight.Width - 24, 220);
            txtIvPreview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pnlRight.Controls.Add(txtIvPreview);

            page.Controls.Add(pnlRight);
            pnlRight.BringToFront();

            RecalcIv();
        }

        private void RecalcIv() {
            if (numIvVolume == null) return;

            string fluid = cmbIvFluid != null ? cmbIvFluid.Text.Trim() : "IV Fluid";
            if (string.IsNullOrEmpty(fluid)) fluid = "IV Fluid";

            decimal vol = numIvVolume.Value;
            decimal hrs = numIvHours.Value;
            decimal mins = numIvMinutes.Value;
            decimal totalHrs = hrs + (mins / 60.0m);
            if (totalHrs <= 0) {
                lblIvRateBig.Text = "⚠️ กรุณาระบุระยะเวลามากกว่า 0 นาที";
                lblIvDropsBig.Text = "💧 อัตราหยด: - หยด/นาที (gtt/min)";
                lblIvInterval.Text = "⏱️ ความเร็วหยด: -";
                lblIvFinishTime.Text = "🕒 กรุณาระบุชั่วโมงหรือนาทีเพื่อให้ระบบคำนวณ";
                txtIvPreview.Text = "";
                return;
            }

            decimal factor = 20m;
            int factorIdx = cmbIvDropFactor != null ? cmbIvDropFactor.SelectedIndex : 0;
            if (factorIdx == 1) factor = 15m;
            else if (factorIdx == 2) factor = 60m;
            else if (factorIdx == 3) factor = 10m;

            decimal rateMlHr = vol / totalHrs;
            decimal dropRate = (rateMlHr * factor) / 60.0m;
            decimal secPerDrop = dropRate > 0 ? (60.0m / dropRate) : 0m;

            DateTime finish = DateTime.Now.AddHours((double)totalHrs);
            int thaiYear = finish.Year + 543;
            string finishStr = string.Format("{0:D2}:{1:D2} น.", finish.Hour, finish.Minute);

            lblIvRateBig.Text = string.Format("อัตราการให้: {0:F1} ml/hr", rateMlHr);
            lblIvDropsBig.Text = string.Format("💧 อัตราหยด: {0:F0} หยด/นาที (gtt/min)", dropRate);
            lblIvInterval.Text = string.Format("⏱️ ความเร็วหยด: 1 หยด ทุกๆ {0:F1} วินาที", secPerDrop);
            lblIvFinishTime.Text = string.Format("🕒 เวลาคาดว่าจะหมดถุง: {0} (อีก {1:F0} ชม. {2} นาที)", finishStr, Math.Floor(totalHrs), (int)mins);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[คำนวณอัตราสารน้ำ IV Infusion]");
            sb.AppendLine(string.Format("- สารน้ำ: {0} จำนวน {1:F0} ml", fluid, vol));
            sb.AppendLine(string.Format("- แผนการให้: ให้หมดใน {0:F0} ชม. {1} นาที (ชุดให้ {2:F0} gtt/ml)", Math.Floor(totalHrs), mins, factor));
            sb.AppendLine(string.Format("- อัตราการให้ (Rate): {0:F1} ml/hr", rateMlHr));
            sb.AppendLine(string.Format("- อัตราหยด: {0:F0} หยด/นาที (gtt/min) [ความเร็ว 1 หยด ทุก {1:F1} วินาที]", dropRate, secPerDrop));
            sb.AppendLine(string.Format("- คาดว่าสารน้ำจะหมดเวลา: {0}", finishStr));
            sb.AppendLine("- การพยาบาล: ตรวจสอบ IV site ไม่บวมแดง รั่ว หรืออักเสบ phlebitis gr.0");

            txtIvPreview.Text = sb.ToString();
        }

        // ==========================================
        // TAB 4: INOTROPE & DRUG DRIP
        // ==========================================
        private void BuildDripsTab(TabPage page) {
            Panel pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 440;
            pnlLeft.Padding = new Padding(14);
            pnlLeft.AutoScroll = true;

            int y = 10;
            pnlLeft.Controls.Add(CreateLbl("สูตรยาและการคำนวณดริปยาฉุกเฉิน:", 14, y, true));

            y += 30;
            pnlLeft.Controls.Add(CreateLbl("เลือกรายการยาฉุกเฉินมาตรฐาน (Drug Preset):", 14, y, true));
            y += 24;
            cmbDrugPreset = new ComboBox();
            cmbDrugPreset.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDrugPreset.Font = new Font("Segoe UI", 9.5f);
            cmbDrugPreset.Location = new Point(14, y);
            cmbDrugPreset.Size = new Size(390, 29);
            cmbDrugPreset.Items.Add("Levophed (Norepinephrine) [4 mg / 100 ml D5W = 40 mcg/ml]");
            cmbDrugPreset.Items.Add("Levophed (Norepinephrine) [4 mg / 250 ml D5W = 16 mcg/ml]");
            cmbDrugPreset.Items.Add("Levophed (Norepinephrine) [8 mg / 100 ml D5W = 80 mcg/ml]");
            cmbDrugPreset.Items.Add("Dopamine [250 mg / 250 ml D5W = 1,000 mcg/ml]");
            cmbDrugPreset.Items.Add("Dobutamine [250 mg / 250 ml D5W = 1,000 mcg/ml]");
            cmbDrugPreset.Items.Add("Nicardipine [10 mg / 100 ml NSS = 0.1 mg/ml]");
            cmbDrugPreset.Items.Add("Regular Insulin (RI) [100 units / 100 ml NSS = 1 unit/ml]");
            cmbDrugPreset.Items.Add("Cordarone (Amiodarone) [900 mg / 500 ml D5W = 1.8 mg/ml]");
            cmbDrugPreset.Items.Add("กำหนดสูตรยาเอง (Custom Drug Mix)");
            cmbDrugPreset.SelectedIndex = 0;
            cmbDrugPreset.SelectedIndexChanged += (s, e) => OnDrugPresetChanged();
            pnlLeft.Controls.Add(cmbDrugPreset);

            y += 36;
            pnlCustomDrug = new Panel();
            pnlCustomDrug.Location = new Point(14, y);
            pnlCustomDrug.Size = new Size(390, 56);
            pnlCustomDrug.BackColor = Color.FromArgb(241, 245, 249);
            pnlCustomDrug.BorderStyle = BorderStyle.FixedSingle;
            pnlCustomDrug.Visible = false;
            pnlCustomDrug.Controls.Add(CreateLbl("ปริมาณยา (mg):", 8, 6, true));
            numCustomDrugMg = CreateNum(4m, 0.1m, 5000m, 1m, 1, 8, 26, 150, (s, e) => RecalcDrip());
            pnlCustomDrug.Controls.Add(numCustomDrugMg);
            pnlCustomDrug.Controls.Add(CreateLbl("สารน้ำผสม (ml):", 185, 6, true));
            numCustomFluidMl = CreateNum(100m, 1m, 2000m, 10m, 0, 185, 26, 150, (s, e) => RecalcDrip());
            pnlCustomDrug.Controls.Add(numCustomFluidMl);
            pnlLeft.Controls.Add(pnlCustomDrug);

            y += 62;
            pnlLeft.Controls.Add(CreateLbl("น้ำหนักตัวผู้ป่วย (Patient Weight, kg):", 14, y, true));
            y += 24;
            numDripWeight = CreateNum(60m, 10m, 250m, 1m, 1, 14, y, 160, (s, e) => RecalcDrip());
            pnlLeft.Controls.Add(numDripWeight);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("โหมดการคำนวณ:", 14, y, true));
            y += 24;
            radModeDoseToRate = new RadioButton();
            radModeDoseToRate.Text = "คำนวณ Rate ปั๊ม (ml/hr) จากขนาดยา";
            radModeDoseToRate.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            radModeDoseToRate.Location = new Point(14, y);
            radModeDoseToRate.Size = new Size(390, 24);
            radModeDoseToRate.Checked = true;
            radModeDoseToRate.CheckedChanged += (s, e) => OnModeChanged();
            pnlLeft.Controls.Add(radModeDoseToRate);

            y += 26;
            radModeRateToDose = new RadioButton();
            radModeRateToDose.Text = "คำนวณ ขนาดยาที่ได้รับ จาก Rate ปั๊ม (Reverse)";
            radModeRateToDose.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            radModeRateToDose.Location = new Point(14, y);
            radModeRateToDose.Size = new Size(390, 24);
            radModeRateToDose.CheckedChanged += (s, e) => OnModeChanged();
            pnlLeft.Controls.Add(radModeRateToDose);

            y += 34;
            pnlLeft.Controls.Add(CreateLbl("ขนาดยาที่ต้องการ (Desired Dose):", 14, y, true));
            y += 24;
            numDose = CreateNum(0.1m, 0.001m, 1000m, 0.05m, 3, 14, y, 160, (s, e) => {
                if (radModeDoseToRate.Checked) RecalcDrip();
            });
            pnlLeft.Controls.Add(numDose);

            lblDoseUnit = new Label();
            lblDoseUnit.Text = "mcg/kg/min";
            lblDoseUnit.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblDoseUnit.Location = new Point(185, y + 4);
            lblDoseUnit.AutoSize = true;
            pnlLeft.Controls.Add(lblDoseUnit);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("อัตราปั๊มสารน้ำ (Infusion Pump Rate, ml/hr):", 14, y, true));
            y += 24;
            numPumpRate = CreateNum(9.0m, 0.1m, 999m, 0.5m, 1, 14, y, 160, (s, e) => {
                if (radModeRateToDose.Checked) RecalcDrip();
            });
            numPumpRate.Enabled = false;
            pnlLeft.Controls.Add(numPumpRate);

            page.Controls.Add(pnlLeft);

            // Right Panel
            Panel pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.Padding = new Padding(12);
            pnlRight.BackColor = Color.White;

            Panel pnlCard = new Panel();
            pnlCard.Dock = DockStyle.Top;
            pnlCard.Height = 165;
            pnlCard.BackColor = Color.FromArgb(240, 253, 250);
            pnlCard.BorderStyle = BorderStyle.FixedSingle;
            pnlCard.Padding = new Padding(12);

            lblDripResultBig = new Label();
            lblDripResultBig.Text = "Infusion Rate = 9.0 ml/hr";
            lblDripResultBig.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
            lblDripResultBig.ForeColor = Color.FromArgb(15, 118, 110);
            lblDripResultBig.Location = new Point(12, 10);
            lblDripResultBig.AutoSize = true;
            pnlCard.Controls.Add(lblDripResultBig);

            lblDripSubtitle = new Label();
            lblDripSubtitle.Text = "ยา: Levophed (40 mcg/ml) | ขนาดยา: 0.100 mcg/kg/min";
            lblDripSubtitle.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblDripSubtitle.ForeColor = Color.FromArgb(14, 116, 144);
            lblDripSubtitle.Location = new Point(14, 52);
            lblDripSubtitle.AutoSize = true;
            pnlCard.Controls.Add(lblDripSubtitle);

            lblDripSafetyAdvice = new Label();
            lblDripSafetyAdvice.Text = "⚠️ ข้อควรระวังทางการพยาบาล:\n" +
                                       "• บริหารยาผ่าน Infusion Pump เท่านั้น | วัด BP/HR ทุก 15 นาที\n" +
                                       "• แนะนำให้ผ่าน Central Line ป้องกัน Peripheral Extravasation & Necrosis";
            lblDripSafetyAdvice.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            lblDripSafetyAdvice.ForeColor = Color.FromArgb(185, 28, 28);
            lblDripSafetyAdvice.Location = new Point(14, 86);
            lblDripSafetyAdvice.Size = new Size(460, 65);
            pnlCard.Controls.Add(lblDripSafetyAdvice);

            pnlRight.Controls.Add(pnlCard);

            // Action Buttons
            Panel pnlActions = new Panel();
            pnlActions.Dock = DockStyle.Bottom;
            pnlActions.Height = 52;
            pnlActions.BackColor = Color.FromArgb(241, 245, 249);
            pnlActions.Padding = new Padding(6);

            btnDripInsert = CreateActionButton("🛏️ บันทึกลงเตียง 1", Color.FromArgb(13, 148, 136), Color.White, (s, e) => {
                context.InsertToBedNote(currentBed, txtDripPreview.Text);
            });
            pnlActions.Controls.Add(btnDripInsert);

            Button btnDripCopy = CreateActionButton("📋 คัดลอก (Copy)", Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), (s, e) => {
                CopyText(txtDripPreview.Text);
            });
            btnDripCopy.Left = btnDripInsert.Right + 8;
            pnlActions.Controls.Add(btnDripCopy);

            Button btnDripPaste = CreateActionButton("🚀 วางลง e-PHIS ทันที", Color.FromArgb(15, 118, 110), Color.White, (s, e) => {
                PasteDirectly(txtDripPreview.Text);
            });
            btnDripPaste.Left = btnDripCopy.Right + 8;
            pnlActions.Controls.Add(btnDripPaste);

            pnlRight.Controls.Add(pnlActions);

            Label lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "📝 ตัวอย่างข้อความบันทึก Nurse Note:";
            lblPreviewTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPreviewTitle.Location = new Point(12, 180);
            lblPreviewTitle.AutoSize = true;
            pnlRight.Controls.Add(lblPreviewTitle);

            txtDripPreview = new TextBox();
            txtDripPreview.Multiline = true;
            txtDripPreview.ScrollBars = ScrollBars.Vertical;
            txtDripPreview.Font = new Font("Leelawadee UI", 9.5f);
            txtDripPreview.Location = new Point(12, 206);
            txtDripPreview.Size = new Size(pnlRight.Width - 24, 220);
            txtDripPreview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pnlRight.Controls.Add(txtDripPreview);

            page.Controls.Add(pnlRight);
            pnlRight.BringToFront();

            OnDrugPresetChanged();
        }

        private void OnModeChanged() {
            if (radModeDoseToRate.Checked) {
                numDose.Enabled = true;
                numPumpRate.Enabled = false;
            } else {
                numDose.Enabled = false;
                numPumpRate.Enabled = true;
            }
            RecalcDrip();
        }

        private void OnDrugPresetChanged() {
            isUpdatingDrip = true;
            try {
                int idx = cmbDrugPreset.SelectedIndex;
                if (pnlCustomDrug != null) pnlCustomDrug.Visible = (idx == 8);
                if (idx == 0) { // Levophed 4mg in 100ml
                    lblDoseUnit.Text = "mcg/kg/min";
                    numDose.Value = 0.1m;
                } else if (idx == 1) { // Levophed 4mg in 250ml
                    lblDoseUnit.Text = "mcg/kg/min";
                    numDose.Value = 0.1m;
                } else if (idx == 2) { // Levophed 8mg in 100ml
                    lblDoseUnit.Text = "mcg/kg/min";
                    numDose.Value = 0.1m;
                } else if (idx == 3) { // Dopamine 250mg in 250ml
                    lblDoseUnit.Text = "mcg/kg/min";
                    numDose.Value = 5.0m;
                } else if (idx == 4) { // Dobutamine 250mg in 250ml
                    lblDoseUnit.Text = "mcg/kg/min";
                    numDose.Value = 5.0m;
                } else if (idx == 5) { // Nicardipine 10mg in 100ml
                    lblDoseUnit.Text = "mg/hr";
                    numDose.Value = 5.0m;
                } else if (idx == 6) { // RI 100u in 100ml
                    lblDoseUnit.Text = "units/hr";
                    numDose.Value = 2.0m;
                } else if (idx == 7) { // Amiodarone 900mg in 500ml
                    lblDoseUnit.Text = "mg/min";
                    numDose.Value = 1.0m;
                } else {
                    lblDoseUnit.Text = "mcg/kg/min";
                    numDose.Value = 0.1m;
                }
            } finally {
                isUpdatingDrip = false;
            }
            RecalcDrip();
        }

        private static decimal ClampDecimal(decimal val, decimal min, decimal max) {
            if (val < min) return min;
            if (val > max) return max;
            return val;
        }

        private void RecalcDrip() {
            if (isUpdatingDrip || numDripWeight == null) return;
            isUpdatingDrip = true;
            try {
                int idx = cmbDrugPreset.SelectedIndex;
                decimal weight = numDripWeight.Value;
                if (weight <= 0) weight = 60m;

                string drugName = "";
                string concDesc = "";
                decimal conc = 40m; // in mcg/ml or mg/ml
                bool isWeightBased = true;
                bool isPerMinute = true;
                string unit = lblDoseUnit.Text;

                if (idx == 0) {
                    drugName = "Levophed (Norepinephrine)";
                    concDesc = "4 mg in D5W 100 ml (40 mcg/ml)";
                    conc = 40m; // mcg/ml
                    isWeightBased = true;
                    isPerMinute = true;
                } else if (idx == 1) {
                    drugName = "Levophed (Norepinephrine)";
                    concDesc = "4 mg in D5W 250 ml (16 mcg/ml)";
                    conc = 16m;
                    isWeightBased = true;
                    isPerMinute = true;
                } else if (idx == 2) {
                    drugName = "Levophed (Norepinephrine Double)";
                    concDesc = "8 mg in D5W 100 ml (80 mcg/ml)";
                    conc = 80m;
                    isWeightBased = true;
                    isPerMinute = true;
                } else if (idx == 3) {
                    drugName = "Dopamine";
                    concDesc = "250 mg in D5W 250 ml (1,000 mcg/ml)";
                    conc = 1000m;
                    isWeightBased = true;
                    isPerMinute = true;
                } else if (idx == 4) {
                    drugName = "Dobutamine";
                    concDesc = "250 mg in D5W 250 ml (1,000 mcg/ml)";
                    conc = 1000m;
                    isWeightBased = true;
                    isPerMinute = true;
                } else if (idx == 5) {
                    drugName = "Nicardipine (Cardene)";
                    concDesc = "10 mg in NSS 100 ml (0.1 mg/ml)";
                    conc = 0.1m; // mg/ml
                    isWeightBased = false;
                    isPerMinute = false;
                } else if (idx == 6) {
                    drugName = "Regular Insulin (RI)";
                    concDesc = "100 units in NSS 100 ml (1 unit/ml)";
                    conc = 1.0m; // unit/ml
                    isWeightBased = false;
                    isPerMinute = false;
                } else if (idx == 7) {
                    drugName = "Cordarone (Amiodarone)";
                    concDesc = "900 mg in D5W 500 ml (1.8 mg/ml)";
                    conc = 1.8m; // mg/ml
                    isWeightBased = false;
                    isPerMinute = true;
                } else {
                    decimal customMg = (numCustomDrugMg != null && numCustomDrugMg.Value > 0) ? numCustomDrugMg.Value : 4m;
                    decimal customMl = (numCustomFluidMl != null && numCustomFluidMl.Value > 0) ? numCustomFluidMl.Value : 100m;
                    conc = (customMg * 1000m) / customMl; // mcg/ml
                    drugName = "Custom Drug Mix";
                    concDesc = string.Format("{0:F1} mg in {1:F0} ml ({2:F1} mcg/ml)", customMg, customMl, conc);
                    isWeightBased = true;
                    isPerMinute = true;
                }

                decimal dose = numDose.Value;
                decimal pumpRate = numPumpRate.Value;
                string rangeNote = "";

                if (radModeDoseToRate.Checked) {
                    // Dose -> Rate
                    if (isWeightBased) {
                        pumpRate = conc > 0 ? ((dose * weight * 60m) / conc) : 0m;
                    } else if (isPerMinute) {
                        pumpRate = conc > 0 ? ((dose * 60m) / conc) : 0m;
                    } else {
                        pumpRate = conc > 0 ? (dose / conc) : 0m;
                    }

                    if (pumpRate > numPumpRate.Maximum) {
                        rangeNote = " ⚠️ เกินช่วงปั๊มสูงสุด (" + numPumpRate.Maximum + " ml/hr)";
                    } else if (pumpRate < numPumpRate.Minimum) {
                        rangeNote = " ⚠️ ต่ำกว่า 0.1 ml/hr (ตรวจสอบความเข้มข้น)";
                    }
                    numPumpRate.Value = ClampDecimal(Math.Round(pumpRate, 1), numPumpRate.Minimum, numPumpRate.Maximum);
                } else {
                    // Rate -> Dose
                    if (isWeightBased) {
                        dose = (weight > 0 && conc > 0) ? ((pumpRate * conc) / (weight * 60m)) : 0m;
                    } else if (isPerMinute) {
                        dose = conc > 0 ? ((pumpRate * conc) / 60m) : 0m;
                    } else {
                        dose = conc * pumpRate;
                    }
                    if (dose > numDose.Maximum) {
                        rangeNote = " ⚠️ ขนาดยาสูงเกินช่วงปกติ";
                    } else if (dose < numDose.Minimum) {
                        rangeNote = " (ค่าน้อยกว่า 0.001)";
                    }
                    numDose.Value = ClampDecimal(Math.Round(dose, 3), numDose.Minimum, numDose.Maximum);
                }

                string doseDisplay = (dose > 0 && dose < 0.001m) ? dose.ToString("F4") : dose.ToString("F3");
                string rateDisplay = (pumpRate > 0 && pumpRate < 0.1m) ? pumpRate.ToString("F2") : pumpRate.ToString("F1");

                lblDripResultBig.Text = string.Format("Infusion Pump Rate = {0} ml/hr", rateDisplay);
                lblDripSubtitle.Text = string.Format("ยา: {0} ({1}) | ขนาดยา: {2} {3}{4}", drugName, concDesc, doseDisplay, unit, rangeNote);

                StringBuilder sb = new StringBuilder();
                sb.AppendLine("[คำนวณและปรับอัตราดริปยาฉุกเฉิน (Inotrope/Vasopressor)]");
                sb.AppendLine(string.Format("- เวลา: {0}", GetTimestampHeader()));
                sb.AppendLine(string.Format("- ข้อมูล: น้ำหนักผู้ป่วย {0:F1} kg", weight));
                sb.AppendLine(string.Format("- รายการยา: {0} [{1}]", drugName, concDesc));
                sb.AppendLine(string.Format("- ขนาดยาที่ได้รับ: {0} {1}", doseDisplay, unit));
                sb.AppendLine(string.Format("- อัตราการให้ (Infusion Pump Rate): {0} ml/hr", rateDisplay));
                sb.AppendLine("- การพยาบาล: บริหารยาผ่าน Infusion pump เท่านั้น, ติดตาม BP/HR ทุก 15 นาที, ตรวจสอบ IV site ป้องกัน extravasation");

                txtDripPreview.Text = sb.ToString();
            } finally {
                isUpdatingDrip = false;
            }
        }

        // ==========================================
        // TAB 5: RENAL FUNCTION (CrCl) & BMI
        // ==========================================
        private void BuildRenalTab(TabPage page) {
            Panel pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 440;
            pnlLeft.Padding = new Padding(14);
            pnlLeft.AutoScroll = true;

            int y = 14;
            pnlLeft.Controls.Add(CreateLbl("ข้อมูลผู้ป่วยสำหรับการคำนวณการทำงานของไต:", 14, y, true));

            y += 30;
            pnlLeft.Controls.Add(CreateLbl("เพศ (Gender):", 14, y, true));
            y += 24;
            radGenderMale = new RadioButton();
            radGenderMale.Text = "ชาย (Male)";
            radGenderMale.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            radGenderMale.Location = new Point(14, y);
            radGenderMale.Size = new Size(120, 24);
            radGenderMale.Checked = true;
            radGenderMale.CheckedChanged += (s, e) => RecalcRenal();
            pnlLeft.Controls.Add(radGenderMale);

            radGenderFemale = new RadioButton();
            radGenderFemale.Text = "หญิง (Female) [CrCl x 0.85]";
            radGenderFemale.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            radGenderFemale.Location = new Point(140, y);
            radGenderFemale.Size = new Size(240, 24);
            radGenderFemale.CheckedChanged += (s, e) => RecalcRenal();
            pnlLeft.Controls.Add(radGenderFemale);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("อายุ (Age, ปี):", 14, y, true));
            y += 24;
            numRenalAge = CreateNum(65m, 1m, 120m, 1m, 0, 14, y, 160, (s, e) => RecalcRenal());
            pnlLeft.Controls.Add(numRenalAge);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("น้ำหนัก (Weight, kg):", 14, y, true));
            y += 24;
            numRenalWeight = CreateNum(60m, 10m, 250m, 1m, 1, 14, y, 160, (s, e) => RecalcRenal());
            pnlLeft.Controls.Add(numRenalWeight);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ส่วนสูง (Height, cm):", 14, y, true));
            y += 24;
            numRenalHeight = CreateNum(160m, 50m, 230m, 1m, 0, 14, y, 160, (s, e) => RecalcRenal());
            pnlLeft.Controls.Add(numRenalHeight);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("Serum Creatinine (mg/dL):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ค่าปกติ ~0.6 - 1.2)", 230, y, false));
            y += 24;
            numRenalCr = CreateNum(1.20m, 0.10m, 25.0m, 0.05m, 2, 14, y, 160, (s, e) => RecalcRenal());
            pnlLeft.Controls.Add(numRenalCr);

            page.Controls.Add(pnlLeft);

            // Right Panel
            Panel pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.Padding = new Padding(12);
            pnlRight.BackColor = Color.White;

            Panel pnlCard = new Panel();
            pnlCard.Dock = DockStyle.Top;
            pnlCard.Height = 175;
            pnlCard.BackColor = Color.FromArgb(240, 253, 250);
            pnlCard.BorderStyle = BorderStyle.FixedSingle;
            pnlCard.Padding = new Padding(12);

            lblCrClBig = new Label();
            lblCrClBig.Text = "CrCl = 52.1 ml/min";
            lblCrClBig.Font = new Font("Segoe UI", 20f, FontStyle.Bold);
            lblCrClBig.ForeColor = Color.FromArgb(15, 118, 110);
            lblCrClBig.Location = new Point(12, 10);
            lblCrClBig.AutoSize = true;
            pnlCard.Controls.Add(lblCrClBig);

            lblCkdStageBadge = new Label();
            lblCkdStageBadge.Text = "🟡 CKD Stage 3 (ไตลดลงปานกลาง 30 - 59 ml/min)";
            lblCkdStageBadge.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblCkdStageBadge.ForeColor = Color.FromArgb(217, 119, 6);
            lblCkdStageBadge.Location = new Point(14, 52);
            lblCkdStageBadge.AutoSize = true;
            pnlCard.Controls.Add(lblCkdStageBadge);

            lblBmiBig = new Label();
            lblBmiBig.Text = "BMI: 23.44 kg/m²";
            lblBmiBig.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblBmiBig.ForeColor = Color.FromArgb(15, 23, 42);
            lblBmiBig.Location = new Point(14, 80);
            lblBmiBig.AutoSize = true;
            pnlCard.Controls.Add(lblBmiBig);

            lblBmiBadge = new Label();
            lblBmiBadge.Text = "(น้ำหนักเกินเกณฑ์เล็กน้อย / Overweight)";
            lblBmiBadge.Font = new Font("Segoe UI", 9.5f);
            lblBmiBadge.ForeColor = Color.FromArgb(71, 85, 105);
            lblBmiBadge.Location = new Point(160, 80);
            lblBmiBadge.AutoSize = true;
            pnlCard.Controls.Add(lblBmiBadge);

            lblIbw = new Label();
            lblIbw.Text = "น้ำหนักมาตรฐาน (IBW): 56.9 kg";
            lblIbw.Font = new Font("Segoe UI", 9f);
            lblIbw.ForeColor = Color.FromArgb(100, 116, 139);
            lblIbw.Location = new Point(14, 104);
            lblIbw.AutoSize = true;
            pnlCard.Controls.Add(lblIbw);

            lblRenalAdvice = new Label();
            lblRenalAdvice.Text = "⚠️ ข้อควรระวัง: ต้องปรับขนาดยาปฏิชีวนะและยาที่ขับทางไต (Enoxaparin, Colistin, Meropenem)";
            lblRenalAdvice.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            lblRenalAdvice.ForeColor = Color.FromArgb(185, 28, 28);
            lblRenalAdvice.Location = new Point(14, 126);
            lblRenalAdvice.Size = new Size(460, 42);
            pnlCard.Controls.Add(lblRenalAdvice);

            pnlRight.Controls.Add(pnlCard);

            // Action Buttons
            Panel pnlActions = new Panel();
            pnlActions.Dock = DockStyle.Bottom;
            pnlActions.Height = 52;
            pnlActions.BackColor = Color.FromArgb(241, 245, 249);
            pnlActions.Padding = new Padding(6);

            btnRenalInsert = CreateActionButton("🛏️ บันทึกลงเตียง 1", Color.FromArgb(13, 148, 136), Color.White, (s, e) => {
                context.InsertToBedNote(currentBed, txtRenalPreview.Text);
            });
            pnlActions.Controls.Add(btnRenalInsert);

            Button btnRenalCopy = CreateActionButton("📋 คัดลอก (Copy)", Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), (s, e) => {
                CopyText(txtRenalPreview.Text);
            });
            btnRenalCopy.Left = btnRenalInsert.Right + 8;
            pnlActions.Controls.Add(btnRenalCopy);

            Button btnRenalPaste = CreateActionButton("🚀 วางลง e-PHIS ทันที", Color.FromArgb(15, 118, 110), Color.White, (s, e) => {
                PasteDirectly(txtRenalPreview.Text);
            });
            btnRenalPaste.Left = btnRenalCopy.Right + 8;
            pnlActions.Controls.Add(btnRenalPaste);

            pnlRight.Controls.Add(pnlActions);

            Label lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "📝 ตัวอย่างข้อความบันทึก Nurse Note:";
            lblPreviewTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPreviewTitle.Location = new Point(12, 190);
            lblPreviewTitle.AutoSize = true;
            pnlRight.Controls.Add(lblPreviewTitle);

            txtRenalPreview = new TextBox();
            txtRenalPreview.Multiline = true;
            txtRenalPreview.ScrollBars = ScrollBars.Vertical;
            txtRenalPreview.Font = new Font("Leelawadee UI", 9.5f);
            txtRenalPreview.Location = new Point(12, 216);
            txtRenalPreview.Size = new Size(pnlRight.Width - 24, 210);
            txtRenalPreview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pnlRight.Controls.Add(txtRenalPreview);

            page.Controls.Add(pnlRight);
            pnlRight.BringToFront();

            RecalcRenal();
        }

        private void RecalcRenal() {
            if (numRenalCr == null) return;

            bool isMale = radGenderMale.Checked;
            decimal age = numRenalAge.Value;
            decimal weight = numRenalWeight.Value;
            decimal height = numRenalHeight.Value;
            decimal scr = numRenalCr.Value;
            if (scr <= 0) scr = 1.0m;

            // Cockcroft-Gault CrCl
            decimal crcl = ((140m - age) * weight) / (72m * scr);
            if (!isMale) crcl *= 0.85m;

            // BMI
            decimal heightM = height / 100m;
            decimal bmi = heightM > 0 ? (weight / (heightM * heightM)) : 0m;

            // IBW
            decimal ibw = isMale ? (50m + 0.91m * (height - 152.4m)) : (45.5m + 0.91m * (height - 152.4m));
            if (height < 152.4m) ibw = weight;

            string ckdTitle;
            Color ckdColor;
            string advice;

            if (crcl >= 90m) {
                ckdTitle = "🟢 CKD Stage 1 (การทำงานของไตปกติ >= 90 ml/min)";
                ckdColor = Color.FromArgb(22, 101, 52);
                advice = "การทำงานของไตปกติ ไม่จำเป็นต้องปรับขนาดยาไตขับทั่วไป";
            } else if (crcl >= 60m) {
                ckdTitle = "🟢 CKD Stage 2 (ไตลดลงเล็กน้อย 60 - 89 ml/min)";
                ckdColor = Color.FromArgb(22, 101, 52);
                advice = "ไตลดลงเล็กน้อย ติดตามค่าไตตามรอบการรักษา";
            } else if (crcl >= 30m) {
                ckdTitle = "🟡 CKD Stage 3 (ไตลดลงปานกลาง 30 - 59 ml/min)";
                ckdColor = Color.FromArgb(217, 119, 6);
                advice = "⚠️ ข้อควรระวัง: ต้องปรับขนาดยาที่ขับทางไต (เช่น LMWH/Enoxaparin, Colistin, Meropenem, Vancomycin, Digoxin)";
            } else if (crcl >= 15m) {
                ckdTitle = "🔴 CKD Stage 4 (ไตลดลงรุนแรง 15 - 29 ml/min)";
                ckdColor = Color.FromArgb(220, 38, 38);
                advice = "🔴 ไตเสื่อมขั้นรุนแรง ยาหลายชนิดสะสมในร่างกายและเป็นพิษ ตรวจสอบขนาดยาทุกรายการกับเภสัชกร/แพทย์";
            } else {
                ckdTitle = "🔴 CKD Stage 5 (ไตวายระยะสุดท้าย < 15 ml/min)";
                ckdColor = Color.FromArgb(220, 38, 38);
                advice = "🔴 ภาวะไตวายระยะสุดท้าย (ESRD) เฝ้าระวังน้ำเกิน เกลือแร่ผิดปกติ และพิษจากยาสะสม";
            }

            string bmiStatus;
            if (bmi < 18.5m) bmiStatus = "น้ำหนักต่ำกว่าเกณฑ์ (Underweight)";
            else if (bmi <= 22.9m) bmiStatus = "น้ำหนักปกติสมส่วน (Normal)";
            else if (bmi <= 24.9m) bmiStatus = "น้ำหนักเกินเกณฑ์/ท้วม (Overweight)";
            else if (bmi <= 29.9m) bmiStatus = "โรคอ้วนระดับ 1 (Obese class I)";
            else bmiStatus = "โรคอ้วนระดับ 2 (Obese class II)";

            lblCrClBig.Text = string.Format("CrCl = {0:F1} ml/min", crcl);
            lblCrClBig.ForeColor = ckdColor;
            lblCkdStageBadge.Text = ckdTitle;
            lblCkdStageBadge.ForeColor = ckdColor;
            lblBmiBig.Text = string.Format("BMI: {0:F2} kg/m²", bmi);
            lblBmiBadge.Text = string.Format("({0})", bmiStatus);
            lblIbw.Text = string.Format("น้ำหนักมาตรฐาน (IBW): {0:F1} kg", ibw);
            lblRenalAdvice.Text = advice;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("[ประเมินการทำงานของไตและสัดส่วนร่างกาย]");
            sb.AppendLine(string.Format("- เวลา: {0}", GetTimestampHeader()));
            sb.AppendLine(string.Format("- ข้อมูล: เพศ{0}, อายุ {1} ปี, นน. {2:F1} kg, สส. {3} cm, Cr: {4:F2} mg/dL",
                isMale ? "ชาย" : "หญิง", age, weight, height, scr));
            sb.AppendLine(string.Format("- Creatinine Clearance (CrCl Cockcroft-Gault) = {0:F1} ml/min [{1}]", crcl, ckdTitle));
            sb.AppendLine(string.Format("- Body Mass Index (BMI) = {0:F2} kg/m² ({1}), IBW = {2:F1} kg", bmi, bmiStatus, ibw));
            sb.AppendLine(string.Format("- คำแนะนำ: {0}", advice));

            txtRenalPreview.Text = sb.ToString();
        }

        // ==========================================
        // TAB 6: ARTERIAL BLOOD GAS (ABG) INTERPRETER
        // ==========================================
        private void BuildAbgTab(TabPage page) {
            // Left Input Panel
            Panel pnlLeft = new Panel();
            pnlLeft.Dock = DockStyle.Left;
            pnlLeft.Width = 440;
            pnlLeft.Padding = new Padding(14);
            pnlLeft.AutoScroll = true;

            int y = 10;
            Label lblHeader = new Label();
            lblHeader.Text = "พารามิเตอร์ผลเจาะก๊าซในเลือด (Arterial Blood Gas):";
            lblHeader.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblHeader.ForeColor = Color.FromArgb(15, 23, 42);
            lblHeader.Location = new Point(14, y);
            lblHeader.AutoSize = true;
            pnlLeft.Controls.Add(lblHeader);

            y += 28;
            Label lblScenarios = new Label();
            lblScenarios.Text = "ตัวอย่างเคสทางคลินิกด่วน (Presets):";
            lblScenarios.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblScenarios.ForeColor = Color.FromArgb(71, 85, 105);
            lblScenarios.Location = new Point(14, y);
            lblScenarios.AutoSize = true;
            pnlLeft.Controls.Add(lblScenarios);

            y += 20;
            FlowLayoutPanel pnlPresets = new FlowLayoutPanel();
            pnlPresets.Location = new Point(14, y);
            pnlPresets.Size = new Size(410, 84);
            pnlPresets.WrapContents = true;

            AddAbgPresetBtn(pnlPresets, "ปกติ (Normal)", 7.40m, 40m, 24m, 95m, 21m);
            AddAbgPresetBtn(pnlPresets, "Met Acidosis (DKA/Sepsis)", 7.20m, 25m, 10m, 95m, 21m);
            AddAbgPresetBtn(pnlPresets, "Met Alkalosis (Vomiting)", 7.52m, 48m, 38m, 90m, 21m);
            AddAbgPresetBtn(pnlPresets, "Resp Acidosis (Acute)", 7.24m, 65m, 26m, 65m, 21m);
            AddAbgPresetBtn(pnlPresets, "Resp Acidosis (Compensated)", 7.36m, 62m, 35m, 70m, 21m);
            AddAbgPresetBtn(pnlPresets, "Resp Alkalosis (Hypervent)", 7.56m, 24m, 22m, 98m, 21m);
            AddAbgPresetBtn(pnlPresets, "Mixed Acidosis (Severe)", 7.10m, 58m, 16m, 50m, 100m);
            AddAbgPresetBtn(pnlPresets, "Severe ARDS / Hypoxemia", 7.32m, 48m, 24m, 52m, 80m);

            pnlLeft.Controls.Add(pnlPresets);

            y += 92;
            pnlLeft.Controls.Add(CreateLbl("ความเป็นกรด-ด่าง pH:", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ค่าปกติ 7.35 - 7.45)", 210, y, false));
            y += 24;
            numAbgPH = CreateNum(7.40m, 6.80m, 7.80m, 0.01m, 2, 14, y, 160, (s, e) => RecalcAbg());
            pnlLeft.Controls.Add(numAbgPH);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ก๊าซคาร์บอนไดออกไซด์ PaCO2 (mmHg):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ค่าปกติ 35 - 45)", 265, y, false));
            y += 24;
            numAbgPaCO2 = CreateNum(40.0m, 10.0m, 150.0m, 1.0m, 1, 14, y, 160, (s, e) => RecalcAbg());
            pnlLeft.Controls.Add(numAbgPaCO2);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ไบคาร์บอเนต HCO3 (mEq/L):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ค่าปกติ 22 - 26)", 210, y, false));
            y += 24;
            numAbgHCO3 = CreateNum(24.0m, 2.0m, 60.0m, 1.0m, 1, 14, y, 160, (s, e) => RecalcAbg());
            pnlLeft.Controls.Add(numAbgHCO3);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("แรงดันออกซิเจน PaO2 (mmHg):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(ค่าปกติ 80 - 100)", 235, y, false));
            y += 24;
            numAbgPaO2 = CreateNum(95.0m, 20.0m, 500.0m, 1.0m, 1, 14, y, 160, (s, e) => RecalcAbg());
            pnlLeft.Controls.Add(numAbgPaO2);

            y += 36;
            pnlLeft.Controls.Add(CreateLbl("ความเข้มข้นออกซิเจน FiO2 (%):", 14, y, true));
            pnlLeft.Controls.Add(CreateLbl("(Room air = 21%)", 235, y, false));
            y += 24;
            numAbgFiO2 = CreateNum(21.0m, 21.0m, 100.0m, 1.0m, 0, 14, y, 160, (s, e) => RecalcAbg());
            pnlLeft.Controls.Add(numAbgFiO2);

            page.Controls.Add(pnlLeft);

            // Right Result Panel
            Panel pnlRight = new Panel();
            pnlRight.Dock = DockStyle.Fill;
            pnlRight.Padding = new Padding(12);
            pnlRight.AutoScroll = true;

            lblAbgDiagnosisBig = new Label();
            lblAbgDiagnosisBig.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            lblAbgDiagnosisBig.Location = new Point(12, 10);
            lblAbgDiagnosisBig.Size = new Size(pnlRight.Width - 24, 38);
            lblAbgDiagnosisBig.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblAbgDiagnosisBig.TextAlign = ContentAlignment.MiddleLeft;
            lblAbgDiagnosisBig.BackColor = Color.FromArgb(240, 253, 250);
            lblAbgDiagnosisBig.ForeColor = Color.FromArgb(13, 148, 136);
            lblAbgDiagnosisBig.Padding = new Padding(8, 0, 0, 0);
            pnlRight.Controls.Add(lblAbgDiagnosisBig);

            lblAbgOxygenationBadge = new Label();
            lblAbgOxygenationBadge.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblAbgOxygenationBadge.Location = new Point(12, 52);
            lblAbgOxygenationBadge.Size = new Size(pnlRight.Width - 24, 28);
            lblAbgOxygenationBadge.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblAbgOxygenationBadge.TextAlign = ContentAlignment.MiddleLeft;
            lblAbgOxygenationBadge.BackColor = Color.FromArgb(241, 245, 249);
            lblAbgOxygenationBadge.ForeColor = Color.FromArgb(30, 41, 59);
            lblAbgOxygenationBadge.Padding = new Padding(8, 0, 0, 0);
            pnlRight.Controls.Add(lblAbgOxygenationBadge);

            lblAbgExpectedComp = new Label();
            lblAbgExpectedComp.Font = new Font("Segoe UI", 9f);
            lblAbgExpectedComp.Location = new Point(12, 84);
            lblAbgExpectedComp.Size = new Size(pnlRight.Width - 24, 44);
            lblAbgExpectedComp.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblAbgExpectedComp.BackColor = Color.FromArgb(248, 250, 252);
            lblAbgExpectedComp.ForeColor = Color.FromArgb(15, 23, 42);
            lblAbgExpectedComp.BorderStyle = BorderStyle.FixedSingle;
            lblAbgExpectedComp.Padding = new Padding(6);
            pnlRight.Controls.Add(lblAbgExpectedComp);

            lblAbgAdvice = new Label();
            lblAbgAdvice.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblAbgAdvice.Location = new Point(12, 132);
            lblAbgAdvice.Size = new Size(pnlRight.Width - 24, 46);
            lblAbgAdvice.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblAbgAdvice.BackColor = Color.FromArgb(254, 243, 199);
            lblAbgAdvice.ForeColor = Color.FromArgb(146, 64, 14);
            lblAbgAdvice.BorderStyle = BorderStyle.FixedSingle;
            lblAbgAdvice.Padding = new Padding(6);
            pnlRight.Controls.Add(lblAbgAdvice);

            FlowLayoutPanel pnlActions = new FlowLayoutPanel();
            pnlActions.Location = new Point(12, 184);
            pnlActions.Size = new Size(pnlRight.Width - 24, 44);
            pnlActions.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            pnlActions.WrapContents = false;

            btnAbgInsert = CreateActionButton(string.Format("🛏️ บันทึกลงเตียง {0}", currentBed), Color.FromArgb(13, 148, 136), Color.White, (s, e) => {
                context.InsertToBedNote(currentBed, txtAbgPreview.Text);
            });
            pnlActions.Controls.Add(btnAbgInsert);

            Button btnCopy = CreateActionButton("📋 คัดลอก (Copy)", Color.FromArgb(226, 232, 240), Color.FromArgb(15, 23, 42), (s, e) => {
                CopyText(txtAbgPreview.Text);
            });
            pnlActions.Controls.Add(btnCopy);

            Button btnPasteDirect = CreateActionButton("📋 วาง e-PHIS ทันที", Color.FromArgb(204, 251, 241), Color.FromArgb(15, 118, 110), (s, e) => {
                PasteDirectly(txtAbgPreview.Text);
            });
            pnlActions.Controls.Add(btnPasteDirect);

            pnlRight.Controls.Add(pnlActions);

            Label lblPreviewTitle = new Label();
            lblPreviewTitle.Text = "📝 ตัวอย่างข้อความบันทึก Nurse Note (ABG):";
            lblPreviewTitle.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPreviewTitle.Location = new Point(12, 232);
            lblPreviewTitle.AutoSize = true;
            pnlRight.Controls.Add(lblPreviewTitle);

            txtAbgPreview = new TextBox();
            txtAbgPreview.Multiline = true;
            txtAbgPreview.ScrollBars = ScrollBars.Vertical;
            txtAbgPreview.Font = new Font("Leelawadee UI", 9.5f);
            txtAbgPreview.Location = new Point(12, 256);
            txtAbgPreview.Size = new Size(pnlRight.Width - 24, 180);
            txtAbgPreview.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            pnlRight.Controls.Add(txtAbgPreview);

            page.Controls.Add(pnlRight);
            pnlRight.BringToFront();

            RecalcAbg();
        }

        private void AddAbgPresetBtn(FlowLayoutPanel pnl, string label, decimal ph, decimal paco2, decimal hco3, decimal pao2, decimal fio2) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 7.5f);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Height = 24;
            btn.AutoSize = true;
            btn.Margin = new Padding(2);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                if (numAbgPH != null) numAbgPH.Value = ph;
                if (numAbgPaCO2 != null) numAbgPaCO2.Value = paco2;
                if (numAbgHCO3 != null) numAbgHCO3.Value = hco3;
                if (numAbgPaO2 != null) numAbgPaO2.Value = pao2;
                if (numAbgFiO2 != null) numAbgFiO2.Value = fio2;
                RecalcAbg();
            };
            pnl.Controls.Add(btn);
        }

        private void RecalcAbg() {
            if (numAbgPH == null) return;

            decimal ph = numAbgPH.Value;
            decimal paco2 = numAbgPaCO2.Value;
            decimal hco3 = numAbgHCO3.Value;
            decimal pao2 = numAbgPaO2.Value;
            decimal fio2 = numAbgFiO2.Value;

            string primaryDisorder = "";
            string compStatus = "";
            string compDetails = "";
            string advice = "";
            Color badgeBg = Color.FromArgb(240, 253, 250);
            Color badgeFg = Color.FromArgb(13, 148, 136);

            // Step 1: Acidemia vs Alkalemia vs Normal
            if (ph < 7.35m) {
                badgeBg = Color.FromArgb(254, 226, 226);
                badgeFg = Color.FromArgb(185, 28, 28);
                bool respAcid = (paco2 > 45.0m);
                bool metAcid = (hco3 < 22.0m);

                if (respAcid && metAcid) {
                    primaryDisorder = "Mixed Acidosis (Respiratory & Metabolic Acidosis)";
                    compStatus = "Combined Severe Acidosis (ไม่มีการชดเชย)";
                    compDetails = "พบทั้ง PaCO2 คั่งสูง (>45) และ HCO3 ลดต่ำ (<22) มักเกิดจาก Cardiac Arrest หรือ Severe Shock ร่วมกับหายใจล้มเหลว";
                    advice = "🚨 ภาวะวิกฤตฉุกเฉิน! รายงานแพทย์ทันที เตรียมช่วยหายใจ (Intubation/BVM) แก้ไข Hypoxemia และให้สารน้ำ/แก้ไขตามสาเหตุ";
                } else if (metAcid) {
                    primaryDisorder = "Metabolic Acidosis";
                    decimal expPaCO2 = (1.5m * hco3) + 8.0m;
                    decimal expLow = expPaCO2 - 2.0m;
                    decimal expHigh = expPaCO2 + 2.0m;

                    if (paco2 >= expLow && paco2 <= expHigh) {
                        compStatus = "with Appropriate Respiratory Compensation";
                        compDetails = string.Format("สูตร Winter's: Expected PaCO2 = {0:F1} - {1:F1} mmHg (ค่าจริง {2:F1} mmHg อยู่ในเกณฑ์ชดเชยสมบูรณ์)", expLow, expHigh, paco2);
                    } else if (paco2 > expHigh) {
                        compStatus = "with Concomitant Respiratory Acidosis";
                        compDetails = string.Format("สูตร Winter's: Expected PaCO2 = {0:F1} - {1:F1} mmHg (ค่าจริง {2:F1} mmHg สูงกว่าคาด -> มีภาวะกดการหายใจร่วมด้วย)", expLow, expHigh, paco2);
                    } else {
                        compStatus = "with Concomitant Respiratory Alkalosis";
                        compDetails = string.Format("สูตร Winter's: Expected PaCO2 = {0:F1} - {1:F1} mmHg (ค่าจริง {2:F1} mmHg ต่ำกว่าคาด -> มีภาวะ Hyperventilation ร่วมด้วย)", expLow, expHigh, paco2);
                    }
                    advice = "📌 ตรวจ DTX/Ketones (ระวัง DKA), เฝ้าระวัง K+ ในเลือด, ประเมิน Anion Gap, ติดตาม V/S และ SOS สกอร์ใกล้ชิด";
                } else if (respAcid) {
                    primaryDisorder = "Respiratory Acidosis";
                    if (hco3 >= 22.0m && hco3 <= 26.0m) {
                        compStatus = "Uncompensated (Acute Respiratory Acidosis)";
                        compDetails = "HCO3 ปกติ (22-26) เป็นระยะเฉียบพลัน ไตยังไม่ทันชดเชย";
                    } else if (hco3 > 26.0m) {
                        compStatus = "Partially Compensated (Renal Compensation)";
                        compDetails = string.Format("ไตชดเชยโดยการเพิ่ม HCO3 เป็น {0:F1} mEq/L", hco3);
                    }
                    advice = "📌 ประเมินทางเดินหายใจ (Airway), ดูดเสมหะ, ตรวจสอบตำแหน่งท่อช่วยหายใจ, ปรับเพิ่ม Minute Ventilation ตามคำสั่งแพทย์";
                } else {
                    primaryDisorder = "Unclassified Acidemia";
                    compStatus = "ประเมินติดตามซ้ำ";
                    compDetails = "pH ต่ำแต่ PaCO2 และ HCO3 ยังไม่ผิดปกติเด่นชัด";
                    advice = "ตรวจสอบความถูกต้องของตัวอย่างเลือดและตรวจติดตามอาการ";
                }
            } else if (ph > 7.45m) {
                badgeBg = Color.FromArgb(219, 234, 254);
                badgeFg = Color.FromArgb(29, 78, 216);
                bool respAlk = (paco2 < 35.0m);
                bool metAlk = (hco3 > 26.0m);

                if (respAlk && metAlk) {
                    primaryDisorder = "Mixed Alkalosis (Respiratory & Metabolic Alkalosis)";
                    compStatus = "Combined Alkalosis";
                    compDetails = "พบทั้ง PaCO2 ลดต่ำมาก และ HCO3 สูงเกินเกณฑ์";
                    advice = "📌 ระวังภาวะ Hypokalemia, Hypocalcemia (กล้ามเนื้อเกร็ง/ชัก), ตรวจสอบ Ventilator settings";
                } else if (metAlk) {
                    primaryDisorder = "Metabolic Alkalosis";
                    decimal expPaCO2 = (0.7m * hco3) + 21.0m;
                    decimal expLow = expPaCO2 - 2.0m;
                    decimal expHigh = expPaCO2 + 2.0m;
                    if (paco2 > 45.0m) {
                        compStatus = "with Partial Respiratory Compensation";
                        compDetails = string.Format("คาดหมาย PaCO2 ชดเชย = {0:F1} - {1:F1} mmHg (ค่าจริง {2:F1} mmHg)", expLow, expHigh, paco2);
                    } else {
                        compStatus = "Uncompensated";
                        compDetails = "ยังไม่มีการคั่งของ PaCO2 เพื่อชดเชยด่าง";
                    }
                    advice = "📌 ซักประวัติการสูญเสียกรด (NG tube suction, อาเจียนบ่อย), ได้รับยาขับปัสสาวะ Diuretics, ตรวจระดับเกลือแร่ K+, Cl-";
                } else if (respAlk) {
                    primaryDisorder = "Respiratory Alkalosis";
                    if (hco3 >= 22.0m && hco3 <= 26.0m) {
                        compStatus = "Uncompensated (Acute Hyperventilation)";
                        compDetails = "HCO3 ปกติ เกิดจากการหายใจเร็วเฉียบพลัน เช่น ความเจ็บปวด, วิตกกังวล, ไข้สูง, หรือ Hypoxemia";
                    } else if (hco3 < 22.0m) {
                        compStatus = "Partially Compensated";
                        compDetails = string.Format("ไตลดการดูดกลับ HCO3 เหลือ {0:F1} mEq/L เพื่อชดเชย", hco3);
                    }
                    advice = "📌 บรรเทาความเจ็บปวด/ความเครียด, ตรวจหาภาวะขาดออกซิเจนซ่อนเร้น (Hypoxemia), ปรับลดอัตราหายใจบนเครื่องช่วยหายใจ";
                } else {
                    primaryDisorder = "Unclassified Alkalemia";
                    compStatus = "ประเมินติดตามซ้ำ";
                    compDetails = "pH สูงแต่ PaCO2 และ HCO3 ยังไม่ผิดปกติเด่นชัด";
                    advice = "ตรวจติดตามอาการและประเมินผลเลือดซ้ำ";
                }
            } else {
                // Normal pH (7.35 - 7.45)
                bool paco2Abn = (paco2 < 35.0m || paco2 > 45.0m);
                bool hco3Abn = (hco3 < 22.0m || hco3 > 26.0m);

                if (!paco2Abn && !hco3Abn) {
                    primaryDisorder = "Normal Acid-Base Balance (สมดุลกรด-ด่างปกติ)";
                    compStatus = "ค่าก๊าซในเลือดอยู่ในเกณฑ์ปกติทุกตัว";
                    compDetails = "pH (7.35-7.45), PaCO2 (35-45) และ HCO3 (22-26) ปกติทั้งหมด";
                    advice = "✔️ สมดุลกรด-ด่างอยู่ในเกณฑ์ปกติ ติดตามสัญญาณชีพและอาการตามรอบการดูแล";
                    badgeBg = Color.FromArgb(240, 253, 250);
                    badgeFg = Color.FromArgb(13, 148, 136);
                } else {
                    badgeBg = Color.FromArgb(254, 243, 199);
                    badgeFg = Color.FromArgb(180, 83, 9);
                    if (ph < 7.40m) {
                        if (paco2 > 45.0m && hco3 > 26.0m) {
                            primaryDisorder = "Fully Compensated Respiratory Acidosis";
                            compStatus = "Fully Compensated (Chronic / COPD baseline)";
                            compDetails = string.Format("pH ปกติ ({0:F2}) โดยไตสะสม HCO3 สูงถึง {1:F1} mEq/L ชดเชยได้สมบูรณ์", ph, hco3);
                            advice = "📌 พบใน COPD เรื้อรัง ระวังการให้ออกซิเจนเข้มข้นสูงเกินไป (O2 induced CO2 narcosis)";
                        } else {
                            primaryDisorder = "Fully Compensated Metabolic Acidosis";
                            compStatus = "Fully Compensated";
                            compDetails = string.Format("pH ปกติ ({0:F2}) โดยการหายใจระบาย PaCO2 เหลือ {1:F1} mmHg ชดเชยได้สมบูรณ์", ph, paco2);
                            advice = "📌 ตรวจหาสาเหตุภาวะกรดเกินและติดตามสมดุลกรด-ด่างต่อเนื่อง";
                        }
                    } else {
                        if (paco2 < 35.0m && hco3 < 22.0m) {
                            primaryDisorder = "Fully Compensated Respiratory Alkalosis";
                            compStatus = "Fully Compensated (Chronic)";
                            compDetails = string.Format("pH ปกติ ({0:F2}) ไตขับ HCO3 เหลือ {1:F1} mEq/L ชดเชยได้สมบูรณ์", ph, hco3);
                            advice = "📌 ตรวจติดตามสาเหตุเรื้อรัง เช่น โรคตับ หรือโรคปอดระยะแรก";
                        } else {
                            primaryDisorder = "Fully Compensated Metabolic Alkalosis";
                            compStatus = "Fully Compensated";
                            compDetails = string.Format("pH ปกติ ({0:F2}) ร่างกายลดการหายใจจน PaCO2 คั่ง {1:F1} mmHg ชดเชยได้สมบูรณ์", ph, paco2);
                            advice = "📌 ตรวจระดับ Electrolyte (K+, Cl-) และปริมาณสารน้ำในร่างกาย";
                        }
                    }
                }
            }

            // Step 2: Oxygenation & P/F ratio
            decimal pfRatio = fio2 > 0 ? (pao2 / (fio2 / 100.0m)) : 0;
            string o2BadgeText = "";
            string o2Category = "";
            Color o2Bg = Color.FromArgb(241, 245, 249);
            Color o2Fg = Color.FromArgb(30, 41, 59);

            if (pao2 >= 80.0m) {
                o2Category = "Normal Oxygenation";
            } else if (pao2 >= 60.0m) {
                o2Category = "Mild Hypoxemia";
                o2Bg = Color.FromArgb(254, 243, 199);
                o2Fg = Color.FromArgb(180, 83, 9);
            } else if (pao2 >= 45.0m) {
                o2Category = "Moderate Hypoxemia";
                o2Bg = Color.FromArgb(254, 226, 226);
                o2Fg = Color.FromArgb(185, 28, 28);
            } else {
                o2Category = "🚨 Severe Hypoxemia (วิกฤตขาดออกซิเจนรุนแรง)";
                o2Bg = Color.FromArgb(254, 202, 202);
                o2Fg = Color.FromArgb(153, 27, 27);
            }

            string ardsInfo = "";
            if (fio2 > 21.0m) {
                if (pfRatio <= 100.0m) ardsInfo = string.Format(" | P/F ratio: {0:F0} (เข้าเกณฑ์ Severe ARDS)", pfRatio);
                else if (pfRatio <= 200.0m) ardsInfo = string.Format(" | P/F ratio: {0:F0} (เข้าเกณฑ์ Moderate ARDS)", pfRatio);
                else if (pfRatio <= 300.0m) ardsInfo = string.Format(" | P/F ratio: {0:F0} (เข้าเกณฑ์ Mild ARDS)", pfRatio);
                else ardsInfo = string.Format(" | P/F ratio: {0:F0} (ปกติ)", pfRatio);
            } else {
                ardsInfo = string.Format(" (Room air | P/F: {0:F0})", pfRatio);
            }

            o2BadgeText = string.Format("🫁 ออกซิเจน: {0} (PaO2 {1:F1} mmHg, FiO2 {2:F0}%){3}", o2Category, pao2, fio2, ardsInfo);

            // Update UI
            lblAbgDiagnosisBig.Text = string.Format("🫁 ผลวิเคราะห์: {0}", primaryDisorder);
            lblAbgDiagnosisBig.BackColor = badgeBg;
            lblAbgDiagnosisBig.ForeColor = badgeFg;

            lblAbgOxygenationBadge.Text = o2BadgeText;
            lblAbgOxygenationBadge.BackColor = o2Bg;
            lblAbgOxygenationBadge.ForeColor = o2Fg;

            lblAbgExpectedComp.Text = string.Format("🔍 ภาวะการชดเชย (Compensation):\n{0} • {1}", compStatus, compDetails);
            lblAbgAdvice.Text = string.Format("💡 ข้อเสนอแนะทางการพยาบาล: {0}", advice);

            // Generate Note
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(string.Format("[ผลวิเคราะห์ก๊าซในเลือด (ABG Analysis) - {0}]", GetTimestampHeader()));
            sb.AppendLine(string.Format("- ค่าที่วัดได้: pH: {0:F2}, PaCO2: {1:F1} mmHg, HCO3: {2:F1} mEq/L", ph, paco2, hco3));
            sb.AppendLine(string.Format("- ออกซิเจน: PaO2: {0:F1} mmHg, FiO2: {1:F0}% (P/F ratio: {2:F0} - {3})", pao2, fio2, pfRatio, o2Category));
            sb.AppendLine(string.Format("- การแปลผลหลัก: {0}", primaryDisorder));
            sb.AppendLine(string.Format("- ภาวะการชดเชย: {0} ({1})", compStatus, compDetails));
            sb.AppendLine(string.Format("- แผนการพยาบาล/คำแนะนำ: {0}", advice));

            txtAbgPreview.Text = sb.ToString();
        }

        // ==========================================
        // UI HELPERS & ACTIONS
        // ==========================================
        private Label CreateLbl(string text, int x, int y, bool isBold) {
            Label lbl = new Label();
            lbl.Text = text;
            lbl.Location = new Point(x, y);
            lbl.AutoSize = true;
            lbl.Font = new Font("Segoe UI", 9.5f, isBold ? FontStyle.Bold : FontStyle.Regular);
            lbl.ForeColor = isBold ? Color.FromArgb(15, 23, 42) : Color.FromArgb(100, 116, 139);
            return lbl;
        }

        private NumericUpDown CreateNum(decimal val, decimal min, decimal max, decimal step, int dec, int x, int y, int w, EventHandler onValChanged) {
            NumericUpDown num = new NumericUpDown();
            num.Location = new Point(x, y);
            num.Size = new Size(w, 29);
            num.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            num.Minimum = min;
            num.Maximum = max;
            num.DecimalPlaces = dec;
            num.Increment = step;
            num.Value = val;
            num.ValueChanged += onValChanged;
            return num;
        }

        private Button CreateActionButton(string text, Color bg, Color fg, EventHandler onClick) {
            Button btn = new Button();
            btn.Text = text;
            btn.BackColor = bg;
            btn.ForeColor = fg;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btn.Size = new Size(160, 38);
            btn.Cursor = Cursors.Hand;
            btn.Click += onClick;
            return btn;
        }

        private void CopyText(string text) {
            if (string.IsNullOrEmpty(text)) return;
            try {
                Clipboard.SetDataObject(text, true, 5, 50);
                context.ShowNotification("คัดลอกข้อความผลการคำนวณเรียบร้อยแล้ว");
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถคัดลอกได้: " + ex.Message);
            }
        }

        private void PasteDirectly(string text) {
            if (string.IsNullOrEmpty(text)) return;
            this.Hide();

            System.Threading.ThreadPool.QueueUserWorkItem(state => {
                System.Threading.Thread.Sleep(80);
                if (lastActiveWindow != IntPtr.Zero) {
                    SetForegroundWindow(lastActiveWindow);
                    System.Threading.Thread.Sleep(50);
                }
                context.ExecutePaste(0, text);
            });
        }

        public void ShowAndFocus(int bedNum = 1) {
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != this.Handle) {
                lastActiveWindow = fg;
            }

            int maxBeds = (context != null) ? context.TotalBeds : 30;
            if (cmbBedSelector != null && cmbBedSelector.Items.Count != maxBeds) {
                cmbBedSelector.Items.Clear();
                for (int i = 1; i <= maxBeds; i++) {
                    cmbBedSelector.Items.Add(string.Format("🛏️ เตียง {0}", i));
                }
            }
            if (bedNum < 1 || bedNum > maxBeds) bedNum = 1;
            currentBed = bedNum;
            if (cmbBedSelector != null && bedNum - 1 < cmbBedSelector.Items.Count && cmbBedSelector.SelectedIndex != bedNum - 1) {
                cmbBedSelector.SelectedIndex = bedNum - 1;
            }
            ChangeTargetBed(bedNum);

            // Refresh calculations to update time
            RecalcSos();
            RecalcMap();
            RecalcIv();
            RecalcDrip();
            RecalcRenal();
            RecalcAbg();

            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
        }
    }
}
