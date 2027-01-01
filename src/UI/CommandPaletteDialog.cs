using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace MedicalTextExpander {
    // =========================================================================
    // Spotlight-Style Ctrl+K Command Palette (Desktop WinForms — v2.6.0)
    // =========================================================================
    public class CommandPaletteDialog : Form {
        private class PaletteEntry {
            public string Icon;
            public string Title;
            public string Subtitle;
            public string SearchKey;
            public string Category;
            public Action Execute;
        }

        private readonly ExpanderContext context;
        private readonly BedNotesManager manager;
        private readonly int currentBed;
        private TextBox txtQuery;
        private ListBox lstResults;
        private Label lblHint;
        private readonly List<PaletteEntry> allEntries = new List<PaletteEntry>();
        private readonly List<PaletteEntry> filteredEntries = new List<PaletteEntry>();

        private static readonly Regex RxQuickTag = new Regex(@"^tag\s+(\d{1,2})\s+([a-zA-Z]+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RxQuickRemind = new Regex(@"^remind\s+(\d{1,2})\s+(\d{1,3})m?\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public CommandPaletteDialog(ExpanderContext ctx, BedNotesManager mgr, int activeBed) {
            context = ctx;
            manager = mgr;
            currentBed = activeBed;
            BuildCatalog();
            InitializeUI();
            ApplyFilter("");
        }

        private void BuildCatalog() {
            allEntries.Clear();
            int totalBeds = (context != null) ? context.TotalBeds : 30;
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;

            // 1. Core Actions & Tools
            AddAction("📝", "ฟอร์มกรอกช่องว่างอัตโนมัติ (Dynamic Snippet Form)", "กรอก V/S, Pain, CMS, แผล หรือเติมช่อง ... ของเทมเพลตอัตโนมัติ (Ctrl+Shift+F)", "form espanso snippet กรอก ฟอร์ม vs pain cms", "เครื่องมือ", () => context.ShowDynamicSnippetForm(null, currentBed));
            AddAction("📋", "สรุปส่งเวร SBAR ทั้งวอร์ด 1 หน้า (Ward Handover)", "รวมเตียงที่มีผู้ป่วย ป้ายแท็กสถานะ พร้อมคัดลอกและพิมพ์ A4", "sbar handover ส่งเวร สรุป เวร ward", "เครื่องมือ", () => context.ShowWardHandover());
            AddAction("🤖", "ผู้ช่วย AI สร้างแผนการพยาบาล (Google Gemini)", "ร่าง DAR / NIC-NOC หรือดึงบริบทเตียงเดิม (Alt+G)", "ai gemini ร่าง แผนการพยาบาล", "เครื่องมือ", () => context.ShowAiNursing(currentBed));
            AddAction("🩺", "แผนการพยาบาลมาตรฐานสากล NANDA-I, NIC, NOC", "เลือกข้อวินิจฉัย 34 รายการแยกตามเวร (Alt+N)", "nic noc nanda แผนการพยาบาล", "เครื่องมือ", () => context.ShowNicNoc(currentBed));
            AddAction("📚", "คลังข้อวินิจฉัยและกิจกรรมการพยาบาล 142 เทมเพลต", "เปิดคลัง DAR / คีย์ลัดทั้งหมด (F8)", "template catalog คลัง เทมเพลต f8 dar", "เครื่องมือ", () => context.ShowPalette(currentBed));
            AddAction("🧮", "คำนวณค่าวิกฤต SOS / MAP / IV / Drip / Renal / ABG", "เปิดเครื่องคำนวณทางคลินิก (Alt+C)", "calc sos map iv drip abg renal คำนวณ", "เครื่องมือ", () => context.ShowCalculator(currentBed));
            AddAction("⏰", "ตัวเตือนหัตถการค้างหน้าจอ (Ward Sticky Pad)", "เปิดดูหรือเพิ่มการเตือนรายเตียง (Alt+T)", "remind timer sticky เตือน หัตถการ", "เครื่องมือ", () => context.ShowStickyReminders());
            AddAction("📜", "ประวัติข้อมูลเตียงย้อนหลังและกู้คืนข้อมูลที่ถูกลบ", string.Format("เปิดประวัติย้อนหลังของเตียง {0:D2}", currentBed), "history undo restore ประวัติ กู้คืน ลบ", "เครื่องมือ", () => context.ShowBedHistory(currentBed));
            AddAction("📅", "เปิดฟอร์มทำใบนัดชั่วคราว (รพ.ธรรมศาสตร์ฯ)", "สร้างและพิมพ์ใบนัด A4/A5 พร้อมบาร์โค้ด HN", "appointment ใบนัด นัด", "เครื่องมือ", () => context.OpenAppointmentSlip());
            AddAction("🚪", "ออกจากระบบทันที (Logout)", "บันทึกข้อมูลล่าสุดแล้วออกจากระบบเพื่อความปลอดภัย", "logout exit ออกจากระบบ", "ระบบ", () => context.Logout());

            // 2. Quick Status Tag toggles for current bed
            foreach (BedTagDef tag in BedTagCatalog.AllTags) {
                BedTagDef t = tag;
                bool active = BedTagCatalog.HasTag(slot, currentBed, t.Id);
                AddAction(
                    active ? "✅" : "🏷️",
                    string.Format("{0} ติด/ถอดแท็ก {1} ให้เตียง {2:D2}", active ? "[กำลังติด]" : "", t.DisplayLabel, currentBed),
                    t.Description,
                    "tag แท็ก " + t.Id + " " + t.DisplayLabel + " " + t.Description,
                    "แท็กเตียงปัจจุบัน",
                    () => context.ToggleBedTagAndSync(currentBed, t.Id)
                );
            }

            // 3. All Beds (1..TotalBeds)
            for (int b = 1; b <= totalBeds; b++) {
                int bedNum = b;
                string preview = manager != null ? manager.GetPreview(bedNum) : "";
                string tagText = BedTagCatalog.GetFullTagLabels(slot, bedNum);
                string noteFull = manager != null ? manager.GetBedNote(bedNum) : "";
                string title = string.Format("เตียง {0:D2}{1}", bedNum, string.IsNullOrEmpty(tagText) ? "" : "  " + tagText);
                string sub = preview.Length > 72 ? preview.Substring(0, 72) + "..." : preview;
                string searchKey = string.Format("b{0} {0} เตียง {0} เตียง{0:D2} {1} {2}", bedNum, tagText, noteFull);
                AddAction("🛏️", title, sub, searchKey, "เตียงผู้ป่วย", () => context.ShowBedNotes(bedNum));
            }

            // 4. All 142 Templates
            List<TemplateItem> tpls = context != null ? context.GetTemplates() : null;
            if (tpls != null) {
                foreach (TemplateItem item in tpls) {
                    TemplateItem t = item;
                    bool hasBlanks = !string.IsNullOrEmpty(t.Content) && t.Content.Contains("...");
                    AddAction(
                        hasBlanks ? "📝" : "⚡",
                        string.Format("[{0}] {1}", t.Shortcut, t.Title),
                        hasBlanks ? "มีช่องว่าง (...) — กด Enter เพื่อเปิดฟอร์มกรอกอัตโนมัติลงเตียง " + currentBed.ToString("D2") : "กด Enter เพื่อต่อท้ายลงเตียง " + currentBed.ToString("D2"),
                        t.Shortcut + " " + t.Title + " " + t.Category,
                        "เทมเพลต",
                        () => {
                            if (hasBlanks) {
                                context.ShowDynamicSnippetForm(t, currentBed);
                            } else {
                                context.InsertToBedNote(currentBed, t.Content, string.Format("ต่อท้ายเทมเพลต [{0}] ลงเตียง {1:D2} เรียบร้อยแล้ว", t.Shortcut, currentBed), "📋 สำรองก่อนแทรกเทมเพลต (Ctrl+K)");
                            }
                        }
                    );
                }
            }
        }

        private void AddAction(string icon, string title, string subtitle, string searchKey, string category, Action execute) {
            allEntries.Add(new PaletteEntry {
                Icon = icon,
                Title = title,
                Subtitle = subtitle,
                SearchKey = (title + " " + subtitle + " " + searchKey).ToLowerInvariant(),
                Category = category,
                Execute = execute
            });
        }

        private void InitializeUI() {
            this.Text = "⌘ ค้นหาและสั่งงานด่วน (Command Palette — Ctrl+K)";
            this.Size = new Size(660, 490);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            try { this.Icon = Program.GetAppIcon(); } catch {}

            Panel pnlSearch = new Panel {
                Dock = DockStyle.Top,
                Height = 62,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(14, 12, 14, 10)
            };

            txtQuery = new TextBox {
                Dock = DockStyle.Fill,
                Font = new Font("Leelawadee UI", 12.5f),
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            txtQuery.TextChanged += (s, e) => ApplyFilter(txtQuery.Text);
            txtQuery.KeyDown += TxtQuery_KeyDown;
            pnlSearch.Controls.Add(txtQuery);

            lblHint = new Label {
                Dock = DockStyle.Top,
                Height = 28,
                BackColor = Color.FromArgb(226, 232, 240),
                ForeColor = Color.FromArgb(51, 65, 85),
                Font = new Font("Leelawadee UI", 8.5f),
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                Text = "💡 พิมพ์เลขเตียง (เช่น 12), คีย์เทมเพลต (.pain), คำสั่ง (sbar, ai, form) หรือคำสั่งลัด: tag 5 npo  |  remind 5 30 วัด V/S"
            };

            lstResults = new ListBox {
                Dock = DockStyle.Fill,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 46,
                BorderStyle = BorderStyle.None,
                BackColor = Color.White,
                IntegralHeight = false
            };
            UiPerfHelper.EnableDoubleBuffering(lstResults);
            lstResults.DrawItem += LstResults_DrawItem;
            lstResults.DoubleClick += (s, e) => ExecuteSelected();
            lstResults.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Enter) { ExecuteSelected(); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape) { this.Close(); e.Handled = true; }
            };

            Panel pnlFooter = new Panel {
                Dock = DockStyle.Bottom,
                Height = 32,
                BackColor = Color.FromArgb(241, 245, 249)
            };
            Label lblKeys = new Label {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                ForeColor = Color.FromArgb(100, 116, 139),
                Font = new Font("Leelawadee UI", 8.25f),
                Text = "↑↓ เลือกรายการ   •   Enter ทำงานทันที   •   Esc ปิดหน้าต่าง"
            };
            pnlFooter.Controls.Add(lblKeys);

            this.Controls.Add(lstResults);
            this.Controls.Add(lblHint);
            this.Controls.Add(pnlSearch);
            this.Controls.Add(pnlFooter);

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) {
                    this.Close();
                    e.Handled = true;
                }
            };
            this.Shown += (s, e) => txtQuery.Focus();
        }

        private void TxtQuery_KeyDown(object sender, KeyEventArgs e) {
            if (e.KeyCode == Keys.Down) {
                if (lstResults.Items.Count > 0) {
                    lstResults.SelectedIndex = Math.Min(lstResults.Items.Count - 1, lstResults.SelectedIndex + 1);
                }
                e.Handled = true;
            } else if (e.KeyCode == Keys.Up) {
                if (lstResults.Items.Count > 0) {
                    lstResults.SelectedIndex = Math.Max(0, lstResults.SelectedIndex - 1);
                }
                e.Handled = true;
            } else if (e.KeyCode == Keys.Enter) {
                ExecuteSelected();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void ApplyFilter(string raw) {
            string q = (raw ?? "").Trim();
            string ql = q.ToLowerInvariant();
            filteredEntries.Clear();

            // Check special inline power commands first
            Match mTag = RxQuickTag.Match(q);
            if (mTag.Success) {
                int bNum;
                BedTagDef def = BedTagCatalog.FindDef(mTag.Groups[2].Value);
                if (int.TryParse(mTag.Groups[1].Value, out bNum) && def != null && bNum >= 1 && bNum <= context.TotalBeds) {
                    filteredEntries.Add(new PaletteEntry {
                        Icon = "⚡",
                        Title = string.Format("สลับแท็ก {0} ให้เตียง {1:D2}", def.DisplayLabel, bNum),
                        Subtitle = "กด Enter เพื่อบันทึกและซิงค์ Cloud ทันที",
                        Category = "คำสั่งลัด",
                        Execute = () => context.ToggleBedTagAndSync(bNum, def.Id)
                    });
                }
            }

            Match mRem = RxQuickRemind.Match(q);
            if (mRem.Success) {
                int bNum, mins;
                string remText = mRem.Groups[3].Value.Trim();
                if (int.TryParse(mRem.Groups[1].Value, out bNum) && int.TryParse(mRem.Groups[2].Value, out mins) && bNum >= 1 && bNum <= context.TotalBeds && mins >= 1) {
                    filteredEntries.Add(new PaletteEntry {
                        Icon = "⏰",
                        Title = string.Format("ตั้งเตือนเตียง {0:D2}: {1} (อีก {2} นาที)", bNum, remText, mins),
                        Subtitle = "กด Enter เพื่อเพิ่มลง Sticky Pad ทันที",
                        Category = "คำสั่งลัด",
                        Execute = () => {
                            if (context.ReminderManager != null) {
                                context.ReminderManager.Add(bNum, remText, DateTime.Now.AddMinutes(mins));
                                context.ShowNotification(string.Format("ตั้งเตือนเตียง {0:D2}: {1} (อีก {2} นาที)", bNum, remText, mins));
                                context.ShowStickyReminders();
                            }
                        }
                    });
                }
            }

            if (string.IsNullOrEmpty(ql)) {
                // Default view: tools + tags + first few beds
                for (int i = 0; i < allEntries.Count && filteredEntries.Count < 35; i++) {
                    if (allEntries[i].Category != "เทมเพลต") {
                        filteredEntries.Add(allEntries[i]);
                    }
                }
            } else {
                string[] tokens = ql.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < allEntries.Count; i++) {
                    bool match = true;
                    string key = allEntries[i].SearchKey;
                    for (int t = 0; t < tokens.Length; t++) {
                        if (!key.Contains(tokens[t])) { match = false; break; }
                    }
                    if (match) {
                        filteredEntries.Add(allEntries[i]);
                        if (filteredEntries.Count >= 60) break;
                    }
                }
            }

            lstResults.BeginUpdate();
            lstResults.Items.Clear();
            foreach (var item in filteredEntries) {
                lstResults.Items.Add(item);
            }
            if (lstResults.Items.Count > 0) lstResults.SelectedIndex = 0;
            lstResults.EndUpdate();
        }

        private void LstResults_DrawItem(object sender, DrawItemEventArgs e) {
            if (e.Index < 0 || e.Index >= filteredEntries.Count) return;
            PaletteEntry entry = filteredEntries[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (var bg = new SolidBrush(selected ? Color.FromArgb(240, 253, 250) : Color.White))
            using (var border = new Pen(Color.FromArgb(241, 245, 249))) {
                e.Graphics.FillRectangle(bg, e.Bounds);
                e.Graphics.DrawLine(border, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }
            if (selected) {
                using (var bar = new SolidBrush(Color.FromArgb(13, 148, 136))) {
                    e.Graphics.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top + 2, 4, e.Bounds.Height - 4);
                }
            }

            Font fIcon = FontCache.Get("Segoe UI Emoji", 13f, FontStyle.Regular);
            Font fTitle = FontCache.Get("Leelawadee UI", 9.5f, FontStyle.Bold);
            Font fSub = FontCache.Get("Leelawadee UI", 8.25f, FontStyle.Regular);
            Font fCat = FontCache.Get("Leelawadee UI", 7.75f, FontStyle.Bold);

            using (var titleBrush = new SolidBrush(selected ? Color.FromArgb(15, 118, 110) : Color.FromArgb(15, 23, 42)))
            using (var subBrush = new SolidBrush(Color.FromArgb(100, 116, 139)))
            using (var catBg = new SolidBrush(Color.FromArgb(241, 245, 249)))
            using (var catFg = new SolidBrush(Color.FromArgb(71, 85, 105))) {
                e.Graphics.DrawString(entry.Icon, fIcon, titleBrush, e.Bounds.Left + 10, e.Bounds.Top + 10);
                e.Graphics.DrawString(entry.Title, fTitle, titleBrush, new RectangleF(e.Bounds.Left + 44, e.Bounds.Top + 5, e.Bounds.Width - 150, 20));
                e.Graphics.DrawString(entry.Subtitle, fSub, subBrush, new RectangleF(e.Bounds.Left + 44, e.Bounds.Top + 25, e.Bounds.Width - 150, 18));

                SizeF catSize = e.Graphics.MeasureString(entry.Category, fCat);
                RectangleF catRect = new RectangleF(e.Bounds.Right - catSize.Width - 20, e.Bounds.Top + 13, catSize.Width + 10, 20);
                e.Graphics.FillRectangle(catBg, catRect);
                e.Graphics.DrawString(entry.Category, fCat, catFg, catRect.Left + 5, catRect.Top + 3);
            }
        }

        private void ExecuteSelected() {
            int idx = lstResults.SelectedIndex;
            if (idx < 0 || idx >= filteredEntries.Count) return;
            Action act = filteredEntries[idx].Execute;
            this.Close();
            if (act != null) {
                try { act(); } catch {}
            }
        }
    }
}
