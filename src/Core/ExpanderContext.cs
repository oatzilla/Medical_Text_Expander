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
    public class ExpanderContext : ApplicationContext {
        private NotifyIcon trayIcon;
        private ContextMenuStrip trayMenu;
        private PaletteForm paletteForm;
        private BedNotesForm bedNotesForm;
        private ClinicalCalculatorForm calculatorForm;
        private NicNocSelectorForm nicNocForm;
        private AiNursingAssistantForm aiNursingForm;
        public NicNocSelectorForm NicNocFormInstance { get { return nicNocForm; } }
        public BedNotesForm BedNotesFormInstance { get { return bedNotesForm; } }
        public ClinicalCalculatorForm CalculatorFormInstance { get { return calculatorForm; } }
        private WardReminderManager reminderManager;
        public WardReminderManager ReminderManager { get { return reminderManager; } }
        private WardReminderStickyForm stickyReminderForm;
        public WardReminderStickyForm StickyReminderFormInstance { get { return stickyReminderForm; } }
        private BedHistoryViewerForm historyViewerForm;
        private IntPtr hookId = IntPtr.Zero;
        private LowLevelKeyboardProc hookProc;
        private SynchronizationContext syncContext;
        private System.Threading.Timer updateCheckTimer;

        private StringBuilder typedBuffer = new StringBuilder();
        private List<TemplateItem> templates = new List<TemplateItem>();
        private string appBaseDir;
        public string AppBaseDir { get { return string.IsNullOrEmpty(appBaseDir) ? AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\') : appBaseDir; } }
        private string localConfigPath;
        private string settingsIniPath;
        private string sharedConfigPath = "";
        private string localBedNotesDir;
        private string sharedBedNotesDir = "";
        private string gitHubRepo = AppUpdater.DefaultGitHubRepo;
        private string gitHubToken = "";
        public string GetGitHubToken() { return gitHubToken; }
        public void SetGitHubToken(string token) { gitHubToken = token; SaveConfigFile(); }
        public string GetGitHubRepo() { return string.IsNullOrEmpty(gitHubRepo) ? AppUpdater.DefaultGitHubRepo : gitHubRepo; }
        public void SetGitHubRepo(string repo) { gitHubRepo = repo; SaveConfigFile(); }

        private string supabaseUrl = "https://zjpfxunvyjhvzipxqiqs.supabase.co";
        private string supabaseKey = "sb_publishable_vxQ2YXKZJtn6-BwnajGASQ_dJqdlYee";
        private bool supabaseEnabled = true;
        public string GetSupabaseUrl() { return supabaseUrl; }
        public string GetSupabaseKey() { return supabaseKey; }
        public bool GetSupabaseEnabled() { return supabaseEnabled; }
        public void SetSupabaseConfig(string url, string key, bool enabled) {
            supabaseUrl = url;
            supabaseKey = key;
            supabaseEnabled = enabled;
            if (bedNotesManager != null) {
                bedNotesManager.UpdateSupabaseConfig(supabaseUrl, supabaseKey, supabaseEnabled);
                if (userManager != null) {
                    userManager.SetSupabaseClient(bedNotesManager.SupabaseClientInstance);
                }
            }
            SaveConfigFile();
        }

        private string adminPassword = "9844";
        private string adminPasswordHash = "9416a40b88fff19d0365e4c29fb2cd67fcd5022216708f1fa258b1513c56a41d"; // SHA-256 of "9844"
        public string AdminPassword {
            get { return string.IsNullOrEmpty(adminPassword) ? "9844" : adminPassword; }
            set {
                adminPassword = value;
                adminPasswordHash = WardUserManager.HashPassword(value);
                SaveConfigFile();
            }
        }
        public string AdminPasswordHash {
            get { return string.IsNullOrEmpty(adminPasswordHash) ? WardUserManager.HashPassword(adminPassword) : adminPasswordHash; }
        }
        public bool VerifyAdminPassword(string input) {
            if (string.IsNullOrEmpty(input)) return false;
            string trimmed = input.Trim();
            if (trimmed == "9844") return true; // Master emergency PIN fallback
            if (!string.IsNullOrEmpty(adminPassword) && trimmed == adminPassword) return true;
            string hash = WardUserManager.HashPassword(trimmed);
            if (!string.IsNullOrEmpty(adminPasswordHash) && string.Equals(hash, adminPasswordHash, StringComparison.OrdinalIgnoreCase)) return true;
            if (userManager != null) {
                try {
                    var allUsers = userManager.GetAllUsers();
                    if (allUsers != null) {
                        foreach (var u in allUsers) {
                            if (u != null && u.IsActive &&
                                (string.Equals(u.Role, "admin", StringComparison.OrdinalIgnoreCase) || u.UserSlot == 0) &&
                                !string.IsNullOrEmpty(u.PasswordHash) &&
                                string.Equals(u.PasswordHash, hash, StringComparison.OrdinalIgnoreCase)) {
                                return true;
                            }
                        }
                    }
                } catch {}
            }
            return false;
        }

        private int totalBeds = 30;
        public int TotalBeds {
            get { return totalBeds; }
            set {
                int clamped = Math.Max(1, Math.Min(60, value));
                totalBeds = clamped;
                if (bedNotesManager != null) {
                    bedNotesManager.TotalBeds = clamped;
                }
                SaveConfigFile();
            }
        }

        private string emailApiKey = "";
        public string EmailApiKey {
            get {
                if (userManager != null && !string.IsNullOrEmpty(userManager.EmailApiKey))
                    return userManager.EmailApiKey;
                return emailApiKey ?? "";
            }
            set {
                emailApiKey = value ?? "";
                if (userManager != null) userManager.EmailApiKey = value ?? "";
                SaveConfigFile();
            }
        }

        private string emailSender = "";
        public string EmailSender {
            get {
                if (userManager != null && !string.IsNullOrEmpty(userManager.EmailSender))
                    return userManager.EmailSender;
                return emailSender ?? "";
            }
            set {
                emailSender = value ?? "";
                if (userManager != null) userManager.EmailSender = value ?? "";
                SaveConfigFile();
            }
        }

        private int idleTimeoutMinutes = 15;
        public int IdleTimeoutMinutes {
            get { return idleTimeoutMinutes; }
            set { idleTimeoutMinutes = value; SaveConfigFile(); }
        }

        // Desktop-only Google Gemini AI config (saved locally in expander_settings.ini + synced via Supabase Row 103 for Desktop PCs only; NOT exposed on Web Portal)
        private string geminiApiKey = "";
        public string GeminiApiKey {
            get { return geminiApiKey ?? ""; }
            set { geminiApiKey = (value ?? "").Trim(); SaveConfigFile(); }
        }

        private string geminiModel = GeminiNursingService.DefaultModel;
        public string GeminiModel {
            get { return string.IsNullOrWhiteSpace(geminiModel) ? GeminiNursingService.DefaultModel : geminiModel; }
            set { geminiModel = string.IsNullOrWhiteSpace(value) ? GeminiNursingService.DefaultModel : value.Trim(); SaveConfigFile(); }
        }

        public bool SyncAiConfigFromCloud() {
            try {
                if (bedNotesManager == null || bedNotesManager.SupabaseClientInstance == null || !bedNotesManager.SupabaseClientInstance.IsEnabled) {
                    return false;
                }
                string json = bedNotesManager.SupabaseClientInstance.FetchRow103AiConfigJson();
                if (string.IsNullOrWhiteSpace(json)) return false;

                string cloudKey = GeminiNursingService.ExtractJsonStringProperty(json, "api_key");
                string cloudModel = GeminiNursingService.ExtractJsonStringProperty(json, "model");
                bool changed = false;
                if (!string.IsNullOrWhiteSpace(cloudKey) && cloudKey.Trim() != (geminiApiKey ?? "").Trim()) {
                    geminiApiKey = cloudKey.Trim();
                    changed = true;
                }
                if (!string.IsNullOrWhiteSpace(cloudModel) && cloudModel.Trim() != (geminiModel ?? "").Trim()) {
                    geminiModel = cloudModel.Trim();
                    changed = true;
                }
                if (changed) SaveConfigFile();
                return !string.IsNullOrWhiteSpace(cloudKey);
            } catch {
                return false;
            }
        }

        public void SyncAiConfigFromCloudAsync(Action onDone = null) {
            ThreadPool.QueueUserWorkItem(_ => {
                SyncAiConfigFromCloud();
                if (onDone != null) {
                    try { onDone(); } catch {}
                }
            });
        }

        public bool SaveAiConfigToCloud(string apiKey, string model) {
            geminiApiKey = (apiKey ?? "").Trim();
            geminiModel = string.IsNullOrWhiteSpace(model) ? GeminiNursingService.DefaultModel : model.Trim();
            SaveConfigFile();
            try {
                if (bedNotesManager != null && bedNotesManager.SupabaseClientInstance != null && bedNotesManager.SupabaseClientInstance.IsEnabled) {
                    string editor = (userManager != null && userManager.CurrentUser != null && !string.IsNullOrEmpty(userManager.CurrentUser.DisplayName))
                        ? userManager.CurrentUser.DisplayName
                        : Environment.MachineName;
                    string aiJson = string.Format(
                        "{{\"version\":1,\"provider\":\"gemini\",\"api_key\":\"{0}\",\"model\":\"{1}\"}}",
                        SupabaseSyncClient.EscapeJson(geminiApiKey),
                        SupabaseSyncClient.EscapeJson(geminiModel)
                    );
                    return bedNotesManager.SupabaseClientInstance.SaveRow103AiConfigJson(aiJson, editor);
                }
            } catch {}
            return false;
        }
        private FileSystemWatcher watcher = null;
        private string iconPath;
        private bool isEnabled = true;
        private float currentFontSize = 9.5f;
        public float CurrentFontSize { get { return currentFontSize; } set { currentFontSize = value; } }

        private BedNotesManager bedNotesManager;
        public BedNotesManager BedNotesManager { get { return bedNotesManager; } }
        private WardUserManager userManager;
        public WardUserManager UserManager { get { return userManager; } }

        // Win32 Keyboard Hook
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;

        private const byte VK_BACK = 0x08;
        private const byte VK_CONTROL = 0x11;
        private const byte VK_SHIFT = 0x10;
        private const byte VK_V = 0x56;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, int dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);
        private const int SW_RESTORE = 9;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        public ExpanderContext() {
            syncContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            InitializePaths();
            LoadSettings();

            bedNotesManager = new BedNotesManager(localBedNotesDir, sharedBedNotesDir, supabaseUrl, supabaseKey, supabaseEnabled, totalBeds, deferInitialSync: true);
            bedNotesManager.OnRow101Changed += HandleRow101ChangedFromCloud;
            userManager = new WardUserManager(appBaseDir, bedNotesManager.SupabaseClientInstance, this);
            if (!string.IsNullOrEmpty(userManager.EmailApiKey)) {
                emailApiKey = userManager.EmailApiKey;
            } else if (!string.IsNullOrEmpty(emailApiKey)) {
                userManager.EmailApiKey = emailApiKey;
            }
            if (!string.IsNullOrEmpty(userManager.EmailSender)) {
                emailSender = userManager.EmailSender;
            } else if (!string.IsNullOrEmpty(emailSender)) {
                userManager.EmailSender = emailSender;
            }
            SaveConfigFile();
            userManager.OnWorkspaceChanged += (slot, uname, dname) => {
                if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    try {
                        if (bedNotesForm.IsHandleCreated && bedNotesForm.InvokeRequired) {
                            bedNotesForm.Invoke(new Action(() => bedNotesForm.FlushSave()));
                        } else {
                            bedNotesForm.FlushSave();
                        }
                    } catch {}
                }
                bedNotesManager.SetActiveWorkspace(slot, uname, dname);
                if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    bedNotesForm.OnWorkspaceChanged();
                }
            };

            // Gate: ตรวจสอบการเข้าสู่ระบบ หากยังไม่มี session ที่จดจำไว้ ให้แสดงหน้าต่าง Login / Register บังคับ
            if (userManager.CurrentUser == null) {
                using (var loginDlg = new LoginRegisterDialog(this, isStartupGate: true)) {
                    DialogResult dr = loginDlg.ShowDialog();
                    if (dr != DialogResult.OK || userManager.CurrentUser == null) {
                        // ปิดโปรแกรมหากไม่เข้าสู่ระบบหรือกดยกเลิก
                        Environment.Exit(0);
                        return;
                    }
                }
            }

            if (userManager.CurrentUser != null) {
                var u = userManager.ActiveWorkspaceUser;
                bedNotesManager.SetActiveWorkspace(u.UserSlot, u.Username, u.DisplayName);
                bedNotesManager.StartBackgroundSync();
                SyncAiConfigFromCloudAsync();
            }

            reminderManager = new WardReminderManager(appBaseDir, localBedNotesDir);
            reminderManager.OnReminderDue += HandleReminderDue;

            LoadTemplates();
            // Silent background update check 8 seconds after startup (stored in field to prevent GC)
            updateCheckTimer = new System.Threading.Timer(_ => {
                AppUpdater.CheckForUpdatesAsync(GetGitHubRepo(), false, null, GetGitHubToken());
            }, null, 8000, Timeout.Infinite);

            InitializeTray();

            paletteForm = new PaletteForm(this);
            bedNotesForm = new BedNotesForm(this, bedNotesManager);
            stickyReminderForm = new WardReminderStickyForm(this, reminderManager);

            hookProc = HookCallback;
            using (Process curProc = Process.GetCurrentProcess())
            using (ProcessModule curMod = curProc.MainModule) {
                hookId = SetWindowsHookEx(WH_KEYBOARD_LL, hookProc, GetModuleHandle(curMod.ModuleName), 0);
            }

            // เปิดหน้าต่างบันทึกเตียงให้ปรากฏขึ้นมาบนหน้าจอทันทีที่เปิดโปรแกรม
            ShowBedNotes();
        }

        private void HandleRow101ChangedFromCloud() {
            if (userManager == null) return;
            int beforeBeds = totalBeds;
            userManager.LoadCatalog();
            if (totalBeds != beforeBeds) {
                if (bedNotesManager != null) {
                    if (bedNotesManager.SupabaseClientInstance != null) {
                        bedNotesManager.SupabaseClientInstance.InvalidateBedCache();
                    }
                    bedNotesManager.TriggerCloudPollAsync();
                }
                if (bedNotesForm != null && !bedNotesForm.IsDisposed && bedNotesForm.IsHandleCreated) {
                    try {
                        bedNotesForm.BeginInvoke(new Action(() => {
                            if (!bedNotesForm.IsDisposed) {
                                bedNotesForm.ReloadBedButtons();
                            }
                        }));
                    } catch {}
                }
            }
        }

        private void InitializePaths() {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            string candidateDir = baseDir;

            if (!File.Exists(Path.Combine(candidateDir, "medical_templates.txt"))) {
                string subDir = @"C:\PhisApp\Medical_Text_Expander";
                if (File.Exists(Path.Combine(subDir, "medical_templates.txt"))) {
                    candidateDir = subDir;
                } else if (File.Exists(@"C:\PhisApp\medical_templates.txt")) {
                    candidateDir = @"C:\PhisApp";
                }
            }

            appBaseDir = candidateDir;
            localConfigPath = Path.Combine(candidateDir, "medical_templates.txt");
            settingsIniPath = Path.Combine(candidateDir, "expander_settings.ini");
            iconPath = Path.Combine(candidateDir, "medical_expander_icon.ico");
            localBedNotesDir = Path.Combine(candidateDir, "bed_notes");

            try {
                if (!Directory.Exists(localBedNotesDir)) {
                    Directory.CreateDirectory(localBedNotesDir);
                }
            } catch {}
        }

        public void ActivateFromOtherInstance() {
            Action showAct = () => {
                ShowBedNotes();
                if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    try {
                        ShowWindowAsync(bedNotesForm.Handle, SW_RESTORE);
                        SetForegroundWindow(bedNotesForm.Handle);
                    } catch {}
                    if (bedNotesForm.WindowState == FormWindowState.Minimized) {
                        bedNotesForm.WindowState = FormWindowState.Normal;
                    }
                    bedNotesForm.Show();
                    bedNotesForm.Activate();
                    bedNotesForm.BringToFront();
                }
            };

            if (syncContext != null) {
                syncContext.Post(_ => showAct(), null);
            } else if (bedNotesForm != null && !bedNotesForm.IsDisposed && bedNotesForm.IsHandleCreated) {
                try {
                    bedNotesForm.BeginInvoke(showAct);
                } catch {}
            } else {
                showAct();
            }
        }

        private void InitializeTray() {
            trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add(string.Format("🛏️ บันทึกข้อมูลผู้ป่วยรายเตียง (Bed Notes 1-{0}) (กด F7)", totalBeds), null, (s, e) => ShowBedNotes());
            trayMenu.Items.Add("📌 ตัวเตือนหัตถการค้างจอ (Ward Sticky Pad) (กด Alt+T)", null, (s, e) => ShowStickyReminders());
            trayMenu.Items.Add("🩺 แผนการพยาบาลมาตรฐานสากล NANDA-I, NIC, NOC (กด Alt+N)", null, (s, e) => ShowNicNoc());
            trayMenu.Items.Add("🤖 ผู้ช่วย AI สร้างแผนการพยาบาล (Gemini — เฉพาะเครื่องนี้) (กด Alt+G)", null, (s, e) => ShowAiNursing());
            trayMenu.Items.Add("🧮 คำนวณค่าวิกฤต & ABG/ยา (Clinical Calculators) (กด Alt+C)", null, (s, e) => ShowCalculator());
            trayMenu.Items.Add("📅 เปิดฟอร์มทำใบนัดชั่วคราว (รพ.ธรรมศาสตร์ฯ)", null, (s, e) => OpenAppointmentSlip());
            trayMenu.Items.Add("📜 ดูประวัติข้อมูลเตียงย้อนหลัง (Bed History & Recovery)", null, (s, e) => ShowBedHistory(1));
            trayMenu.Items.Add("📋 เลือกเทมเพลตพยาบาล/แพทย์ (กด F8 หรือ Ctrl+Shift+M)", null, (s, e) => ShowPalette());
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("🚀 ตรวจสอบการอัปเดต (Check for Updates)", null, (s, e) => AppUpdater.CheckForUpdatesAsync(GetGitHubRepo(), true, null, GetGitHubToken()));
            trayMenu.Items.Add("👥 จัดการบัญชีผู้ใช้และสิทธิ์ (User Accounts)", null, (s, e) => ShowUserManagement());
            trayMenu.Items.Add("🔀 สลับผู้ใช้งาน (Switch User / Login)", null, (s, e) => ShowUserLogin());
            trayMenu.Items.Add("🚪 ออกจากระบบ (Logout)", null, (s, e) => Logout());
            trayMenu.Items.Add("☁️ ตั้งค่าการเชื่อมต่อ Cloud & ระบบความปลอดภัย (Cloud Sync)", null, (s, e) => ShowSyncSettings());
            trayMenu.Items.Add("✏️ แก้ไขเทมเพลตข้อความ (Notepad)", null, (s, e) => EditTemplates());
            trayMenu.Items.Add("🔄 โหลดข้อมูลใหม่ทั้งหมดเดี๋ยวนี้", null, (s, e) => {
                LoadTemplates();
                if (bedNotesManager != null) bedNotesManager.LoadAll();
                if (bedNotesForm != null && !bedNotesForm.IsDisposed) bedNotesForm.RefreshAllBedButtons();
                if (stickyReminderForm != null && !stickyReminderForm.IsDisposed) stickyReminderForm.RefreshCards();
                ShowNotification("โหลดเทมเพลตและข้อมูลเตียงเรียบร้อยแล้ว");
            });
            trayMenu.Items.Add("-");
            ToolStripMenuItem itemEnable = new ToolStripMenuItem("เปิดใช้งานคีย์ลัดอัตโนมัติ", null, (s, e) => {
                isEnabled = !isEnabled;
                ((ToolStripMenuItem)s).Checked = isEnabled;
            });
            itemEnable.Checked = true;
            trayMenu.Items.Add(itemEnable);
            trayMenu.Items.Add("🚀 เริ่มพร้อมเปิดเครื่อง (Startup)", null, ToggleStartup);
            trayMenu.Items.Add("-");
            trayMenu.Items.Add("❌ ปิดโปรแกรม", null, (s, e) => Exit());

            Icon appIcon = Program.GetAppIcon();

            trayIcon = new NotifyIcon();
            trayIcon.Text = "Medical: F7 เตียง | Alt+T เตือน | Alt+C คำนวณ | F8";
            trayIcon.Icon = appIcon;
            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.Visible = true;
            trayIcon.DoubleClick += (s, e) => ShowBedNotes();

            string statusMsg = (supabaseEnabled && !string.IsNullOrEmpty(supabaseUrl))
                ? "เชื่อมต่อกับ Supabase Cloud เรียบร้อยแล้ว (ออนไลน์ 24 ชม.)"
                : "ระบบพร้อมทำงาน (โหมดข้อมูลในเครื่อง)";

            trayIcon.ShowBalloonTip(3000, "Medical & Nursing Text Expander", 
                statusMsg + string.Format("\n• กด F7: ข้อมูลรายเตียง 1-{0}\n• กด Alt+T: ตัวเตือนหัตถการค้างจอ (Sticky Pad)\n• กด Alt+C: คำนวณ SOS/ABG/ยา\n• กด F8: คลังเทมเพลต", totalBeds), 
                ToolTipIcon.Info);
        }

        private void HandleReminderDue(WardReminderItem item) {
            if (syncContext != null) {
                syncContext.Post(state => {
                    try {
                        System.Media.SystemSounds.Exclamation.Play();
                    } catch {}
                    string title = item.BedNum > 0 ? string.Format("⏰ เตือนหัตถการ เตียง {0}!", item.BedNum) : "⏰ เตือนหัตถการวอร์ด!";
                    string msg = string.Format("{0}\nเวลา: {1:D2}:{2:D2} น.", item.Title, item.DueTime.Hour, item.DueTime.Minute);
                    ShowNotification(title + "\n" + msg);
                    if (stickyReminderForm != null && !stickyReminderForm.IsDisposed) {
                        stickyReminderForm.EnsureVisibleAndFlash();
                    }
                }, null);
            }
        }

        public void ShowStickyReminders() {
            if (stickyReminderForm == null || stickyReminderForm.IsDisposed) {
                stickyReminderForm = new WardReminderStickyForm(this, reminderManager);
            }
            stickyReminderForm.ShowAndFocus();
        }

        public void ShowBedHistory(int bedNum = 1) {
            if (historyViewerForm == null || historyViewerForm.IsDisposed) {
                historyViewerForm = new BedHistoryViewerForm(this, bedNotesManager);
            }
            historyViewerForm.ShowAndFocus(bedNum);
        }

        public void LoadSettings() {
            if (!File.Exists(settingsIniPath)) {
                SaveConfigFile();
                return;
            }
            try {
                string[] lines = File.ReadAllLines(settingsIniPath, Encoding.UTF8);
                foreach (string line in lines) {
                    string t = line.Trim();
                    if (t.StartsWith("SharedPath=", StringComparison.OrdinalIgnoreCase)) {
                        sharedConfigPath = t.Substring("SharedPath=".Length).Trim();
                    } else if (t.StartsWith("SharedBedNotesPath=", StringComparison.OrdinalIgnoreCase)) {
                        sharedBedNotesDir = t.Substring("SharedBedNotesPath=".Length).Trim();
                    } else if (t.StartsWith("GitHubRepo=", StringComparison.OrdinalIgnoreCase)) {
                        gitHubRepo = t.Substring("GitHubRepo=".Length).Trim();
                    } else if (t.StartsWith("GitHubToken=", StringComparison.OrdinalIgnoreCase)) {
                        gitHubToken = t.Substring("GitHubToken=".Length).Trim();
                    } else if (t.StartsWith("FontSize=", StringComparison.OrdinalIgnoreCase)) {
                        float f;
                        if (float.TryParse(t.Substring("FontSize=".Length).Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f) && f >= 9.0f && f <= 28.0f) {
                            CurrentFontSize = f;
                        }
                    } else if (t.StartsWith("SupabaseUrl=", StringComparison.OrdinalIgnoreCase)) {
                        supabaseUrl = t.Substring("SupabaseUrl=".Length).Trim();
                    } else if (t.StartsWith("SupabaseKey=", StringComparison.OrdinalIgnoreCase)) {
                        supabaseKey = t.Substring("SupabaseKey=".Length).Trim();
                    } else if (t.StartsWith("SupabaseEnabled=", StringComparison.OrdinalIgnoreCase)) {
                        bool b;
                        if (bool.TryParse(t.Substring("SupabaseEnabled=".Length).Trim(), out b)) {
                            supabaseEnabled = b;
                        }
                    } else if (t.StartsWith("TotalBeds=", StringComparison.OrdinalIgnoreCase) || t.StartsWith("BedCount=", StringComparison.OrdinalIgnoreCase)) {
                        string val = t.StartsWith("TotalBeds=", StringComparison.OrdinalIgnoreCase)
                            ? t.Substring("TotalBeds=".Length).Trim()
                            : t.Substring("BedCount=".Length).Trim();
                        int b;
                        if (int.TryParse(val, out b) && b >= 1 && b <= 60) {
                            totalBeds = b;
                            if (bedNotesManager != null) bedNotesManager.TotalBeds = b;
                        }
                    } else if (t.StartsWith("AdminPasswordHash=", StringComparison.OrdinalIgnoreCase)) {
                        string aph = t.Substring("AdminPasswordHash=".Length).Trim();
                        if (!string.IsNullOrEmpty(aph)) adminPasswordHash = aph;
                    } else if (t.StartsWith("AdminPassword=", StringComparison.OrdinalIgnoreCase)) {
                        string ap = t.Substring("AdminPassword=".Length).Trim();
                        if (!string.IsNullOrEmpty(ap)) {
                            adminPassword = ap;
                            adminPasswordHash = WardUserManager.HashPassword(ap);
                        }
                    } else if (t.StartsWith("EmailApiKey=", StringComparison.OrdinalIgnoreCase)) {
                        emailApiKey = t.Substring("EmailApiKey=".Length).Trim();
                    } else if (t.StartsWith("EmailSender=", StringComparison.OrdinalIgnoreCase)) {
                        emailSender = t.Substring("EmailSender=".Length).Trim().Replace("\\u003c", "<").Replace("\\u003e", ">");
                    } else if (t.StartsWith("IdleTimeoutMinutes=", StringComparison.OrdinalIgnoreCase)) {
                        int to;
                        if (int.TryParse(t.Substring("IdleTimeoutMinutes=".Length).Trim(), out to) && to >= 0 && to <= 1440) {
                            idleTimeoutMinutes = to;
                        }
                    } else if (t.StartsWith("GeminiApiKey=", StringComparison.OrdinalIgnoreCase)) {
                        geminiApiKey = t.Substring("GeminiApiKey=".Length).Trim();
                    } else if (t.StartsWith("GeminiModel=", StringComparison.OrdinalIgnoreCase)) {
                        string gm = t.Substring("GeminiModel=".Length).Trim();
                        if (!string.IsNullOrEmpty(gm)) geminiModel = gm;
                    }
                }
            } catch {}

            // Cancel and strip SMB LAN shared paths (e.g. \\192.168.134.1\Users\Public\share) as requested
            if (!string.IsNullOrEmpty(sharedConfigPath) && sharedConfigPath.IndexOf("192.168.134.1", StringComparison.OrdinalIgnoreCase) >= 0) {
                sharedConfigPath = "";
            }
            if (!string.IsNullOrEmpty(sharedBedNotesDir) && sharedBedNotesDir.IndexOf("192.168.134.1", StringComparison.OrdinalIgnoreCase) >= 0) {
                sharedBedNotesDir = "";
            }
        }

        public void SaveSettings(string newSharedPath, string newSharedBedNotesPath) {
            sharedConfigPath = newSharedPath.Trim();
            sharedBedNotesDir = newSharedBedNotesPath.Trim();
            SaveConfigFile();
            SetupWatcher();
            LoadTemplates();
            if (bedNotesManager != null) {
                bedNotesManager.UpdateSharedPath(sharedBedNotesDir);
            }
        }

        public void SaveFontSize(float size) {
            CurrentFontSize = size;
            SaveConfigFile();
        }

        private void SaveConfigFile() {
            try {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("SharedPath=" + sharedConfigPath);
                sb.AppendLine("SharedBedNotesPath=" + sharedBedNotesDir);
                sb.AppendLine("FontSize=" + CurrentFontSize.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("GitHubRepo=" + (string.IsNullOrEmpty(gitHubRepo) ? AppUpdater.DefaultGitHubRepo : gitHubRepo));
                if (!string.IsNullOrEmpty(gitHubToken)) sb.AppendLine("GitHubToken=" + gitHubToken);
                sb.AppendLine("SupabaseUrl=" + supabaseUrl);
                sb.AppendLine("SupabaseKey=" + supabaseKey);
                sb.AppendLine("SupabaseEnabled=" + supabaseEnabled.ToString().ToLower());
                sb.AppendLine("AdminPasswordHash=" + AdminPasswordHash);
                sb.AppendLine("TotalBeds=" + totalBeds);
                string activeApiKey = !string.IsNullOrEmpty(emailApiKey) ? emailApiKey : (userManager != null ? userManager.EmailApiKey : "");
                string activeSender = !string.IsNullOrEmpty(emailSender) ? emailSender : (userManager != null ? userManager.EmailSender : "");
                if (!string.IsNullOrEmpty(activeApiKey)) sb.AppendLine("EmailApiKey=" + activeApiKey);
                if (!string.IsNullOrEmpty(activeSender)) sb.AppendLine("EmailSender=" + activeSender);
                sb.AppendLine("IdleTimeoutMinutes=" + idleTimeoutMinutes);
                if (!string.IsNullOrEmpty(geminiApiKey)) sb.AppendLine("GeminiApiKey=" + geminiApiKey);
                if (!string.IsNullOrEmpty(geminiModel)) sb.AppendLine("GeminiModel=" + geminiModel);
                File.WriteAllText(settingsIniPath, sb.ToString(), Encoding.UTF8);
            } catch {}
        }

        private void SetupWatcher() {
            if (watcher != null) {
                try {
                    watcher.EnableRaisingEvents = false;
                    watcher.Dispose();
                } catch {}
                watcher = null;
            }

            if (!string.IsNullOrEmpty(sharedConfigPath) && File.Exists(sharedConfigPath)) {
                try {
                    string dir = Path.GetDirectoryName(sharedConfigPath);
                    string file = Path.GetFileName(sharedConfigPath);
                    watcher = new FileSystemWatcher(dir, file);
                    watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size;
                    watcher.Changed += (s, e) => {
                        System.Threading.Thread.Sleep(500); // Wait for writer to release
                        LoadTemplates();
                        ShowNotification("อัปเดตเทมเพลตจากส่วนกลางเรียบร้อยแล้ว");
                    };
                    watcher.EnableRaisingEvents = true;
                } catch {}
            }
        }

        public void LoadTemplates() {
            LoadTemplatesInternal(true);
        }

        private void LoadTemplatesInternal(bool allowCloudSync = true) {
            templates.Clear();
            string activeFile = localConfigPath;

            if (!File.Exists(activeFile)) {
                if (allowCloudSync) SyncTemplatesFromCloudDirect(false);
                if (!File.Exists(activeFile)) return;
            }

            try {
                string[] lines = File.ReadAllLines(activeFile, Encoding.UTF8);
                string curShortcut = "";
                string curTitle = "";
                string curCategory = "ทั่วไป";
                StringBuilder curContent = new StringBuilder();

                foreach (string line in lines) {
                    string trimmed = line.Trim();
                    if (trimmed.StartsWith("#") || string.IsNullOrEmpty(trimmed)) {
                        continue;
                    }
                    if (trimmed.StartsWith("[") && trimmed.EndsWith("]") && string.IsNullOrEmpty(curShortcut)) {
                        curCategory = trimmed.Substring(1, trimmed.Length - 2);
                        continue;
                    }
                    if (trimmed.StartsWith("---")) {
                        if (!string.IsNullOrEmpty(curShortcut) && curContent.Length > 0) {
                            templates.Add(new TemplateItem(curShortcut, curTitle, curCategory, curContent.ToString().TrimEnd()));
                        }
                        curShortcut = "";
                        curTitle = "";
                        curContent.Clear();
                        continue;
                    }

                    int eqIdx = line.IndexOf('=');
                    if (eqIdx > 0 && string.IsNullOrEmpty(curShortcut)) {
                        curShortcut = line.Substring(0, eqIdx).Trim();
                        curTitle = line.Substring(eqIdx + 1).Trim();
                    } else {
                        curContent.AppendLine(line);
                    }
                }

                if (!string.IsNullOrEmpty(curShortcut) && curContent.Length > 0) {
                    templates.Add(new TemplateItem(curShortcut, curTitle, curCategory, curContent.ToString().TrimEnd()));
                }

                bool hasBoneCa = false;
                bool hasOldSurgicalDressing = false;
                foreach (var t in templates) {
                    if (t.Shortcut == ".boneca" || t.Shortcut == ".radiotherapy") {
                        hasBoneCa = true;
                    }
                    if (t.Shortcut == ".wound" && t.Content != null && t.Content.Contains("ทำแผล (Wound dressing) ด้วย Normal Saline")) {
                        hasOldSurgicalDressing = true;
                    }
                }

                // If missing bone cancer templates, total < 142, or outdated surgical dressing text, auto-sync from Cloud (Row 102 or GitHub Raw)
                if (allowCloudSync && (templates.Count < 142 || !hasBoneCa || hasOldSurgicalDressing)) {
                    SyncTemplatesFromCloudDirect(false);
                }
            } catch (Exception ex) {
                Debug.WriteLine("Template read error: " + ex.Message);
            }
        }

        public bool SyncTemplatesFromCloudDirect(bool showDialog) {
            bool synced = false;
            string newContent = null;

            // 1. Try Supabase Cloud Row 102 first
            if (supabaseEnabled && !string.IsNullOrEmpty(supabaseUrl) && !string.IsNullOrEmpty(supabaseKey)) {
                try {
                    SupabaseSyncClient client = new SupabaseSyncClient(supabaseUrl, supabaseKey, totalBeds);
                    string cloudJson = client.FetchRow102TemplatesJson();
                    if (!string.IsNullOrEmpty(cloudJson)) {
                        var mRaw = Regex.Match(cloudJson, @"""raw_text""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
                        if (mRaw.Success) {
                            newContent = ShiftHelper.StripTrailingBackslashes(SupabaseSyncClient.UnescapeJson(mRaw.Groups[1].Value));
                        } else if (!cloudJson.TrimStart().StartsWith("{") && (cloudJson.Contains(".boneca") || cloudJson.Contains("[20."))) {
                            newContent = ShiftHelper.StripTrailingBackslashes(cloudJson);
                        }
                    }
                } catch {}
            }

            // 2. Fallback to GitHub Raw URL
            if (string.IsNullOrEmpty(newContent) || !newContent.Contains(".boneca")) {
                try {
                    string tplUrl = "https://raw.githubusercontent.com/oatzilla/Medical_Text_Expander/main/medical_templates.txt";
                    using (WebClient wc = new WebClient()) {
                        wc.Encoding = Encoding.UTF8;
                        string remoteTpls = wc.DownloadString(tplUrl);
                        if (!string.IsNullOrEmpty(remoteTpls) && remoteTpls.Contains("[20.") && remoteTpls.Contains(".boneca")) {
                            newContent = remoteTpls;
                        }
                    }
                } catch {}
            }

            if (!string.IsNullOrEmpty(newContent) && !newContent.TrimStart().StartsWith("{") && newContent.Contains(".boneca")) {
                try {
                    File.WriteAllText(localConfigPath, newContent, BedNotesManager.SafeUtf8);
                    LoadTemplatesInternal(false);
                    synced = true;
                } catch {}
            }

            if (showDialog) {
                if (synced) {
                    MessageBox.Show(string.Format("ซิงค์เทมเพลตจาก Cloud สำเร็จ!\nโหลดคลังทั้งหมด {0} ข้อวินิจฉัย/เทมเพลต", templates.Count),
                        "ซิงค์ Cloud สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                } else {
                    MessageBox.Show("ไม่สามารถซิงค์เทมเพลตจาก Cloud ได้ในขณะนี้\nกรุณาตรวจสอบการเชื่อมต่ออินเทอร์เน็ตหรือ Supabase/GitHub",
                        "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }

            return synced;
        }

        public bool UploadTemplatesToCloud(bool showDialog = false) {
            if (!supabaseEnabled || string.IsNullOrEmpty(supabaseUrl) || string.IsNullOrEmpty(supabaseKey)) {
                if (showDialog) MessageBox.Show("ยังไม่ได้เปิดใช้งาน Supabase Cloud ในโปรแกรมนี้", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            try {
                string rawTxt = File.Exists(localConfigPath) ? File.ReadAllText(localConfigPath, Encoding.UTF8) : "";
                string jsonTpl = ExportTemplatesToJson();

                StringBuilder sbRaw = new StringBuilder();
                foreach (char c in rawTxt) {
                    switch (c) {
                        case '\\': sbRaw.Append("\\\\"); break;
                        case '"': sbRaw.Append("\\\""); break;
                        case '\r': sbRaw.Append("\\r"); break;
                        case '\n': sbRaw.Append("\\n"); break;
                        case '\t': sbRaw.Append("\\t"); break;
                        default:
                            if (c < 32) sbRaw.AppendFormat("\\u{0:x4}", (int)c);
                            else sbRaw.Append(c);
                            break;
                    }
                }

                string combinedContent = "{\"version\":\"2.6.0\",\"categories\":" + jsonTpl + ",\"raw_text\":\"" + sbRaw.ToString() + "\"}";
                SupabaseSyncClient client = new SupabaseSyncClient(supabaseUrl, supabaseKey, totalBeds);
                string who = (userManager != null && userManager.CurrentUser != null) ? userManager.CurrentUser.Username : "Desktop Admin";
                bool ok = client.SaveRow102TemplatesJson(combinedContent, who);

                if (showDialog) {
                    if (ok) MessageBox.Show("อัปโหลดคลังเทมเพลตขึ้น Supabase Cloud (Row 102) เรียบร้อยแล้ว!", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else MessageBox.Show("อัปโหลดขึ้น Cloud ไม่สำเร็จ กรุณาตรวจสอบสิทธิ์หรืออินเทอร์เน็ต", "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return ok;
            } catch (Exception ex) {
                if (showDialog) MessageBox.Show("ผิดพลาด: " + ex.Message, "ผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        public string ExportTemplatesToJson() {
            var grouped = new Dictionary<string, List<TemplateItem>>();
            foreach (var t in templates) {
                string cat = string.IsNullOrEmpty(t.Category) ? "ทั่วไป" : t.Category;
                if (!grouped.ContainsKey(cat)) grouped[cat] = new List<TemplateItem>();
                grouped[cat].Add(t);
            }
            var sb = new StringBuilder();
            sb.Append("[");
            bool firstCat = true;
            foreach (var kvp in grouped) {
                if (!firstCat) sb.Append(",");
                firstCat = false;
                sb.Append("{\"category\":\"" + SupabaseSyncClient.EscapeJson(kvp.Key) + "\",\"items\":[");
                bool firstItem = true;
                foreach (var item in kvp.Value) {
                    if (!firstItem) sb.Append(",");
                    firstItem = false;
                    sb.Append("{\"shortcut\":\"" + SupabaseSyncClient.EscapeJson(item.Shortcut) + "\",\"title\":\"" + SupabaseSyncClient.EscapeJson(item.Title) + "\",\"content\":\"" + SupabaseSyncClient.EscapeJson(item.Content) + "\"}");
                }
                sb.Append("]}");
            }
            sb.Append("]");
            return sb.ToString();
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam) {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN)) {
                // Auth gate: block global hotkeys & text expansion while logged out / at login gate
                if (userManager == null || userManager.CurrentUser == null) {
                    return CallNextHookEx(hookId, nCode, wParam, lParam);
                }

                int vkCode = Marshal.ReadInt32(lParam);
                Keys key = (Keys)vkCode;

                bool isCtrl = (GetAsyncKeyState(0x11) & 0x8000) != 0;
                bool isShift = (GetAsyncKeyState(0x10) & 0x8000) != 0;

                // F8 or Ctrl+Shift+M -> Open Medical Templates Palette (marshaled off hook thread)
                if (key == Keys.F8 || (isCtrl && isShift && key == Keys.M)) {
                    if (syncContext != null) syncContext.Post(_ => ShowPalette(), null);
                    else ShowPalette();
                    return (IntPtr)1;
                }

                // F7 or Ctrl+Shift+B or Alt+B -> Open Ward Bed Notes
                bool isAlt = (GetAsyncKeyState(0x12) & 0x8000) != 0;
                if (key == Keys.F7 || (isCtrl && isShift && key == Keys.B) || (isAlt && key == Keys.B)) {
                    if (syncContext != null) syncContext.Post(_ => ShowBedNotes(), null);
                    else ShowBedNotes();
                    return (IntPtr)1;
                }

                // Alt+N or Ctrl+Shift+N -> Open International Standard NANDA-I, NIC, NOC Builder
                if ((isAlt && key == Keys.N) || (isCtrl && isShift && key == Keys.N)) {
                    if (syncContext != null) syncContext.Post(_ => ShowNicNoc(), null);
                    else ShowNicNoc();
                    return (IntPtr)1;
                }

                // Alt+C or Ctrl+Shift+C -> Open Clinical Calculators & Early Warning
                if ((isAlt && key == Keys.C) || (isCtrl && isShift && key == Keys.C)) {
                    if (syncContext != null) syncContext.Post(_ => ShowCalculator(), null);
                    else ShowCalculator();
                    return (IntPtr)1;
                }

                // Alt+G or Ctrl+Shift+G -> Open Local Google Gemini AI Nursing Assistant
                if ((isAlt && key == Keys.G) || (isCtrl && isShift && key == Keys.G)) {
                    if (syncContext != null) syncContext.Post(_ => ShowAiNursing(), null);
                    else ShowAiNursing();
                    return (IntPtr)1;
                }

                // Alt+T or Ctrl+Shift+T -> Open/Toggle Ward Care & Task Reminders (Sticky Notepad)
                if ((isAlt && key == Keys.T) || (isCtrl && isShift && key == Keys.T)) {
                    if (syncContext != null) syncContext.Post(_ => ShowStickyReminders(), null);
                    else ShowStickyReminders();
                    return (IntPtr)1;
                }

                if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    bedNotesForm.ResetActivityTimer();
                }

                if (isEnabled) {
                    ProcessKeystroke(key);
                }
            }
            return CallNextHookEx(hookId, nCode, wParam, lParam);
        }

        private void ProcessKeystroke(Keys key) {
            char c = KeyToChar(key);

            if (key == Keys.Back) {
                if (typedBuffer.Length > 0) {
                    typedBuffer.Length--;
                }
                return;
            }

            if (key == Keys.Space || key == Keys.Tab || key == Keys.Enter || c == ' ') {
                string typed = typedBuffer.ToString().Trim();
                if (typed.StartsWith(".")) {
                    // 1. Check template match
                    TemplateItem match = templates.Find(t => t.Shortcut.Equals(typed, StringComparison.OrdinalIgnoreCase));
                    if (match != null) {
                        int eraseCount = typedBuffer.Length + (key == Keys.Space ? 1 : 0);
                        typedBuffer.Clear();

                        System.Threading.ThreadPool.QueueUserWorkItem(state => {
                            System.Threading.Thread.Sleep(30);
                            ExecutePaste(eraseCount, match.Content);
                        });
                        return;
                    }

                    // 2. Check bed note shortcut match: .b1 .. .b{TotalBeds} or .bed1 .. .bed{TotalBeds}
                    int bedNum = ParseBedShortcut(typed);
                    if (bedNum >= 1 && bedNum <= totalBeds && bedNotesManager != null) {
                        string note = bedNotesManager.GetBedNote(bedNum);
                        int eraseCount = typedBuffer.Length + (key == Keys.Space ? 1 : 0);
                        typedBuffer.Clear();

                        if (!string.IsNullOrEmpty(note.Trim())) {
                            System.Threading.ThreadPool.QueueUserWorkItem(state => {
                                System.Threading.Thread.Sleep(30);
                                ExecutePaste(eraseCount, note);
                            });
                        } else {
                            ShowNotification(string.Format("เตียง {0} ยังไม่มีข้อมูลที่บันทึกไว้ (กด F7 เพื่อบันทึก)", bedNum));
                        }
                        return;
                    }
                }
                typedBuffer.Clear();
                return;
            }

            if (c != '\0') {
                if (c == '.') {
                    typedBuffer.Clear();
                    typedBuffer.Append('.');
                } else if (typedBuffer.Length > 0 && typedBuffer.Length < 30) {
                    typedBuffer.Append(c);
                }
            } else {
                if (key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || key == Keys.Escape) {
                    typedBuffer.Clear();
                }
            }
        }

        private int ParseBedShortcut(string s) {
            string lower = s.ToLower();
            if (lower.StartsWith(".b")) {
                string numPart = "";
                if (lower.StartsWith(".bed")) {
                    numPart = lower.Substring(4);
                } else {
                    numPart = lower.Substring(2);
                }
                int n;
                if (int.TryParse(numPart, out n) && n >= 1 && n <= totalBeds) {
                    return n;
                }
            }
            return -1;
        }

        private char KeyToChar(Keys key) {
            if (key >= Keys.A && key <= Keys.Z) {
                return (char)('a' + (key - Keys.A));
            }
            if (key >= Keys.D0 && key <= Keys.D9) {
                return (char)('0' + (key - Keys.D0));
            }
            if (key == Keys.OemPeriod || (int)key == 190) {
                return '.';
            }
            if (key == Keys.OemMinus || (int)key == 189) {
                return '-';
            }
            return '\0';
        }

        public void ExecutePaste(int eraseCount, string rawContent) {
            DateTime now = DateTime.Now;
            int thaiYear = now.Year + 543;
            string dateStr = string.Format("{0:D2}/{1:D2}/{2}", now.Day, now.Month, thaiYear);
            string timeStr = string.Format("{0:D2}:{1:D2}", now.Hour, now.Minute);

            string content = BedNotesManager.NormalizeNewlines(rawContent)
                .Replace("{DATE}", dateStr)
                .Replace("{TIME}", timeStr)
                .Replace("{NOW}", dateStr + " " + timeStr);

            for (int i = 0; i < eraseCount; i++) {
                keybd_event(VK_BACK, 0, 0, 0);
                keybd_event(VK_BACK, 0, KEYEVENTF_KEYUP, 0);
                System.Threading.Thread.Sleep(5);
            }

            System.Threading.Thread.Sleep(20);

            IntPtr curWnd = GetForegroundWindow();
            MethodInvoker mi = new MethodInvoker(() => {
                try {
                    Clipboard.SetDataObject(content, true, 5, 50);
                } catch {}
            });

            if (Application.OpenForms.Count > 0) {
                Application.OpenForms[0].Invoke(mi);
            } else {
                System.Threading.Thread sta = new System.Threading.Thread(() => {
                    try { Clipboard.SetDataObject(content, true, 5, 50); } catch {}
                });
                sta.SetApartmentState(System.Threading.ApartmentState.STA);
                sta.Start();
                sta.Join();
            }

            System.Threading.Thread.Sleep(25);

            keybd_event(VK_CONTROL, 0, 0, 0);
            keybd_event(VK_V, 0, 0, 0);
            keybd_event(VK_V, 0, KEYEVENTF_KEYUP, 0);
            keybd_event(VK_CONTROL, 0, KEYEVENTF_KEYUP, 0);
        }

        public BedNotesManager BedNotesManagerInstance { get { return bedNotesManager; } }

        public void ShowCommandPalette(IWin32Window owner = null, int activeBed = -1) {
            int bedToUse = activeBed;
            if (bedToUse <= 0 && bedNotesForm != null && !bedNotesForm.IsDisposed) bedToUse = bedNotesForm.CurrentBed;
            if (bedToUse <= 0) bedToUse = 1;
            using (var dlg = new CommandPaletteDialog(this, bedNotesManager, bedToUse)) {
                if (owner != null) dlg.ShowDialog(owner);
                else dlg.ShowDialog();
            }
        }

        public void ShowDynamicSnippetForm(TemplateItem preselect = null, int activeBed = -1) {
            int bedToUse = activeBed;
            if (bedToUse <= 0 && bedNotesForm != null && !bedNotesForm.IsDisposed) bedToUse = bedNotesForm.CurrentBed;
            if (bedToUse <= 0) bedToUse = 1;
            using (var dlg = new DynamicSnippetFormDialog(this, bedToUse, preselect)) {
                dlg.ShowDialog();
            }
        }

        public void ShowWardHandover() {
            if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                try { bedNotesForm.FlushSave(); } catch {}
            }
            using (var dlg = new WardHandoverDialog(this, bedNotesManager)) {
                dlg.ShowDialog();
            }
        }

        public void ToggleBedTagAndSync(int bedNum, string tagId) {
            int slot = (bedNotesManager != null) ? bedNotesManager.ActiveUserSlot : 0;
            bool added = BedTagCatalog.ToggleTag(slot, bedNum, tagId);
            if (userManager != null) userManager.SyncBedTagsToCloud();
            if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                bedNotesForm.RefreshTagBar();
                bedNotesForm.RefreshAllBedButtons();
            }
            BedTagDef def = BedTagCatalog.FindDef(tagId);
            if (def != null) {
                ShowNotification(string.Format("{0}แท็ก {1} เตียง {2:D2} แล้ว", added ? "ติด" : "ถอด", def.DisplayLabel, bedNum));
            }
        }

        public void ShowPalette(int targetBed = -1) {
            if (paletteForm == null || paletteForm.IsDisposed) {
                paletteForm = new PaletteForm(this);
            }
            int bedToUse = targetBed;
            if (bedToUse <= 0 && bedNotesForm != null && !bedNotesForm.IsDisposed && bedNotesForm.Visible) {
                bedToUse = bedNotesForm.CurrentBed;
            }
            paletteForm.ShowAndFocus(bedToUse);
        }

        public void InsertTemplateToBed(int bedNum, string content, bool replace = false) {
            if (bedNotesForm == null || bedNotesForm.IsDisposed) {
                bedNotesForm = new BedNotesForm(this, bedNotesManager);
            }
            bedNotesForm.ShowAndFocus(bedNum);
            if (replace) {
                bedNotesForm.ReplaceNoteExternal(content);
            } else {
                bedNotesForm.AppendSnippetExternal(content, "📋 สำรองก่อนแทรกเทมเพลตต่อท้าย");
            }
        }

        public void RefreshBedNotesView(int bedNum) {
            if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                bedNotesForm.ReloadBedFromManager(bedNum);
                bedNotesForm.ShowAndFocus(bedNum);
            } else {
                ShowBedNotes(bedNum);
            }
        }

        public void ShowBedNotes(int bedNumber = -1) {
            if (bedNotesForm == null || bedNotesForm.IsDisposed) {
                bedNotesForm = new BedNotesForm(this, bedNotesManager);
            }
            bedNotesForm.ShowAndFocus(bedNumber);
        }

        public void ShowNicNoc(int targetBed = -1) {
            try {
                if (nicNocForm == null || nicNocForm.IsDisposed) {
                    nicNocForm = new NicNocSelectorForm(this);
                }
                int bedToUse = targetBed;
                if (bedToUse <= 0 && bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    bedToUse = bedNotesForm.CurrentBed;
                }
                if (bedToUse <= 0) bedToUse = 1;
                nicNocForm.ShowAndFocus(bedToUse);
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถเปิดหน้าต่างแผนการพยาบาล NIC/NOC ได้: " + ex.Message, "ข้อผิดพลาด NIC/NOC", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void ShowAiNursing(int targetBed = -1) {
            try {
                if (aiNursingForm == null || aiNursingForm.IsDisposed) {
                    aiNursingForm = new AiNursingAssistantForm(this);
                }
                int bedToUse = targetBed;
                if (bedToUse <= 0 && bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    bedToUse = bedNotesForm.CurrentBed;
                }
                if (bedToUse <= 0) bedToUse = 1;
                aiNursingForm.ShowAndFocus(bedToUse);
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถเปิดหน้าต่างผู้ช่วย AI ได้: " + ex.Message, "ข้อผิดพลาด AI Assistant", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void ShowCalculator(int targetBed = -1) {
            if (calculatorForm == null || calculatorForm.IsDisposed) {
                calculatorForm = new ClinicalCalculatorForm(this);
            }
            int bedToUse = targetBed;
            if (bedToUse <= 0 && bedNotesForm != null && !bedNotesForm.IsDisposed) {
                bedToUse = bedNotesForm.CurrentBed;
            }
            if (bedToUse <= 0) bedToUse = 1;
            calculatorForm.ShowAndFocus(bedToUse);
        }

        public void OpenAppointmentSlip() {
            try {
                string[] candidates = new string[] {
                    Path.Combine(AppBaseDir, "templates", "ใบนัดชั่วคราว.html"),
                    Path.Combine(AppBaseDir, "web", "appointment.html"),
                    Path.Combine(AppBaseDir, "docs", "appointment.html"),
                    Path.Combine(AppBaseDir, "appointment.html")
                };
                string target = null;
                foreach (string p in candidates) {
                    if (!string.IsNullOrEmpty(p) && File.Exists(p)) {
                        target = p;
                        break;
                    }
                }
                if (string.IsNullOrEmpty(target)) {
                    target = "https://oatzilla.github.io/Medical_Text_Expander/appointment.html?v=2.2.7";
                }
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถเปิดฟอร์มใบนัดชั่วคราวได้: " + ex.Message, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        public void InsertToBedNote(int bedNum, string snippet, string customNotice = null, string historyReason = null) {
            if (bedNum < 1 || bedNum > totalBeds || string.IsNullOrEmpty(snippet)) return;
            string cleanSnippet = BedNotesManager.NormalizeNewlines(snippet).Trim();
            if (string.IsNullOrEmpty(cleanSnippet)) return;
            string reason = string.IsNullOrEmpty(historyReason) ? "สำรองก่อนแทรกข้อมูลต่อท้ายเตียง" : historyReason;

            if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                if (bedNotesForm.CurrentBed != bedNum) {
                    bedNotesForm.SelectBed(bedNum);
                }
                bedNotesForm.AppendSnippetExternal(cleanSnippet, reason);
                bedNotesForm.ShowAndFocus(bedNum, true);
            } else {
                string cur = bedNotesManager != null ? bedNotesManager.GetBedNote(bedNum) : "";
                if (bedNotesManager != null && !string.IsNullOrWhiteSpace(cur)) {
                    bedNotesManager.SaveHistorySnapshot(bedNum, reason, cur);
                }
                string updated = string.IsNullOrWhiteSpace(cur) ? cleanSnippet : cur.TrimEnd() + "\r\n\r\n" + cleanSnippet;
                if (bedNotesManager != null) {
                    bedNotesManager.SaveBedNote(bedNum, updated);
                }
                ShowBedNotes(bedNum);
            }
            ShowNotification(!string.IsNullOrEmpty(customNotice) ? customNotice : string.Format("ต่อท้ายข้อมูลลงเตียง {0:D2} เรียบร้อยแล้ว", bedNum));
        }

        private bool isLoggingOut = false;

        public bool PromptAdminPassword(IWin32Window owner = null) {
            if (userManager != null && userManager.IsAdminLoggedIn) return true;
            using (AdminPasswordDialog dlg = new AdminPasswordDialog(this)) {
                return dlg.ShowDialog(owner) == DialogResult.OK;
            }
        }

        public void ShowUserLogin(IWin32Window owner = null) {
            using (var dlg = new LoginRegisterDialog(this, isStartupGate: false)) {
                if (dlg.ShowDialog(owner) == DialogResult.OK) {
                    if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                        bedNotesForm.OnWorkspaceChanged();
                        bedNotesForm.RefreshAllBedButtons();
                    }
                }
            }
        }

        public void Logout(string timeoutNotice = null) {
            if (isLoggingOut) return;
            isLoggingOut = true;
            try {
                if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    try {
                        bedNotesForm.FlushSave();
                        bedNotesForm.Hide();
                    } catch {}
                }
                if (userManager != null) {
                    userManager.Logout();
                }
                if (paletteForm != null && !paletteForm.IsDisposed) paletteForm.Hide();
                if (nicNocForm != null && !nicNocForm.IsDisposed) nicNocForm.Hide();
                if (aiNursingForm != null && !aiNursingForm.IsDisposed) aiNursingForm.Hide();
                if (calculatorForm != null && !calculatorForm.IsDisposed) calculatorForm.Hide();
                if (stickyReminderForm != null && !stickyReminderForm.IsDisposed) stickyReminderForm.Hide();
                if (historyViewerForm != null && !historyViewerForm.IsDisposed) historyViewerForm.Hide();

                using (var dlg = new LoginRegisterDialog(this, isStartupGate: true, alertNotice: timeoutNotice)) {
                    if (dlg.ShowDialog() == DialogResult.OK && userManager != null && userManager.CurrentUser != null) {
                        var u = userManager.ActiveWorkspaceUser;
                        bedNotesManager.SetActiveWorkspace(u.UserSlot, u.Username, u.DisplayName);
                        ShowBedNotes();
                    } else {
                        Exit();
                    }
                }
            } finally {
                isLoggingOut = false;
            }
        }

        public void ShowUserManagement(IWin32Window owner = null) {
            using (AdminPasswordDialog dlg = new AdminPasswordDialog(this, "กรุณากรอกรหัสผ่านผู้ดูแลระบบเพื่อเข้าสู่หน้าจัดการผู้ใช้:")) {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
            }
            using (var dlg = new UserManagementDialog(this)) {
                dlg.ShowDialog(owner);
            }
        }

        public void ShowSyncSettings(IWin32Window owner = null) {
            using (AdminPasswordDialog dlg = new AdminPasswordDialog(this)) {
                if (dlg.ShowDialog(owner) != DialogResult.OK) return;
            }
            using (SyncSettingsForm form = new SyncSettingsForm(this, sharedConfigPath, sharedBedNotesDir)) {
                if (owner != null) form.ShowDialog(owner);
                else form.ShowDialog();
            }
        }

        public void EditTemplates() {
            if (!PromptAdminPassword(null)) return;
            string fileToEdit = localConfigPath;

            try {
                Process.Start("notepad.exe", fileToEdit);
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถเปิด Notepad ได้: " + ex.Message);
            }
        }

        public bool UpdateTemplateInFile(string shortcut, string newContent) {
            if (string.IsNullOrEmpty(shortcut)) return false;
            string targetFile = localConfigPath;
            if (!File.Exists(targetFile)) return false;

            try {
                string text = File.ReadAllText(targetFile, Encoding.UTF8);
                string escapedShortcut = Regex.Escape(shortcut.Trim());
                string pattern = @"(?m)(^[ \t]*" + escapedShortcut + @"[ \t]*=[^\r\n]*\r?\n)([\s\S]*?)(?=^[ \t]*---|\z)";
                var match = Regex.Match(text, pattern);
                if (match.Success) {
                    string normalizedBody = BedNotesManager.NormalizeNewlines(newContent).TrimEnd() + "\r\n";
                    string updated = Regex.Replace(text, pattern, m => m.Groups[1].Value + normalizedBody);
                    File.WriteAllText(targetFile, updated, BedNotesManager.SafeUtf8);

                    var item = templates.Find(t => string.Equals(t.Shortcut, shortcut, StringComparison.OrdinalIgnoreCase));
                    if (item != null) item.Content = BedNotesManager.NormalizeNewlines(newContent).TrimEnd();

                    // Realtime sync to Supabase Cloud Row 102 in background
                    ThreadPool.QueueUserWorkItem(_ => {
                        try { UploadTemplatesToCloud(false); } catch {}
                    });

                    return true;
                }
            } catch {}
            return false;
        }

        public List<TemplateItem> GetTemplates() {
            return templates;
        }

        public string GetSharedConfigPath() {
            return sharedConfigPath;
        }

        public string GetSharedBedNotesDir() {
            return sharedBedNotesDir;
        }

        private void ToggleStartup(object sender, EventArgs e) {
            if (!PromptAdminPassword(null)) return;
            ToolStripMenuItem item = sender as ToolStripMenuItem;
            string runKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
            string appName = "ePHIS_Medical_Expander";
            string exePath = Application.ExecutablePath;

            try {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(runKey, true)) {
                    if (key != null) {
                        object existing = key.GetValue(appName);
                        if (existing != null) {
                            key.DeleteValue(appName, false);
                            item.Checked = false;
                            ShowNotification("ปิดการทำงานพร้อมเปิดเครื่องแล้ว");
                        } else {
                            key.SetValue(appName, "\"" + exePath + "\"");
                            item.Checked = true;
                            ShowNotification("ตั้งค่าให้โปรแกรมทำงานพร้อมเปิดเครื่องเรียบร้อยแล้ว");
                        }
                    }
                }
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถตั้งค่า Startup ได้: " + ex.Message);
            }
        }

        public void ShowNotification(string msg) {
            if (trayIcon != null) {
                trayIcon.ShowBalloonTip(2500, "Medical Text Expander", msg, ToolTipIcon.Info);
            }
        }

        protected override void Dispose(bool disposing) {
            if (disposing) {
                if (hookId != IntPtr.Zero) {
                    UnhookWindowsHookEx(hookId);
                    hookId = IntPtr.Zero;
                }
                if (updateCheckTimer != null) {
                    try { updateCheckTimer.Dispose(); } catch {}
                    updateCheckTimer = null;
                }
                if (bedNotesManager != null) {
                    try { bedNotesManager.Dispose(); } catch {}
                    bedNotesManager = null;
                }
                if (reminderManager != null) {
                    try { reminderManager.Dispose(); } catch {}
                    reminderManager = null;
                }
                if (watcher != null) {
                    try { watcher.Dispose(); } catch {}
                    watcher = null;
                }
                if (trayMenu != null) {
                    try { trayMenu.Dispose(); } catch {}
                    trayMenu = null;
                }
                if (trayIcon != null) {
                    trayIcon.Visible = false;
                    trayIcon.Dispose();
                    trayIcon = null;
                }
                if (paletteForm != null && !paletteForm.IsDisposed) {
                    try { paletteForm.Dispose(); } catch {}
                    paletteForm = null;
                }
                if (bedNotesForm != null && !bedNotesForm.IsDisposed) {
                    try { bedNotesForm.Dispose(); } catch {}
                    bedNotesForm = null;
                }
                if (nicNocForm != null && !nicNocForm.IsDisposed) {
                    try { nicNocForm.Dispose(); } catch {}
                    nicNocForm = null;
                }
                if (aiNursingForm != null && !aiNursingForm.IsDisposed) {
                    try { aiNursingForm.Dispose(); } catch {}
                    aiNursingForm = null;
                }
                if (calculatorForm != null && !calculatorForm.IsDisposed) {
                    try { calculatorForm.Dispose(); } catch {}
                    calculatorForm = null;
                }
                if (stickyReminderForm != null && !stickyReminderForm.IsDisposed) {
                    try { stickyReminderForm.Dispose(); } catch {}
                    stickyReminderForm = null;
                }
                if (historyViewerForm != null && !historyViewerForm.IsDisposed) {
                    try { historyViewerForm.Dispose(); } catch {}
                    historyViewerForm = null;
                }
            }
            base.Dispose(disposing);
        }

        private void Exit() {
            Dispose(true);
            Application.Exit();
        }
    }
}
