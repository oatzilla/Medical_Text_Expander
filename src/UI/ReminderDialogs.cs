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
    public class AddReminderDialog : Form {
        private WardReminderItem editingItem;
        private ComboBox cmbBed;
        private TextBox txtTitle;
        private RadioButton radRelative;
        private RadioButton radExact;
        private NumericUpDown numMinutes;
        private DateTimePicker dtExactTime;

        public int SelectedBed { get; private set; }
        public string ReminderTitle { get; private set; }
        public DateTime DueTime { get; private set; }
        public bool IsDeleted { get; private set; }

        public AddReminderDialog(WardReminderItem itemToEdit, int defaultBed = 1, string defaultTitle = "", int defaultMinutes = 30) {
            editingItem = itemToEdit;
            InitializeDialog(defaultBed, defaultTitle, defaultMinutes);
        }

        public AddReminderDialog(int defaultBed = 1, string defaultTitle = "", int defaultMinutes = 30) {
            editingItem = null;
            InitializeDialog(defaultBed, defaultTitle, defaultMinutes);
        }

        private void InitializeDialog(int defaultBed, string defaultTitle, int defaultMinutes) {
            bool isEditing = (editingItem != null);
            this.Text = isEditing ? "✏️ แก้ไขการแจ้งเตือนหัตถการ (Edit Bed Reminder)" : "⏰ ตั้งเตือนเวลาทำหัตถการรายเตียง (Set Bed Reminder)";
            this.Size = new Size(620, 625);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 9.5f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            Panel pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 46;
            pnlTop.BackColor = isEditing ? Color.FromArgb(13, 148, 136) : Color.FromArgb(245, 158, 11);

            Label lblTop = new Label();
            lblTop.Text = isEditing 
                ? (editingItem.BedNum > 0 ? string.Format("✏️ แก้ไขการแจ้งเตือนหัตถการ เตียง {0:D2}", editingItem.BedNum) : "✏️ แก้ไขการแจ้งเตือนหัตถการทั่วไป")
                : "⏰ ตั้งเตือนเวลาตรวจซ้ำ / ทำหัตถการประจำเตียง";
            lblTop.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            lblTop.ForeColor = Color.White;
            lblTop.Location = new Point(14, 11);
            lblTop.AutoSize = true;
            pnlTop.Controls.Add(lblTop);
            this.Controls.Add(pnlTop);

            int y = 54;

            Label lblBed = new Label();
            lblBed.Text = "หมายเลขเตียง:";
            lblBed.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblBed.Location = new Point(16, y);
            lblBed.AutoSize = true;
            this.Controls.Add(lblBed);

            cmbBed = new ComboBox();
            cmbBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBed.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            int maxBeds = (Program.CurrentContext != null) ? Program.CurrentContext.TotalBeds : 30;
            for (int i = 1; i <= maxBeds; i++) {
                cmbBed.Items.Add(string.Format("เตียง {0:D2}", i));
            }
            cmbBed.Items.Add("ทั่วไป (วอร์ด)");

            int bedToSelect = isEditing ? editingItem.BedNum : defaultBed;
            if (bedToSelect >= 1 && bedToSelect <= maxBeds) cmbBed.SelectedIndex = bedToSelect - 1;
            else cmbBed.SelectedIndex = maxBeds;
            cmbBed.Location = new Point(120, y - 3);
            cmbBed.Size = new Size(150, 28);
            this.Controls.Add(cmbBed);

            y += 34;
            Label lblPresets = new Label();
            lblPresets.Text = "📋 ปุ่มลัดชื่อหัตถการ (คลิกเพื่อใส่ข้อความด่วน โดยไม่ต้องพิมพ์ซ้ำ):";
            lblPresets.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblPresets.ForeColor = Color.FromArgb(71, 85, 105);
            lblPresets.Location = new Point(16, y);
            lblPresets.AutoSize = true;
            this.Controls.Add(lblPresets);

            FlowLayoutPanel pnlPresets = new FlowLayoutPanel();
            pnlPresets.Location = new Point(16, y + 20);
            pnlPresets.Size = new Size(572, 60);
            pnlPresets.WrapContents = true;

            // Pure procedure shortcut buttons without time
            AddProcedurePresetButton(pnlPresets, "🩺 วัด V/S & SOS ซ้ำ", "วัด V/S และประเมิน SOS ซ้ำ");
            AddProcedurePresetButton(pnlPresets, "📞 โทรตามผล X-ray / Lab ด่วน", "โทรตามผล X-ray / Lab ด่วน");
            AddProcedurePresetButton(pnlPresets, "🩸 เจาะ DTX ก่อนอาหาร", "เจาะ DTX ก่อนอาหาร");
            AddProcedurePresetButton(pnlPresets, "💧 เตรียมเปลี่ยนถุง IV", "เตรียมเปลี่ยนถุงน้ำเกลือ (IV)");
            AddProcedurePresetButton(pnlPresets, "🩹 ตรวจแผล / ให้ยา ATB", "ตรวจแผล / ให้ยา ATB");
            AddProcedurePresetButton(pnlPresets, "🩸 สังเกตอาการหลังให้เลือด", "สังเกตอาการหลังให้เลือด");
            AddProcedurePresetButton(pnlPresets, "🧪 วัด I/O & ปัสสาวะ", "วัด I/O และสังเกตปัสสาวะ");
            AddProcedurePresetButton(pnlPresets, "💊 ประเมินอาการหลังให้ยา", "ประเมินอาการหลังให้ยา");

            this.Controls.Add(pnlPresets);

            y += 84;
            Label lblTitle = new Label();
            lblTitle.Text = "📝 รายละเอียดงาน / คำสั่งหัตถการที่ต้องทำ (ช่องพิมพ์เด่นชัด):";
            lblTitle.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(15, 23, 42);
            lblTitle.Location = new Point(16, y);
            lblTitle.AutoSize = true;
            this.Controls.Add(lblTitle);

            txtTitle = new TextBox();
            txtTitle.Multiline = true;
            txtTitle.ScrollBars = ScrollBars.Vertical;
            txtTitle.Font = new Font("Segoe UI", 11f);
            txtTitle.BackColor = Color.White;
            txtTitle.ForeColor = Color.FromArgb(15, 23, 42);
            txtTitle.Location = new Point(16, y + 23);
            txtTitle.Size = new Size(572, 68);
            if (isEditing) {
                txtTitle.Text = editingItem.Title;
            } else {
                txtTitle.Text = string.IsNullOrEmpty(defaultTitle) ? "วัด V/S และประเมิน SOS ซ้ำ" : defaultTitle;
            }
            this.Controls.Add(txtTitle);

            y += 98;
            GroupBox grpTime = new GroupBox();
            grpTime.Text = "⏰ กำหนดเวลาเตือน (เลือกเวลาได้ง่าย ไม่มีวินาที)";
            grpTime.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            grpTime.Location = new Point(16, y);
            grpTime.Size = new Size(572, 240);

            // Row 1: Exact Clock Time & Minute Chips
            radExact = new RadioButton();
            radExact.Text = "🕒 ระบุเวลาตรง:";
            radExact.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            radExact.Location = new Point(12, 22);
            radExact.AutoSize = true;
            grpTime.Controls.Add(radExact);

            dtExactTime = new DateTimePicker();
            dtExactTime.Format = DateTimePickerFormat.Custom;
            dtExactTime.CustomFormat = "HH:mm";
            dtExactTime.ShowUpDown = true;
            dtExactTime.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            dtExactTime.Location = new Point(115, 19);
            dtExactTime.Size = new Size(80, 26);
            if (isEditing) {
                dtExactTime.Value = new DateTime(editingItem.DueTime.Year, editingItem.DueTime.Month, editingItem.DueTime.Day, editingItem.DueTime.Hour, editingItem.DueTime.Minute, 0);
                radExact.Checked = true;
            } else {
                dtExactTime.Value = DateTime.Now.AddMinutes(30);
                radExact.Checked = true;
            }
            grpTime.Controls.Add(dtExactTime);

            FlowLayoutPanel pnlMinChips = new FlowLayoutPanel();
            pnlMinChips.Location = new Point(202, 18);
            pnlMinChips.Size = new Size(362, 28);
            pnlMinChips.WrapContents = false;
            pnlMinChips.Margin = new Padding(0);

            AddExactMinuteChip(pnlMinChips, ":00 ตรง", 0);
            AddExactMinuteChip(pnlMinChips, ":15 น.", 15);
            AddExactMinuteChip(pnlMinChips, ":30 น.", 30);
            AddExactMinuteChip(pnlMinChips, ":45 น.", 45);
            AddNowChip(pnlMinChips, "ตอนนี้");
            AddMinuteStepChip(pnlMinChips, "+15น.", 15);
            AddMinuteStepChip(pnlMinChips, "+30น.", 30);
            grpTime.Controls.Add(pnlMinChips);

            // Row 2: Clock Section Label
            Label lblClockSection = new Label();
            lblClockSection.Text = "🕒 เลือกรอบเวลาตามเข็มนาฬิกา (ทุก 1 ชั่วโมง ทั้ง 24 ชั่วโมง):";
            lblClockSection.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblClockSection.ForeColor = Color.FromArgb(71, 85, 105);
            lblClockSection.Location = new Point(12, 52);
            lblClockSection.AutoSize = true;
            grpTime.Controls.Add(lblClockSection);

            // Shift 1: ☀️ Morning shift (08:00 - 15:00)
            Label lblShiftM = new Label();
            lblShiftM.Text = "☀️ เช้า:";
            lblShiftM.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblShiftM.ForeColor = Color.FromArgb(180, 83, 9);
            lblShiftM.Location = new Point(12, 73);
            lblShiftM.Size = new Size(52, 25);
            lblShiftM.TextAlign = ContentAlignment.MiddleRight;
            grpTime.Controls.Add(lblShiftM);

            FlowLayoutPanel pnlShiftM = new FlowLayoutPanel();
            pnlShiftM.Location = new Point(68, 71);
            pnlShiftM.Size = new Size(495, 27);
            pnlShiftM.WrapContents = false;
            pnlShiftM.Margin = new Padding(0);
            for (int h = 8; h <= 15; h++) {
                AddHourButton(pnlShiftM, h);
            }
            grpTime.Controls.Add(pnlShiftM);

            // Shift 2: 🌅 Afternoon shift (16:00 - 23:00)
            Label lblShiftA = new Label();
            lblShiftA.Text = "🌅 บ่าย:";
            lblShiftA.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblShiftA.ForeColor = Color.FromArgb(109, 40, 217);
            lblShiftA.Location = new Point(12, 102);
            lblShiftA.Size = new Size(52, 25);
            lblShiftA.TextAlign = ContentAlignment.MiddleRight;
            grpTime.Controls.Add(lblShiftA);

            FlowLayoutPanel pnlShiftA = new FlowLayoutPanel();
            pnlShiftA.Location = new Point(68, 100);
            pnlShiftA.Size = new Size(495, 27);
            pnlShiftA.WrapContents = false;
            pnlShiftA.Margin = new Padding(0);
            for (int h = 16; h <= 23; h++) {
                AddHourButton(pnlShiftA, h);
            }
            grpTime.Controls.Add(pnlShiftA);

            // Shift 3: 🌙 Night shift (00:00 - 07:00)
            Label lblShiftN = new Label();
            lblShiftN.Text = "🌙 ดึก:";
            lblShiftN.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblShiftN.ForeColor = Color.FromArgb(30, 58, 138);
            lblShiftN.Location = new Point(12, 131);
            lblShiftN.Size = new Size(52, 25);
            lblShiftN.TextAlign = ContentAlignment.MiddleRight;
            grpTime.Controls.Add(lblShiftN);

            FlowLayoutPanel pnlShiftN = new FlowLayoutPanel();
            pnlShiftN.Location = new Point(68, 129);
            pnlShiftN.Size = new Size(495, 27);
            pnlShiftN.WrapContents = false;
            pnlShiftN.Margin = new Padding(0);
            for (int h = 0; h <= 7; h++) {
                AddHourButton(pnlShiftN, h);
            }
            grpTime.Controls.Add(pnlShiftN);

            // Row 5: Relative countdown
            radRelative = new RadioButton();
            radRelative.Text = "⏱️ หรือนับถอยหลังอีก:";
            radRelative.Font = new Font("Segoe UI", 9f);
            radRelative.Location = new Point(12, 166);
            radRelative.AutoSize = true;
            grpTime.Controls.Add(radRelative);

            numMinutes = new NumericUpDown();
            numMinutes.Minimum = 1;
            numMinutes.Maximum = 1440;
            numMinutes.Value = defaultMinutes > 0 ? defaultMinutes : 30;
            numMinutes.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            numMinutes.Location = new Point(155, 164);
            numMinutes.Size = new Size(60, 26);
            grpTime.Controls.Add(numMinutes);

            Label lblMinUnit = new Label();
            lblMinUnit.Text = "นาที";
            lblMinUnit.Font = new Font("Segoe UI", 9f);
            lblMinUnit.Location = new Point(218, 167);
            lblMinUnit.AutoSize = true;
            grpTime.Controls.Add(lblMinUnit);

            FlowLayoutPanel pnlRelChips = new FlowLayoutPanel();
            pnlRelChips.Location = new Point(252, 162);
            pnlRelChips.Size = new Size(310, 28);
            pnlRelChips.WrapContents = false;
            pnlRelChips.Margin = new Padding(0);

            AddRelativeMinuteChip(pnlRelChips, "+15น.", 15);
            AddRelativeMinuteChip(pnlRelChips, "+30น.", 30);
            AddRelativeMinuteChip(pnlRelChips, "+45น.", 45);
            AddRelativeMinuteChip(pnlRelChips, "+1ชม.", 60);
            AddRelativeMinuteChip(pnlRelChips, "+2ชม.", 120);
            AddRelativeMinuteChip(pnlRelChips, "+4ชม.", 240);
            grpTime.Controls.Add(pnlRelChips);

            // Bottom tip label
            Label lblHint = new Label();
            lblHint.Text = "💡 คลิกปุ่มชั่วโมงเพื่อตั้งเวลารอบนั้นๆ ทันที และสามารถกด [:15] [:30] [:45] เพื่อปรับเศษนาทีได้สะดวกรวดเร็ว";
            lblHint.Font = new Font("Segoe UI", 8f, FontStyle.Italic);
            lblHint.ForeColor = Color.FromArgb(100, 116, 139);
            lblHint.Location = new Point(12, 202);
            lblHint.AutoSize = true;
            grpTime.Controls.Add(lblHint);

            radRelative.CheckedChanged += (s, e) => {
                numMinutes.Enabled = radRelative.Checked;
                dtExactTime.Enabled = !radRelative.Checked;
            };
            radExact.CheckedChanged += (s, e) => {
                numMinutes.Enabled = radRelative.Checked;
                dtExactTime.Enabled = !radRelative.Checked;
            };
            numMinutes.Enabled = radRelative.Checked;
            dtExactTime.Enabled = radExact.Checked;

            this.Controls.Add(grpTime);

            y += 250;
            if (isEditing) {
                Button btnDeleteInDlg = new Button();
                btnDeleteInDlg.Text = "🗑️ ลบรายการนี้";
                btnDeleteInDlg.Font = new Font("Segoe UI", 9.5f);
                btnDeleteInDlg.BackColor = Color.FromArgb(254, 242, 242);
                btnDeleteInDlg.ForeColor = Color.FromArgb(220, 38, 38);
                btnDeleteInDlg.FlatStyle = FlatStyle.Flat;
                btnDeleteInDlg.FlatAppearance.BorderColor = Color.FromArgb(254, 202, 202);
                btnDeleteInDlg.Location = new Point(16, y);
                btnDeleteInDlg.Size = new Size(130, 38);
                btnDeleteInDlg.Cursor = Cursors.Hand;
                btnDeleteInDlg.Click += (s, e) => {
                    if (MessageBox.Show("ต้องการลบการแจ้งเตือนหัตถการนี้ใช่หรือไม่?", "ยืนยันการลบ", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes) {
                        IsDeleted = true;
                        this.DialogResult = DialogResult.OK;
                        this.Close();
                    }
                };
                this.Controls.Add(btnDeleteInDlg);
            }

            Button btnSave = new Button();
            btnSave.Text = isEditing ? "💾 บันทึกการแก้ไข (Save)" : "✅ บันทึกตัวเตือน (Add Reminder)";
            btnSave.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnSave.BackColor = isEditing ? Color.FromArgb(13, 148, 136) : Color.FromArgb(245, 158, 11);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.Location = isEditing ? new Point(160, y) : new Point(150, y);
            btnSave.Size = isEditing ? new Size(230, 38) : new Size(240, 38);
            btnSave.Cursor = Cursors.Hand;
            btnSave.Click += (s, e) => {
                string title = txtTitle.Text.Trim();
                if (string.IsNullOrEmpty(title)) {
                    MessageBox.Show("กรุณาระบุรายละเอียดหัตถการ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                SelectedBed = (cmbBed.SelectedIndex >= maxBeds || cmbBed.SelectedIndex < 0) ? 0 : cmbBed.SelectedIndex + 1;
                ReminderTitle = title;
                if (radRelative.Checked) {
                    DateTime calc = DateTime.Now.AddMinutes((double)numMinutes.Value);
                    DueTime = new DateTime(calc.Year, calc.Month, calc.Day, calc.Hour, calc.Minute, 0);
                } else {
                    DateTime t = dtExactTime.Value;
                    DateTime target = new DateTime(DateTime.Now.Year, DateTime.Now.Month, DateTime.Now.Day, t.Hour, t.Minute, 0);
                    if (target <= DateTime.Now && !isEditing) {
                        target = target.AddDays(1);
                    }
                    DueTime = target;
                }
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            Button btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Font = new Font("Segoe UI", 9.5f);
            btnCancel.BackColor = Color.FromArgb(226, 232, 240);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.Location = isEditing ? new Point(402, y) : new Point(405, y);
            btnCancel.Size = new Size(95, 38);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => this.Close();
            this.Controls.Add(btnCancel);
        }

        private void AddProcedurePresetButton(FlowLayoutPanel pnl, string label, string textToSet) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 8.5f);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Height = 26;
            btn.AutoSize = true;
            btn.Margin = new Padding(2);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                txtTitle.Text = textToSet;
                txtTitle.Focus();
                txtTitle.Select(txtTitle.Text.Length, 0);
            };
            pnl.Controls.Add(btn);
        }

        private void AddHourButton(FlowLayoutPanel pnl, int hour) {
            Button btn = new Button();
            btn.Text = string.Format("{0:D2}:00", hour);
            btn.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Size = new Size(56, 25);
            btn.Margin = new Padding(2, 0, 2, 0);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                radExact.Checked = true;
                DateTime now = DateTime.Now;
                dtExactTime.Value = new DateTime(now.Year, now.Month, now.Day, hour, 0, 0);
            };
            pnl.Controls.Add(btn);
        }

        private void AddExactMinuteChip(FlowLayoutPanel pnl, string label, int minute) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btn.BackColor = Color.FromArgb(241, 245, 249);
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Height = 25;
            btn.AutoSize = true;
            btn.Margin = new Padding(1, 0, 2, 0);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                radExact.Checked = true;
                DateTime curr = dtExactTime.Value;
                dtExactTime.Value = new DateTime(curr.Year, curr.Month, curr.Day, curr.Hour, minute, 0);
            };
            pnl.Controls.Add(btn);
        }

        private void AddNowChip(FlowLayoutPanel pnl, string label) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 8f);
            btn.BackColor = Color.FromArgb(254, 243, 199);
            btn.ForeColor = Color.FromArgb(146, 64, 14);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(252, 211, 77);
            btn.Height = 25;
            btn.AutoSize = true;
            btn.Margin = new Padding(1, 0, 2, 0);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                radExact.Checked = true;
                DateTime now = DateTime.Now;
                dtExactTime.Value = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
            };
            pnl.Controls.Add(btn);
        }

        private void AddMinuteStepChip(FlowLayoutPanel pnl, string label, int stepMinutes) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 8f);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(15, 23, 42);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Height = 25;
            btn.AutoSize = true;
            btn.Margin = new Padding(1, 0, 2, 0);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                radExact.Checked = true;
                DateTime curr = dtExactTime.Value.AddMinutes(stepMinutes);
                dtExactTime.Value = new DateTime(curr.Year, curr.Month, curr.Day, curr.Hour, curr.Minute, 0);
            };
            pnl.Controls.Add(btn);
        }

        private void AddRelativeMinuteChip(FlowLayoutPanel pnl, string label, int minutes) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 8f);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(15, 23, 42);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.Height = 25;
            btn.AutoSize = true;
            btn.Margin = new Padding(1, 0, 2, 0);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                radRelative.Checked = true;
                numMinutes.Value = minutes;
            };
            pnl.Controls.Add(btn);
        }
    }

    public class WardReminderStickyForm : Form {
        private ExpanderContext context;
        private WardReminderManager manager;
        private FlowLayoutPanel flowList;
        private System.Windows.Forms.Timer refreshTimer;
        private Button btnPin;
        private ComboBox cmbFilterBed;
        private Label lblCount;
        private bool isPinned = true;
        private int lastFormWidth = 0;
        private bool isBlinkPhase = false;

        // Reusable static fonts to prevent GDI leaks during countdown updates
        private static readonly Font FontStickyBold85 = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private static readonly Font FontStickyRegular8 = new Font("Segoe UI", 8f, FontStyle.Regular);

        public WardReminderStickyForm(ExpanderContext ctx, WardReminderManager mgr) {
            context = ctx;
            manager = mgr;
            InitializeUI();

            if (manager != null) {
                manager.OnRemindersChanged += () => {
                    if (this.InvokeRequired) {
                        try { this.BeginInvoke(new Action(RefreshCards)); } catch {}
                    } else {
                        RefreshCards();
                    }
                };
            }
        }

        private void InitializeUI() {
            this.Text = "📌 ตัวเตือนหัตถการรายเตียง (Ward Sticky Notepad) (Alt+T)";
            this.Size = new Size(395, 520);
            this.MinimumSize = new Size(310, 320);
            this.Font = new Font("Segoe UI", 9f);
            this.BackColor = Color.FromArgb(254, 252, 232);
            this.TopMost = true;
            this.ShowInTaskbar = false;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            this.StartPosition = FormStartPosition.Manual;
            this.Location = new Point(Math.Max(wa.Left + 20, wa.Right - 400), wa.Top + 60);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 44;
            pnlHeader.BackColor = Color.FromArgb(245, 158, 11);

            Label lblTitle = new Label();
            lblTitle.Text = "📌 Ward Task Reminders";
            lblTitle.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(10, 11);
            lblTitle.AutoSize = true;
            pnlHeader.Controls.Add(lblTitle);

            btnPin = new Button();
            btnPin.Text = "📌 ค้างจอ: เปิด";
            btnPin.Size = new Size(95, 28);
            btnPin.Location = new Point(205, 8);
            btnPin.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnPin.BackColor = Color.FromArgb(254, 243, 199);
            btnPin.ForeColor = Color.FromArgb(180, 83, 9);
            btnPin.FlatStyle = FlatStyle.Flat;
            btnPin.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            btnPin.Click += (s, e) => {
                isPinned = !isPinned;
                this.TopMost = isPinned;
                btnPin.Text = isPinned ? "📌 ค้างจอ: เปิด" : "📌 ค้างจอ: ปิด";
                btnPin.BackColor = isPinned ? Color.FromArgb(254, 243, 199) : Color.FromArgb(226, 232, 240);
                btnPin.ForeColor = isPinned ? Color.FromArgb(180, 83, 9) : Color.FromArgb(71, 85, 105);
            };
            pnlHeader.Controls.Add(btnPin);

            Button btnMin = new Button();
            btnMin.Text = "✕";
            btnMin.Size = new Size(32, 28);
            btnMin.Location = new Point(335, 8);
            btnMin.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnMin.BackColor = Color.FromArgb(217, 119, 6);
            btnMin.ForeColor = Color.White;
            btnMin.FlatStyle = FlatStyle.Flat;
            btnMin.FlatAppearance.BorderSize = 0;
            btnMin.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnMin.Click += (s, e) => this.Hide();
            pnlHeader.Controls.Add(btnMin);

            this.Controls.Add(pnlHeader);

            Panel pnlActions = new Panel();
            pnlActions.Dock = DockStyle.Top;
            pnlActions.Height = 40;
            pnlActions.BackColor = Color.FromArgb(254, 249, 195);
            pnlActions.Padding = new Padding(6, 4, 6, 4);

            Button btnAdd = new Button();
            btnAdd.Text = "+ เพิ่มเตือนด่วน";
            btnAdd.Size = new Size(110, 30);
            btnAdd.Location = new Point(6, 5);
            btnAdd.BackColor = Color.FromArgb(13, 148, 136);
            btnAdd.ForeColor = Color.White;
            btnAdd.FlatStyle = FlatStyle.Flat;
            btnAdd.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnAdd.Cursor = Cursors.Hand;
            btnAdd.Click += (s, e) => OpenAddDialog();
            pnlActions.Controls.Add(btnAdd);

            cmbFilterBed = new ComboBox();
            cmbFilterBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFilterBed.Font = new Font("Segoe UI", 8.5f);
            cmbFilterBed.Items.Add("ทุกเตียง");
            int maxBeds = (context != null) ? context.TotalBeds : (Program.CurrentContext != null ? Program.CurrentContext.TotalBeds : 30);
            for (int i = 1; i <= maxBeds; i++) cmbFilterBed.Items.Add(string.Format("เตียง {0:D2}", i));
            cmbFilterBed.Items.Add("ทั่วไป");
            cmbFilterBed.SelectedIndex = 0;
            cmbFilterBed.Location = new Point(122, 6);
            cmbFilterBed.Size = new Size(85, 26);
            cmbFilterBed.SelectedIndexChanged += (s, e) => RefreshCards();
            pnlActions.Controls.Add(cmbFilterBed);

            Button btnClearDone = new Button();
            btnClearDone.Text = "ล้างที่เสร็จ";
            btnClearDone.Size = new Size(72, 30);
            btnClearDone.Location = new Point(212, 5);
            btnClearDone.BackColor = Color.FromArgb(241, 245, 249);
            btnClearDone.FlatStyle = FlatStyle.Flat;
            btnClearDone.Font = new Font("Segoe UI", 8f);
            btnClearDone.Click += (s, e) => {
                if (manager != null) manager.ClearCompleted();
            };
            pnlActions.Controls.Add(btnClearDone);

            lblCount = new Label();
            lblCount.Text = "0 รายการ";
            lblCount.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            lblCount.ForeColor = Color.FromArgb(120, 53, 15);
            lblCount.Location = new Point(290, 11);
            lblCount.AutoSize = true;
            pnlActions.Controls.Add(lblCount);

            this.Controls.Add(pnlActions);

            Panel pnlBottomPresets = new Panel();
            pnlBottomPresets.Dock = DockStyle.Bottom;
            pnlBottomPresets.Height = 36;
            pnlBottomPresets.BackColor = Color.FromArgb(254, 240, 138);

            FlowLayoutPanel flowQuick = new FlowLayoutPanel();
            flowQuick.Dock = DockStyle.Fill;
            flowQuick.WrapContents = false;
            flowQuick.AutoScroll = true;
            flowQuick.Padding = new Padding(4, 3, 4, 3);

            AddQuickBottomButton(flowQuick, "+30น. V/S", 30, "วัด V/S และประเมิน SOS ซ้ำ");
            AddQuickBottomButton(flowQuick, "+1ชม. Lab/X-ray", 60, "โทรตามผล X-ray / Lab ด่วน");
            AddQuickBottomButton(flowQuick, "11:30 DTX", 11, 30, "เจาะ DTX ก่อนอาหาร");
            AddQuickBottomButton(flowQuick, "14:00 IV", 14, 0, "เตรียมเปลี่ยนถุงน้ำเกลือ (IV)");

            pnlBottomPresets.Controls.Add(flowQuick);
            this.Controls.Add(pnlBottomPresets);

            flowList = new FlowLayoutPanel();
            flowList.Dock = DockStyle.Fill;
            flowList.AutoScroll = true;
            flowList.FlowDirection = FlowDirection.TopDown;
            flowList.WrapContents = false;
            flowList.BackColor = Color.FromArgb(254, 252, 232);
            flowList.Padding = new Padding(6);
            this.Controls.Add(flowList);
            flowList.BringToFront();

            refreshTimer = new System.Windows.Forms.Timer();
            refreshTimer.Interval = 1000;
            refreshTimer.Tick += (s, e) => UpdateCountdowns();
            refreshTimer.Start();

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    this.Hide();
                }
            };

            this.Resize += (s, e) => {
                if (flowList != null && Math.Abs(this.ClientSize.Width - lastFormWidth) >= 8) {
                    lastFormWidth = this.ClientSize.Width;
                    RefreshCards();
                }
            };

            RefreshCards();
        }

        private void AddQuickBottomButton(FlowLayoutPanel pnl, string label, int minutes, string title) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(120, 53, 15);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(245, 158, 11);
            btn.Height = 24;
            btn.AutoSize = true;
            btn.Margin = new Padding(2);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                int activeBed = context.BedNotesFormInstance != null ? context.BedNotesFormInstance.CurrentBed : 1;
                if (manager != null) {
                    manager.Add(activeBed, title, DateTime.Now.AddMinutes(minutes));
                    context.ShowNotification(string.Format("ตั้งเตือนเตียง {0}: {1} (อีก {2} นาที)", activeBed, title, minutes));
                }
            };
            pnl.Controls.Add(btn);
        }

        private void AddQuickBottomButton(FlowLayoutPanel pnl, string label, int hour, int min, string title) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(120, 53, 15);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(245, 158, 11);
            btn.Height = 24;
            btn.AutoSize = true;
            btn.Margin = new Padding(2);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                int activeBed = context.BedNotesFormInstance != null ? context.BedNotesFormInstance.CurrentBed : 1;
                DateTime now = DateTime.Now;
                DateTime target = new DateTime(now.Year, now.Month, now.Day, hour, min, 0);
                if (target <= now) target = target.AddDays(1);
                if (manager != null) {
                    manager.Add(activeBed, title, target);
                    context.ShowNotification(string.Format("ตั้งเตือนเตียง {0}: {1} (เวลา {2:D2}:{3:D2} น.)", activeBed, title, hour, min));
                }
            };
            pnl.Controls.Add(btn);
        }

        public void OpenAddDialog(int targetBed = -1) {
            int bed = targetBed;
            if (bed <= 0 && context.BedNotesFormInstance != null) {
                bed = context.BedNotesFormInstance.CurrentBed;
            }
            if (bed <= 0) bed = 1;

            using (AddReminderDialog dlg = new AddReminderDialog(bed)) {
                if (dlg.ShowDialog() == DialogResult.OK) {
                    if (manager != null) {
                        manager.Add(dlg.SelectedBed, dlg.ReminderTitle, dlg.DueTime);
                        context.ShowNotification(string.Format("บันทึกตัวเตือนเตียง {0} เรียบร้อยแล้ว ({1:D2}:{2:D2} น.)", 
                            dlg.SelectedBed > 0 ? dlg.SelectedBed.ToString() : "ทั่วไป",
                            dlg.DueTime.Hour,
                            dlg.DueTime.Minute));
                    }
                }
            }
        }

        public void OpenEditDialog(WardReminderItem item) {
            if (item == null) return;
            using (AddReminderDialog dlg = new AddReminderDialog(item)) {
                if (dlg.ShowDialog() == DialogResult.OK) {
                    if (dlg.IsDeleted) {
                        if (manager != null) {
                            manager.Delete(item.Id);
                            context.ShowNotification(string.Format("ลบการแจ้งเตือนเรียบร้อยแล้ว"));
                        }
                    } else if (manager != null) {
                        manager.Update(item.Id, dlg.SelectedBed, dlg.ReminderTitle, dlg.DueTime);
                        context.ShowNotification(string.Format("แก้ไขตัวเตือนเตียง {0}: {1} ({2:D2}:{3:D2} น.)", 
                            dlg.SelectedBed > 0 ? dlg.SelectedBed.ToString() : "ทั่วไป",
                            dlg.ReminderTitle,
                            dlg.DueTime.Hour,
                            dlg.DueTime.Minute));
                    }
                }
            }
        }

        public void RefreshCards() {
            flowList.SuspendLayout();
            flowList.Controls.Clear();

            if (manager == null) {
                flowList.ResumeLayout();
                return;
            }

            int filterIndex = cmbFilterBed != null ? cmbFilterBed.SelectedIndex : 0;
            int filterBed = -1;
            int maxBeds = (context != null) ? context.TotalBeds : (Program.CurrentContext != null ? Program.CurrentContext.TotalBeds : 30);
            if (filterIndex > 0 && filterIndex <= maxBeds) filterBed = filterIndex;
            else if (filterIndex == maxBeds + 1) filterBed = 0;

            List<WardReminderItem> all = manager.GetAll();
            int activeCount = 0;

            foreach (WardReminderItem item in all) {
                if (filterBed != -1 && item.BedNum != filterBed) continue;
                if (!item.IsCompleted) activeCount++;

                Panel card = CreateReminderCard(item);
                flowList.Controls.Add(card);
            }

            if (lblCount != null) {
                lblCount.Text = string.Format("{0} รายการที่ต้องทำ", activeCount);
            }

            if (flowList.Controls.Count == 0) {
                Label lblEmpty = new Label();
                lblEmpty.Text = "🎉 ไม่มีรายการเตือนหัตถการค้าง\n(กดปุ่ม '+ เพิ่มเตือนด่วน' ด้านบนเพื่อตั้งเตือน)";
                lblEmpty.Font = new Font("Segoe UI", 9.5f, FontStyle.Italic);
                lblEmpty.ForeColor = Color.FromArgb(148, 163, 184);
                lblEmpty.TextAlign = ContentAlignment.MiddleCenter;
                lblEmpty.Size = new Size(flowList.ClientSize.Width - 20, 100);
                lblEmpty.Margin = new Padding(10, 20, 10, 10);
                flowList.Controls.Add(lblEmpty);
            }

            flowList.ResumeLayout();
        }

        private Panel CreateReminderCard(WardReminderItem item) {
            int cardW = flowList.ClientSize.Width - 18;
            if (cardW < 270) cardW = 270;

            Panel card = new Panel();
            card.Size = new Size(cardW, 68);
            card.Margin = new Padding(2, 3, 2, 3);
            card.Tag = item;

            TimeSpan diff = item.DueTime - DateTime.Now;
            bool isDue = item.IsDue;
            bool isNearDue = (!item.IsCompleted && !isDue && diff.TotalMinutes > 0 && diff.TotalMinutes <= 15);
            BedColorHelper.BedTheme theme = BedColorHelper.GetTheme(item.BedNum);

            if (item.IsCompleted) {
                card.BackColor = Color.FromArgb(241, 245, 249);
            } else if (isDue) {
                card.BackColor = Color.FromArgb(254, 202, 202); // Red alert
            } else if (isNearDue) {
                card.BackColor = Color.FromArgb(254, 243, 199); // Amber warning
            } else {
                card.BackColor = Color.White;
            }

            CheckBox chk = new CheckBox();
            chk.Location = new Point(8, 8);
            chk.Size = new Size(20, 20);
            chk.Checked = item.IsCompleted;
            chk.CheckedChanged += (s, e) => {
                if (manager != null) manager.MarkCompleted(item.Id, chk.Checked);
            };
            card.Controls.Add(chk);

            Label lblBed = new Label();
            lblBed.Name = "lblBed";
            lblBed.Text = item.BedText;
            lblBed.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblBed.Location = new Point(30, 8);
            lblBed.Size = new Size(58, 20);
            lblBed.TextAlign = ContentAlignment.MiddleCenter;
            if (item.IsCompleted) {
                lblBed.BackColor = Color.FromArgb(148, 163, 184);
                lblBed.ForeColor = Color.White;
            } else {
                lblBed.BackColor = theme.Primary;
                lblBed.ForeColor = Color.White;
            }
            card.Controls.Add(lblBed);

            ToolTip tt = new ToolTip();

            int btnDelW = 24;
            int btnEditW = 26;
            int btnH = 24;
            int btnY = 6;
            int rightPad = 8;

            // Button Delete (✕) - Clear red styling
            Button btnDel = new Button();
            btnDel.Text = "✕";
            btnDel.Size = new Size(btnDelW, btnH);
            btnDel.Location = new Point(cardW - rightPad - btnDelW, btnY);
            btnDel.BackColor = Color.FromArgb(254, 242, 242);
            btnDel.ForeColor = Color.FromArgb(220, 38, 38);
            btnDel.FlatStyle = FlatStyle.Flat;
            btnDel.FlatAppearance.BorderColor = Color.FromArgb(254, 202, 202);
            btnDel.FlatAppearance.BorderSize = 1;
            btnDel.FlatAppearance.MouseOverBackColor = Color.FromArgb(254, 202, 202);
            btnDel.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnDel.Cursor = Cursors.Hand;
            tt.SetToolTip(btnDel, "ลบการเตือนนี้");
            btnDel.Click += (s, e) => {
                if (manager != null) manager.Delete(item.Id);
            };
            card.Controls.Add(btnDel);

            // Button Edit (✏️) - Clear slate styling
            Button btnEdit = new Button();
            btnEdit.Text = "✏️";
            btnEdit.Size = new Size(btnEditW, btnH);
            btnEdit.Location = new Point(cardW - rightPad - btnDelW - 4 - btnEditW, btnY);
            btnEdit.BackColor = Color.FromArgb(241, 245, 249);
            btnEdit.ForeColor = Color.FromArgb(51, 65, 85);
            btnEdit.FlatStyle = FlatStyle.Flat;
            btnEdit.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnEdit.FlatAppearance.BorderSize = 1;
            btnEdit.FlatAppearance.MouseOverBackColor = Color.FromArgb(226, 232, 240);
            btnEdit.Font = new Font("Segoe UI", 8f);
            btnEdit.Cursor = Cursors.Hand;
            tt.SetToolTip(btnEdit, "แก้ไขหัตถการหรือเวลาเตือน");
            btnEdit.Click += (s, e) => OpenEditDialog(item);
            card.Controls.Add(btnEdit);

            // Dynamically reposition buttons on card resize
            card.Resize += (s, e) => {
                int w = card.ClientSize.Width;
                btnDel.Location = new Point(w - rightPad - btnDelW, btnY);
                btnEdit.Location = new Point(w - rightPad - btnDelW - 4 - btnEditW, btnY);
            };

            btnDel.BringToFront();
            btnEdit.BringToFront();

            // Title Label (Multi-line auto-wrap, bounded by buttons on the right)
            int titleStartX = 92;
            int buttonsTotalW = rightPad + btnDelW + 4 + btnEditW + 6;
            int titleW = cardW - titleStartX - buttonsTotalW;
            if (titleW < 100) titleW = 100;

            Label lblTitle = new Label();
            lblTitle.Text = item.Title ?? "";
            lblTitle.Font = new Font("Segoe UI", 9f, item.IsCompleted ? FontStyle.Strikeout : FontStyle.Bold);
            lblTitle.ForeColor = item.IsCompleted ? Color.FromArgb(148, 163, 184) : Color.FromArgb(15, 23, 42);
            lblTitle.Location = new Point(titleStartX, 7);

            Size titleSize = TextRenderer.MeasureText(
                string.IsNullOrEmpty(item.Title) ? " " : item.Title,
                lblTitle.Font,
                new Size(titleW, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl
            );
            int titleH = Math.Max(20, titleSize.Height);
            lblTitle.Size = new Size(titleW, titleH);
            lblTitle.AutoEllipsis = false;
            tt.SetToolTip(lblTitle, item.Title);
            card.Controls.Add(lblTitle);

            // Time Label without seconds, placed safely below Title
            int timeY = Math.Max(32, 7 + titleH + 4);

            Label lblTime = new Label();
            lblTime.Name = "lblTime";
            lblTime.Location = new Point(30, timeY);
            lblTime.Size = new Size(cardW - 40, 18);

            if (isDue) {
                lblTime.Text = string.Format("{0} ({1:D2}:{2:D2} น.)", item.RemainingText, item.DueTime.Hour, item.DueTime.Minute);
                lblTime.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                lblTime.ForeColor = Color.FromArgb(185, 28, 28);
            } else if (isNearDue) {
                lblTime.Text = string.Format("⚠️ {0} ({1:D2}:{2:D2} น.)", item.RemainingText, item.DueTime.Hour, item.DueTime.Minute);
                lblTime.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                lblTime.ForeColor = Color.FromArgb(180, 83, 9);
            } else {
                lblTime.Text = string.Format("{0} ({1:D2}:{2:D2} น.)", item.RemainingText, item.DueTime.Hour, item.DueTime.Minute);
                lblTime.Font = new Font("Segoe UI", 8f, FontStyle.Regular);
                lblTime.ForeColor = Color.FromArgb(71, 85, 105);
            }
            card.Controls.Add(lblTime);

            int cardH = timeY + 18 + 7;
            if (cardH < 62) cardH = 62;
            card.Height = cardH;

            card.Paint += (s, e) => {
                // Left colored accent bar matching the bed's distinct theme
                using (Brush b = new SolidBrush(item.IsCompleted ? Color.FromArgb(148, 163, 184) : theme.Primary)) {
                    e.Graphics.FillRectangle(b, 0, 0, 4, card.Height);
                }
                TimeSpan curDiff = item.DueTime - DateTime.Now;
                Color borderCol;
                if (item.IsCompleted) borderCol = Color.FromArgb(226, 232, 240);
                else if (curDiff.TotalSeconds <= 0) borderCol = isBlinkPhase ? Color.FromArgb(239, 68, 68) : Color.FromArgb(248, 113, 113);
                else if (curDiff.TotalMinutes <= 15) borderCol = Color.FromArgb(245, 158, 11);
                else borderCol = Color.FromArgb(226, 232, 240);

                using (Pen p = new Pen(borderCol, 1)) {
                    e.Graphics.DrawRectangle(p, 0, 0, card.Width - 1, card.Height - 1);
                }
            };

            // Context Menu on right click
            ContextMenuStrip cmsCard = new ContextMenuStrip();
            cmsCard.Font = new Font("Segoe UI", 9f);
            cmsCard.Items.Add("✏️ แก้ไขการแจ้งเตือนนี้ (Edit)...", null, (s, e) => OpenEditDialog(item));
            cmsCard.Items.Add("-");
            cmsCard.Items.Add("⏱️ เลื่อนเวลาอีก +15 นาที", null, (s, e) => {
                if (manager != null) manager.Postpone(item.Id, 15);
            });
            cmsCard.Items.Add("⏱️ เลื่อนเวลาอีก +30 นาที", null, (s, e) => {
                if (manager != null) manager.Postpone(item.Id, 30);
            });
            cmsCard.Items.Add("⏱️ เลื่อนเวลาอีก +1 ชั่วโมง", null, (s, e) => {
                if (manager != null) manager.Postpone(item.Id, 60);
            });
            cmsCard.Items.Add("-");
            int maxBedsSticky = (context != null) ? context.TotalBeds : 30;
            if (item.BedNum >= 1 && item.BedNum <= maxBedsSticky) {
                cmsCard.Items.Add(string.Format("🛏️ เปิดข้อมูลเตียง {0:D2} (F7)", item.BedNum), null, (s, e) => context.ShowBedNotes(item.BedNum));
            }
            cmsCard.Items.Add(item.IsCompleted ? "↩️ ทำเครื่องหมายว่ายังไม่เสร็จ" : "✔️ ทำเสร็จแล้ว (Mark Complete)", null, (s, e) => {
                if (manager != null) manager.MarkCompleted(item.Id, !item.IsCompleted);
            });
            cmsCard.Items.Add("❌ ลบการแจ้งเตือนนี้", null, (s, e) => {
                if (manager != null) manager.Delete(item.Id);
            });

            card.ContextMenuStrip = cmsCard;
            lblTitle.ContextMenuStrip = cmsCard;
            lblBed.ContextMenuStrip = cmsCard;
            lblTime.ContextMenuStrip = cmsCard;

            EventHandler openBed = (s, e) => {
                int curMaxBeds = (context != null) ? context.TotalBeds : 30;
                if (item.BedNum >= 1 && item.BedNum <= curMaxBeds) {
                    context.ShowBedNotes(item.BedNum);
                }
            };
            card.DoubleClick += openBed;
            lblTitle.DoubleClick += openBed;
            lblBed.DoubleClick += openBed;
            lblTime.DoubleClick += openBed;

            return card;
        }

        private void UpdateCountdowns() {
            if (!this.Visible) return;
            isBlinkPhase = !isBlinkPhase;
            foreach (Control c in flowList.Controls) {
                Panel card = c as Panel;
                if (card != null && card.Tag is WardReminderItem) {
                    WardReminderItem item = (WardReminderItem)card.Tag;
                    if (item.IsCompleted) continue;

                    TimeSpan diff = item.DueTime - DateTime.Now;
                    BedColorHelper.BedTheme theme = BedColorHelper.GetTheme(item.BedNum);
                    Control[] matches = card.Controls.Find("lblTime", false);
                    Control[] bedMatches = card.Controls.Find("lblBed", false);
                    Label lblTime = matches.Length > 0 ? matches[0] as Label : null;
                    Label lblBed = bedMatches.Length > 0 ? bedMatches[0] as Label : null;

if (diff.TotalSeconds <= 0) {
                        // ถึงเวลาแล้ว / เกินกำหนด -> กระพริบเตือนสีแดง (Blinking Red Alert)
                        if (isBlinkPhase) {
                            card.BackColor = Color.FromArgb(254, 202, 202);
                            if (lblBed != null) lblBed.BackColor = Color.FromArgb(220, 38, 38);
                        } else {
                            card.BackColor = Color.FromArgb(255, 241, 242);
                            if (lblBed != null) lblBed.BackColor = theme.Primary;
                        }
                        if (lblTime != null) {
                            lblTime.Text = string.Format("{0} ({1:D2}:{2:D2} น.)", item.RemainingText, item.DueTime.Hour, item.DueTime.Minute);
                            lblTime.ForeColor = Color.FromArgb(185, 28, 28);
                            if (lblTime.Font != FontStickyBold85) lblTime.Font = FontStickyBold85;
                        }
                        card.Invalidate();
                    } else if (diff.TotalMinutes <= 15) {
                        // ใกล้ถึงเวลาแล้ว (ภายใน 15 นาที) -> สีเหลืองส้มแจ้งเตือน (Amber Warning Alert)
                        if (diff.TotalMinutes <= 5 && isBlinkPhase) {
                            card.BackColor = Color.FromArgb(254, 215, 170); // Pulse warning when <= 5 min
                        } else {
                            card.BackColor = Color.FromArgb(254, 243, 199);
                        }
                        if (lblBed != null) lblBed.BackColor = theme.Primary;
                        if (lblTime != null) {
                            lblTime.Text = string.Format("⚠️ {0} ({1:D2}:{2:D2} น.)", item.RemainingText, item.DueTime.Hour, item.DueTime.Minute);
                            lblTime.ForeColor = Color.FromArgb(180, 83, 9);
                            if (lblTime.Font != FontStickyBold85) lblTime.Font = FontStickyBold85;
                        }
                        card.Invalidate();
                    } else {
                        // ปกติ (> 15 นาที)
                        card.BackColor = Color.White;
                        if (lblBed != null) lblBed.BackColor = theme.Primary;
                        if (lblTime != null) {
                            lblTime.Text = string.Format("{0} ({1:D2}:{2:D2} น.)", item.RemainingText, item.DueTime.Hour, item.DueTime.Minute);
                            lblTime.ForeColor = Color.FromArgb(71, 85, 105);
                            if (lblTime.Font != FontStickyRegular8) lblTime.Font = FontStickyRegular8;
                        }
                        card.Invalidate();
                    }
                }
            }
        }

        public void EnsureVisibleAndFlash() {
            if (this.WindowState == FormWindowState.Minimized) {
                this.WindowState = FormWindowState.Normal;
            }
            this.Show();
            this.BringToFront();
            RefreshCards();
        }

        public void ShowAndFocus() {
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            if (cmbFilterBed != null && cmbFilterBed.Items.Count != maxBeds + 2) {
                int oldIdx = cmbFilterBed.SelectedIndex;
                cmbFilterBed.Items.Clear();
                cmbFilterBed.Items.Add("ทุกเตียง");
                for (int i = 1; i <= maxBeds; i++) cmbFilterBed.Items.Add(string.Format("เตียง {0:D2}", i));
                cmbFilterBed.Items.Add("ทั่วไป");
                cmbFilterBed.SelectedIndex = (oldIdx >= 0 && oldIdx < cmbFilterBed.Items.Count) ? oldIdx : 0;
            }
            if (this.WindowState == FormWindowState.Minimized) {
                this.WindowState = FormWindowState.Normal;
            }
            this.Show();
            this.BringToFront();
            this.Activate();
            RefreshCards();
        }
    }
}
