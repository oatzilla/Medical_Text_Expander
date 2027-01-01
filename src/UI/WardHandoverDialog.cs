using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace MedicalTextExpander {
    // =========================================================================
    // 1-Page Ward Shift Handover / SBAR Summary & Printable A4 Sheet (v2.6.0)
    // =========================================================================
    public class WardHandoverDialog : Form {
        private readonly ExpanderContext context;
        private readonly BedNotesManager manager;
        private CheckedListBox chkBeds;
        private ComboBox cmbTagFilter;
        private TextBox txtSummary;
        private Label lblStats;
        private Button btnAiBrief;
        private readonly List<int> listedBeds = new List<int>();

        public WardHandoverDialog(ExpanderContext ctx, BedNotesManager mgr) {
            context = ctx;
            manager = mgr;
            InitializeUI();
            PopulateBeds("");
        }

        private void InitializeUI() {
            this.Text = "📋 สรุปส่งเวร SBAR ทั้งวอร์ด 1 หน้า (Ward Shift Handover Summary)";
            this.Size = new Size(960, 640);
            this.MinimumSize = new Size(780, 500);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            try { this.Icon = Program.GetAppIcon(); } catch {}

            // Header
            Panel pnlHeader = new Panel {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = Color.FromArgb(15, 76, 129)
            };
            pnlHeader.Controls.Add(new Label {
                Text = "📋 ใบสรุปส่งเวรประจำหอผู้ป่วย (SBAR Ward Handover Summary)",
                Font = new Font("Leelawadee UI", 12.5f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 8),
                AutoSize = true
            });
            lblStats = new Label {
                Text = "กำลังโหลดข้อมูลเตียง...",
                Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold),
                ForeColor = Color.FromArgb(186, 230, 253),
                Location = new Point(18, 34),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblStats);

            // Bottom Action Bar
            Panel pnlBottom = new Panel {
                Dock = DockStyle.Bottom,
                Height = 54,
                BackColor = Color.FromArgb(241, 245, 249)
            };

            Button btnCopy = new Button {
                Text = "📋 คัดลอกสรุปส่งเวร",
                Location = new Point(14, 9),
                Size = new Size(155, 36),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Click += (s, e) => {
                if (!string.IsNullOrWhiteSpace(txtSummary.Text)) {
                    try { Clipboard.SetDataObject(BedNotesManager.NormalizeNewlines(txtSummary.Text), true, 5, 50); } catch {}
                    if (context != null) context.ShowNotification("คัดลอกสรุปส่งเวรทั้งวอร์ดเรียบร้อยแล้ว");
                }
            };
            pnlBottom.Controls.Add(btnCopy);

            Button btnPrintA4 = new Button {
                Text = "🖨️ พิมพ์ / บันทึก PDF (A4)",
                Location = new Point(178, 9),
                Size = new Size(185, 36),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnPrintA4.FlatAppearance.BorderSize = 0;
            btnPrintA4.Click += (s, e) => ExportAndPrintHtml();
            pnlBottom.Controls.Add(btnPrintA4);

            btnAiBrief = new Button {
                Text = "🤖 AI สรุปจุดเฝ้าระวังทั้งวอร์ด (PDPA-Safe)",
                Location = new Point(372, 9),
                Size = new Size(265, 36),
                BackColor = Color.FromArgb(109, 40, 217),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.25f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnAiBrief.FlatAppearance.BorderSize = 0;
            btnAiBrief.Click += (s, e) => GenerateAiWardBriefing();
            pnlBottom.Controls.Add(btnAiBrief);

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

            // Left pane (bed checklist + tag filter) + Right pane (summary text)
            Panel pnlLeft = new Panel { Dock = DockStyle.Left, Width = 280, Padding = new Padding(10) };
            Splitter split = new Splitter { Dock = DockStyle.Left, Width = 5, BackColor = Color.FromArgb(203, 213, 225) };
            Panel pnlRight = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10) };

            Label lblFilter = new Label { Text = "กรองตามแท็กสถานะ:", Dock = DockStyle.Top, Height = 20, Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold) };
            cmbTagFilter = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Leelawadee UI", 9f) };
            cmbTagFilter.Items.Add("แสดงทุกเตียงที่มีผู้ป่วย");
            foreach (var t in BedTagCatalog.AllTags) cmbTagFilter.Items.Add(t.DisplayLabel);
            cmbTagFilter.SelectedIndex = 0;
            cmbTagFilter.SelectedIndexChanged += (s, e) => {
                string tagId = cmbTagFilter.SelectedIndex == 0 ? "" : BedTagCatalog.AllTags[cmbTagFilter.SelectedIndex - 1].Id;
                PopulateBeds(tagId);
            };

            Panel pnlSelBtns = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(0, 6, 0, 2) };
            Button btnAll = new Button { Text = "เลือกทั้งหมด", Location = new Point(0, 6), Size = new Size(124, 25), FlatStyle = FlatStyle.Flat, BackColor = Color.White, Font = new Font("Leelawadee UI", 8.5f) };
            btnAll.Click += (s, e) => { for (int i = 0; i < chkBeds.Items.Count; i++) chkBeds.SetItemChecked(i, true); RebuildSummary(); };
            Button btnNone = new Button { Text = "ล้างการเลือก", Location = new Point(130, 6), Size = new Size(124, 25), FlatStyle = FlatStyle.Flat, BackColor = Color.White, Font = new Font("Leelawadee UI", 8.5f) };
            btnNone.Click += (s, e) => { for (int i = 0; i < chkBeds.Items.Count; i++) chkBeds.SetItemChecked(i, false); RebuildSummary(); };
            pnlSelBtns.Controls.Add(btnAll);
            pnlSelBtns.Controls.Add(btnNone);

            chkBeds = new CheckedListBox {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                Font = new Font("Leelawadee UI", 9f),
                BorderStyle = BorderStyle.FixedSingle
            };
            chkBeds.ItemCheck += (s, e) => {
                this.BeginInvoke(new Action(RebuildSummary));
            };

            pnlLeft.Controls.Add(chkBeds);
            pnlLeft.Controls.Add(pnlSelBtns);
            pnlLeft.Controls.Add(cmbTagFilter);
            pnlLeft.Controls.Add(lblFilter);

            txtSummary = new TextBox {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = true,
                Font = new Font("Leelawadee UI", 10f),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            pnlRight.Controls.Add(txtSummary);

            this.Controls.Add(pnlRight);
            this.Controls.Add(split);
            this.Controls.Add(pnlLeft);
            this.Controls.Add(pnlBottom);
            this.Controls.Add(pnlHeader);

            this.KeyPreview = true;
            this.KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) this.Close(); };
        }

        private string GetShiftDisplay() {
            string s = ShiftHelper.GetCurrentShift();
            if (s == "morning") return "☀️ เวรเช้า (08:00-16:00)";
            if (s == "afternoon") return "⛅ เวรบ่าย (16:00-24:00)";
            return "🌙 เวรดึก (24:00-08:00)";
        }

        private void PopulateBeds(string filterTagId) {
            listedBeds.Clear();
            chkBeds.Items.Clear();

            int total = (context != null) ? context.TotalBeds : 30;
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;
            int occupied = 0, npo = 0, postop = 0, fall = 0, dc = 0;

            for (int b = 1; b <= total; b++) {
                bool hasNote = manager != null && manager.HasNote(b);
                var tags = BedTagCatalog.GetTags(slot, b);
                if (!hasNote && tags.Count == 0) continue;

                occupied++;
                if (tags.Contains("NPO")) npo++;
                if (tags.Contains("POSTOP")) postop++;
                if (tags.Contains("FALL")) fall++;
                if (tags.Contains("DC")) dc++;

                if (!string.IsNullOrEmpty(filterTagId) && !BedTagCatalog.HasTag(slot, b, filterTagId)) continue;

                listedBeds.Add(b);
                string tagStr = BedTagCatalog.GetCompactBadgeText(slot, b);
                string label = string.Format("เตียง {0:D2}{1}", b, string.IsNullOrEmpty(tagStr) ? "" : " " + tagStr);
                chkBeds.Items.Add(label, true);
            }

            lblStats.Text = string.Format("มีผู้ป่วย {0}/{1} เตียง  •  🔴 NPO: {2}  •  🔵 Post-Op: {3}  •  🟡 Fall Risk: {4}  •  🟢 D/C: {5}  •  {6}",
                occupied, total, npo, postop, fall, dc, GetShiftDisplay());

            RebuildSummary();
        }

        private List<int> GetSelectedBeds() {
            var res = new List<int>();
            for (int i = 0; i < chkBeds.Items.Count && i < listedBeds.Count; i++) {
                if (chkBeds.GetItemChecked(i)) res.Add(listedBeds[i]);
            }
            return res;
        }

        private void RebuildSummary() {
            var selected = GetSelectedBeds();
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;
            DateTime now = DateTime.Now;
            string dateThai = string.Format("{0:D2}/{1:D2}/{2} เวลา {3:D2}:{4:D2} น.", now.Day, now.Month, now.Year + 543, now.Hour, now.Minute);
            string nurseName = (context != null && context.UserManager != null && context.UserManager.CurrentUser != null)
                ? context.UserManager.CurrentUser.DisplayName : "พยาบาลเวร";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("============================================================");
            sb.AppendLine("📋 สรุปส่งเวรประจำหอผู้ป่วย (WARD SHIFT HANDOVER / SBAR)");
            sb.AppendFormat("วันที่: {0}  |  {1}\r\n", dateThai, GetShiftDisplay());
            sb.AppendFormat("ผู้สรุปส่งเวร: {0}  |  จำนวนเตียงที่เลือก: {1} เตียง\r\n", nurseName, selected.Count);
            sb.AppendLine("============================================================");
            sb.AppendLine();

            if (selected.Count == 0) {
                sb.AppendLine("(ยังไม่ได้เลือกเตียง หรือยังไม่มีเตียงที่มีข้อมูลผู้ป่วย)");
            } else {
                foreach (int b in selected) {
                    string tags = BedTagCatalog.GetFullTagLabels(slot, b);
                    string note = manager != null ? manager.GetBedNote(b).Trim() : "";
                    sb.AppendFormat("▶ [เตียง {0:D2}]{1}\r\n", b, string.IsNullOrEmpty(tags) ? "" : "  " + tags);
                    sb.AppendLine(string.IsNullOrEmpty(note) ? "   (ไม่มีบันทึกข้อความ)" : note);
                    sb.AppendLine("------------------------------------------------------------");
                }
            }
            txtSummary.Text = BedNotesManager.NormalizeNewlines(sb.ToString());
        }

        private static string HtmlEsc(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private void ExportAndPrintHtml() {
            var selected = GetSelectedBeds();
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;
            DateTime now = DateTime.Now;
            string dateThai = string.Format("{0:D2}/{1:D2}/{2} {3:D2}:{4:D2} น.", now.Day, now.Month, now.Year + 543, now.Hour, now.Minute);

            StringBuilder html = new StringBuilder();
            html.AppendLine("<!DOCTYPE html><html lang='th'><head><meta charset='UTF-8'><title>ใบสรุปส่งเวรหอผู้ป่วย</title>");
            html.AppendLine("<style>");
            html.AppendLine("@page { size: A4; margin: 12mm; }");
            html.AppendLine("body { font-family: 'Sarabun','Leelawadee UI',sans-serif; color:#0f172a; font-size:13px; margin:0; }");
            html.AppendLine(".hdr { display:flex; justify-content:space-between; align-items:flex-end; border-bottom:2px solid #0f766e; padding-bottom:8px; margin-bottom:10px; }");
            html.AppendLine("h1 { margin:0; font-size:18px; color:#0f766e; }");
            html.AppendLine("table { width:100%; border-collapse:collapse; }");
            html.AppendLine("th, td { border:1px solid #cbd5e1; padding:6px 8px; vertical-align:top; text-align:left; }");
            html.AppendLine("th { background:#f1f5f9; font-weight:700; }");
            html.AppendLine(".bed { font-weight:800; font-size:14px; color:#0f766e; white-space:nowrap; width:74px; }");
            html.AppendLine(".tags { margin-top:4px; display:flex; flex-wrap:wrap; gap:3px; }");
            html.AppendLine(".tag { font-size:11px; font-weight:700; padding:1px 5px; border-radius:4px; background:#e2e8f0; display:inline-block; }");
            html.AppendLine(".note { white-space:pre-wrap; line-height:1.45; }");
            html.AppendLine(".no-print { margin-bottom:10px; }");
            html.AppendLine("@media print { .no-print { display:none; } }");
            html.AppendLine("</style></head><body>");
            html.AppendLine("<div class='no-print'><button onclick='window.print()' style='padding:8px 16px;background:#0f766e;color:#fff;border:none;border-radius:6px;font-weight:700;cursor:pointer;'>🖨️ สั่งพิมพ์ / บันทึก PDF</button></div>");
            html.AppendFormat("<div class='hdr'><div><h1>📋 ใบสรุปส่งเวรประจำหอผู้ป่วย (Ward SBAR Handover)</h1><div>{0} • {1}</div></div><div>จำนวน {2} เตียง</div></div>",
                HtmlEsc(dateThai), HtmlEsc(GetShiftDisplay()), selected.Count);
            html.AppendLine("<table><thead><tr><th>เตียง / สถานะ</th><th>ข้อมูลผู้ป่วย / แผนการพยาบาล / สิ่งที่ต้องส่งเวรต่อ</th></tr></thead><tbody>");
            foreach (int b in selected) {
                string tags = BedTagCatalog.GetFullTagLabels(slot, b);
                string note = manager != null ? manager.GetBedNote(b).Trim() : "";
                html.AppendFormat("<tr><td class='bed'>เตียง {0:D2}<div class='tags'>{1}</div></td><td class='note'>{2}</td></tr>",
                    b, string.IsNullOrEmpty(tags) ? "" : "<span class='tag'>" + HtmlEsc(tags) + "</span>", HtmlEsc(note));
            }
            html.AppendLine("</tbody></table></body></html>");

            try {
                string path = Path.Combine(Path.GetTempPath(), "ward_handover_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".html");
                File.WriteAllText(path, html.ToString(), new UTF8Encoding(true));
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถสร้างไฟล์พิมพ์ได้: " + ex.Message, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void GenerateAiWardBriefing() {
            string apiKey = context != null ? context.GeminiApiKey : "";
            if (string.IsNullOrWhiteSpace(apiKey)) {
                MessageBox.Show("ยังไม่ได้ตั้งค่า Google Gemini API Key กรุณาตั้งค่าในหน้าต่าง 🤖 AI ช่วยร่าง ก่อนครับ", "ต้องตั้งค่า API Key", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string raw = GeminiNursingService.StripPossiblePhi(txtSummary.Text ?? "");
            if (string.IsNullOrWhiteSpace(raw)) return;

            string model = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            btnAiBrief.Enabled = false;
            btnAiBrief.Text = "⏳ AI กำลังสรุปจุดเฝ้าระวัง...";

            ThreadPool.QueueUserWorkItem(_ => {
                GeminiResult res = GeminiNursingService.GenerateWardHandoverBrief(apiKey, model, raw);
                if (!this.IsDisposed && this.IsHandleCreated) {
                    try {
                        this.BeginInvoke(new MethodInvoker(() => {
                            if (this.IsDisposed) return;
                            btnAiBrief.Enabled = true;
                            btnAiBrief.Text = "🤖 AI สรุปจุดเฝ้าระวังทั้งวอร์ด (PDPA-Safe)";
                            if (res.Success) {
                                txtSummary.Text = "🤖 [AI สรุปจุดเฝ้าระวังสำคัญทั้งวอร์ด]\r\n" + res.Text + "\r\n\r\n" + txtSummary.Text;
                                txtSummary.SelectionStart = 0;
                                txtSummary.ScrollToCaret();
                            } else {
                                MessageBox.Show(res.ErrorMessage, "Google Gemini AI", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                    } catch {}
                }
            });
        }
    }
}
