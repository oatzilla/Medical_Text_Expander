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
    public class BedNotesForm : Form {
        private ExpanderContext context;
        private BedNotesManager manager;
        private int currentBed = 1;
        public int CurrentBed { get { return currentBed; } }
        private Button[] bedButtons = new Button[65];
        private TextBox txtSearchBed;
        private TextBox txtNote;
        private Label lblBedTitle;
        private Label lblAutoSave;
        private Label lblCharCount;
        private Label lblNetworkStatus;
        private System.Windows.Forms.Timer autoSaveTimer;
        private System.Windows.Forms.Timer reminderBlinkTimer;
        private bool isBlinkPhase = false;
        private bool hadActiveReminders = false;
        private bool isInitialized = false;
        private bool isDirty = false;
        private bool isSuppressingEvents = false;
        private IntPtr lastActiveWindow = IntPtr.Zero;
        private float currentFontSize = 13.0f;
        private ToolTip bedToolTip;
        private Point bedDragStart = Point.Empty;
        private int bedDragSource = 0;

        // Reusable static fonts to prevent GDI resource leaks and GC stutter
        private static readonly Font FontBedBold8 = new Font("Segoe UI", 8f, FontStyle.Bold);
        private static readonly Font FontBedBold85 = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private static readonly Font FontBedRegular8 = new Font("Segoe UI", 8f, FontStyle.Regular);
        private static readonly Font FontTitleBold11 = new Font("Leelawadee UI", 11f, FontStyle.Bold);
        private static readonly Font FontStatus825 = new Font("Leelawadee UI", 8.25f);
        private static readonly Font FontMenu95 = new Font("Leelawadee UI", 9.5f);
        private static readonly Font FontMenu95Bold = new Font("Segoe UI", 9.5f, FontStyle.Bold);

        private SplitContainer split;
        private Panel pnlTop;
        private Panel pnlBottom;
        private Panel pnlLeftHeader;
        private Label lblListTitle;
        private FlowLayoutPanel flowBeds;
        private Panel pnlNoteHeader;
        private FlowLayoutPanel pnlTagBar;
        private readonly Dictionary<string, Button> tagToggleButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        private FlowLayoutPanel pnlQuickButtons;

        private Label lblAppTitle;
        private Button btnCalc;
        private Button btnNicNoc;
        private Button btnAiNursing;
        private Button btnMobilePortal;
        private Button btnIoTemplate;
        private Button btnAppointment;
        private Button btnGoToPalette;
        private Button btnZoomOut;
        private Button btnZoomIn;
        private Button btnCheckUpdate;

        private Button btnCopy;
        private Button btnInsertTime;
        private Button btnHistory;
        private Button btnSwapBed;
        private Button btnClear;
        private Button btnSyncSettings;
        private Button btnClose;

        private Button btnUserAccount;
        private ComboBox cboWorkspaceUser;
        private Panel pnlWorkspaceNotice;
        private Label lblWorkspaceNotice;
        private Button btnBackToMyWorkspace;
        private Button btnManageUsers;

        private Panel pnlTimeoutWarning;
        private Label lblTimeoutWarning;
        private Button btnStayLoggedIn;
        private System.Windows.Forms.Timer idleCheckTimer;
        private DateTime lastActivityTime = DateTime.Now;

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO {
            public static readonly int SizeOf = Marshal.SizeOf(typeof(LASTINPUTINFO));
            [MarshalAs(UnmanagedType.U4)]
            public UInt32 cbSize;
            [MarshalAs(UnmanagedType.U4)]
            public UInt32 dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        public void ResetActivityTimer() {
            lastActivityTime = DateTime.Now;
            if (pnlTimeoutWarning != null && pnlTimeoutWarning.Visible) {
                pnlTimeoutWarning.Visible = false;
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        public BedNotesForm(ExpanderContext ctx, BedNotesManager mgr) {
            context = ctx;
            manager = mgr;
            currentFontSize = context.CurrentFontSize;
            InitializeUI();
            IntPtr forceHandle = this.Handle;

            if (manager != null) {
                manager.OnBedChanged += Manager_OnBedChanged;
                manager.OnCloudSaveCompleted += (bNum, success) => {
                    if (this.IsDisposed || !this.IsHandleCreated) return;
                    this.BeginInvoke(new Action(() => {
                        if (bNum == currentBed && !isDirty) {
                            if (success) {
                                lblAutoSave.Text = "☁️ บันทึกลงฐานข้อมูล Cloud สำเร็จแล้ว (" + DateTime.Now.ToString("HH:mm:ss") + " น.)";
                                lblAutoSave.ForeColor = Color.FromArgb(13, 148, 136);
                            } else {
                                lblAutoSave.Text = "💾 บันทึกลงเครื่องแล้ว (⚠️ เน็ตหลุด/รอซิงค์ขึ้น Cloud)";
                                lblAutoSave.ForeColor = Color.FromArgb(217, 119, 6);
                            }
                            RepositionNoteHeaderControls();
                        }
                    }));
                };
                manager.OnCloudStatusChanged += (active) => {
                    if (this.IsDisposed || !this.IsHandleCreated) return;
                    this.BeginInvoke(new Action(() => {
                        UpdateNetworkStatusDisplay();
                    }));
                };
            }
        }

        private void InitializeUI() {
            int initTotalBeds = (context != null) ? context.TotalBeds : 30;
            this.Text = string.Format("🛏️ บันทึกข้อมูลผู้ป่วยรายเตียง (Bed Notes 1-{0}) v{1} - ใช้ซ้ำใน Nurse Note & ซิงค์ทั้งวอร์ด (F7)", initTotalBeds, AppUpdater.CurrentVersion);
            this.Size = new Size(960, 680);
            this.MinimumSize = new Size(640, 440);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.Font = new Font("Segoe UI", 10f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            bedToolTip = new ToolTip();
            bedToolTip.InitialDelay = 300;
            bedToolTip.AutoPopDelay = 8000;

            // Top Header Panel
            pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 56;
            pnlTop.BackColor = Color.FromArgb(13, 148, 136); // Medical Teal

            lblAppTitle = new Label();
            lblAppTitle.Text = string.Format("🛏️ ข้อมูลรายเตียง 1-{0} v{1}", initTotalBeds, AppUpdater.CurrentVersion);
            lblAppTitle.ForeColor = Color.White;
            lblAppTitle.Font = FontTitleBold11;
            lblAppTitle.Location = new Point(12, 7);
            lblAppTitle.AutoSize = true;
            pnlTop.Controls.Add(lblAppTitle);

            lblNetworkStatus = new Label();
            lblNetworkStatus.Text = manager.StatusText;
            lblNetworkStatus.ForeColor = Color.FromArgb(204, 251, 241);
            lblNetworkStatus.Font = FontStatus825;
            lblNetworkStatus.Location = new Point(13, 31);
            lblNetworkStatus.AutoSize = true;
            lblNetworkStatus.Cursor = Cursors.Hand;
            pnlTop.Controls.Add(lblNetworkStatus);
            UpdateNetworkStatusDisplay();

            btnMobilePortal = new Button();
            btnMobilePortal.Text = "📱 มือถือ (QR)";
            btnMobilePortal.Size = new Size(115, 34);
            btnMobilePortal.BackColor = Color.FromArgb(79, 70, 229);
            btnMobilePortal.ForeColor = Color.White;
            btnMobilePortal.FlatStyle = FlatStyle.Flat;
            btnMobilePortal.FlatAppearance.BorderSize = 0;
            btnMobilePortal.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnMobilePortal.Cursor = Cursors.Hand;
            btnMobilePortal.Click += (s, e) => {
                using (var dlg = new MobilePortalDialog()) {
                    dlg.ShowDialog(this);
                }
            };
            pnlTop.Controls.Add(btnMobilePortal);

            btnIoTemplate = new Button();
            btnIoTemplate.Text = "📁 เอกสาร & แบบฟอร์มวอร์ด";
            btnIoTemplate.Size = new Size(195, 34);
            btnIoTemplate.BackColor = Color.FromArgb(16, 185, 129);
            btnIoTemplate.ForeColor = Color.White;
            btnIoTemplate.FlatStyle = FlatStyle.Flat;
            btnIoTemplate.FlatAppearance.BorderSize = 0;
            btnIoTemplate.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnIoTemplate.Cursor = Cursors.Hand;
            btnIoTemplate.Click += (s, e) => {
                using (var dlg = new WardDocumentCenterDialog(context)) {
                    dlg.ShowDialog(this);
                }
            };
            pnlTop.Controls.Add(btnIoTemplate);

            btnAppointment = new Button();
            btnAppointment.Text = "📅 ใบนัดชั่วคราว";
            btnAppointment.Size = new Size(128, 34);
            btnAppointment.BackColor = Color.FromArgb(37, 99, 235);
            btnAppointment.ForeColor = Color.White;
            btnAppointment.FlatStyle = FlatStyle.Flat;
            btnAppointment.FlatAppearance.BorderSize = 0;
            btnAppointment.Font = FontMenu95Bold;
            btnAppointment.Cursor = Cursors.Hand;
            btnAppointment.Click += (s, e) => context.OpenAppointmentSlip();
            pnlTop.Controls.Add(btnAppointment);

            btnCalc = new Button();
            btnCalc.Text = "🧮 คำนวณ SOS/ยา (Alt+C)";
            btnCalc.Size = new Size(185, 34);
            btnCalc.BackColor = Color.FromArgb(245, 158, 11);
            btnCalc.ForeColor = Color.White;
            btnCalc.FlatStyle = FlatStyle.Flat;
            btnCalc.FlatAppearance.BorderSize = 0;
            btnCalc.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnCalc.Cursor = Cursors.Hand;
            btnCalc.Click += (s, e) => context.ShowCalculator(currentBed);
            pnlTop.Controls.Add(btnCalc);

            btnNicNoc = new Button();
            btnNicNoc.Text = "🩺 NIC / NOC";
            btnNicNoc.Size = new Size(130, 34);
            btnNicNoc.BackColor = Color.FromArgb(79, 70, 229);
            btnNicNoc.ForeColor = Color.White;
            btnNicNoc.FlatStyle = FlatStyle.Flat;
            btnNicNoc.FlatAppearance.BorderSize = 0;
            btnNicNoc.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnNicNoc.Cursor = Cursors.Hand;
            btnNicNoc.Click += (s, e) => context.ShowNicNoc(currentBed);
            pnlTop.Controls.Add(btnNicNoc);

            btnAiNursing = new Button();
            btnAiNursing.Text = "🤖 AI ช่วยร่าง";
            btnAiNursing.Size = new Size(122, 34);
            btnAiNursing.BackColor = Color.FromArgb(109, 40, 217);
            btnAiNursing.ForeColor = Color.White;
            btnAiNursing.FlatStyle = FlatStyle.Flat;
            btnAiNursing.FlatAppearance.BorderSize = 0;
            btnAiNursing.Font = FontMenu95Bold;
            btnAiNursing.Cursor = Cursors.Hand;
            btnAiNursing.Click += (s, e) => context.ShowAiNursing(currentBed);
            pnlTop.Controls.Add(btnAiNursing);

            btnGoToPalette = new Button();
            btnGoToPalette.Text = "📋 คลังข้อวินิจฉัย/DAR (F8)";
            btnGoToPalette.Size = new Size(150, 34);
            btnGoToPalette.BackColor = Color.FromArgb(15, 118, 110);
            btnGoToPalette.ForeColor = Color.White;
            btnGoToPalette.FlatStyle = FlatStyle.Flat;
            btnGoToPalette.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnGoToPalette.Cursor = Cursors.Hand;
            btnGoToPalette.Click += (s, e) => {
                FlushSave();
                context.ShowPalette(currentBed);
            };
            pnlTop.Controls.Add(btnGoToPalette);

            btnZoomOut = new Button();
            btnZoomOut.Text = "A -";
            btnZoomOut.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnZoomOut.Size = new Size(38, 34);
            btnZoomOut.BackColor = Color.FromArgb(240, 240, 240);
            btnZoomOut.FlatStyle = FlatStyle.Flat;
            btnZoomOut.Cursor = Cursors.Hand;
            btnZoomOut.Click += (s, e) => AdjustFontSize(-1.5f);
            pnlTop.Controls.Add(btnZoomOut);

            btnZoomIn = new Button();
            btnZoomIn.Text = "A +";
            btnZoomIn.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnZoomIn.Size = new Size(38, 34);
            btnZoomIn.BackColor = Color.FromArgb(240, 240, 240);
            btnZoomIn.FlatStyle = FlatStyle.Flat;
            btnZoomIn.Cursor = Cursors.Hand;
            btnZoomIn.Click += (s, e) => AdjustFontSize(1.5f);
            pnlTop.Controls.Add(btnZoomIn);

            btnCheckUpdate = new Button();
            btnCheckUpdate.Text = "🚀 v" + AppUpdater.CurrentVersion;
            btnCheckUpdate.Name = "btnCheckUpdate";
            btnCheckUpdate.Size = new Size(88, 34);
            btnCheckUpdate.BackColor = Color.FromArgb(224, 231, 255);
            btnCheckUpdate.ForeColor = Color.FromArgb(67, 56, 202);
            btnCheckUpdate.FlatStyle = FlatStyle.Flat;
            btnCheckUpdate.FlatAppearance.BorderSize = 0;
            btnCheckUpdate.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnCheckUpdate.Cursor = Cursors.Hand;
            btnCheckUpdate.Click += (s, e) => AppUpdater.CheckForUpdatesAsync(context.GetGitHubRepo(), true, this, context.GetGitHubToken());
            pnlTop.Controls.Add(btnCheckUpdate);

            btnUserAccount = new Button();
            btnUserAccount.Size = new Size(160, 34);
            btnUserAccount.BackColor = Color.FromArgb(15, 76, 129);
            btnUserAccount.ForeColor = Color.White;
            btnUserAccount.FlatStyle = FlatStyle.Flat;
            btnUserAccount.FlatAppearance.BorderSize = 0;
            btnUserAccount.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnUserAccount.Cursor = Cursors.Hand;
            UpdateUserAccountButton();
            btnUserAccount.Click += (s, e) => ShowUserMenu();
            pnlTop.Controls.Add(btnUserAccount);

            cboWorkspaceUser = new ComboBox();
            cboWorkspaceUser.Size = new Size(185, 30);
            cboWorkspaceUser.DropDownStyle = ComboBoxStyle.DropDownList;
            cboWorkspaceUser.Font = new Font("Leelawadee UI", 9.5f);
            cboWorkspaceUser.SelectedIndexChanged += CboWorkspaceUser_SelectedIndexChanged;
            pnlTop.Controls.Add(cboWorkspaceUser);
            RefreshWorkspaceDropdown();

            pnlWorkspaceNotice = new Panel();
            pnlWorkspaceNotice.Dock = DockStyle.Top;
            pnlWorkspaceNotice.Height = 36;
            pnlWorkspaceNotice.BackColor = Color.FromArgb(254, 243, 199);
            pnlWorkspaceNotice.Visible = false;

            lblWorkspaceNotice = new Label();
            lblWorkspaceNotice.Text = "👁️ คุณกำลังดูและจัดการเตียงของผู้ใช้อื่น";
            lblWorkspaceNotice.ForeColor = Color.FromArgb(146, 64, 14);
            lblWorkspaceNotice.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblWorkspaceNotice.Location = new Point(14, 8);
            lblWorkspaceNotice.AutoSize = true;

            btnBackToMyWorkspace = new Button();
            btnBackToMyWorkspace.Text = "🔄 กลับไปเตียงของฉัน";
            btnBackToMyWorkspace.Size = new Size(175, 28);
            btnBackToMyWorkspace.Location = new Point(this.ClientSize.Width - 190, 4);
            btnBackToMyWorkspace.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnBackToMyWorkspace.BackColor = Color.FromArgb(217, 119, 6);
            btnBackToMyWorkspace.ForeColor = Color.White;
            btnBackToMyWorkspace.FlatStyle = FlatStyle.Flat;
            btnBackToMyWorkspace.FlatAppearance.BorderSize = 0;
            btnBackToMyWorkspace.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnBackToMyWorkspace.Cursor = Cursors.Hand;
            btnBackToMyWorkspace.Click += (s, e) => {
                FlushSave();
                if (context != null && context.UserManager != null) context.UserManager.ResetToMyWorkspace();
            };

            pnlWorkspaceNotice.Controls.Add(lblWorkspaceNotice);
            pnlWorkspaceNotice.Controls.Add(btnBackToMyWorkspace);

            // Idle Timeout Warning Banner
            pnlTimeoutWarning = new Panel();
            pnlTimeoutWarning.Dock = DockStyle.Top;
            pnlTimeoutWarning.Height = 36;
            pnlTimeoutWarning.BackColor = Color.FromArgb(254, 242, 242);
            pnlTimeoutWarning.Visible = false;

            lblTimeoutWarning = new Label();
            lblTimeoutWarning.Text = "⏳ ไม่มีการใช้งาน ระบบจะออกจากระบบอัตโนมัติในอีก 60 วินาทีเพื่อความปลอดภัย";
            lblTimeoutWarning.ForeColor = Color.FromArgb(185, 28, 28);
            lblTimeoutWarning.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblTimeoutWarning.Location = new Point(14, 8);
            lblTimeoutWarning.AutoSize = true;

            btnStayLoggedIn = new Button();
            btnStayLoggedIn.Text = "🔄 ใช้งานต่อ (Stay Logged In)";
            btnStayLoggedIn.Size = new Size(185, 28);
            btnStayLoggedIn.Location = new Point(this.ClientSize.Width - 200, 4);
            btnStayLoggedIn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnStayLoggedIn.BackColor = Color.FromArgb(220, 38, 38);
            btnStayLoggedIn.ForeColor = Color.White;
            btnStayLoggedIn.FlatStyle = FlatStyle.Flat;
            btnStayLoggedIn.FlatAppearance.BorderSize = 0;
            btnStayLoggedIn.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnStayLoggedIn.Cursor = Cursors.Hand;
            btnStayLoggedIn.Click += (s, e) => ResetActivityTimer();

            pnlTimeoutWarning.Controls.Add(lblTimeoutWarning);
            pnlTimeoutWarning.Controls.Add(btnStayLoggedIn);

            // Bottom Action Panel
            pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 52;
            pnlBottom.BackColor = Color.FromArgb(238, 240, 246);

            btnCopy = new Button();
            btnCopy.Text = "📋 คัดลอก (Copy)";
            btnCopy.Size = new Size(115, 34);
            btnCopy.BackColor = Color.FromArgb(225, 228, 238);
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Font = new Font("Segoe UI", 9f);
            btnCopy.Cursor = Cursors.Hand;
            btnCopy.Click += (s, e) => {
                FlushSave();
                if (!string.IsNullOrEmpty(txtNote.SelectedText)) {
                    try { Clipboard.SetDataObject(txtNote.SelectedText, true, 5, 50); } catch {}
                    context.ShowNotification(string.Format("คัดลอกข้อความที่เลือกเตียง {0} ไปยังคลิปบอร์ดแล้ว", currentBed));
                } else if (!string.IsNullOrEmpty(txtNote.Text)) {
                    try { Clipboard.SetDataObject(txtNote.Text, true, 5, 50); } catch {}
                    context.ShowNotification(string.Format("คัดลอกข้อมูลเตียง {0} ไปยังคลิปบอร์ดแล้ว", currentBed));
                }
            };
            pnlBottom.Controls.Add(btnCopy);

            btnInsertTime = new Button();
            btnInsertTime.Text = "🕒 ใส่วันที่/เวลา";
            btnInsertTime.Size = new Size(110, 34);
            btnInsertTime.BackColor = Color.FromArgb(225, 228, 238);
            btnInsertTime.FlatStyle = FlatStyle.Flat;
            btnInsertTime.Font = new Font("Segoe UI", 9f);
            btnInsertTime.Cursor = Cursors.Hand;
            btnInsertTime.Click += (s, e) => InsertDateTimeAtCursor();
            pnlBottom.Controls.Add(btnInsertTime);

            btnHistory = new Button();
            btnHistory.Text = "📜 ประวัติ/กู้คืน";
            btnHistory.Size = new Size(115, 34);
            btnHistory.BackColor = Color.FromArgb(225, 228, 238);
            btnHistory.FlatStyle = FlatStyle.Flat;
            btnHistory.Font = new Font("Segoe UI", 9f);
            btnHistory.Cursor = Cursors.Hand;
            btnHistory.Click += (s, e) => {
                FlushSave();
                context.ShowBedHistory(currentBed);
            };
            pnlBottom.Controls.Add(btnHistory);

            btnSwapBed = new Button();
            btnSwapBed.Text = "🔄 สลับ/ย้ายเตียง";
            btnSwapBed.Size = new Size(130, 34);
            btnSwapBed.BackColor = Color.FromArgb(237, 233, 254);
            btnSwapBed.ForeColor = Color.FromArgb(67, 56, 202);
            btnSwapBed.FlatStyle = FlatStyle.Flat;
            btnSwapBed.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);
            btnSwapBed.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnSwapBed.Cursor = Cursors.Hand;
            btnSwapBed.Click += (s, e) => ShowSwapBedDialog();
            pnlBottom.Controls.Add(btnSwapBed);

            btnClear = new Button();
            btnClear.Text = "🗑️ ล้างข้อมูลเตียงนี้";
            btnClear.Size = new Size(125, 34);
            btnClear.BackColor = Color.FromArgb(254, 226, 226);
            btnClear.ForeColor = Color.FromArgb(185, 28, 28);
            btnClear.FlatStyle = FlatStyle.Flat;
            btnClear.Font = new Font("Segoe UI", 9f);
            btnClear.Cursor = Cursors.Hand;
            btnClear.Click += (s, e) => ClearCurrentBed();
            pnlBottom.Controls.Add(btnClear);

            btnSyncSettings = new Button();
            btnSyncSettings.Text = "⚙️ ตั้งค่าระบบ Cloud";
            btnSyncSettings.Size = new Size(135, 34);
            btnSyncSettings.BackColor = Color.FromArgb(225, 228, 238);
            btnSyncSettings.FlatStyle = FlatStyle.Flat;
            btnSyncSettings.Font = new Font("Segoe UI", 9f);
            btnSyncSettings.Cursor = Cursors.Hand;
            btnSyncSettings.Visible = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            btnSyncSettings.Click += (s, e) => context.ShowSyncSettings(this);
            pnlBottom.Controls.Add(btnSyncSettings);

            btnManageUsers = new Button();
            btnManageUsers.Text = "👥 จัดการผู้ใช้";
            btnManageUsers.Size = new Size(110, 34);
            btnManageUsers.BackColor = Color.FromArgb(225, 228, 238);
            btnManageUsers.FlatStyle = FlatStyle.Flat;
            btnManageUsers.Font = new Font("Segoe UI", 9f);
            btnManageUsers.Cursor = Cursors.Hand;
            btnManageUsers.Visible = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            btnManageUsers.Click += (s, e) => context.ShowUserManagement(this);
            pnlBottom.Controls.Add(btnManageUsers);



            btnClose = new Button();
            btnClose.Text = "🚪 ออกจากระบบ (Esc)";
            btnClose.Size = new Size(132, 34);
            btnClose.BackColor = Color.FromArgb(254, 226, 226);
            btnClose.ForeColor = Color.FromArgb(185, 28, 28);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => {
                FlushSave();
                if (context != null) {
                    context.Logout();
                } else {
                    this.Hide();
                }
            };
            pnlBottom.Controls.Add(btnClose);

            // Split Container: Left for Bed List, Right for Notepad
            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.FixedPanel = FixedPanel.Panel1;
            split.SplitterWidth = 5;
            split.SplitterMoved += (s, e) => UpdateBedButtonSizes();

            // --- Panel 1: Left Beds Navigation ---
            pnlLeftHeader = new Panel();
            pnlLeftHeader.Dock = DockStyle.Top;
            pnlLeftHeader.Height = 52;
            pnlLeftHeader.BackColor = Color.FromArgb(241, 245, 249);

            lblListTitle = new Label();
            lblListTitle.Text = string.Format("หมายเลขเตียง 1 - {0}:", context != null ? context.TotalBeds : 30);
            lblListTitle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblListTitle.Location = new Point(8, 4);
            lblListTitle.AutoSize = true;
            pnlLeftHeader.Controls.Add(lblListTitle);

            txtSearchBed = new TextBox();
            txtSearchBed.Location = new Point(8, 24);
            txtSearchBed.Size = new Size(185, 24);
            txtSearchBed.Font = new Font("Segoe UI", 9f);
            txtSearchBed.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            txtSearchBed.TextChanged += (s, e) => FilterBeds(txtSearchBed.Text);
            pnlLeftHeader.Controls.Add(txtSearchBed);

            flowBeds = new FlowLayoutPanel();
            flowBeds.Dock = DockStyle.Fill;
            flowBeds.AutoScroll = true;
            flowBeds.BackColor = Color.White;
            flowBeds.Padding = new Padding(3);
            UiPerfHelper.EnableDoubleBuffering(this);
            UiPerfHelper.EnableDoubleBuffering(flowBeds);
            flowBeds.ClientSizeChanged += (s, e) => UpdateBedButtonSizes();

            BuildBedButtons();

            split.Panel1.Controls.Add(flowBeds);
            split.Panel1.Controls.Add(pnlLeftHeader);

            // --- Panel 2: Right Notepad Area ---
            pnlNoteHeader = new Panel();
            pnlNoteHeader.Dock = DockStyle.Top;
            pnlNoteHeader.Height = 44;
            pnlNoteHeader.BackColor = Color.FromArgb(248, 250, 252);
            pnlNoteHeader.Padding = new Padding(8, 4, 8, 4);

            lblBedTitle = new Label();
            lblBedTitle.Text = "🛏️ ข้อมูลผู้ป่วย เตียง 01";
            lblBedTitle.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblBedTitle.ForeColor = Color.FromArgb(15, 23, 42);
            lblBedTitle.Location = new Point(8, 10);
            lblBedTitle.AutoSize = true;
            pnlNoteHeader.Controls.Add(lblBedTitle);

            lblAutoSave = new Label();
            lblAutoSave.Text = "💾 บันทึกอัตโนมัติแล้ว";
            lblAutoSave.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblAutoSave.ForeColor = Color.FromArgb(21, 128, 61);
            lblAutoSave.Location = new Point(220, 13);
            lblAutoSave.AutoSize = true;
            pnlNoteHeader.Controls.Add(lblAutoSave);

            lblCharCount = new Label();
            lblCharCount.Text = "0 ตัวอักษร | 0 บรรทัด";
            lblCharCount.Font = new Font("Segoe UI", 8.5f);
            lblCharCount.ForeColor = Color.FromArgb(100, 116, 139);
            lblCharCount.Location = new Point(480, 14);
            lblCharCount.AutoSize = true;
            pnlNoteHeader.Controls.Add(lblCharCount);

            // --- Visual Bed Status Tag Toggle Strip ---
            pnlTagBar = new FlowLayoutPanel();
            pnlTagBar.Dock = DockStyle.Top;
            pnlTagBar.AutoSize = true;
            pnlTagBar.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pnlTagBar.WrapContents = true;
            pnlTagBar.BackColor = Color.FromArgb(248, 250, 252);
            pnlTagBar.Padding = new Padding(6, 2, 6, 3);

            Label lblTagsHead = new Label();
            lblTagsHead.Text = "🏷️ แท็กเตียง:";
            lblTagsHead.Font = new Font("Leelawadee UI", 8.25f, FontStyle.Bold);
            lblTagsHead.ForeColor = Color.FromArgb(71, 85, 105);
            lblTagsHead.Margin = new Padding(0, 4, 4, 0);
            lblTagsHead.AutoSize = true;
            pnlTagBar.Controls.Add(lblTagsHead);

            foreach (BedTagDef def in BedTagCatalog.AllTags) {
                BedTagDef tagDef = def;
                Button tBtn = new Button();
                tBtn.Text = tagDef.DisplayLabel;
                tBtn.Font = new Font("Leelawadee UI", 8f, FontStyle.Bold);
                tBtn.Height = 23;
                tBtn.AutoSize = true;
                tBtn.FlatStyle = FlatStyle.Flat;
                tBtn.Margin = new Padding(2, 1, 2, 1);
                tBtn.Cursor = Cursors.Hand;
                if (bedToolTip != null) bedToolTip.SetToolTip(tBtn, tagDef.Description + " (คลิกเพื่อติด/ถอดแท็กเตียงนี้)");
                tBtn.Click += (s, e) => {
                    if (context != null) context.ToggleBedTagAndSync(currentBed, tagDef.Id);
                };
                tagToggleButtons[tagDef.Id] = tBtn;
                pnlTagBar.Controls.Add(tBtn);
            }

            // --- Quick Templates Toolbar ---
            pnlQuickButtons = new FlowLayoutPanel();
            pnlQuickButtons.Dock = DockStyle.Top;
            pnlQuickButtons.AutoSize = true;
            pnlQuickButtons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pnlQuickButtons.WrapContents = true;
            pnlQuickButtons.BackColor = Color.FromArgb(241, 245, 249);
            pnlQuickButtons.Padding = new Padding(5, 2, 5, 2);

            Label lblQuick = new Label();
            lblQuick.Text = "⚡ คีย์ด่วน:";
            lblQuick.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblQuick.ForeColor = Color.FromArgb(15, 118, 110);
            lblQuick.Margin = new Padding(0, 4, 3, 0);
            lblQuick.AutoSize = true;
            pnlQuickButtons.Controls.Add(lblQuick);

            Button btnDarCatalog = new Button();
            btnDarCatalog.Text = "📋 คลังข้อวินิจฉัย/DAR (142 เทมเพลต)";
            btnDarCatalog.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnDarCatalog.BackColor = Color.FromArgb(13, 148, 136);
            btnDarCatalog.ForeColor = Color.White;
            btnDarCatalog.FlatStyle = FlatStyle.Flat;
            btnDarCatalog.FlatAppearance.BorderSize = 0;
            btnDarCatalog.AutoSize = true;
            btnDarCatalog.Height = 26;
            btnDarCatalog.Cursor = Cursors.Hand;
            btnDarCatalog.Click += (s, e) => {
                FlushSave();
                context.ShowPalette(currentBed);
            };
            pnlQuickButtons.Controls.Add(btnDarCatalog);

            // ปุ่มคีย์ด่วนข้อวินิจฉัย Orthopedic ที่พบบ่อย
            AddQuickOrthoButton(pnlQuickButtons, "🦴 Pre-op", ".preop", "Focus: เตรียมความพร้อมผู้ป่วยก่อนส่งผ่าตัด\r\nGoal: ผู้ป่วยมีความพร้อมทั้งร่างกายและจิตใจก่อนเข้าห้องผ่าตัด ปฏิบัติตัวตามแผน NPO ถูกต้อง เอกสารและผลตรวจครบถ้วน และไม่เกิดภาวะแทรกซ้อนก่อนผ่าตัด\r\nData: ผู้ป่วยมีแผนผ่าตัด... วันนี้ NPO ตั้งแต่... น., V/S: T... °C, BP.../... mmHg, PR... /min, RR... /min, SpO2... %\r\nAction:\r\n- ตรวจสอบความถูกต้องของใบยินยอมผ่าตัด (Informed consent) เซ็นเรียบร้อย\r\n- ตรวจสอบผลตรวจทางห้องปฏิบัติการ (CBC, Coagulogram, Electrolyte) และผล X-ray พร้อม Chart\r\n- อาบน้ำเปลี่ยนชุดผู้ป่วย ถอดฟันปลอม แว่นตา คอนแทคเลนส์ และเครื่องประดับทุกชนิด\r\n- ตรวจสอบแถบข้อมือระบุตัวตน (Patient ID) ถูกต้อง\r\n- ให้สารน้ำทางหลอดเลือดดำตามแผนการรักษา\r\n- สวมหมวกคลุมผม และนำส่งห้องผ่าตัดพร้อมเอกสารครบถ้วน\r\nResponse: ส่งผู้ป่วยถึงห้องผ่าตัดเวลา... น. ปลอดภัยดี พยาบาลห้องผ่าตัดรับมอบผู้ป่วยและเอกสารเรียบร้อย");
            AddQuickOrthoButton(pnlQuickButtons, "🩹 Post-op", ".postop", "Focus: เสี่ยงต่อภาวะแทรกซ้อนจากการระงับความรู้สึกและการผ่าตัด\r\nGoal: สัญญาณชีพคงที่ ฟื้นตัวจากยาระงับความรู้สึกได้ดี แผลผ่าตัดไม่มี active bleeding และไม่เกิดภาวะแทรกซ้อนหลังผ่าตัด\r\nData: รับย้ายผู้ป่วยกลับจากห้องผ่าตัด/ห้องพักฟื้น หลังทำผ่าตัด... ระดับความรู้สึกตัว: ตื่นดี รู้เรื่อง (Alert), V/S แรกรับ: BP.../... mmHg, PR... /min, RR... /min, SpO2... %, แผลผ่าตัดปิด gauze แนบสนิท ไม่มีเลือดสดซึมเปื้อน, สายระบายออก... ml ลักษณะ serosanguinous\r\nAction:\r\n- จัดท่านอนราบ/ศีรษะสูงตามข้อกำหนดการระงับความรู้สึก\r\n- ตรวจวัดและบันทึกสัญญาณชีพทุก 15 นาที x 4 ครั้ง, ทุก 30 นาที x 2 ครั้ง และทุก 1 ชั่วโมงจนคงที่\r\n- ตรวจสอบแผลผ่าตัดและสายระบาย\r\n- ประเมินการไหลเวียนโลหิตและประสาทรับรู้ส่วนปลาย\r\n- ดูแลให้สารน้ำและยาบรรเทาปวดตามแผนการรักษา\r\n- ยกไม้กั้นเตียงขึ้นทั้ง 2 ข้าง\r\nResponse: สัญญาณชีพคงที่ รู้สึกตัวดี ไม่มีคลื่นไส้อาเจียน แผลผ่าตัดแห้งดี ไม่มี active bleeding");
            AddQuickOrthoButton(pnlQuickButtons, "😣 Pain", ".pain", "Focus: ปวดแผลผ่าตัดเนื่องจากเนื้อเยื่อได้รับบาดเจ็บจากการผ่าตัด\r\nGoal: ผู้ป่วยสุขสบายขึ้น ระดับความปวดลดลง Pain score ≤ 3/10 สามารถพักผ่อนได้ และไม่มีผลข้างเคียงจากยาบรรเทาปวด\r\nData: ผู้ป่วยบ่นปวดแผลผ่าตัด Pain score = .../10, สีหน้าหน้านิ่วคิ้วขมวด ไม่กล้าขยับตัว V/S: BP.../... mmHg, PR... /min\r\nAction:\r\n- ประเมินตำแหน่ง ลักษณะ และระดับความรุนแรงของความปวด\r\n- ดูแลให้ยาบรรเทาปวด... ตามแผนการรักษาของแพทย์\r\n- จัดท่านอนให้ผ่อนคลายและหนุนหมอนรองรับส่วนที่ผ่าตัด\r\n- สอนเทคนิคการหายใจช้าๆ ลึกๆ ผ่อนคลายกล้ามเนื้อ (Deep breathing exercise) และการใช้มือประคองแผลเวลาเคลื่อนไหว\r\nResponse: หลังให้ยา 30 นาที ผู้ป่วยบอกอาการปวดทุเลาลง Pain score ลดลงเหลือ.../10 สีหน้าผ่อนคลาย สามารถนอนพักได้");
            AddQuickOrthoButton(pnlQuickButtons, "✨ Wound", ".wound", "Focus: แผลผ่าตัดสะอาด ไม่มีสัญญาณการติดเชื้อ\r\nGoal: แผลผ่าตัดสมานตัวดี ขอบแผลแนบสนิท แห้งสะอาด ไม่มีเลือดหรือหนองซึมเปื้อน และไม่เกิดการติดเชื้อที่แผลผ่าตัด (SSI)\r\nData: แผลผ่าตัดบริเวณ... ปิดแผลเรียบร้อย ขอบแผลเย็บแนบสนิทดี (Well-approximated)\r\nAction:\r\n- สังเกตและประเมินสภาพผ้าปิดแผลและแผลผ่าตัด (ความชุ่มซึมของเลือด/สารคัดหลั่ง อาการปวด บวม แดง ร้อน หรือสัญญาณติดเชื้อ)\r\n- ดูแลให้ผ้าปิดแผลสะอาด แห้ง แนบสนิท ไม่เลื่อนหลุด และรายงานแพทย์หากมีเลือดหรือสารคัดหลั่งซึมมากผิดปกติ\r\n- แนะนำผู้ป่วยระวังอย่าให้แผลโดนน้ำและไม่แกะเกาผ้าปิดแผล\r\nResponse: แผลผ่าตัดแห้ง สะอาดดี ไม่มีเลือดหรือสิ่งคัดหลั่งซึมเปื้อน ไม่มีรอยบวมแดง (No signs of inflammation/infection)");
            AddQuickOrthoButton(pnlQuickButtons, "🩸 Drain", ".drain", "Focus: เสี่ยงต่อการติดเชื้อและมีสารน้ำคั่งค้างบริเวณแผลผ่าตัด\r\nGoal: สารคัดหลั่งระบายได้สะดวก สายระบายทำงานมีประสิทธิภาพ แผลรอบสายระบายสะอาด แห้งดี และไม่พบสัญญาณการติดเชื้อ\r\nData: มีสายระบาย (Redivac / Hemovac / Jackson-Pratt / ICD) บริเวณแผลผ่าตัด มีสารคัดหลั่งออกสะสม... ml ลักษณะ serosanguinous ไม่มีเลือดสดออกเพิ่ม แผลผ่าตัดเย็บแนบสนิท\r\nAction:\r\n- ตรวจเช็คระบบสุญญากาศของขวดระบายให้คงสภาพ vacuum อยู่เสมอ\r\n- บันทึกปริมาณ สี และลักษณะของสารคัดหลั่ง\r\n- สังเกตและประเมินสภาพผ้าปิดแผลและผิวหนังรอบรอยเจาะสายระบาย (เลือด/สารคัดหลั่งซึม อาการบวม แดง ร้อน หรือหนอง) และรายงานแพทย์เมื่อพบความผิดปกติ\r\n- ปักตรึงสายระบายด้วยเข็มกลัด/พลาสเตอร์ไม่ให้เลื่อนหลุดหรือดึงรั้ง\r\nResponse: สายระบายไม่หักพับงอ การระบายไหลสะดวก สารคัดหลั่งออกลดลง แผลรอบสายระบายไม่มีอาการบวมแดงหรือมีหนอง");
            AddQuickOrthoButton(pnlQuickButtons, "🦶 CMS Check", ".ortho", "Focus: เสี่ยงต่อภาวะเนื้อเยื่อขาดเลือดและภาวะความดันในช่องกล้ามเนื้อสูง (Compartment Syndrome)\r\nGoal: การไหลเวียนโลหิตและประสาทรับรู้ส่วนปลายปกติ ปลายเท้า/มืออุ่น สีชมพู CRT < 2 วินาที คลำชีพจรได้ชัดเจน และไม่เกิดภาวะ Compartment syndrome\r\nData: ผู้ป่วยได้รับการผ่าตัด/ใส่เฝือกบริเวณ... มีอาการปวด บวม ตึง บริเวณแผลผ่าตัด/รยางค์\r\nAction:\r\n- ประเมินภาวะ 5Ps (Pain, Pallor, Pulselessness, Paresthesia, Paralysis) ทุก... ชม.\r\n- ตรวจ Capillary refill time (CRT)\r\n- คลำชีพจรส่วนปลาย (Radial / Dorsalis pedis pulse)\r\n- จัดยกอวัยวะส่วนปลายให้สูงกว่าระดับหัวใจด้วยหมอนหนุนเพื่อลดบวม\r\n- กระตุ้นให้ขยับนิ้วมือ/นิ้วเท้าบ่อยๆ\r\nResponse: ปลายมือ/เท้าข้างที่ผ่าตัดอุ่น สีชมพูดี CRT < 2 วินาที, คลำชีพจรส่วนปลายได้ชัดเจน, ความรู้สึกและการขยับนิ้วมือ/เท้าปกติ ไม่มีอาการชา ไม่พบภาวะ Compartment syndrome");
            AddQuickOrthoButton(pnlQuickButtons, "🏃 Rehab", ".tkarehab", "Focus: ฟื้นฟูสมรรถภาพกล้ามเนื้อและการเคลื่อนไหวข้อเข่า (Impaired Physical Mobility / Knee Rehabilitation)\r\nGoal: ผู้ป่วยสามารถงอและเหยียดข้อเข่าได้ตามเป้าหมาย (Extension 0°, Flexion ≥ 90°) กล้ามเนื้อต้นขาแข็งแรงขึ้น และใช้อุปกรณ์ช่วยเดินได้ถูกต้อง\r\nData: ผู้ป่วยหลังผ่าตัด TKA วันที่... ข้อเข่ายังมีอาการตึงตัว งอเข่าได้... องศา กล้ามเนื้อต้นขายังล้า\r\nAction:\r\n1. ให้ยาแก้ปวดก่อนเริ่มทำกายภาพบำบัด 30 นาทีเพื่อให้บริหารข้อเข่าได้อย่างมีประสิทธิภาพ\r\n2. ดูแลและจัดตำแหน่งผู้ป่วยบนเครื่องช่วยงอข้อเข่าอัตโนมัติ (Continuous Passive Motion: CPM) ตั้งมุมงอเริ่มต้นที่... องศา วันละ 2 ครั้ง ครั้งละ 1-2 ชม. ตามคำสั่งแพทย์\r\n3. ฝึกสอนท่าบริหารกล้ามเนื้อ: Isometric Quad setting, Terminal knee extension, และ Heel slide\r\n4. ประเมินอาการปวด บวม แดงร้อน บริเวณข้อเข่าหลังการฝึก พร้อมประคบเย็นหลังฝึกเสร็จ\r\n5. ฝึกสอนการเดินโดยใช้อุปกรณ์ช่วยเดิน (Walker) และการก้าวเดินที่ถูกต้อง\r\nResponse: ผู้ป่วยสามารถงอเข่าบนเครื่อง CPM ได้... องศาโดยไม่ปวดรุนแรง, ยกขาตรง (SLR) ได้มั่นคง, ฝึกเดินด้วย Walker ได้ระยะทาง... เมตร สัญญาณชีพคงที่ ปลอดภัยดี");
            AddQuickOrthoButton(pnlQuickButtons, "🦿 TKA", ".tka", "Focus: การพยาบาลหลังผ่าตัดเปลี่ยนข้อเข่าเทียม (Post-Op TKA)\r\nGoal: การไหลเวียนโลหิตและเส้นประสาทปลายเท้าปกติ (CMS Intact) ควบคุมความปวดได้ดี สายระบายทำงานมีประสิทธิภาพ และไม่เกิดภาวะข้อเข่างอติดหรือ DVT\r\nData: รับย้ายผู้ป่วยหลังทำผ่าตัด Total Knee Arthroplasty (TKA) เข่าข้าง... แผลผ่าตัดปิด pressure dressing แนบสนิทดี, มีสายระบาย (Redivac/Hemovac) ต่อลงขวดสุญญากาศ มีเลือดออกสะสม... ml ลักษณะ serosanguinous, CMS check ปลายเท้า: ปลายเท้าอุ่น capillary refill < 2 วินาที, คลำชีพจร Dorsalis pedis pulse ได้ชัดเจน, กระดิกนิ้วเท้าและข้อเท้าได้ ไม่บวมตึง, Pain score = .../10\r\nAction:\r\n1. ประเมินสัญญาณชีพ และตรวจประเมินระบบประสาทและหลอดเลือดส่วนปลาย (CMS check: Color, Motion, Sensation, Pulse, Temp) ทุก 1 ชม. x 4 ครั้ง และทุก 2-4 ชม.\r\n2. จัดท่านอนหงาย หนุนหมอนรองใต้ข้อเท้าให้เหยียดตรงและยกขาสูงเล็กน้อย (ห้ามหนุนหมอนใต้ข้อพับเข่าเด็ดขาด เพื่อป้องกันภาวะข้อเข่างอติด Knee flexion contracture)\r\n3. ประคบเย็นรอบข้อเข่า (Cryotherapy / Cold pack) ครั้งละ 20-30 นาที ทุก 2-3 ชม. เพื่อลดอาการบวมและบรรเทาความปวด\r\n4. ดูแลสายระบายแผลผ่าตัดให้อยู่ในระบบสุญญากาศ บันทึกปริมาณและสีของเลือดที่ออก หากออก > 100 ml/hr ติดต่อกัน 2 ชม. ให้รายงานแพทย์ทันที\r\n5. แนะนำและกระตุ้นการบริหารกล้ามเนื้อขา: กระดกข้อเท้าขึ้น-ลง (Ankle pumping exercise) 20-30 ครั้ง/ชม. และเกร็งกล้ามเนื้อต้นขาเหยียดเข่าตรงกดลงบนที่นอน (Quadriceps setting exercise) เพื่อป้องกันลิ่มเลือดอุดตันในหลอดเลือดดำ (DVT)\r\nResponse: สัญญาณชีพคงที่, CMS check ปลายเท้าปกติ ปลายเท้าอุ่น ชีพจรเต้นดี ขยับนิ้วเท้าได้, แผลผ่าตัดไม่มีเลือดสดซึมเปื้อน, สายระบายออกลดลง, ปฏิบัติการบริหารกล้ามเนื้อขาได้ถูกต้อง");
            AddQuickOrthoButton(pnlQuickButtons, "🩼 THA", ".tha", "Focus: การพยาบาลหลังผ่าตัดเปลี่ยนข้อสะโพกเทียมและเฝ้าระวังข้อสะโพกหลุด (Post-Op THA & Dislocation Prevention)\r\nGoal: ข้อสะโพกเทียมอยู่ในตำแหน่งที่ถูกต้อง ไม่เกิดภาวะข้อสะโพกหลุด (No Dislocation) CMS ปลายเท้าปกติ และฟื้นฟูการเดินได้อย่างปลอดภัย\r\nData: รับย้ายผู้ป่วยหลังทำผ่าตัด Total Hip Arthroplasty (THA) สะโพกข้าง... แผลผ่าตัดปิด pressure dressing เรียบร้อย ไม่มีเลือดสดซึม, มีสายระบาย (Redivac) เลือดออกสะสม... ml, ปลายเท้าอุ่น ขยับนิ้วเท้าและข้อเท้าได้ปกติ, Pain score = .../10\r\nAction:\r\n1. ตรวจวัดสัญญาณชีพและประเมิน CMS check ปลายเท้าข้างที่ผ่าตัดอย่างสม่ำเสมอ\r\n2. จัดท่านอนหงายและวางหมอนรูปสามเหลี่ยม (Abduction pillow) ระหว่างขาทั้งสองข้างตลอดเวลาที่อยู่บนเตียง เพื่อจัดให้ขากางออกเล็กน้อย (Abduction 15-20 องศา) และป้องกันขาหุบหรือหมุนเข้าด้านใน (Internal rotation)\r\n3. ปฏิบัติตามข้อควรระวังเพื่อป้องกันข้อสะโพกเทียมหลุด (Hip Precautions) อย่างเคร่งครัด:\r\n   - ห้ามงอข้อสะโพกเกิน 90 องศา (ห้ามก้มตัวลงหยิบของที่พื้น, ห้ามนั่งเก้าอี้เตี้ยหรือชักโครกต่ำ ให้ใช้ที่นั่งเสริมชักโครก Raised toilet seat)\r\n   - ห้ามนอนตะแคงโดยไม่มีหมอนหนุนคั่นระหว่างขาทั้งสองข้างเด็ดขาด\r\n   - ห้ามนั่งไขว่ห้าง (Do not cross legs)\r\n4. ดูแลสายระบายสุญญากาศและบันทึกปริมาณเลือดที่ออก\r\n5. กระตุ้นให้ทำ Ankle pumping exercise บ่อยๆ เพื่อป้องกัน DVT\r\nResponse: ข้อสะโพกอยู่ในแนวปกติ ไม่พบอาการข้อสะโพกหลุด (ขาไม่สั้นเต่อ ปลายเท้าไม่บิดหมุนผิดรูป), ปลายเท้าอุ่น ขยับได้ดี CMS ปกติ, ผู้ป่วยและญาติเข้าใจและปฏิบัติตามข้อห้ามการงอสะโพกได้ถูกต้อง");
            AddQuickOrthoButton(pnlQuickButtons, "🛡️ Spine", ".laminectomy", "Focus: เฝ้าระวังการกดทับไขสันหลังและเส้นประสาทหลังผ่าตัดกระดูกสันหลัง (Post-Op Spine Surgery / Neurological Check)\r\nGoal: การทำงานของเส้นประสาทและไขสันหลังปกติ (Motor & Sensory Intact) อาการชาและปวดร้าวลดลง แผลผ่าตัดแห้งดี และไม่มี CSF leak\r\nData: รับย้ายผู้ป่วยหลังทำผ่าตัด Laminectomy / Discectomy ระดับ... แผลผ่าตัดบริเวณหลังปิด dressing แนบสนิท, มีสายระบายเลือด... ml, รู้สึกตัวดี, Pain score = .../10\r\nAction:\r\n1. ตรวจวัดสัญญาณชีพและตรวจประเมินระบบประสาทส่วนปลาย (Neurological & Motor power check: กระดกข้อเท้า นิ้วเท้า เหยียด-งอเข่า และการรับความรู้สึก) ทุก 1 ชม. x 4 ครั้ง และทุก 2-4 ชม.\r\n2. จัดท่านอนหงายราบหรือศีรษะสูงไม่เกิน 30 องศา (ตามคำสั่งแพทย์)\r\n3. การพลิกตัวต้องใช้วิธีพลิกตัวแบบท่อนซุง (Log rolling technique) โดยมีเจ้าหน้าที่ช่วยอย่างน้อย 2-3 คน รักษาระนาบศีรษะ ลำตัว และสะโพกให้ตรงเป็นแนวเดียวกันตลอดเวลา ห้ามบิดเอี้ยวลำตัวเด็ดขาด\r\n4. ตรวจสอบแผลผ่าตัดและสายระบายอย่างใกล้ชิด: สังเกตลักษณะของสารคัดหลั่ง หากมีน้ำใสหรือสีเหลืองฟางข้าวออกมากผิดปกติร่วมกับผู้ป่วยบ่นปวดศีรษะ ให้สงสัยภาวะน้ำไขสันหลังรั่ว (CSF leakage) และรายงานแพทย์ทันที\r\n5. ประเมินการขับถ่ายปัสสาวะ (Bladder function) และดูแลให้ยาแก้ปวดตามแผน\r\nResponse: ระบบประสาทส่วนปลายปกติ Motor power ขาทั้ง 2 ข้าง grade V, อาการชาปลายเท้าลดลง, แผลผ่าตัดแห้งดี ไม่มี CSF leak, พลิกตัวแบบ Log rolling ได้ราบรื่น");
            AddQuickOrthoButton(pnlQuickButtons, "🧱 Cast", ".cast", "Focus: เสี่ยงต่อการกดทับของเฝือกและผิวหนังบาดเจ็บ\r\nGoal: เฝือกคงรูปดี ไม่แตกหัก ไม่กดทับเนื้อเยื่อ ไม่เกิดแผลกดทับใต้เฝือก การไหลเวียนโลหิตส่วนปลายปกติ และผู้ป่วยดูแลเฝือกได้ถูกต้อง\r\nData: ผู้ป่วยได้รับการใส่เฝือก (Cast / Splint / Slab) บริเวณ... มีอาการตึง แน่น หรือปวดรยางค์ส่วนที่ใส่เฝือก\r\nAction:\r\n- ตรวจสอบสภาพเฝือกไม่แตกหัก ไม่เปียกชื้น และไม่รัดแน่นเกินไป\r\n- ตรวจสอบขอบเฝือกไม่กดทับผิวหนัง\r\n- สังเกตการไหลเวียนโลหิตปลายรยางค์\r\n- แนะนำห้ามนำสิ่งแปลกปลอมแคะเกาในเฝือก ระวังไม่ให้เฝือกเปียกน้ำ\r\n- แนะนำการเกร็งกล้ามเนื้อใต้เฝือก (Isometric exercise) เพื่อคงสภาพกล้ามเนื้อ\r\nResponse: เฝือกแห้ง แข็งแรงดี ไม่รัดแน่น ปลายรยางค์อุ่น สีชมพู คลำชีพจรได้ ขยับนิ้วได้ ไม่บวม ไม่มีอาการชา ขอบเฝือกไม่กดทับผิวหนัง");
            AddQuickOrthoButton(pnlQuickButtons, "⚠️ Fall", ".fall", "Focus: เสี่ยงต่อการพลัดตกหกล้มเนื่องจากข้อจำกัดในการเคลื่อนไหวและยาที่มีผลต่อความดันโลหิต/การรับรู้\r\nGoal: ผู้ป่วยและญาติมีความตระหนักและปฏิบัติตามมาตรการป้องกันการพลัดตกหกล้ม ไม่เกิดอุบัติเหตุพลัดตกหกล้มตลอดการพักรักษาตัวในโรงพยาบาล\r\nData: ประเมินความเสี่ยงต่อการพลัดตกหกล้ม (Morse Fall Scale / Hendrich II Fall Model) ได้... คะแนน (จัดอยู่ในกลุ่ม High Risk)\r\nAction:\r\n- ติดป้ายสัญลักษณ์เสี่ยงล้มที่ข้อมือและหัวเตียง\r\n- ยกไม้กั้นเตียงขึ้นทั้ง 2 ข้างตลอดเวลา\r\n- ปรับระดับเตียงลงต่ำสุดและล็อกล้อเตียง\r\n- วางกริ่งเรียกพยาบาลและของใช้จำเป็นในระยะเอื้อมถึง\r\n- จัดสภาพแวดล้อมให้แห้ง สะอาด มีแสงสว่างเพียงพอ\r\n- ให้สุขศึกษาผู้ป่วยและญาติให้เรียกพยาบาลทุกครั้งที่ต้องการลุกจากเตียง\r\nResponse: ผู้ป่วยและญาติเข้าใจมาตรการป้องกันการพลัดตกหกล้ม ให้ความร่วมมือในการกดกริ่งเรียกพยาบาล ไม่พบอุบัติเหตุพลัดตกหกล้ม ปลอดภัยดี");

            Button btnQuickCalc = new Button();
            btnQuickCalc.Text = "🧮 คำนวณ SOS/ยา";
            btnQuickCalc.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnQuickCalc.BackColor = Color.FromArgb(254, 243, 199);
            btnQuickCalc.ForeColor = Color.FromArgb(180, 83, 9);
            btnQuickCalc.FlatStyle = FlatStyle.Flat;
            btnQuickCalc.FlatAppearance.BorderColor = Color.FromArgb(251, 191, 36);
            btnQuickCalc.Height = 25;
            btnQuickCalc.AutoSize = true;
            btnQuickCalc.Margin = new Padding(2, 1, 2, 1);
            btnQuickCalc.Cursor = Cursors.Hand;
            btnQuickCalc.Click += (s, e) => context.ShowCalculator(currentBed);
            pnlQuickButtons.Controls.Add(btnQuickCalc);

            Button btnQuickAppt = new Button();
            btnQuickAppt.Text = "📅 ใบนัดชั่วคราว";
            btnQuickAppt.Font = FontBedBold85;
            btnQuickAppt.BackColor = Color.FromArgb(219, 234, 254);
            btnQuickAppt.ForeColor = Color.FromArgb(29, 78, 216);
            btnQuickAppt.FlatStyle = FlatStyle.Flat;
            btnQuickAppt.FlatAppearance.BorderColor = Color.FromArgb(96, 165, 250);
            btnQuickAppt.Height = 25;
            btnQuickAppt.AutoSize = true;
            btnQuickAppt.Margin = new Padding(2, 1, 2, 1);
            btnQuickAppt.Cursor = Cursors.Hand;
            btnQuickAppt.Click += (s, e) => context.OpenAppointmentSlip();
            pnlQuickButtons.Controls.Add(btnQuickAppt);

            Button btnStickyPad = new Button();
            btnStickyPad.Text = "📌 ตัวเตือนค้างจอ (Alt+T)";
            btnStickyPad.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnStickyPad.BackColor = Color.FromArgb(254, 240, 138); // Yellow note
            btnStickyPad.ForeColor = Color.FromArgb(146, 64, 14);
            btnStickyPad.FlatStyle = FlatStyle.Flat;
            btnStickyPad.FlatAppearance.BorderColor = Color.FromArgb(245, 158, 11);
            btnStickyPad.Height = 25;
            btnStickyPad.AutoSize = true;
            btnStickyPad.Margin = new Padding(2, 1, 2, 1);
            btnStickyPad.Cursor = Cursors.Hand;
            btnStickyPad.Click += (s, e) => context.ShowStickyReminders();
            pnlQuickButtons.Controls.Add(btnStickyPad);

            Button btnQuickRemind = new Button();
            btnQuickRemind.Text = "⏰ +ตั้งเตือนเตียงนี้ ▼";
            btnQuickRemind.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnQuickRemind.BackColor = Color.FromArgb(254, 243, 199);
            btnQuickRemind.ForeColor = Color.FromArgb(180, 83, 9);
            btnQuickRemind.FlatStyle = FlatStyle.Flat;
            btnQuickRemind.FlatAppearance.BorderColor = Color.FromArgb(251, 191, 36);
            btnQuickRemind.Height = 25;
            btnQuickRemind.AutoSize = true;
            btnQuickRemind.Margin = new Padding(2, 1, 2, 1);
            btnQuickRemind.Cursor = Cursors.Hand;
            btnQuickRemind.Click += (s, e) => ShowQuickRemindDropdown(btnQuickRemind);
            pnlQuickButtons.Controls.Add(btnQuickRemind);

            Button btnBedHistory = new Button();
            btnBedHistory.Text = "📜 ประวัติเตียง";
            btnBedHistory.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnBedHistory.BackColor = Color.FromArgb(241, 245, 249);
            btnBedHistory.ForeColor = Color.FromArgb(51, 65, 85);
            btnBedHistory.FlatStyle = FlatStyle.Flat;
            btnBedHistory.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnBedHistory.Height = 25;
            btnBedHistory.AutoSize = true;
            btnBedHistory.Margin = new Padding(2, 1, 2, 1);
            btnBedHistory.Cursor = Cursors.Hand;
            btnBedHistory.Click += (s, e) => context.ShowBedHistory(currentBed);
            pnlQuickButtons.Controls.Add(btnBedHistory);

            Button btnAllTemplates = new Button();
            btnAllTemplates.Text = "📋 คลังเทมเพลตทั้งหมด ▼";
            btnAllTemplates.Font = new Font("Segoe UI", 8f, FontStyle.Bold);
            btnAllTemplates.BackColor = Color.FromArgb(204, 251, 241);
            btnAllTemplates.ForeColor = Color.FromArgb(15, 118, 110);
            btnAllTemplates.FlatStyle = FlatStyle.Flat;
            btnAllTemplates.FlatAppearance.BorderColor = Color.FromArgb(45, 212, 191);
            btnAllTemplates.Height = 25;
            btnAllTemplates.AutoSize = true;
            btnAllTemplates.Margin = new Padding(2, 1, 2, 1);
            btnAllTemplates.Cursor = Cursors.Hand;
            btnAllTemplates.Click += (s, e) => ShowTemplatesDropdown(btnAllTemplates);
            pnlQuickButtons.Controls.Add(btnAllTemplates);

            Button btnQuickNicNoc = new Button();
            btnQuickNicNoc.Text = "🩺 แผนการพยาบาล NIC/NOC";
            btnQuickNicNoc.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            btnQuickNicNoc.BackColor = Color.FromArgb(238, 242, 255);
            btnQuickNicNoc.ForeColor = Color.FromArgb(67, 56, 202);
            btnQuickNicNoc.FlatStyle = FlatStyle.Flat;
            btnQuickNicNoc.FlatAppearance.BorderColor = Color.FromArgb(165, 180, 252);
            btnQuickNicNoc.Height = 25;
            btnQuickNicNoc.AutoSize = true;
            btnQuickNicNoc.Margin = new Padding(2, 1, 2, 1);
            btnQuickNicNoc.Cursor = Cursors.Hand;
            btnQuickNicNoc.Click += (s, e) => context.ShowNicNoc(currentBed);
            pnlQuickButtons.Controls.Add(btnQuickNicNoc);

            Button btnQuickAi = new Button();
            btnQuickAi.Text = "🤖 AI ช่วยร่าง DAR (Alt+G)";
            btnQuickAi.Font = FontBedBold85;
            btnQuickAi.BackColor = Color.FromArgb(237, 233, 254);
            btnQuickAi.ForeColor = Color.FromArgb(91, 33, 182);
            btnQuickAi.FlatStyle = FlatStyle.Flat;
            btnQuickAi.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);
            btnQuickAi.Height = 25;
            btnQuickAi.AutoSize = true;
            btnQuickAi.Margin = new Padding(2, 1, 2, 1);
            btnQuickAi.Cursor = Cursors.Hand;
            btnQuickAi.Click += (s, e) => context.ShowAiNursing(currentBed);
            pnlQuickButtons.Controls.Add(btnQuickAi);

            Button btnQuickCmdK = new Button();
            btnQuickCmdK.Text = "⌘ ค้นหาด่วน (Ctrl+K)";
            btnQuickCmdK.Font = new Font("Leelawadee UI", 8.2f, FontStyle.Bold);
            btnQuickCmdK.BackColor = Color.FromArgb(15, 23, 42);
            btnQuickCmdK.ForeColor = Color.White;
            btnQuickCmdK.FlatStyle = FlatStyle.Flat;
            btnQuickCmdK.FlatAppearance.BorderSize = 0;
            btnQuickCmdK.Height = 25;
            btnQuickCmdK.AutoSize = true;
            btnQuickCmdK.Margin = new Padding(2, 1, 2, 1);
            btnQuickCmdK.Cursor = Cursors.Hand;
            btnQuickCmdK.Click += (s, e) => context.ShowCommandPalette(this, currentBed);
            pnlQuickButtons.Controls.Add(btnQuickCmdK);

            Button btnQuickDynForm = new Button();
            btnQuickDynForm.Text = "📝 ฟอร์มกรอกด่วน";
            btnQuickDynForm.Font = new Font("Leelawadee UI", 8.2f, FontStyle.Bold);
            btnQuickDynForm.BackColor = Color.FromArgb(219, 234, 254);
            btnQuickDynForm.ForeColor = Color.FromArgb(29, 78, 216);
            btnQuickDynForm.FlatStyle = FlatStyle.Flat;
            btnQuickDynForm.FlatAppearance.BorderColor = Color.FromArgb(147, 197, 253);
            btnQuickDynForm.Height = 25;
            btnQuickDynForm.AutoSize = true;
            btnQuickDynForm.Margin = new Padding(2, 1, 2, 1);
            btnQuickDynForm.Cursor = Cursors.Hand;
            btnQuickDynForm.Click += (s, e) => context.ShowDynamicSnippetForm(null, currentBed);
            pnlQuickButtons.Controls.Add(btnQuickDynForm);

            Button btnQuickHandover = new Button();
            btnQuickHandover.Text = "📋 สรุปส่งเวร SBAR";
            btnQuickHandover.Font = new Font("Leelawadee UI", 8.2f, FontStyle.Bold);
            btnQuickHandover.BackColor = Color.FromArgb(204, 251, 241);
            btnQuickHandover.ForeColor = Color.FromArgb(15, 118, 110);
            btnQuickHandover.FlatStyle = FlatStyle.Flat;
            btnQuickHandover.FlatAppearance.BorderColor = Color.FromArgb(94, 234, 212);
            btnQuickHandover.Height = 25;
            btnQuickHandover.AutoSize = true;
            btnQuickHandover.Margin = new Padding(2, 1, 2, 1);
            btnQuickHandover.Cursor = Cursors.Hand;
            btnQuickHandover.Click += (s, e) => context.ShowWardHandover();
            pnlQuickButtons.Controls.Add(btnQuickHandover);

            txtNote = new TextBox();
            txtNote.Dock = DockStyle.Fill;
            txtNote.HideSelection = false;
            txtNote.Multiline = true;
            txtNote.ScrollBars = ScrollBars.Vertical;
            txtNote.WordWrap = true;
            txtNote.BackColor = Color.White;
            txtNote.ForeColor = Color.FromArgb(15, 23, 42);
            txtNote.TextChanged += TxtNote_TextChanged;
            txtNote.KeyDown += TxtNote_KeyDown;
            txtNote.MouseWheel += (s, e) => {
                if ((Control.ModifierKeys & Keys.Control) == Keys.Control) {
                    if (e.Delta > 0) AdjustFontSize(1.0f);
                    else if (e.Delta < 0) AdjustFontSize(-1.0f);
                }
            };

            split.Panel2.Controls.Add(txtNote);
            split.Panel2.Controls.Add(pnlQuickButtons);
            split.Panel2.Controls.Add(pnlTagBar);
            split.Panel2.Controls.Add(pnlNoteHeader);

            pnlNoteHeader.SendToBack();
            pnlTagBar.SendToBack();
            pnlQuickButtons.SendToBack();
            txtNote.BringToFront();

            BedTagCatalog.OnTagsChanged += () => {
                if (!this.IsDisposed && this.IsHandleCreated) {
                    try {
                        this.BeginInvoke(new Action(() => {
                            if (!this.IsDisposed) {
                                RefreshTagBar();
                                RefreshAllBedButtons();
                            }
                        }));
                    } catch {}
                }
            };

            // Docking order
            this.Controls.Add(split);
            this.Controls.Add(pnlTimeoutWarning);
            this.Controls.Add(pnlWorkspaceNotice);
            this.Controls.Add(pnlBottom);
            this.Controls.Add(pnlTop);

            pnlTop.SendToBack();
            pnlWorkspaceNotice.SendToBack();
            pnlTimeoutWarning.SendToBack();
            pnlBottom.SendToBack();
            split.BringToFront();

            // Auto-save timer (debounce 450ms)
            autoSaveTimer = new System.Windows.Forms.Timer();
            autoSaveTimer.Interval = 450;
            autoSaveTimer.Tick += (s, e) => {
                autoSaveTimer.Stop();
                FlushSave();
            };

            // Reminder alert & blink timer (1000ms) - skip full bed refresh when 0 active reminders
            reminderBlinkTimer = new System.Windows.Forms.Timer();
            reminderBlinkTimer.Interval = 1000;
            reminderBlinkTimer.Tick += (s, e) => {
                if (!this.Visible) return;
                bool hasActive = (context != null && context.ReminderManager != null && context.ReminderManager.GetActive().Count > 0);
                if (!hasActive && !hadActiveReminders) return;
                hadActiveReminders = hasActive;
                isBlinkPhase = !isBlinkPhase;
                RefreshAllBedButtons();
            };
            reminderBlinkTimer.Start();

            // Idle timeout check timer (1000ms)
            idleCheckTimer = new System.Windows.Forms.Timer();
            idleCheckTimer.Interval = 1000;
            idleCheckTimer.Tick += IdleCheckTimer_Tick;
            idleCheckTimer.Start();

            this.MouseMove += (s, e) => ResetActivityTimer();
            split.MouseMove += (s, e) => ResetActivityTimer();
            flowBeds.MouseMove += (s, e) => ResetActivityTimer();

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    FlushSave();
                    if (context != null) {
                        this.BeginInvoke(new Action(() => context.Logout()));
                    } else {
                        this.Hide();
                    }
                } else if (e.Control && e.KeyCode == Keys.K) {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    FlushSave();
                    if (context != null) context.ShowCommandPalette(this, currentBed);
                } else if (e.Control && e.Shift && e.KeyCode == Keys.F) {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    FlushSave();
                    if (context != null) context.ShowDynamicSnippetForm(null, currentBed);
                } else if (e.Control && (e.KeyCode == Keys.Oemplus || e.KeyCode == Keys.Add)) {
                    AdjustFontSize(1.0f);
                    e.Handled = true;
                } else if (e.Control && (e.KeyCode == Keys.OemMinus || e.KeyCode == Keys.Subtract)) {
                    AdjustFontSize(-1.0f);
                    e.Handled = true;
                } else if (e.KeyCode == Keys.PageUp) {
                    if (currentBed > 1) SelectBed(currentBed - 1);
                    e.Handled = true;
                } else if (e.KeyCode == Keys.PageDown) {
                    if (currentBed < (context != null ? context.TotalBeds : 30)) SelectBed(currentBed + 1);
                    e.Handled = true;
                }
            };

            this.FormClosing += (s, e) => {
                FlushSave();
                if (e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    if (context != null) {
                        this.BeginInvoke(new Action(() => context.Logout()));
                    } else {
                        this.Hide();
                    }
                }
            };

            ApplyFontSize();
            SelectBed(1);
            isInitialized = true;

            SetSafeSplitterDistance(205);
            UpdateBedButtonSizes();
            RepositionTopControls();
            RepositionBottomControls();
            RepositionNoteHeaderControls();
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                try { if (autoSaveTimer != null) autoSaveTimer.Dispose(); } catch {}
                try { if (reminderBlinkTimer != null) reminderBlinkTimer.Dispose(); } catch {}
                try { if (idleCheckTimer != null) idleCheckTimer.Dispose(); } catch {}
                try { if (bedToolTip != null) bedToolTip.Dispose(); } catch {}
            }
            base.Dispose(disposing);
        }

        private void IdleCheckTimer_Tick(object sender, EventArgs e) {
            if (context == null || context.IdleTimeoutMinutes <= 0 || context.UserManager == null || context.UserManager.CurrentUser == null) {
                if (pnlTimeoutWarning != null && pnlTimeoutWarning.Visible) {
                    pnlTimeoutWarning.Visible = false;
                }
                return;
            }

            try {
                LASTINPUTINFO lii = new LASTINPUTINFO();
                lii.cbSize = (uint)Marshal.SizeOf(lii);
                if (GetLastInputInfo(ref lii)) {
                    uint systemIdleMs = (uint)Environment.TickCount - lii.dwTime;
                    if (systemIdleMs < 3000) {
                        lastActivityTime = DateTime.Now;
                    }
                }
            } catch {}

            int totalTimeoutSec = context.IdleTimeoutMinutes * 60;
            int elapsedSec = (int)(DateTime.Now - lastActivityTime).TotalSeconds;
            int remainingSec = totalTimeoutSec - elapsedSec;

            if (remainingSec <= 0) {
                if (pnlTimeoutWarning != null) pnlTimeoutWarning.Visible = false;
                lastActivityTime = DateTime.Now;
                string notice = string.Format("⚠️ ออกจากระบบอัตโนมัติเนื่องจากไม่มีการใช้งานเกิน {0} นาที\nเพื่อความปลอดภัยของข้อมูลผู้ป่วย กรุณาเข้าสู่ระบบใหม่", context.IdleTimeoutMinutes);
                context.Logout(notice);
            } else if (remainingSec <= 60) {
                if (pnlTimeoutWarning != null) {
                    lblTimeoutWarning.Text = string.Format("⏳ ไม่มีการใช้งาน ระบบจะออกจากระบบอัตโนมัติในอีก {0} วินาทีเพื่อความปลอดภัยของข้อมูลผู้ป่วย", remainingSec);
                    if (!pnlTimeoutWarning.Visible) pnlTimeoutWarning.Visible = true;
                }
            } else {
                if (pnlTimeoutWarning != null && pnlTimeoutWarning.Visible) {
                    pnlTimeoutWarning.Visible = false;
                }
            }
        }

        private void SetSafeSplitterDistance(int dist) {
            if (split == null) return;
            try {
                int max = split.ClientSize.Width - 100;
                int min = 80;
                if (max > min) {
                    if (dist > max) dist = max;
                    if (dist < min) dist = min;
                    split.SplitterDistance = dist;
                }
            } catch {}
        }

        private void BuildBedButtons() {
            if (flowBeds == null) return;
            flowBeds.SuspendLayout();
            var oldControls = new List<Control>();
            foreach (Control c in flowBeds.Controls) oldControls.Add(c);
            flowBeds.Controls.Clear();
            foreach (Control c in oldControls) {
                try {
                    if (c.ContextMenuStrip != null) {
                        var cms = c.ContextMenuStrip;
                        c.ContextMenuStrip = null;
                        cms.Dispose();
                    }
                    c.Dispose();
                } catch {}
            }
            int total = (context != null) ? context.TotalBeds : 30;
            if (bedButtons.Length <= total) {
                Array.Resize(ref bedButtons, total + 5);
            }
            for (int i = 0; i < bedButtons.Length; i++) bedButtons[i] = null;

            this.Text = string.Format("🛏️ บันทึกข้อมูลผู้ป่วยรายเตียง (Bed Notes 1-{0}) v{1} - ใช้ซ้ำใน Nurse Note & ซิงค์ทั้งวอร์ด (F7)", total, AppUpdater.CurrentVersion);
            if (lblListTitle != null) {
                lblListTitle.Text = string.Format("หมายเลขเตียง 1 - {0}:", total);
            }

            for (int i = 1; i <= total; i++) {
                int bedNum = i;
                Button btn = new Button();
                btn.Size = new Size(90, 34);
                btn.Margin = new Padding(2);
                btn.Cursor = Cursors.Hand;
                btn.Tag = bedNum;
                btn.Click += (s, e) => SelectBed(bedNum);

                ContextMenuStrip ctx = new ContextMenuStrip();
                ToolStripMenuItem itmSwap = new ToolStripMenuItem("🔄 สลับ/ย้ายเตียงนี้...");
                itmSwap.Click += (s, e) => {
                    SelectBed(bedNum);
                    ShowSwapBedDialog();
                };
                ToolStripMenuItem itmHist = new ToolStripMenuItem("📜 ประวัติเตียงย้อนหลัง");
                itmHist.Click += (s, e) => {
                    context.ShowBedHistory(bedNum);
                };
                ToolStripMenuItem itmClear = new ToolStripMenuItem("🗑️ ล้างข้อมูลเตียงนี้");
                itmClear.Click += (s, e) => {
                    SelectBed(bedNum);
                    ClearCurrentBed();
                };
                ctx.Items.Add(itmSwap);
                ctx.Items.Add(itmHist);
                ctx.Items.Add(new ToolStripSeparator());
                ctx.Items.Add(itmClear);
                btn.ContextMenuStrip = ctx;

                btn.AllowDrop = true;
                btn.MouseDown += (s, e) => {
                    if (e.Button == MouseButtons.Left) {
                        bedDragStart = e.Location;
                        bedDragSource = bedNum;
                    }
                };
                btn.MouseMove += (s, e) => {
                    if (e.Button == MouseButtons.Left && bedDragSource == bedNum) {
                        int dx = Math.Abs(e.X - bedDragStart.X);
                        int dy = Math.Abs(e.Y - bedDragStart.Y);
                        if (dx > SystemInformation.DragSize.Width || dy > SystemInformation.DragSize.Height) {
                            int src = bedDragSource;
                            bedDragSource = 0;
                            btn.DoDragDrop(new BedDragDropData(src), DragDropEffects.Move);
                        }
                    }
                };
                btn.MouseUp += (s, e) => {
                    bedDragSource = 0;
                };
                btn.DragEnter += (s, e) => {
                    if (e.Data.GetDataPresent(typeof(BedDragDropData))) {
                        BedDragDropData data = (BedDragDropData)e.Data.GetData(typeof(BedDragDropData));
                        if (data != null && data.SourceBed != bedNum) {
                            e.Effect = DragDropEffects.Move;
                            btn.BackColor = Color.FromArgb(224, 231, 255);
                            btn.ForeColor = Color.FromArgb(67, 56, 202);
                            return;
                        }
                    }
                    e.Effect = DragDropEffects.None;
                };
                btn.DragLeave += (s, e) => {
                    RefreshAllBedButtons();
                };
                btn.DragDrop += (s, e) => {
                    RefreshAllBedButtons();
                    if (e.Data.GetDataPresent(typeof(BedDragDropData))) {
                        BedDragDropData data = (BedDragDropData)e.Data.GetData(typeof(BedDragDropData));
                        if (data != null && data.SourceBed != bedNum) {
                            int src = data.SourceBed;
                            int tgt = bedNum;
                            HandleBedDragDrop(src, tgt);
                        }
                    }
                };

                bedButtons[i] = btn;
                flowBeds.Controls.Add(btn);
            }
            flowBeds.ResumeLayout();
            UpdateBedButtonSizes();
            RefreshAllBedButtons();
            if (txtNote != null) {
                if (currentBed > total) {
                    currentBed = 1;
                    SelectBed(currentBed);
                } else if (!isInitialized) {
                    SelectBed(currentBed);
                }
            }
        }

        public void ReloadBedButtons() {
            if (this.InvokeRequired) {
                this.Invoke(new Action(ReloadBedButtons));
                return;
            }
            BuildBedButtons();
            RepositionTopControls();
        }

        private void UpdateBedButtonSizes() {
            if (flowBeds == null) return;
            int availableW = flowBeds.ClientSize.Width - 8;
            if (availableW < 90) availableW = 90;

            int cols = 2;
            if (availableW >= 500) cols = 5;
            else if (availableW >= 380) cols = 4;
            else if (availableW >= 260) cols = 3;
            else cols = 2;

            int spacing = 3;
            int btnW = (availableW - (spacing * (cols + 1))) / cols;
            if (btnW < 65) btnW = 65;
            int btnH = 34;

            int total = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= total; i++) {
                if (i >= bedButtons.Length) break;
                Button btn = bedButtons[i];
                if (btn != null) {
                    btn.Size = new Size(btnW, btnH);
                    btn.Margin = new Padding(2);
                }
            }
        }

        private void RepositionTopControls() {
            if (pnlTop == null) return;
            int w = pnlTop.ClientSize.Width;
            int totalBeds = (context != null) ? context.TotalBeds : 30;

            // 1. App Title & Cloud Status (Left)
            if (lblAppTitle != null) {
                lblAppTitle.Text = (w < 820) ? string.Format("🛏️ เตียง 1-{0} v{1}", totalBeds, AppUpdater.CurrentVersion) : string.Format("🛏️ ข้อมูลรายเตียง 1-{0} v{1}", totalBeds, AppUpdater.CurrentVersion);
                if (lblAppTitle.Font != FontTitleBold11) lblAppTitle.Font = FontTitleBold11;
                lblAppTitle.Location = new Point(12, 7);
            }
            if (lblNetworkStatus != null) {
                if (lblNetworkStatus.Font != FontStatus825) lblNetworkStatus.Font = FontStatus825;
                lblNetworkStatus.Location = new Point(13, 31);
                UpdateNetworkStatusDisplay();
            }

            // 2. Left side width occupied (App title & Network status strictly contained on left)
            int titleRight = (lblAppTitle != null) ? lblAppTitle.Right : 130;
            int statusRight = (lblNetworkStatus != null) ? lblNetworkStatus.Right : 110;
            int leftOccupied = Math.Max(titleRight, statusRight) + 10;

            if (btnUserAccount != null) {
                int userBtnW = (w < 920) ? 115 : 135;
                btnUserAccount.Size = new Size(userBtnW, 34);
                btnUserAccount.Location = new Point(leftOccupied, 11);
                btnUserAccount.BringToFront();
                leftOccupied = btnUserAccount.Right + 8;
            }
            if (cboWorkspaceUser != null && cboWorkspaceUser.Visible) {
                int cboW = (w < 920) ? 125 : 150;
                cboWorkspaceUser.Size = new Size(cboW, 28);
                cboWorkspaceUser.Location = new Point(leftOccupied, 14);
                cboWorkspaceUser.BringToFront();
                leftOccupied = cboWorkspaceUser.Right + 8;
            }

            // leftLimit: absolute leftmost boundary for right-aligned buttons to prevent ANY overlapping
            int leftLimit = leftOccupied + 8;

            // 3. Right-Aligned Tool Buttons
            int rx = w - 10;
            if (btnZoomIn != null) {
                btnZoomIn.Size = new Size(32, 34);
                int tx = rx - btnZoomIn.Width;
                if (tx >= leftLimit) {
                    btnZoomIn.Visible = true;
                    btnZoomIn.Location = new Point(tx, 11);
                    rx = tx - 4;
                } else {
                    btnZoomIn.Visible = false;
                }
            }
            if (btnZoomOut != null) {
                btnZoomOut.Size = new Size(32, 34);
                int tx = rx - btnZoomOut.Width;
                if (tx >= leftLimit) {
                    btnZoomOut.Visible = true;
                    btnZoomOut.Location = new Point(tx, 11);
                    rx = tx - 6;
                } else {
                    btnZoomOut.Visible = false;
                }
            }
            if (btnCheckUpdate != null) {
                if (w >= 1050) {
                    btnCheckUpdate.Text = "🚀 v" + AppUpdater.CurrentVersion;
                    btnCheckUpdate.Size = new Size(88, 34);
                } else {
                    btnCheckUpdate.Text = "🚀";
                    btnCheckUpdate.Size = new Size(36, 34);
                }
                if (bedToolTip != null) {
                    bedToolTip.SetToolTip(btnCheckUpdate, "คลิกเพื่อตรวจสอบการอัปเดตเวอร์ชันใหม่จาก GitHub (เวอร์ชันปัจจุบัน: v" + AppUpdater.CurrentVersion + ")");
                }
                int tx = rx - btnCheckUpdate.Width;
                if (tx >= leftLimit) {
                    btnCheckUpdate.Visible = true;
                    btnCheckUpdate.Location = new Point(tx, 11);
                    rx = tx - 6;
                } else {
                    btnCheckUpdate.Visible = false;
                }
            }
            if (btnIoTemplate != null) {
                if (w >= 1250) {
                    btnIoTemplate.Text = "📁 เอกสาร & แบบฟอร์มวอร์ด";
                    btnIoTemplate.Size = new Size(185, 34);
                } else if (w >= 1050) {
                    btnIoTemplate.Text = "📁 เอกสาร/ฟอร์ม";
                    btnIoTemplate.Size = new Size(118, 34);
                } else {
                    btnIoTemplate.Text = "📁 ฟอร์ม";
                    btnIoTemplate.Size = new Size(72, 34);
                }
                if (bedToolTip != null) {
                    bedToolTip.SetToolTip(btnIoTemplate, "ศูนย์รวมเอกสารและแบบฟอร์มประจำวอร์ด (Excel, Word, PDF)");
                }
                int tx = rx - btnIoTemplate.Width;
                if (tx >= leftLimit) {
                    btnIoTemplate.Visible = true;
                    btnIoTemplate.Location = new Point(tx, 11);
                    rx = tx - 6;
                } else {
                    btnIoTemplate.Visible = false;
                }
            }
            if (btnAppointment != null) {
                if (w >= 1320) {
                    btnAppointment.Text = "📅 ใบนัดชั่วคราว";
                    btnAppointment.Size = new Size(128, 34);
                } else if (w >= 1120) {
                    btnAppointment.Text = "📅 ใบนัด";
                    btnAppointment.Size = new Size(82, 34);
                } else {
                    btnAppointment.Text = "📅 นัด";
                    btnAppointment.Size = new Size(64, 34);
                }
                if (bedToolTip != null) {
                    bedToolTip.SetToolTip(btnAppointment, "เปิดฟอร์มทำใบนัดผู้ป่วยชั่วคราว รพ.ธรรมศาสตร์ฯ (พร้อมบาร์โค้ด HN และพิมพ์ A4/A5)");
                }
                int tx = rx - btnAppointment.Width;
                if (tx >= leftLimit) {
                    btnAppointment.Visible = true;
                    btnAppointment.Location = new Point(tx, 11);
                    rx = tx - 6;
                } else {
                    btnAppointment.Visible = false;
                }
            }
            if (btnMobilePortal != null) {
                if (w >= 1150) {
                    btnMobilePortal.Text = "📱 มือถือ (QR)";
                    btnMobilePortal.Size = new Size(98, 34);
                } else if (w >= 920) {
                    btnMobilePortal.Text = "📱 มือถือ";
                    btnMobilePortal.Size = new Size(72, 34);
                } else {
                    btnMobilePortal.Text = "📱";
                    btnMobilePortal.Size = new Size(36, 34);
                }
                if (bedToolTip != null) {
                    bedToolTip.SetToolTip(btnMobilePortal, "เปิด Web & Mobile Portal ผ่าน QR Code");
                }
                int tx = rx - btnMobilePortal.Width;
                if (tx >= leftLimit) {
                    btnMobilePortal.Visible = true;
                    btnMobilePortal.Location = new Point(tx, 11);
                    rx = tx - 6;
                } else {
                    btnMobilePortal.Visible = false;
                }
            }

            // 4. Extra Quick Action Buttons on Top Panel
            // Note: DAR Catalog and SOS Calculator are already permanently available
            // on pnlQuickButtons right above the nurse note. Only show them on pnlTop if screen
            // is wide enough (>= 1260px) to prevent ANY collision with left controls.
            if (btnAiNursing != null) {
                int neededW = 122;
                if (w >= 1420 && (rx - neededW >= leftLimit + 15)) {
                    btnAiNursing.Visible = true;
                    btnAiNursing.Text = "🤖 AI ช่วยร่าง";
                    btnAiNursing.Size = new Size(122, 34);
                    btnAiNursing.Location = new Point(rx - btnAiNursing.Width, 11);
                    rx -= (btnAiNursing.Width + 6);
                } else {
                    btnAiNursing.Visible = false;
                }
                if (bedToolTip != null) {
                    bedToolTip.SetToolTip(btnAiNursing, "ผู้ช่วย AI สร้างข้อวินิจฉัย กิจกรรม และประเมินผลการพยาบาลด้วย Google Gemini (เฉพาะเครื่องนี้, Alt+G)");
                }
            }
            if (btnNicNoc != null) {
                int neededW = 125;
                if (w >= 1350 && (rx - neededW >= leftLimit + 15)) {
                    btnNicNoc.Visible = true;
                    btnNicNoc.Text = "🩺 NIC / NOC";
                    btnNicNoc.Size = new Size(120, 34);
                    btnNicNoc.Location = new Point(rx - btnNicNoc.Width, 11);
                    rx -= (btnNicNoc.Width + 6);
                } else {
                    btnNicNoc.Visible = false;
                }
            }
            if (btnGoToPalette != null) {
                int neededW = (btnCalc != null ? 135 + 6 : 0) + 140;
                if (w >= 1260 && (rx - neededW >= leftLimit + 15)) {
                    btnGoToPalette.Visible = true;
                    btnGoToPalette.Text = "📋 คลังข้อวินิจฉัย (F8)";
                    btnGoToPalette.Size = new Size(140, 34);
                    btnGoToPalette.Location = new Point(rx - btnGoToPalette.Width, 11);
                    rx -= (btnGoToPalette.Width + 6);
                } else {
                    btnGoToPalette.Visible = false;
                }
            }
            if (btnCalc != null) {
                if (btnGoToPalette != null && btnGoToPalette.Visible && (rx - 135 >= leftLimit + 15)) {
                    btnCalc.Visible = true;
                    btnCalc.Text = "🧮 คำนวณ SOS/ยา";
                    btnCalc.Size = new Size(135, 34);
                    btnCalc.Location = new Point(rx - btnCalc.Width, 11);
                    rx -= (btnCalc.Width + 6);
                } else {
                    btnCalc.Visible = false;
                }
            }
        }

        private void RepositionBottomControls() {
            if (pnlBottom == null) return;
            int w = pnlBottom.ClientSize.Width;
            bool isVeryNarrow = (w < 760);
            bool isNarrow = (w < 1080);

            if (isVeryNarrow) {
                btnCopy.Text = "คัดลอก";
                btnCopy.Size = new Size(58, 34);
                btnInsertTime.Text = "🕒";
                btnInsertTime.Size = new Size(36, 34);
                btnHistory.Text = "📜";
                btnHistory.Size = new Size(36, 34);
                btnSwapBed.Text = "🔄";
                btnSwapBed.Size = new Size(36, 34);
                btnClear.Text = "🗑️";
                btnClear.Size = new Size(36, 34);
                btnSyncSettings.Text = "⚙️";
                btnSyncSettings.Size = new Size(36, 34);
                if (btnManageUsers != null) {
                    btnManageUsers.Text = "👥";
                    btnManageUsers.Size = new Size(36, 34);
                }
                btnClose.Text = "🚪 ออก";
                btnClose.Size = new Size(64, 34);
            } else if (isNarrow) {
                btnCopy.Text = "📋 คัดลอก";
                btnCopy.Size = new Size(75, 34);
                btnInsertTime.Text = "🕒 เวลา";
                btnInsertTime.Size = new Size(60, 34);
                btnHistory.Text = "📜 ประวัติ";
                btnHistory.Size = new Size(78, 34);
                btnSwapBed.Text = "🔄 สลับ/ย้าย";
                btnSwapBed.Size = new Size(88, 34);
                btnClear.Text = "🗑️ ล้าง";
                btnClear.Size = new Size(60, 34);
                btnSyncSettings.Text = "⚙️ Cloud";
                btnSyncSettings.Size = new Size(75, 34);
                if (btnManageUsers != null) {
                    btnManageUsers.Text = "👥 ผู้ใช้";
                    btnManageUsers.Size = new Size(70, 34);
                }
                btnClose.Text = "🚪 ออก (Esc)";
                btnClose.Size = new Size(92, 34);
            } else {
                btnCopy.Text = "📋 คัดลอก (Copy)";
                btnCopy.Size = new Size(115, 34);
                btnInsertTime.Text = "🕒 ใส่วันที่/เวลา";
                btnInsertTime.Size = new Size(110, 34);
                btnHistory.Text = "📜 ประวัติ/กู้คืน";
                btnHistory.Size = new Size(118, 34);
                btnSwapBed.Text = "🔄 สลับ/ย้ายเตียง";
                btnSwapBed.Size = new Size(122, 34);
                btnClear.Text = "🗑️ ล้างข้อมูลเตียงนี้";
                btnClear.Size = new Size(125, 34);
                btnSyncSettings.Text = "⚙️ ตั้งค่าระบบ Cloud";
                btnSyncSettings.Size = new Size(132, 34);
                if (btnManageUsers != null) {
                    btnManageUsers.Text = "👥 จัดการผู้ใช้";
                    btnManageUsers.Size = new Size(100, 34);
                }
                btnClose.Text = "🚪 ออกจากระบบ (Esc)";
                btnClose.Size = new Size(135, 34);
            }

            int lx = 10;
            btnCopy.Location = new Point(lx, 9);
            lx += btnCopy.Width + 5;

            btnInsertTime.Location = new Point(lx, 9);
            lx += btnInsertTime.Width + 5;

            btnHistory.Location = new Point(lx, 9);
            lx += btnHistory.Width + 5;

            btnSwapBed.Location = new Point(lx, 9);
            lx += btnSwapBed.Width + 5;

            btnClear.Location = new Point(lx, 9);
            lx += btnClear.Width + 5;

            if (btnSyncSettings != null && btnSyncSettings.Visible) {
                btnSyncSettings.Location = new Point(lx, 9);
                lx += btnSyncSettings.Width + 5;
            }

            if (btnManageUsers != null && btnManageUsers.Visible) {
                btnManageUsers.Location = new Point(lx, 9);
                lx += btnManageUsers.Width + 5;
            }

            btnClose.Location = new System.Drawing.Point(w - btnClose.Width - 10, 9);
        }

        private void RepositionNoteHeaderControls() {
            if (pnlNoteHeader == null) return;
            int w = pnlNoteHeader.ClientSize.Width;
            if (lblCharCount != null) {
                lblCharCount.Location = new Point(w - lblCharCount.Width - 12, 14);
            }
            if (lblAutoSave != null && lblBedTitle != null) {
                int left = lblBedTitle.Right + 14;
                lblAutoSave.Location = new Point(left, 13);
                if (lblCharCount != null && lblAutoSave.Right > lblCharCount.Left - 8) {
                    if (lblAutoSave.Text.Contains("บันทึกอัตโนมัติแล้ว")) {
                        lblAutoSave.Text = "💾 บันทึกแล้ว";
                    }
                }
            }
        }

        private void UpdateNetworkStatusDisplay() {
            if (lblNetworkStatus == null) return;
            int w = (pnlTop != null) ? pnlTop.ClientSize.Width : this.ClientSize.Width;
            bool active = manager != null && manager.IsSupabaseActive;
            if (manager != null) {
                if (w < 820 && manager.IsSupabaseActive) {
                    lblNetworkStatus.Text = "🟢 Cloud";
                } else {
                    lblNetworkStatus.Text = manager.StatusText;
                }
                lblNetworkStatus.ForeColor = active ? Color.FromArgb(167, 243, 208) : Color.FromArgb(254, 202, 202);
                if (bedToolTip != null) {
                    bedToolTip.SetToolTip(lblNetworkStatus, manager.FullStatusText);
                }
            }
        }

        private void UpdateUserAccountButton() {
            if (btnUserAccount == null) return;
            string name = (context != null && context.UserManager != null && context.UserManager.CurrentUser != null)
                ? context.UserManager.CurrentUser.DisplayName
                : "Admin";
            bool isAdmin = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            btnUserAccount.Text = (isAdmin ? "👑 " : "👤 ") + name;
            btnUserAccount.BackColor = isAdmin ? Color.FromArgb(15, 76, 129) : Color.FromArgb(19, 78, 74);
            if (bedToolTip != null) {
                bedToolTip.SetToolTip(btnUserAccount, string.Format("ผู้ใช้ปัจจุบัน: {0} ({1})\nคลิกเพื่อเปลี่ยนผู้ใช้/จัดการบัญชี", name, isAdmin ? "ผู้ดูแลระบบ Admin" : "ผู้ใช้งานทั่วไป"));
            }
        }

        private void ShowUserMenu() {
            var menu = new ContextMenuStrip();
            menu.Font = FontMenu95;
            menu.Closed += (s, e) => {
                var m = s as ContextMenuStrip;
                if (m != null && !this.IsDisposed && this.IsHandleCreated) {
                    this.BeginInvoke(new Action(() => { try { m.Dispose(); } catch {} }));
                }
            };
            if (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn) {
                menu.Items.Add("👥 จัดการบัญชีผู้ใช้และสิทธิ์ (Admin)", null, (s, e) => context.ShowUserManagement(this));
                menu.Items.Add("⚙️ ตั้งค่าระบบ Cloud & ความปลอดภัย (Admin)", null, (s, e) => context.ShowSyncSettings(this));
                menu.Items.Add("-");
            }
            menu.Items.Add("🔀 เปลี่ยนผู้ใช้งาน (Switch User / Login)", null, (s, e) => {
                context.ShowUserLogin(this);
            });
            menu.Items.Add("🚪 ออกจากระบบ (Logout)", null, (s, e) => {
                FlushSave();
                if (context != null) {
                    context.Logout();
                }
            });
            menu.Show(btnUserAccount, new Point(0, btnUserAccount.Height));
        }

        private bool isUpdatingWorkspaceDropdown = false;
        private void RefreshWorkspaceDropdown() {
            if (cboWorkspaceUser == null) return;
            isUpdatingWorkspaceDropdown = true;
            try {
                cboWorkspaceUser.Items.Clear();
                if (context == null || context.UserManager == null) return;
                bool isAdmin = context.UserManager.IsAdminLoggedIn;
                cboWorkspaceUser.Visible = isAdmin;
                if (!isAdmin) return;

                var list = context.UserManager.GetAllUsers();
                int selectedIdx = 0;
                for (int i = 0; i < list.Count; i++) {
                    var u = list[i];
                    string prefix = (u.Role == "admin") ? "👑 " : "🗂️ ";
                    string itemText = prefix + u.DisplayName + (u.UserSlot == 0 ? " (หลัก)" : "");
                    cboWorkspaceUser.Items.Add(itemText);
                    if (context.UserManager.ActiveWorkspaceUser != null &&
                        string.Equals(context.UserManager.ActiveWorkspaceUser.Username, u.Username, StringComparison.OrdinalIgnoreCase)) {
                        selectedIdx = i;
                    }
                }
                if (cboWorkspaceUser.Items.Count > selectedIdx) {
                    cboWorkspaceUser.SelectedIndex = selectedIdx;
                }
            } finally {
                isUpdatingWorkspaceDropdown = false;
            }
        }

        private void CboWorkspaceUser_SelectedIndexChanged(object sender, EventArgs e) {
            if (isUpdatingWorkspaceDropdown || context == null || context.UserManager == null) return;
            int idx = cboWorkspaceUser.SelectedIndex;
            var list = context.UserManager.GetAllUsers();
            if (idx >= 0 && idx < list.Count) {
                var selectedUser = list[idx];
                FlushSave();
                context.UserManager.SwitchWorkspace(selectedUser.Username);
            }
        }

        public void OnWorkspaceChanged() {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            if (this.InvokeRequired) {
                try {
                    this.BeginInvoke(new Action(OnWorkspaceChanged));
                } catch {}
                return;
            }

            UpdateUserAccountButton();
            RefreshWorkspaceDropdown();

            if (context != null && context.UserManager != null && context.UserManager.IsInspectingOtherUser) {
                pnlWorkspaceNotice.Visible = true;
                var activeUser = context.UserManager.ActiveWorkspaceUser;
                lblWorkspaceNotice.Text = string.Format("👁️ กำลังดูและจัดการเตียงของ \"{0}\" ({1}) — การบันทึกจะมีผลกับชุดเตียงของผู้นี้", activeUser.DisplayName, activeUser.Username);
            } else {
                pnlWorkspaceNotice.Visible = false;
            }

            if (btnSyncSettings != null) {
                btnSyncSettings.Visible = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            }
            if (btnManageUsers != null) {
                btnManageUsers.Visible = (context != null && context.UserManager != null && context.UserManager.IsAdminLoggedIn);
            }

            RefreshAllBedButtons();
            SelectBed(currentBed);
            RepositionTopControls();
            RepositionBottomControls();
        }

        protected override void OnResize(EventArgs e) {
            base.OnResize(e);
            if (split != null && this.ClientSize.Width <= 1050) {
                if (split.SplitterDistance > 215) {
                    SetSafeSplitterDistance(205);
                }
            }
            UpdateBedButtonSizes();
            RepositionTopControls();
            RepositionBottomControls();
            RepositionNoteHeaderControls();
        }

        private void ApplyFontSize() {
            try {
                Font f;
                try {
                    f = new Font("Leelawadee UI", currentFontSize, FontStyle.Regular);
                } catch {
                    f = new Font("Segoe UI", currentFontSize, FontStyle.Regular);
                }
                Font oldFont = txtNote.Font;
                txtNote.Font = f;
                if (oldFont != null && oldFont != this.Font && oldFont != f) {
                    try { oldFont.Dispose(); } catch {}
                }
            } catch {}
        }

        private void AdjustFontSize(float delta) {
            float newSize = currentFontSize + delta;
            if (newSize < 9.5f) newSize = 9.5f;
            if (newSize > 26.0f) newSize = 26.0f;
            currentFontSize = newSize;
            ApplyFontSize();
            context.SaveFontSize(currentFontSize);
        }

        public void SelectBed(int bedNum) {
            int total = (context != null) ? context.TotalBeds : 30;
            if (bedNum < 1 || bedNum > total) return;
            if (txtNote == null) return;

            if (isDirty) {
                FlushSave();
                if (!string.IsNullOrEmpty(txtNote.Text) && txtNote.Text.Trim().Length >= 10) {
                    manager.SaveHistorySnapshot(currentBed, "บันทึกอัตโนมัติก่อนเปลี่ยนเตียง", txtNote.Text);
                }
            }

            currentBed = bedNum;
            BedColorHelper.BedTheme curTheme = BedColorHelper.GetTheme(currentBed);
            if (lblBedTitle != null) {
                lblBedTitle.Text = string.Format("🛏️ ข้อมูลผู้ป่วย เตียง {0:D2}", currentBed);
                lblBedTitle.ForeColor = curTheme.Primary;
            }

            isSuppressingEvents = true;
            txtNote.Text = BedNotesManager.NormalizeNewlines(manager.GetBedNote(currentBed));
            isSuppressingEvents = false;

            isDirty = false;
            if (lblAutoSave != null) {
                lblAutoSave.Text = "พร้อมใช้งาน (พิมพ์แล้วบันทึกอัตโนมัติทันที)";
                lblAutoSave.ForeColor = Color.FromArgb(71, 85, 105);
            }

            UpdateCharCount();
            RefreshTagBar();
            RefreshAllBedButtons();
            try {
                if (txtNote.CanFocus) {
                    txtNote.Focus();
                    txtNote.SelectionStart = txtNote.TextLength;
                    txtNote.SelectionLength = 0;
                }
            } catch {}
        }

        public void RefreshTagBar() {
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;
            foreach (BedTagDef def in BedTagCatalog.AllTags) {
                Button btn;
                if (!tagToggleButtons.TryGetValue(def.Id, out btn) || btn == null) continue;
                bool active = BedTagCatalog.HasTag(slot, currentBed, def.Id);
                if (active) {
                    btn.BackColor = def.BgColor;
                    btn.ForeColor = def.TextColor;
                    btn.FlatAppearance.BorderColor = def.BorderColor;
                    btn.FlatAppearance.BorderSize = 2;
                    btn.Text = "✓ " + def.DisplayLabel;
                } else {
                    btn.BackColor = Color.White;
                    btn.ForeColor = Color.FromArgb(100, 116, 139);
                    btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
                    btn.FlatAppearance.BorderSize = 1;
                    btn.Text = def.DisplayLabel;
                }
            }
        }

        public void RefreshAllBedButtons() {
            int total = (context != null) ? context.TotalBeds : 30;
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;
            if (flowBeds != null) flowBeds.SuspendLayout();
            try {
                DateTime now = DateTime.Now;
                for (int i = 1; i <= total; i++) {
                    if (i >= bedButtons.Length) break;
                    Button btn = bedButtons[i];
                    if (btn == null) continue;

                    bool hasData = manager.HasNote(i);
                    bool isSelected = (i == currentBed);
                    string compactTags = BedTagCatalog.GetCompactBadgeText(slot, i);
                    bool hasTags = !string.IsNullOrEmpty(compactTags);
                    BedColorHelper.BedTheme theme = BedColorHelper.GetTheme(i);

                    WardReminderItem urgent = null;
                    if (context != null && context.ReminderManager != null) {
                        urgent = context.ReminderManager.GetMostUrgentReminder(i);
                    }

                    if (urgent != null) {
                        TimeSpan diff = urgent.DueTime - now;
                        if (diff.TotalSeconds <= 0) {
                            if (isBlinkPhase) {
                                UiPerfHelper.ApplyBedButtonStyle(btn, Color.FromArgb(239, 68, 68), Color.White, Color.FromArgb(185, 28, 28), 2, FontBedBold8, string.Format("เตียง {0:D2}\n🚨 ถึงเวลา!", i));
                            } else {
                                UiPerfHelper.ApplyBedButtonStyle(btn, Color.FromArgb(254, 202, 202), Color.FromArgb(185, 28, 28), Color.FromArgb(239, 68, 68), 2, FontBedBold8, string.Format("เตียง {0:D2}\n⏱ ถึงเวลา!", i));
                            }
                        } else if (diff.TotalMinutes <= 15) {
                            int mins = (int)Math.Max(1, Math.Ceiling(diff.TotalMinutes));
                            Color bg = (mins <= 5 && isBlinkPhase) ? Color.FromArgb(254, 215, 170) : Color.FromArgb(254, 243, 199);
                            UiPerfHelper.ApplyBedButtonStyle(btn, bg, Color.FromArgb(180, 83, 9), Color.FromArgb(245, 158, 11), 2, FontBedBold8, string.Format("เตียง {0:D2}\n⚠️ อีก {1}น.", i, mins));
                        } else {
                            string timeLabel = string.Format("เตียง {0:D2}\n⏱ {1:D2}:{2:D2}", i, urgent.DueTime.Hour, urgent.DueTime.Minute);
                            if (isSelected) {
                                UiPerfHelper.ApplyBedButtonStyle(btn, theme.Primary, Color.White, theme.TextDark, 2, FontBedBold8, timeLabel);
                            } else {
                                UiPerfHelper.ApplyBedButtonStyle(btn, theme.SoftBg, theme.TextDark, theme.Border, 1, FontBedBold8, timeLabel);
                            }
                        }
                    } else {
                        string line2 = hasTags ? compactTags : (isSelected ? "● เลือก" : (hasData ? "● มีข้อมูล" : "(ว่าง)"));
                        if (isSelected) {
                            UiPerfHelper.ApplyBedButtonStyle(btn, theme.Primary, Color.White, theme.TextDark, 2, FontBedBold85, string.Format("เตียง {0:D2}\n{1}", i, line2));
                        } else if (hasData || hasTags) {
                            UiPerfHelper.ApplyBedButtonStyle(btn, theme.SoftBg, theme.TextDark, theme.Border, 1, FontBedBold8, string.Format("เตียง {0:D2}\n{1}", i, line2));
                        } else {
                            UiPerfHelper.ApplyBedButtonStyle(btn, Color.FromArgb(248, 250, 252), Color.FromArgb(148, 163, 184), theme.Border, 1, FontBedRegular8, string.Format("เตียง {0:D2}\n(ว่าง)", i));
                        }
                    }

                    if (bedToolTip != null) {
                        string fullTags = BedTagCatalog.GetFullTagLabels(slot, i);
                        string tagInfo = !string.IsNullOrEmpty(fullTags) ? "\n🏷️ สถานะ: " + fullTags : "";
                        string remInfo = (urgent != null)
                            ? string.Format("\n⏱ ตัวเตือนหัตถการ: {0} ({1})", urgent.Title, urgent.RemainingText)
                            : "";
                        string tipText = string.Format("เตียง {0:D2}: {1}{2}{3}\n(คีย์ลัดใน e-PHIS: พิมพ์ .b{0})",
                            i, manager.GetPreview(i), tagInfo, remInfo);
                        if (bedToolTip.GetToolTip(btn) != tipText) {
                            bedToolTip.SetToolTip(btn, tipText);
                        }
                    }
                }
            } finally {
                if (flowBeds != null) flowBeds.ResumeLayout(false);
            }

            UpdateNetworkStatusDisplay();
        }

        private void FilterBeds(string query) {
            string q = query.Trim().ToLower();
            int total = (context != null) ? context.TotalBeds : 30;
            int slot = (manager != null) ? manager.ActiveUserSlot : 0;
            if (flowBeds != null) flowBeds.SuspendLayout();
            try {
                for (int i = 1; i <= total; i++) {
                    if (i >= bedButtons.Length) break;
                    Button btn = bedButtons[i];
                    if (btn == null) continue;

                    bool visible;
                    if (string.IsNullOrEmpty(q)) {
                        visible = true;
                    } else {
                        string bedStr = "เตียง " + i;
                        string note = manager.GetBedNote(i).ToLower();
                        string tags = (BedTagCatalog.GetFullTagLabels(slot, i) + " " + string.Join(" ", BedTagCatalog.GetTags(slot, i).ToArray())).ToLower();
                        visible = (i.ToString() == q || bedStr.Contains(q) || note.Contains(q) || tags.Contains(q));
                    }
                    if (btn.Visible != visible) btn.Visible = visible;
                }
            } finally {
                if (flowBeds != null) flowBeds.ResumeLayout(true);
            }
        }

        private void TxtNote_TextChanged(object sender, EventArgs e) {
            if (isSuppressingEvents) return;

            if (txtNote.Text != null && txtNote.Text.Replace("\r\n", "").IndexOfAny(new char[] { '\r', '\n' }) >= 0) {
                int selStart = txtNote.SelectionStart;
                isSuppressingEvents = true;
                txtNote.Text = BedNotesManager.NormalizeNewlines(txtNote.Text);
                txtNote.SelectionStart = Math.Min(selStart, txtNote.Text.Length);
                isSuppressingEvents = false;
            }

            isDirty = true;
            autoSaveTimer.Stop();
            autoSaveTimer.Start();

            lblAutoSave.Text = "✏️ กำลังพิมพ์ (บันทึกอัตโนมัติใน 0.5 วินาที)...";
            lblAutoSave.ForeColor = Color.FromArgb(217, 119, 6);

            UpdateCharCount();
        }

        private void UpdateCharCount() {
            if (txtNote == null || lblCharCount == null) return;
            string text = txtNote.Text ?? string.Empty;
            int chars = text.Length;
            int lines = string.IsNullOrEmpty(text) ? 0 : text.Split(new char[] { '\n' }).Length;
            lblCharCount.Text = string.Format("{0} ตัวอักษร | {1} บรรทัด", chars, lines);
            RepositionNoteHeaderControls();
        }

        private void TxtNote_KeyDown(object sender, KeyEventArgs e) {
            if (e.Control && e.KeyCode == Keys.Enter) {
                PasteToActiveWindow();
                e.Handled = true;
                e.SuppressKeyPress = true;
            } else if (e.Control && e.KeyCode == Keys.V) {
                try {
                    if (Clipboard.ContainsText()) {
                        string clip = Clipboard.GetText();
                        if (clip != null && clip.Replace("\r\n", "").Contains("\n")) {
                            string norm = BedNotesManager.NormalizeNewlines(clip);
                            txtNote.SelectedText = norm;
                            e.Handled = true;
                            e.SuppressKeyPress = true;
                        }
                    }
                } catch {}
            }
        }

        public void FlushSave() {
            if (isDirty) {
                autoSaveTimer.Stop();
                manager.SaveBedNote(currentBed, txtNote.Text);
                isDirty = false;
                if (manager.IsSupabaseActive) {
                    lblAutoSave.Text = "💾 บันทึกลงเครื่องแล้ว... กำลังส่งขึ้น Cloud ☁️";
                    lblAutoSave.ForeColor = Color.FromArgb(37, 99, 235);
                } else {
                    lblAutoSave.Text = "💾 บันทึกอัตโนมัติแล้ว (" + DateTime.Now.ToString("HH:mm:ss") + " น.)";
                    lblAutoSave.ForeColor = Color.FromArgb(21, 128, 61);
                }
                RepositionNoteHeaderControls();
                RefreshAllBedButtons();
            }
        }

        private void AddQuickButton(FlowLayoutPanel pnl, string title, string snippet) {
            Button btn = new Button();
            btn.Text = title;
            btn.Font = new Font("Segoe UI", 8f);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(224, 242, 254);
            btn.Height = 25;
            btn.AutoSize = true;
            btn.Margin = new Padding(2, 1, 2, 1);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => InsertSnippetAtCursor(snippet);
            pnl.Controls.Add(btn);
        }

        private void AddQuickOrthoButton(FlowLayoutPanel pnl, string title, string shortcut, string fallbackSnippet) {
            Button btn = new Button();
            btn.Text = title;
            btn.Font = new Font("Segoe UI", 8.2f, FontStyle.Regular);
            btn.BackColor = Color.White;
            btn.ForeColor = Color.FromArgb(30, 41, 59);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(224, 242, 254);
            btn.Height = 25;
            btn.AutoSize = true;
            btn.Margin = new Padding(2, 1, 2, 1);
            btn.Cursor = Cursors.Hand;
            if (bedToolTip != null) {
                bedToolTip.SetToolTip(btn, string.Format("คลิกเพื่อดูตัวอย่าง/เลือกคัดลอกข้อวินิจฉัย {0} ({1})", title, shortcut));
            }
            btn.Click += (s, e) => {
                List<TemplateItem> tpls = context.GetTemplates();
                TemplateItem match = null;
                if (tpls != null) {
                    match = tpls.Find(t => t.Shortcut.Equals(shortcut, StringComparison.OrdinalIgnoreCase) || 
                                           (shortcut == ".ortho" && t.Shortcut.Equals(".cms", StringComparison.OrdinalIgnoreCase)));
                }
                string content = (match != null && !string.IsNullOrEmpty(match.Content)) ? match.Content : fallbackSnippet;
                string itemTitle = (match != null && !string.IsNullOrEmpty(match.Title)) ? match.Title : title;
                ShowQuickSnippetSelector(title, shortcut, itemTitle, content);
            };
            pnl.Controls.Add(btn);
        }

        private void ShowQuickSnippetSelector(string buttonTitle, string shortcut, string templateTitle, string rawContent) {
            using (QuickSnippetSelectorDialog dlg = new QuickSnippetSelectorDialog(buttonTitle, shortcut, templateTitle, rawContent, currentBed)) {
                if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.ResultTextToInsert)) {
                    InsertSnippetAtCursor(dlg.ResultTextToInsert);
                }
            }
        }

        private void ShowTemplatesDropdown(Button anchor) {
            ContextMenuStrip cms = new ContextMenuStrip();
            cms.Font = FontMenu95;
            cms.Closed += (s, e) => {
                var m = s as ContextMenuStrip;
                if (m != null && !this.IsDisposed && this.IsHandleCreated) {
                    this.BeginInvoke(new Action(() => { try { m.Dispose(); } catch {} }));
                }
            };
            List<TemplateItem> tpls = context.GetTemplates();

            Dictionary<string, List<TemplateItem>> groups = new Dictionary<string, List<TemplateItem>>();
            foreach (TemplateItem t in tpls) {
                string cat = string.IsNullOrEmpty(t.Category) ? "ทั่วไป" : t.Category;
                if (!groups.ContainsKey(cat)) {
                    groups[cat] = new List<TemplateItem>();
                }
                groups[cat].Add(t);
            }

            foreach (KeyValuePair<string, List<TemplateItem>> kvp in groups) {
                ToolStripMenuItem catMenu = new ToolStripMenuItem("📁 " + kvp.Key);
                foreach (TemplateItem item in kvp.Value) {
                    TemplateItem target = item;
                    ToolStripMenuItem subItem = new ToolStripMenuItem(string.Format("{0} ({1})", target.Title, target.Shortcut));
                    subItem.Click += (s, e) => InsertSnippetAtCursor(target.Content);
                    catMenu.DropDownItems.Add(subItem);
                }
                cms.Items.Add(catMenu);
            }

            cms.Show(anchor, new Point(0, anchor.Height));
        }

        private void ShowQuickRemindDropdown(Button anchor) {
            ContextMenuStrip cms = new ContextMenuStrip();
            cms.Font = FontMenu95;
            cms.Closed += (s, e) => {
                var m = s as ContextMenuStrip;
                if (m != null && !this.IsDisposed && this.IsHandleCreated) {
                    this.BeginInvoke(new Action(() => { try { m.Dispose(); } catch {} }));
                }
            };

            cms.Items.Add(string.Format("⏰ ตั้งเตือนด่วนสำหรับ 'เตียง {0}':", currentBed)).Enabled = false;
            cms.Items.Add("-");

            if (context.ReminderManager != null) {
                List<WardReminderItem> bedReminders = new List<WardReminderItem>();
                foreach (WardReminderItem it in context.ReminderManager.GetAll()) {
                    if (it.BedNum == currentBed && !it.IsCompleted) {
                        bedReminders.Add(it);
                    }
                }
                if (bedReminders.Count > 0) {
                    ToolStripMenuItem mnuExisting = new ToolStripMenuItem(string.Format("📝 รายการที่รอเตือนของเตียงนี้ ({0}) ▼", bedReminders.Count));
                    mnuExisting.Font = FontMenu95Bold;
                    foreach (WardReminderItem it in bedReminders) {
                        WardReminderItem closureItem = it;
                        string itemText = string.Format("✏️ {0} ({1:D2}:{2:D2} น. - {3})", 
                            closureItem.Title, closureItem.DueTime.Hour, closureItem.DueTime.Minute, closureItem.RemainingText);
                        mnuExisting.DropDownItems.Add(itemText, null, (s, e) => {
                            if (context.StickyReminderFormInstance != null) {
                                context.StickyReminderFormInstance.OpenEditDialog(closureItem);
                            }
                        });
                    }
                    cms.Items.Add(mnuExisting);
                    cms.Items.Add("-");
                }
            }

            cms.Items.Add("[+30 นาที] วัด V/S และประเมิน SOS ซ้ำ", null, (s, e) => {
                if (context.ReminderManager != null) {
                    context.ReminderManager.Add(currentBed, "วัด V/S และประเมิน SOS ซ้ำ", DateTime.Now.AddMinutes(30));
                    context.ShowNotification(string.Format("ตั้งเตือนเตียง {0}: วัด V/S และ SOS ซ้ำ (อีก 30 นาที)", currentBed));
                    context.ShowStickyReminders();
                }
            });

            cms.Items.Add("[+1 ชั่วโมง] โทรตามผล X-ray / Lab ด่วน", null, (s, e) => {
                if (context.ReminderManager != null) {
                    context.ReminderManager.Add(currentBed, "โทรตามผล X-ray / Lab ด่วน", DateTime.Now.AddMinutes(60));
                    context.ShowNotification(string.Format("ตั้งเตือนเตียง {0}: โทรตามผล X-ray / Lab (อีก 1 ชม.)", currentBed));
                    context.ShowStickyReminders();
                }
            });

            cms.Items.Add("[11:30 น.] เจาะ DTX ก่อนอาหาร", null, (s, e) => {
                DateTime now = DateTime.Now;
                DateTime target = new DateTime(now.Year, now.Month, now.Day, 11, 30, 0);
                if (target <= now) target = target.AddDays(1);
                if (context.ReminderManager != null) {
                    context.ReminderManager.Add(currentBed, "เจาะ DTX ก่อนอาหาร", target);
                    context.ShowNotification(string.Format("ตั้งเตือนเตียง {0}: เจาะ DTX ก่อนอาหาร (11:30 น.)", currentBed));
                    context.ShowStickyReminders();
                }
            });

            cms.Items.Add("[14:00 น.] เตรียมเปลี่ยนถุงน้ำเกลือ (IV)", null, (s, e) => {
                DateTime now = DateTime.Now;
                DateTime target = new DateTime(now.Year, now.Month, now.Day, 14, 0, 0);
                if (target <= now) target = target.AddDays(1);
                if (context.ReminderManager != null) {
                    context.ReminderManager.Add(currentBed, "เตรียมเปลี่ยนถุงน้ำเกลือ (IV)", target);
                    context.ShowNotification(string.Format("ตั้งเตือนเตียง {0}: เตรียมเปลี่ยนถุงน้ำเกลือ (IV) (14:00 น.)", currentBed));
                    context.ShowStickyReminders();
                }
            });

            cms.Items.Add("-");
            cms.Items.Add("➕ กำหนดเวลาและหัตถการเอง...", null, (s, e) => {
                if (context.StickyReminderFormInstance != null) {
                    context.StickyReminderFormInstance.OpenAddDialog(currentBed);
                }
            });
            cms.Items.Add("📌 เปิดดูแผ่นโน้ตเตือนค้างหน้าจอ (Sticky Pad)...", null, (s, e) => {
                context.ShowStickyReminders();
            });

            cms.Show(anchor, new Point(0, anchor.Height));
        }

        private void InsertSnippetAtCursor(string snippet) {
            if (string.IsNullOrEmpty(snippet)) return;
            snippet = BedNotesManager.NormalizeNewlines(snippet);
            int selStart = txtNote.SelectionStart;
            string curText = txtNote.Text;

            if (selStart > 0 && curText.Length > 0) {
                char prevChar = curText[selStart - 1];
                if (prevChar != '\n' && prevChar != ' ' && !snippet.StartsWith("\r\n") && !snippet.StartsWith(" ")) {
                    snippet = "\r\n" + snippet;
                }
            }

            txtNote.SelectedText = snippet;
            txtNote.Focus();

            int dotIndex = txtNote.Text.IndexOf("...", selStart);
            if (dotIndex >= 0) {
                txtNote.SelectionStart = dotIndex;
                txtNote.SelectionLength = 3;
            }
        }

        public void ReplaceNoteExternal(string text) {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            if (this.InvokeRequired) {
                try {
                    this.BeginInvoke(new Action(() => ReplaceNoteExternal(text)));
                } catch {}
                return;
            }
            string existing = txtNote.Text ?? "";
            if (!string.IsNullOrWhiteSpace(existing)) {
                manager.SaveHistorySnapshot(currentBed, "สำรองก่อนแทนที่ข้อมูลเตียง", existing);
            }
            txtNote.Text = BedNotesManager.NormalizeNewlines(text ?? "");
            txtNote.SelectionStart = txtNote.TextLength;
            txtNote.SelectionLength = 0;
            isDirty = true;
            FlushSave();
        }

        public void AppendSnippetExternal(string snippet, string historyReason = null) {
            if (this.IsDisposed || !this.IsHandleCreated || string.IsNullOrEmpty(snippet)) return;
            if (this.InvokeRequired) {
                try {
                    this.BeginInvoke(new Action(() => AppendSnippetExternal(snippet, historyReason)));
                } catch {}
                return;
            }
            string cleanSnippet = BedNotesManager.NormalizeNewlines(snippet).Trim();
            if (string.IsNullOrEmpty(cleanSnippet)) return;

            string existing = BedNotesManager.NormalizeNewlines(txtNote.Text ?? "");
            if (!string.IsNullOrWhiteSpace(existing)) {
                manager.SaveHistorySnapshot(currentBed, string.IsNullOrEmpty(historyReason) ? "สำรองก่อนแทรกข้อมูลต่อท้าย" : historyReason, existing);
            }

            string updated = string.IsNullOrWhiteSpace(existing)
                ? cleanSnippet
                : existing.TrimEnd() + "\r\n\r\n" + cleanSnippet;

            isSuppressingEvents = true;
            txtNote.Text = updated;
            isSuppressingEvents = false;

            txtNote.SelectionStart = txtNote.TextLength;
            txtNote.SelectionLength = 0;
            txtNote.ScrollToCaret();

            isDirty = true;
            UpdateCharCount();
            FlushSave();
        }

        public void ReloadBedFromManager(int bedNum) {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            if (this.InvokeRequired) {
                try {
                    this.BeginInvoke(new Action(() => ReloadBedFromManager(bedNum)));
                } catch {}
                return;
            }
            int total = (context != null) ? context.TotalBeds : 30;
            if (bedNum < 1 || bedNum > total) return;
            if (bedNum != currentBed) {
                SelectBed(bedNum);
                return;
            }
            isSuppressingEvents = true;
            txtNote.Text = BedNotesManager.NormalizeNewlines(manager.GetBedNote(currentBed));
            txtNote.SelectionStart = txtNote.TextLength;
            txtNote.SelectionLength = 0;
            isSuppressingEvents = false;
            isDirty = false;
            UpdateCharCount();
            RefreshAllBedButtons();
        }

        public void InsertSnippetExternal(string snippet) {
            AppendSnippetExternal(snippet, "สำรองก่อนแทรกข้อมูลต่อท้าย");
        }

        private void InsertDateTimeAtCursor() {
            DateTime now = DateTime.Now;
            int thaiYear = now.Year + 543;
            string dtStr = string.Format("{0:D2}/{1:D2}/{2} {3:D2}:{4:D2} น.", now.Day, now.Month, thaiYear, now.Hour, now.Minute);
            InsertSnippetAtCursor(dtStr);
        }

        private void ShowSwapBedDialog() {
            HandleBedDragDrop(currentBed, 0);
        }

        private void HandleBedDragDrop(int sourceBed, int targetBed) {
            FlushSave();
            using (BedSwapDialog dlg = new BedSwapDialog(sourceBed, manager, context, targetBed)) {
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    int resTarget = dlg.TargetBed;
                    bool isSwap = dlg.IsSwap;
                    SelectBed(resTarget);
                    lblAutoSave.Text = isSwap 
                        ? string.Format("🔄 สลับเตียง {0} ⮂ เตียง {1} เรียบร้อยแล้ว (สำรองประวัติแล้ว)", sourceBed, resTarget)
                        : string.Format("➡️ ย้ายข้อมูลมาที่เตียง {0} เรียบร้อยแล้ว (เตียงเดิมว่างลง)", resTarget);
                    lblAutoSave.ForeColor = Color.FromArgb(67, 56, 202);
                }
            }
        }

        private void ClearCurrentBed() {
            DialogResult dr = MessageBox.Show(
                string.Format("คุณต้องการล้างข้อมูลผู้ป่วยของ 'เตียง {0}' หรือไม่?\n\n💡 ระบบจะสำรองข้อมูลปัจจุบันไว้ใน 'ประวัติเตียงย้อนหลัง' อัตโนมัติ หากเผลอลบผิด สามารถเปิดกู้คืนได้ 100%", currentBed),
                "ยืนยันการล้างข้อมูลเตียง",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (dr == DialogResult.Yes) {
                isSuppressingEvents = true;
                txtNote.Text = "";
                isSuppressingEvents = false;
                manager.ClearBedNote(currentBed);
                isDirty = false;
                lblAutoSave.Text = "🗑️ ล้างข้อมูลเตียงนี้แล้ว (สำรองในประวัติย้อนหลังเรียบร้อย กดดูได้ตลอด)";
                lblAutoSave.ForeColor = Color.FromArgb(71, 85, 105);
                UpdateCharCount();
                RefreshAllBedButtons();
            }
        }

        private void PasteToActiveWindow() {
            FlushSave();
            string content = txtNote.Text;
            if (string.IsNullOrEmpty(content.Trim())) {
                MessageBox.Show("เตียงนี้ยังไม่มีข้อมูลบันทึก กรุณาพิมพ์ข้อความก่อนนำไปวาง", "เตียงว่าง", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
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

        private void Manager_OnBedChanged(int bedNum, string content) {
            if (this.IsDisposed || !this.IsHandleCreated) return;
            if (this.InvokeRequired) {
                try {
                    this.BeginInvoke(new Action(() => Manager_OnBedChanged(bedNum, content)));
                } catch {}
                return;
            }

            if (bedNum == currentBed) {
                if (!isDirty) {
                    isSuppressingEvents = true;
                    txtNote.Text = BedNotesManager.NormalizeNewlines(content);
                    isSuppressingEvents = false;
                    lblAutoSave.Text = "🔄 ซิงค์ข้อมูลล่าสุดจาก Cloud แล้ว (" + DateTime.Now.ToString("HH:mm:ss") + " น.)";
                    lblAutoSave.ForeColor = Color.FromArgb(13, 148, 136);
                    UpdateCharCount();
                } else {
                    lblAutoSave.Text = "⚠️ มีการแก้ไขเตียงนี้จากเครื่องอื่นในวอร์ด";
                    lblAutoSave.ForeColor = Color.Crimson;
                }
            }

            RefreshAllBedButtons();
        }

        public void ShowAndFocus(int targetBed = -1, bool moveCaretToEnd = false) {
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != this.Handle) {
                lastActiveWindow = fg;
            }

            int total = (context != null) ? context.TotalBeds : 30;
            if (targetBed >= 1 && targetBed <= total && targetBed != currentBed) {
                SelectBed(targetBed);
            } else {
                RefreshAllBedButtons();
            }

            this.Show();
            if (this.WindowState == FormWindowState.Minimized) {
                this.WindowState = FormWindowState.Normal;
            }
            this.BringToFront();
            this.Activate();
            txtNote.Focus();
            txtNote.SelectionStart = txtNote.TextLength;
            txtNote.SelectionLength = 0;
            if (moveCaretToEnd) {
                txtNote.ScrollToCaret();
            }

            UpdateBedButtonSizes();
            RepositionTopControls();
            RepositionBottomControls();
            RepositionNoteHeaderControls();
        }
    }
}
