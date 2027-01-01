using System.Net;
using System.Text.RegularExpressions;
using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32;
using System.Security.Cryptography;
[assembly: System.Reflection.AssemblyTitle("Medical Text Expander")]
[assembly: System.Reflection.AssemblyDescription("Medical Text Expander for Hospital Ward")]
[assembly: System.Reflection.AssemblyProduct("Medical Text Expander")]
[assembly: System.Reflection.AssemblyVersion("2.3.6.0")]
[assembly: System.Reflection.AssemblyFileVersion("2.3.6.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("2.3.6")]

namespace MedicalTextExpander {
    public class TemplateItem {
        public string Shortcut { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        private string content;
        public string Content {
            get { return ShiftHelper.StripTrailingBackslashes(content ?? ""); }
            set { content = ShiftHelper.StripTrailingBackslashes(value ?? ""); }
        }

        public TemplateItem(string shortcut, string title, string category, string content) {
            Shortcut = shortcut;
            Title = title;
            Category = category;
            Content = content;
        }
    }

    public class Program {
        public static ExpanderContext CurrentContext { get; private set; }
        private const string MutexName = "Medical_Text_Expander_SingleInstance_Mutex";
        private const string EventName = "Medical_Text_Expander_ShowPalette_Event";
        private const string AckEventName = "Medical_Text_Expander_WakeAck_Event";

        [STAThread]
        public static void Main(string[] args) {
            bool forceRestart = false;
            if (args != null) {
                foreach (string arg in args) {
                    if (string.Equals(arg, "/restart", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "-restart", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "--restart", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "/force", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "-force", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(arg, "/kill", StringComparison.OrdinalIgnoreCase)) {
                        forceRestart = true;
                    }
                }
            }

            Process current = Process.GetCurrentProcess();
            // กำจัดโปรเซสเก่า/ค้างจากไดเรกทอรีอื่น หรือชื่อ .bak ทันที เพื่อป้องกันไม่ให้เวอร์ชันเก่าเปิดขึ้นมา
            try {
                string currentExePath = "";
                try { currentExePath = current.MainModule.FileName; } catch {}
                foreach (Process p in Process.GetProcesses()) {
                    try {
                        if (p.Id != current.Id && p.ProcessName.StartsWith("Medical_Text_Expander", StringComparison.OrdinalIgnoreCase)) {
                            string pPath = "";
                            try { pPath = p.MainModule.FileName; } catch {}
                            if (!string.IsNullOrEmpty(pPath) && !string.IsNullOrEmpty(currentExePath) &&
                                !string.Equals(pPath, currentExePath, StringComparison.OrdinalIgnoreCase)) {
                                p.Kill();
                                p.WaitForExit(1000);
                            }
                        }
                    } catch {} finally {
                        try { p.Dispose(); } catch {}
                    }
                }
            } catch {}

            Process[] existingProcesses = Process.GetProcessesByName(current.ProcessName);

            if (forceRestart) {
                DisposeProcesses(existingProcesses);
                KillOtherInstances(current.Id);
            } else if (existingProcesses.Length > 1) {
                // 1. ตรวจสอบและกำจัดโปรเซสที่ค้าง (Not Responding) ใน Task Manager ทันที
                foreach (Process p in existingProcesses) {
                    if (p.Id != current.Id) {
                        try {
                            if (!p.Responding) {
                                try { p.Kill(); p.WaitForExit(1000); } catch {}
                            }
                        } catch {}
                    }
                }
                DisposeProcesses(existingProcesses);

                existingProcesses = Process.GetProcessesByName(current.ProcessName);
                int remainingCount = existingProcesses.Length;
                DisposeProcesses(existingProcesses);
                if (remainingCount > 1) {
                    // 2. ทำ Two-Way Handshake ปลุกอินสแตนซ์เดิม
                    bool ackReceived = false;
                    try {
                        using (EventWaitHandle ackEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AckEventName)) {
                            using (EventWaitHandle activateEvent = EventWaitHandle.OpenExisting(EventName)) {
                                activateEvent.Set();
                            }
                            // รอให้อินสแตนซ์เดิมตอบรับว่าเปิดหน้าต่างสำเร็จภายใน 1.2 วินาที
                            ackReceived = ackEvent.WaitOne(1200);
                        }
                    } catch {}

                    if (ackReceived) {
                        return;
                    }

                    // 3. หากไม่มีการตอบรับ (โปรเซสเดิมค้าง/Zombie ใน Task Manager):
                    // บังคับปิดโปรเซสเดิมที่ค้างทิ้งทั้งหมด แล้วเริ่มโปรแกรมใหม่ขึ้นมาทันที!
                    KillOtherInstances(current.Id);
                }
            } else {
                DisposeProcesses(existingProcesses);
            }

            bool createdNew = false;
            Mutex mutex = null;
            try {
                mutex = new Mutex(true, MutexName, out createdNew);
            } catch (AbandonedMutexException) {
                createdNew = true;
            } catch {
                createdNew = true;
            }

            if (!createdNew) {
                try {
                    using (EventWaitHandle activateEvent = EventWaitHandle.OpenExisting(EventName)) {
                        activateEvent.Set();
                    }
                } catch {}
                if (mutex != null) {
                    try { mutex.Close(); } catch {}
                }
                return;
            }

            try {
                using (EventWaitHandle activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName))
                using (EventWaitHandle ackEvent = new EventWaitHandle(false, EventResetMode.AutoReset, AckEventName)) {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += (s, e) => {
                        LogCrash("ThreadException", e.Exception != null ? e.Exception.ToString() : "null");
                    };
                    AppDomain.CurrentDomain.UnhandledException += (s, e) => {
                        LogCrash("UnhandledException", e.ExceptionObject != null ? e.ExceptionObject.ToString() : "null");
                    };

                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);

                    ExpanderContext context = null;
                    try {
                        context = new ExpanderContext();
                        CurrentContext = context;
                    } catch (Exception exInit) {
                        LogCrash("exInit", exInit.ToString());
                        MessageBox.Show("ข้อผิดพลาดในการเริ่มต้นโปรแกรม:\n" + exInit.ToString(), "Medical Expander Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    // Background thread สำหรับรอรับสัญญาณเมื่อผู้ใช้พยายามกดเปิดโปรแกรมซ้ำ
                    Thread listenerThread = new Thread(() => {
                        while (true) {
                            try {
                                if (activateEvent.WaitOne()) {
                                    // แจ้งตอบรับอินสแตนซ์เดิมว่าเรายังมีชีวิตอยู่และกำลังเปิดหน้าต่าง
                                    try {
                                        ackEvent.Set();
                                    } catch {}

                                    context.ActivateFromOtherInstance();
                                }
                            } catch {
                                break;
                            }
                        }
                    });
                    listenerThread.IsBackground = true;
                    listenerThread.Start();

                    Application.Run(context);
                }
            } catch (Exception exApp) {
                LogCrash("exApp", exApp.ToString());
                MessageBox.Show("ข้อผิดพลาดของโปรแกรม:\n" + exApp.ToString(), "Medical Expander Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            } finally {
                if (mutex != null) {
                    if (createdNew) {
                        try {
                            mutex.ReleaseMutex();
                        } catch {}
                    }
                    mutex.Close();
                }
            }
        }

        private static void LogCrash(string tag, string details) {
            try {
                string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "crash.log");
                string entry = string.Format("[{0}] {1}: {2}\r\n\r\n", DateTime.Now.ToString("o"), tag, details ?? "");
                File.AppendAllText(logPath, entry, Encoding.UTF8);
            } catch {}
        }

        private static void DisposeProcesses(Process[] procs) {
            if (procs == null) return;
            foreach (Process p in procs) {
                try { if (p != null) p.Dispose(); } catch {}
            }
        }

        private static void KillOtherInstances(int currentPid) {
            try {
                foreach (Process p in Process.GetProcesses()) {
                    try {
                        if (p.Id != currentPid && p.ProcessName.StartsWith("Medical_Text_Expander", StringComparison.OrdinalIgnoreCase)) {
                            p.Kill();
                            p.WaitForExit(1000);
                        }
                    } catch {} finally {
                        try { p.Dispose(); } catch {}
                    }
                }
            } catch {}
        }

        private static Icon cachedAppIcon = null;
        public static Icon GetAppIcon() {
            if (cachedAppIcon != null) return cachedAppIcon;
            try {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string icoPath = Path.Combine(baseDir, "medical_expander_icon.ico");
                if (File.Exists(icoPath)) {
                    cachedAppIcon = new Icon(icoPath);
                    return cachedAppIcon;
                }
                string exePath = Application.ExecutablePath;
                if (File.Exists(exePath)) {
                    Icon ext = Icon.ExtractAssociatedIcon(exePath);
                    if (ext != null) {
                        cachedAppIcon = ext;
                        return cachedAppIcon;
                    }
                }
                string p1 = @"C:\PhisApp\Medical_Text_Expander\medical_expander_icon.ico";
                if (File.Exists(p1)) {
                    cachedAppIcon = new Icon(p1);
                    return cachedAppIcon;
                }
                string p2 = @"C:\PhisApp\medical_expander_icon.ico";
                if (File.Exists(p2)) {
                    cachedAppIcon = new Icon(p2);
                    return cachedAppIcon;
                }
            } catch {}
            return SystemIcons.Application;
        }
    }

    public class BedHistoryItem {
        public int BedNum { get; set; }
        public DateTime Timestamp { get; set; }
        public string Reason { get; set; }
        public string Content { get; set; }
        public int CharCount { get { return Content != null ? Content.Length : 0; } }
        public string DisplayText {
            get {
                int thaiYear = Timestamp.Year + 543;
                string dt = string.Format("{0:D2}/{1:D2}/{2} {3:D2}:{4:D2}:{5:D2}", 
                    Timestamp.Day, Timestamp.Month, thaiYear, Timestamp.Hour, Timestamp.Minute, Timestamp.Second);
                return string.Format("{0} [{1}] ({2} ตัวอักษร)", dt, Reason, CharCount);
            }
        }
    }

    
    // =========================================================================
    // ระบบตรวจสอบและอัปเดตโปรแกรมอัตโนมัติผ่าน GitHub (Auto-Updater)
    // =========================================================================
    public class UpdateInfo {
        public string Version { get; set; }
        public string ReleaseDate { get; set; }
        public string Changelog { get; set; }
        public string DownloadUrl { get; set; }
    }

    public static class AppUpdater {
        public const string DefaultVersion = "2.3.6";
        private static string _resolvedVersion = null;

        public static string CurrentVersion {
            get {
                if (_resolvedVersion != null) return _resolvedVersion;
                try {
                    System.Reflection.Assembly asm = typeof(AppUpdater).Assembly;
                    string appDir = "";
                    try {
                        if (!string.IsNullOrEmpty(asm.Location)) {
                            appDir = Path.GetDirectoryName(asm.Location);
                        }
                    } catch { }

                    if (string.IsNullOrEmpty(appDir)) {
                        appDir = AppDomain.CurrentDomain.BaseDirectory;
                    }

                    // 1. Try reading version.json in application directory
                    if (!string.IsNullOrEmpty(appDir)) {
                        string vPath = Path.Combine(appDir, "version.json");
                        if (File.Exists(vPath)) {
                            string vJson = File.ReadAllText(vPath, Encoding.UTF8);
                            string v = ExtractJsonValue(vJson, "version");
                            if (!string.IsNullOrEmpty(v)) {
                                _resolvedVersion = v.Trim().TrimStart('v', 'V');
                                return _resolvedVersion;
                            }
                        }
                    }

                    // 2. Try reading AssemblyInformationalVersion attribute
                    var infoAttr = Attribute.GetCustomAttribute(asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute)) 
                        as System.Reflection.AssemblyInformationalVersionAttribute;
                    if (infoAttr != null && !string.IsNullOrEmpty(infoAttr.InformationalVersion)) {
                        _resolvedVersion = infoAttr.InformationalVersion.Trim().TrimStart('v', 'V');
                        return _resolvedVersion;
                    }

                    // 3. Try reading Assembly Version
                    Version ver = asm.GetName().Version;
                    if (ver != null && (ver.Major > 0 || ver.Minor > 0 || ver.Build > 0)) {
                        _resolvedVersion = string.Format("{0}.{1}.{2}", ver.Major, ver.Minor, Math.Max(0, ver.Build));
                        return _resolvedVersion;
                    }
                } catch { }

                _resolvedVersion = DefaultVersion;
                return _resolvedVersion;
            }
        }
        public const string DefaultGitHubRepo = "oatzilla/Medical_Text_Expander";

        public static void CheckForUpdatesAsync(string repo, bool isManual, Form parent = null, string token = null) {
            ThreadPool.QueueUserWorkItem(_ => {
                CheckForUpdatesInternal(repo, isManual, parent, token);
            });
        }

        private static void CheckForUpdatesInternal(string repo, bool isManual, Form parent, string token) {
            if (string.IsNullOrEmpty(repo)) repo = DefaultGitHubRepo;
            long ts = DateTime.UtcNow.Ticks;
            string rawUrl = string.Format("https://raw.githubusercontent.com/{0}/main/version.json?t={1}", repo.Trim(), ts);
            string ghRawUrl = string.Format("https://github.com/{0}/raw/main/version.json?t={1}", repo.Trim(), ts);
            string apiUrl = string.Format("https://api.github.com/repos/{0}/contents/version.json?t={1}", repo.Trim(), ts);

            try {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

                string json = "";
                using (WebClient client = new WebClient()) {
                    client.Encoding = Encoding.UTF8;
                    client.Headers["User-Agent"] = "MedicalTextExpander-AutoUpdater";
                    client.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                    client.Headers["Pragma"] = "no-cache";
                    if (!string.IsNullOrEmpty(token)) {
                        client.Headers["Authorization"] = "token " + token.Trim();
                    }

                    // 1. First try raw.githubusercontent.com (fastest, no 60 req/hr rate limit, direct file content)
                    try {
                        json = client.DownloadString(rawUrl);
                    } catch {
                        // 2. Fallback to GitHub raw route
                        try {
                            json = client.DownloadString(ghRawUrl);
                        } catch {
                            // 3. Fallback to GitHub API endpoint
                            try {
                                client.Headers["Accept"] = "application/vnd.github.v3.raw";
                                json = client.DownloadString(apiUrl);
                            } catch (Exception exApi) {
                                throw exApi;
                            }
                        }
                    }
                }

                UpdateInfo info = ParseVersionJson(json, repo);

                // If not newer or info is null, try querying GitHub Releases API (releases/latest) directly to bypass CDN cache lag
                if (info == null || !IsNewerVersion(info.Version, CurrentVersion)) {
                    try {
                        using (WebClient relClient = new WebClient()) {
                            relClient.Encoding = Encoding.UTF8;
                            relClient.Headers["User-Agent"] = "MedicalTextExpander-AutoUpdater";
                            relClient.Headers["Accept"] = "application/vnd.github.v3+json";
                            relClient.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                            relClient.Headers["Pragma"] = "no-cache";
                            if (!string.IsNullOrEmpty(token)) {
                                relClient.Headers["Authorization"] = "token " + token.Trim();
                            }
                            string relUrl = string.Format("https://api.github.com/repos/{0}/releases/latest", repo.Trim());
                            string relJson = relClient.DownloadString(relUrl);
                            UpdateInfo relInfo = ParseReleaseJson(relJson, repo);
                            if (relInfo != null && IsNewerVersion(relInfo.Version, CurrentVersion)) {
                                info = relInfo;
                            }
                        }
                    } catch { }
                }
                if (info == null || string.IsNullOrEmpty(info.Version)) {
                    if (isManual) {
                        ShowMessage(parent, "ไม่สามารถอ่านข้อมูลเวอร์ชันจาก GitHub ได้ กรุณาตรวจสอบชื่อ Repository ในการตั้งค่า", "ตรวจสอบการอัปเดต", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                    return;
                }

                if (IsNewerVersion(info.Version, CurrentVersion)) {
                    Action promptAction = () => {
                        string msg = string.Format("\uD83C\uDF89 พบการอัปเดตเวอร์ชันใหม่!\n\n" +
                                                   "เวอร์ชันปัจจุบัน: v{0}\n" +
                                                   "เวอร์ชันใหม่ล่าสุด: v{1} ({2})\n\n" +
                                                   "รายละเอียดการอัปเดต:\n{3}\n\n" +
                                                   "คุณต้องการดาวน์โหลดและติดตั้งอัปเดตเดี๋ยวนี้หรือไม่?",
                                                   CurrentVersion, info.Version, info.ReleaseDate ?? "", info.Changelog ?? "- ปรับปรุงประสิทธิภาพและการทำงาน");
                        
                        DialogResult dr = MessageBox.Show(parent, msg, "มีเวอร์ชันใหม่พร้อมให้อัปเดต", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                        if (dr == DialogResult.Yes) {
                            DownloadAndApplyUpdate(info.DownloadUrl, info.Version, parent, token, repo);
                        }
                    };

                    if (parent != null && !parent.IsDisposed && parent.IsHandleCreated && parent.InvokeRequired) {
                        parent.BeginInvoke(promptAction);
                    } else if (parent == null || !parent.IsDisposed) {
                        promptAction();
                    }
                } else {
                    if (isManual) {
                        ShowMessage(parent, string.Format("คุณกำลังใช้งานเวอร์ชันล่าสุดแล้ว (v{0})", CurrentVersion), "ตรวจสอบการอัปเดต", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            } catch (Exception ex) {
                if (isManual) {
                    ShowMessage(parent, "ไม่สามารถเชื่อมต่อกับ GitHub ได้:\n" + ex.Message + "\n\n(กรุณาตรวจสอบการเชื่อมต่ออินเทอร์เน็ตหรือชื่อ Repository ในการตั้งค่า)", "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private static bool IsNewerVersion(string remote, string current) {
            try {
                Version vRemote = new Version(NormalizeVersion(remote));
                Version vCurrent = new Version(NormalizeVersion(current));
                return vRemote > vCurrent;
            } catch {
                return string.Compare(remote, current, StringComparison.OrdinalIgnoreCase) > 0;
            }
        }

        private static string NormalizeVersion(string v) {
            v = v.TrimStart('v', 'V').Trim();
            string[] parts = v.Split('.');
            if (parts.Length == 1) return v + ".0.0";
            if (parts.Length == 2) return v + ".0";
            return v;
        }

        private static UpdateInfo ParseVersionJson(string json, string repo) {
            try {
                if (string.IsNullOrEmpty(json)) return null;
                UpdateInfo info = new UpdateInfo();
                info.Version = ExtractJsonValue(json, "version");
                info.ReleaseDate = ExtractJsonValue(json, "releaseDate");
                if (string.IsNullOrEmpty(info.ReleaseDate)) info.ReleaseDate = ExtractJsonValue(json, "release_date");
                info.Changelog = ExtractJsonChangelog(json);
                if (string.IsNullOrEmpty(info.Changelog)) info.Changelog = ExtractJsonValue(json, "changelog");
                info.DownloadUrl = ExtractJsonValue(json, "downloadUrl");
                if (string.IsNullOrEmpty(info.DownloadUrl)) info.DownloadUrl = ExtractJsonValue(json, "download_url");
                if (string.IsNullOrEmpty(info.DownloadUrl) && !string.IsNullOrEmpty(repo)) {
                    info.DownloadUrl = string.Format("https://github.com/{0}/releases/latest/download/Medical_Text_Expander.exe", repo);
                }
                return info;
            } catch {
                return null;
            }
        }

        private static UpdateInfo ParseReleaseJson(string json, string repo) {
            try {
                if (string.IsNullOrEmpty(json)) return null;
                UpdateInfo info = new UpdateInfo();
                info.Version = ExtractJsonValue(json, "tag_name").TrimStart('v', 'V').Trim();
                info.ReleaseDate = ExtractJsonValue(json, "published_at");
                if (!string.IsNullOrEmpty(info.ReleaseDate) && info.ReleaseDate.Length >= 10) {
                    info.ReleaseDate = info.ReleaseDate.Substring(0, 10);
                }
                info.Changelog = ExtractJsonValue(json, "body");

                Match m = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]*Medical_Text_Expander\\.exe[^\"]*)\"");
                if (m.Success) {
                    info.DownloadUrl = m.Groups[1].Value;
                } else {
                    info.DownloadUrl = string.Format("https://github.com/{0}/releases/latest/download/Medical_Text_Expander.exe", repo);
                }
                return info;
            } catch {
                return null;
            }
        }

        private static string ExtractJsonValue(string json, string key) {
            if (string.IsNullOrEmpty(json)) return "";
            if (json.Contains("\"encoding\"") && json.Contains("\"base64\"")) {
                Match mc = Regex.Match(json, "\"content\"\\s*:\\s*\"([A-Za-z0-9+/=\\r\\n]+)\"");
                if (mc.Success) {
                    try {
                        string b64 = mc.Groups[1].Value.Replace("\r", "").Replace("\n", "");
                        byte[] bytes = Convert.FromBase64String(b64);
                        json = Encoding.UTF8.GetString(bytes);
                    } catch { }
                }
            }
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"", RegexOptions.Singleline);
            if (m.Success) {
                return SupabaseSyncClient.UnescapeJsonRaw(m.Groups[1].Value).Trim();
            }
            m = Regex.Match(json, "[\"']?" + Regex.Escape(key) + "[\"']?\\s*:\\s*[\"']?([^\"',\r\n}]+)[\"']?", RegexOptions.Singleline);
            if (m.Success) {
                return m.Groups[1].Value.Trim();
            }
            return "";
        }

        private static string ExtractJsonChangelog(string json) {
            if (string.IsNullOrEmpty(json)) return "";
            if (json.Contains("\"encoding\"") && json.Contains("\"base64\"")) {
                Match mc = Regex.Match(json, "\"content\"\\s*:\\s*\"([A-Za-z0-9+/=\\r\\n]+)\"");
                if (mc.Success) {
                    try {
                        string b64 = mc.Groups[1].Value.Replace("\r", "").Replace("\n", "");
                        byte[] bytes = Convert.FromBase64String(b64);
                        json = Encoding.UTF8.GetString(bytes);
                    } catch { }
                }
            }
            Match m = Regex.Match(json, "[\"']?changelog[\"']?\\s*:\\s*\"((?:\\\\.|[^\"\\\\])*)\"(?:\\s*[,}])", RegexOptions.Singleline);
            if (m.Success) {
                return SupabaseSyncClient.UnescapeJsonRaw(m.Groups[1].Value).Trim();
            }
            m = Regex.Match(json, "[\"']?changelog[\"']?\\s*:\\s*([^,\r\n}]+)", RegexOptions.Singleline);
            if (m.Success) {
                return m.Groups[1].Value.Trim();
            }
            return "";
        }

        private static void DownloadAndApplyUpdate(string downloadUrl, string targetVersion, Form parent, string token, string repo) {
            if (string.IsNullOrEmpty(downloadUrl)) {
                ShowMessage(parent, "ไม่พบที่อยู่ดาวน์โหลดของไฟล์อัปเดต", "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (!IsNewerVersion(targetVersion, CurrentVersion)) {
                ShowMessage(parent, string.Format("เวอร์ชันที่พบ (v{0}) ไม่ได้ใหม่กว่าเวอร์ชันที่กำลังใช้งานอยู่ (v{1})\nระบบยกเลิกการดาวน์โหลดเพื่อป้องกันการย้อนเวอร์ชัน (Anti-Downgrade Guard)", targetVersion, CurrentVersion), "ระบบเป็นเวอร์ชันล่าสุดแล้ว", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Form progressForm = new Form();
            progressForm.Text = "กำลังดาวน์โหลดอัปเดต...";
            progressForm.Size = new System.Drawing.Size(380, 140);
            progressForm.StartPosition = FormStartPosition.CenterScreen;
            progressForm.FormBorderStyle = FormBorderStyle.FixedDialog;
            progressForm.MaximizeBox = false;
            progressForm.MinimizeBox = false;
            progressForm.ControlBox = false;
            progressForm.TopMost = true;

            Label lbl = new Label() {
                Text = string.Format("กำลังดาวน์โหลด v{0} จาก GitHub กรุณารอสักครู่...", targetVersion),
                Location = new System.Drawing.Point(20, 20),
                AutoSize = true,
                Font = new System.Drawing.Font("Segoe UI", 9f)
            };
            ProgressBar pb = new ProgressBar() {
                Location = new System.Drawing.Point(20, 50),
                Size = new System.Drawing.Size(325, 23),
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 30
            };
            progressForm.Controls.Add(lbl);
            progressForm.Controls.Add(pb);
            progressForm.Show();

            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string currentExePath = Application.ExecutablePath;
                    string currentDir = Path.GetDirectoryName(currentExePath);
                    string tempExePath = Path.Combine(currentDir, "Medical_Text_Expander_New.exe");
                    string updaterBatPath = Path.Combine(currentDir, "update_runner.bat");

                    using (WebClient client = new WebClient()) {
                        client.Headers["User-Agent"] = "MedicalTextExpander-AutoUpdater";
                        if (!string.IsNullOrEmpty(token)) {
                            client.Headers["Authorization"] = "token " + token.Trim();
                        }
                        client.DownloadFile(downloadUrl, tempExePath);
                    }

                    FileInfo fi = new FileInfo(tempExePath);
                    if (fi.Length < 50000) {
                        try { File.Delete(tempExePath); } catch {}
                        throw new Exception("ไฟล์ที่ดาวน์โหลดมามีขนาดเล็กเกินไป (" + fi.Length + " bytes) อาจเป็นหน้าเว็บ Error ของ GitHub");
                    }

                    // Anti-Downgrade Guard: inspect downloaded binary assembly version
                    try {
                        var downloadedVer = System.Diagnostics.FileVersionInfo.GetVersionInfo(tempExePath);
                        if (downloadedVer != null && !string.IsNullOrEmpty(downloadedVer.ProductVersion) && downloadedVer.ProductVersion != "0.0.0.0") {
                            if (!IsNewerVersion(downloadedVer.ProductVersion, CurrentVersion)) {
                                try { File.Delete(tempExePath); } catch {}
                                throw new Exception(string.Format("ไฟล์ที่ดาวน์โหลดมา (v{0}) ไม่ได้ใหม่กว่าเวอร์ชันปัจจุบัน (v{1})\nยกเลิกการติดตั้งเพื่อป้องกันการลดเวอร์ชัน (Anti-Downgrade Guard)", downloadedVer.ProductVersion, CurrentVersion));
                            }
                        }
                    } catch (Exception exVer) {
                        if (exVer.Message.Contains("Anti-Downgrade Guard")) throw exVer;
                    }

                    // Also download updated version.json if present
                    string tempVersionPath = Path.Combine(currentDir, "version_new.json");
                    string targetVersionPath = Path.Combine(currentDir, "version.json");
                    bool hasNewVersionJson = false;
                    try {
                        using (WebClient vClient = new WebClient()) {
                            vClient.Headers["User-Agent"] = "MedicalTextExpander-AutoUpdater";
                            if (!string.IsNullOrEmpty(token)) {
                                vClient.Headers["Authorization"] = "token " + token.Trim();
                            }
                            string vUrl = string.Format("https://raw.githubusercontent.com/{0}/main/version.json?t={1}", repo.Trim(), DateTime.UtcNow.Ticks);
                            vClient.DownloadFile(vUrl, tempVersionPath);
                            if (File.Exists(tempVersionPath) && new FileInfo(tempVersionPath).Length > 20) {
                                hasNewVersionJson = true;
                            }
                        }
                    } catch {}

                    StringBuilder bat = new StringBuilder();
                    bat.AppendLine("@echo off");
                    bat.AppendLine("chcp 65001 >nul");
                    bat.AppendLine("timeout /t 1 /nobreak >nul");
                    bat.AppendLine(string.Format("copy /y \"{0}\" \"{1}\" >nul", tempExePath, currentExePath));
                    bat.AppendLine(string.Format("del \"{0}\" >nul 2>&1", tempExePath));
                    if (hasNewVersionJson) {
                        bat.AppendLine(string.Format("copy /y \"{0}\" \"{1}\" >nul", tempVersionPath, targetVersionPath));
                        bat.AppendLine(string.Format("del \"{0}\" >nul 2>&1", tempVersionPath));
                    }
                    bat.AppendLine(string.Format("start \"\" \"{0}\"", currentExePath));
                    bat.AppendLine("(goto) 2>nul & del \"%~f0\"");
                    File.WriteAllText(updaterBatPath, bat.ToString(), new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = updaterBatPath;
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    using (Process proc = Process.Start(psi)) { }

                    Action exitAction = () => {
                        try { if (!progressForm.IsDisposed) progressForm.Close(); } catch {}
                        Application.Exit();
                    };
                    if (!progressForm.IsDisposed && progressForm.IsHandleCreated) {
                        progressForm.BeginInvoke(exitAction);
                    } else if (parent != null && !parent.IsDisposed && parent.IsHandleCreated) {
                        parent.BeginInvoke(exitAction);
                    } else {
                        Application.Exit();
                    }
                } catch (Exception ex) {
                    Action errAction = () => {
                        try { if (!progressForm.IsDisposed) progressForm.Close(); } catch {}
                        ShowMessage(parent, "การดาวน์โหลดอัปเดตล้มเหลว:\n" + ex.Message, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    };
                    if (!progressForm.IsDisposed && progressForm.IsHandleCreated) {
                        if (progressForm.InvokeRequired) progressForm.BeginInvoke(errAction);
                        else errAction();
                    } else {
                        ShowMessage(parent, "การดาวน์โหลดอัปเดตล้มเหลว:\n" + ex.Message, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            });
        }

        private static void ShowMessage(Form parent, string text, string title, MessageBoxButtons btn, MessageBoxIcon icon) {
            Action act = () => {
                if (parent != null && !parent.IsDisposed && parent.IsHandleCreated) {
                    MessageBox.Show(parent, text, title, btn, icon);
                } else {
                    MessageBox.Show(text, title, btn, icon);
                }
            };
            if (parent != null && !parent.IsDisposed && parent.IsHandleCreated && parent.InvokeRequired) {
                try { parent.BeginInvoke(act); } catch {}
            } else {
                act();
            }
        }
    }


    // ==========================================
    // Supabase Cloud Realtime Sync Client
    // ==========================================
    public class SupabaseSyncClient {
        public string Url { get; set; }
        public string ApiKey { get; set; }
        public bool IsEnabled { get { return !string.IsNullOrEmpty(Url) && !string.IsNullOrEmpty(ApiKey); } }
        private int totalBeds = 30;
        public int TotalBeds {
            get { return totalBeds; }
            set {
                int clamped = Math.Max(1, Math.Min(60, value));
                if (clamped != totalBeds) {
                    totalBeds = clamped;
                    InvalidateBedCache();
                } else {
                    totalBeds = clamped;
                }
            }
        }

        public SupabaseSyncClient(string url, string apiKey) {
            Url = (url ?? "").Trim().TrimEnd('/');
            ApiKey = (apiKey ?? "").Trim();
            TotalBeds = 30;
        }

        public SupabaseSyncClient(string url, string apiKey, int totalBedsCount) {
            Url = (url ?? "").Trim().TrimEnd('/');
            ApiKey = (apiKey ?? "").Trim();
            TotalBeds = totalBedsCount;
        }

        private HttpWebRequest CreateRequest(string endpoint, string method) {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            string fullUrl = Url + "/rest/v1/" + endpoint.TrimStart('/');
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(fullUrl);
            req.Method = method;
            req.Headers["apikey"] = ApiKey;
            req.Headers["Authorization"] = "Bearer " + ApiKey;
            req.ContentType = "application/json";
            req.UserAgent = "MedicalTextExpander-Supabase";
            req.Timeout = 7000;
            return req;
        }

        public bool TestConnection() {
            try {
                if (!IsEnabled) return false;
                HttpWebRequest req = CreateRequest("bed_notes?select=bed_number&limit=1", "GET");
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) {
                    return resp.StatusCode == HttpStatusCode.OK;
                }
            } catch {
                return false;
            }
        }

        private int cachedBedSlot = -1;
        private int cachedTotalBeds = -1;
        private string cachedBedVersion = null;
        private DateTime cachedBedTime = DateTime.MinValue;
        private Dictionary<int, string> cachedCloudBeds = new Dictionary<int, string>();
        private string lastRow101UpdatedAt = null;

        public void InvalidateBedCache() {
            cachedBedVersion = null;
            cachedBedSlot = -1;
            cachedTotalBeds = -1;
            cachedBedTime = DateTime.MinValue;
        }

        public Dictionary<int, string> FetchAllBeds(int userSlot = 0) {
            bool ignored;
            return FetchAllBeds(userSlot, out ignored);
        }

        public Dictionary<int, string> FetchAllBeds(int userSlot, out bool row101Changed) {
            row101Changed = false;
            var result = new Dictionary<int, string>();
            if (!IsEnabled) return result;
            try {
                int minBed = (userSlot * 100) + 1;
                int maxBed = (userSlot * 100) + TotalBeds;
                string rawMeta;
                string metaEndpoint = string.Format("bed_notes?or=(and(bed_number.gte.{0},bed_number.lte.{1}),bed_number.eq.101)&select=bed_number,updated_at&order=bed_number.asc", minBed, maxBed);
                HttpWebRequest metaReq = CreateRequest(metaEndpoint, "GET");
                using (HttpWebResponse metaResp = (HttpWebResponse)metaReq.GetResponse())
                using (StreamReader metaReader = new StreamReader(metaResp.GetResponseStream(), Encoding.UTF8)) {
                    rawMeta = metaReader.ReadToEnd();
                }

                // Split Row 101 updated_at from bed-range metadata (zero extra HTTP requests)
                string row101Ts = null;
                StringBuilder bedMetaSb = new StringBuilder();
                var metaObjs = Regex.Matches(rawMeta ?? "", @"\{[^{}]*\}", RegexOptions.Singleline);
                foreach (Match om in metaObjs) {
                    string obj = om.Value;
                    Match mNum = Regex.Match(obj, @"""bed_number""\s*:\s*(\d+)");
                    if (mNum.Success && mNum.Groups[1].Value == "101") {
                        Match mUpd = Regex.Match(obj, @"""updated_at""\s*:\s*""((?:\\.|[^""\\])*)""");
                        if (mUpd.Success) {
                            row101Ts = mUpd.Groups[1].Value;
                        }
                    } else {
                        bedMetaSb.Append(obj);
                    }
                }
                if (!string.IsNullOrEmpty(row101Ts)) {
                    if (lastRow101UpdatedAt == null) {
                        lastRow101UpdatedAt = row101Ts;
                    } else if (!string.Equals(lastRow101UpdatedAt, row101Ts, StringComparison.Ordinal)) {
                        lastRow101UpdatedAt = row101Ts;
                        row101Changed = true;
                    }
                }
                string version = bedMetaSb.ToString();

                if (cachedBedSlot == userSlot && cachedTotalBeds == TotalBeds && cachedBedVersion == version &&
                    (DateTime.UtcNow - cachedBedTime).TotalMinutes < 5) {
                    return new Dictionary<int, string>(cachedCloudBeds);
                }
                string query = string.Format("bed_notes?bed_number=gte.{0}&bed_number=lte.{1}&select=bed_number,content&order=bed_number.asc", minBed, maxBed);
                HttpWebRequest req = CreateRequest(query, "GET");
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    string json = reader.ReadToEnd();
                    var matches = Regex.Matches(json, @"\{""bed_number"":\s*(\d+).*?""content"":\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
                    foreach (Match m in matches) {
                        int remoteBed = int.Parse(m.Groups[1].Value);
                        int localBed = remoteBed - (userSlot * 100);
                        if (localBed >= 1 && localBed <= TotalBeds) {
                            string content = UnescapeJson(m.Groups[2].Value);
                            result[localBed] = content;
                        }
                    }
                }
                cachedBedSlot = userSlot;
                cachedTotalBeds = TotalBeds;
                cachedBedVersion = version;
                cachedBedTime = DateTime.UtcNow;
                cachedCloudBeds = new Dictionary<int, string>(result);
            } catch { throw; }
            return result;
        }

        public bool SaveBed(int bedNum, string content, int userSlot = 0, string editorName = "") {
            if (!IsEnabled || bedNum < 1 || (bedNum > TotalBeds && bedNum != 100 && bedNum != 101 && bedNum != 102 && bedNum != 103)) return false;
            try {
                int remoteBed = (bedNum == 100 || bedNum == 101 || bedNum == 102 || bedNum == 103) ? bedNum : ((userSlot * 100) + bedNum);
                string author = string.IsNullOrEmpty(editorName) ? Environment.MachineName : editorName;
                string body = string.Format("{{\"bed_number\":{0},\"content\":\"{1}\",\"updated_at\":\"{2}\",\"updated_by\":\"{3}\"}}",
                    remoteBed, EscapeJson(content), DateTime.UtcNow.ToString("o"), EscapeJson(author));
                byte[] data = Encoding.UTF8.GetBytes(body);

                HttpWebRequest req = CreateRequest("bed_notes?on_conflict=bed_number", "POST");
                req.Headers["Prefer"] = "resolution=merge-duplicates,return=minimal";
                req.ContentLength = data.Length;
                using (Stream stream = req.GetRequestStream()) {
                    stream.Write(data, 0, data.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) {
                    bool ok = resp.StatusCode == HttpStatusCode.OK ||
                              resp.StatusCode == HttpStatusCode.Created ||
                              resp.StatusCode == HttpStatusCode.NoContent;
                    if (ok && remoteBed != 100 && remoteBed != 101 && remoteBed != 102 && remoteBed != 103) {
                        cachedBedVersion = null;
                    }
                    return ok;
                }
            } catch {
                return false;
            }
        }

        public bool SaveRow100DocsJson(string docsJson, string editorName = "") {
            return SaveBed(100, docsJson, 0, editorName);
        }

        public string FetchRow101UsersJson() {
            if (!IsEnabled) return "";
            try {
                HttpWebRequest req = CreateRequest("bed_notes?bed_number=eq.101&select=content,updated_at", "GET");
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    string json = r.ReadToEnd();
                    var mUpd = Regex.Match(json, @"""updated_at""\s*:\s*""((?:\\.|[^""\\])*)""");
                    if (mUpd.Success && !string.IsNullOrEmpty(mUpd.Groups[1].Value)) {
                        lastRow101UpdatedAt = mUpd.Groups[1].Value;
                    }
                    var m = Regex.Match(json, @"""content""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
                    if (m.Success) {
                        return UnescapeJson(m.Groups[1].Value);
                    }
                }
            } catch {}
            return "";
        }

        public bool SaveRow101UsersJson(string catalogJson, string editorName = "") {
            return SaveBed(101, catalogJson, 0, editorName);
        }

        public string FetchRow102TemplatesJson() {
            if (!IsEnabled) return "";
            try {
                HttpWebRequest req = CreateRequest("bed_notes?bed_number=eq.102&select=content", "GET");
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    string json = r.ReadToEnd();
                    var m = Regex.Match(json, @"""content""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
                    if (m.Success) {
                        return UnescapeJson(m.Groups[1].Value);
                    }
                }
            } catch {}
            return "";
        }

        public bool SaveRow102TemplatesJson(string content, string editorName = "") {
            return SaveBed(102, content, 0, editorName);
        }

        public string FetchRow103AiConfigJson() {
            if (!IsEnabled) return "";
            try {
                HttpWebRequest req = CreateRequest("bed_notes?bed_number=eq.103&select=content", "GET");
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    string json = r.ReadToEnd();
                    var m = Regex.Match(json, @"""content""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline);
                    if (m.Success) {
                        return UnescapeJsonRaw(m.Groups[1].Value);
                    }
                }
            } catch {}
            return "";
        }

        public bool SaveRow103AiConfigJson(string aiConfigJson, string editorName = "") {
            return SaveBed(103, aiConfigJson, 0, editorName);
        }

        public bool EnsureUserSlotRowsExist(int userSlot, string username) {
            if (!IsEnabled || userSlot < 0) return true;
            try {
                int minBed = (userSlot * 100) + 1;
                int maxBed = (userSlot * 100) + TotalBeds;
                HttpWebRequest checkReq = CreateRequest(string.Format("bed_notes?bed_number=gte.{0}&bed_number=lte.{1}&select=bed_number", minBed, maxBed), "GET");
                using (HttpWebResponse resp = (HttpWebResponse)checkReq.GetResponse())
                using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    string txt = r.ReadToEnd();
                    int existingCount = Regex.Matches(txt, @"""bed_number""").Count;
                    if (existingCount >= TotalBeds) {
                        return true;
                    }
                }
                var sb = new StringBuilder();
                sb.Append("[");
                for (int i = 1; i <= TotalBeds; i++) {
                    if (i > 1) sb.Append(",");
                    int bNum = (userSlot * 100) + i;
                    sb.AppendFormat("{{\"bed_number\":{0},\"content\":\"\",\"updated_at\":\"{1}\",\"updated_by\":\"{2}\"}}", bNum, DateTime.UtcNow.ToString("o"), EscapeJson(username ?? "user"));
                }
                sb.Append("]");
                byte[] d = Encoding.UTF8.GetBytes(sb.ToString());
                HttpWebRequest postReq = CreateRequest("bed_notes?on_conflict=bed_number", "POST");
                postReq.Headers["Prefer"] = "resolution=ignore-duplicates,return=minimal";
                postReq.ContentLength = d.Length;
                using (Stream st = postReq.GetRequestStream()) st.Write(d, 0, d.Length);
                using (HttpWebResponse respPost = (HttpWebResponse)postReq.GetResponse()) {
                    return respPost.StatusCode == HttpStatusCode.Created ||
                           respPost.StatusCode == HttpStatusCode.OK ||
                           respPost.StatusCode == HttpStatusCode.NoContent;
                }
            } catch {
                return false;
            }
        }

        public bool SaveHistory(int bedNum, string reason, string content, int userSlot = 0) {
            if (!IsEnabled || bedNum < 1 || (bedNum > TotalBeds && bedNum != 100)) return false;
            try {
                int remoteBed = (bedNum == 100) ? bedNum : ((userSlot * 100) + bedNum);
                string body = string.Format("{{\"bed_number\":{0},\"reason\":\"{1}\",\"content\":\"{2}\",\"char_count\":{3},\"created_at\":\"{4}\"}}",
                    remoteBed, EscapeJson(reason), EscapeJson(content), (content ?? "").Length, DateTime.UtcNow.ToString("o"));
                byte[] data = Encoding.UTF8.GetBytes(body);

                HttpWebRequest req = CreateRequest("bed_history", "POST");
                req.ContentLength = data.Length;
                using (Stream stream = req.GetRequestStream()) {
                    stream.Write(data, 0, data.Length);
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) {
                    return resp.StatusCode == HttpStatusCode.OK || resp.StatusCode == HttpStatusCode.Created;
                }
            } catch {
                return false;
            }
        }

        public List<BedHistoryItem> FetchHistory(int bedNum, int userSlot = 0) {
            var list = new List<BedHistoryItem>();
            if (!IsEnabled || bedNum < 1 || bedNum > TotalBeds) return list;
            try {
                int remoteBed = (userSlot * 100) + bedNum;
                HttpWebRequest req = CreateRequest(string.Format("bed_history?bed_number=eq.{0}&order=created_at.desc&limit=50", remoteBed), "GET");
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    string json = reader.ReadToEnd();
                    var matches = Regex.Matches(json, @"\{""id"":(\d+),""bed_number"":(\d+),""reason"":""((?:\\.|[^""\\])*)"",""content"":""((?:\\.|[^""\\])*)"",""char_count"":(\d+),""created_at"":""((?:\\.|[^""\\])*)""\}", RegexOptions.Singleline);
                    foreach (Match m in matches) {
                        var item = new BedHistoryItem();
                        int rBed = int.Parse(m.Groups[2].Value);
                        item.BedNum = rBed - (userSlot * 100);
                        item.Reason = UnescapeJson(m.Groups[3].Value);
                        item.Content = UnescapeJson(m.Groups[4].Value);
                        DateTime dt;
                        if (DateTime.TryParse(m.Groups[6].Value, out dt)) item.Timestamp = dt.ToLocalTime();
                        else item.Timestamp = DateTime.Now;
                        list.Add(item);
                    }
                }
            } catch {}
            return list;
        }

        public static string EscapeJson(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                switch (c) {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    default:
                        if (c < 0x20) {
                            sb.AppendFormat("\\u{0:x4}", (int)c);
                        } else {
                            sb.Append(c);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        public static string UnescapeJsonRaw(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++) {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length) {
                    char next = s[i + 1];
                    switch (next) {
                        case '\\': sb.Append('\\'); i++; break;
                        case '"': sb.Append('"'); i++; break;
                        case '/': sb.Append('/'); i++; break;
                        case 'b': sb.Append('\b'); i++; break;
                        case 'f': sb.Append('\f'); i++; break;
                        case 'n': sb.Append('\n'); i++; break;
                        case 'r': sb.Append('\r'); i++; break;
                        case 't': sb.Append('\t'); i++; break;
                        case '<': sb.Append('<'); i++; break;
                        case '>': sb.Append('>'); i++; break;
                        case 'u':
                            if (i + 5 < s.Length) {
                                int code;
                                if (int.TryParse(s.Substring(i + 2, 4), System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out code)) {
                                    sb.Append((char)code);
                                    i += 5;
                                    break;
                                }
                            }
                            sb.Append('\\');
                            break;
                        default:
                            sb.Append(next);
                            i++;
                            break;
                    }
                } else {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        public static string UnescapeJson(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            return BedNotesManager.NormalizeNewlines(UnescapeJsonRaw(s));
        }
    }

    public class BedNotesManager : IDisposable {
        public static string NormalizeNewlines(string s) {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
        }

        private string localDir;
        private string sharedDir;
        private string historyDir;
        private FileSystemWatcher sharedWatcher;
        private Dictionary<int, string> cache = new Dictionary<int, string>();
        private object syncLock = new object();
        public event Action<int, string> OnBedChanged;

        // Multi-user & Workspace Partitioning
        private int activeUserSlot = 0;
        private string activeUsername = "admin";
        private string currentEditorName = "ผู้ดูแลระบบ (Admin)";
        public int ActiveUserSlot { get { return activeUserSlot; } }
        public string ActiveUsername { get { return activeUsername; } }
        public string CurrentEditorName { get { return currentEditorName; } set { currentEditorName = value; } }

        public void SetActiveWorkspace(int slot, string username, string editorDisplayName) {
            lock (syncLock) {
                activeUserSlot = slot;
                activeUsername = string.IsNullOrEmpty(username) ? "admin" : username.Trim().ToLowerInvariant();
                currentEditorName = string.IsNullOrEmpty(editorDisplayName) ? activeUsername : editorDisplayName;
                cache.Clear();
                lastLocalEditTime.Clear();
            }
            EnsureDirectories();
            LoadAll();
        }

        private string GetHistoryDir() {
            if (activeUserSlot == 0) return historyDir;
            return Path.Combine(localDir, "users", activeUsername, "history");
        }

        // Optimized: Background network share status caching to avoid UI thread blocking
        private volatile bool isSharedActiveCached = false;
        private System.Threading.Timer networkStatusTimer;

        // Supabase Cloud Real-time Sync
        private SupabaseSyncClient supabaseClient;
        public SupabaseSyncClient SupabaseClientInstance { get { return supabaseClient; } }
        private volatile bool isSupabaseActiveCached = false;
        private System.Threading.Timer cloudSyncTimer;
        private Dictionary<int, DateTime> lastLocalEditTime = new Dictionary<int, DateTime>();
        private Dictionary<long, long> bedSaveVersions = new Dictionary<long, long>();
        private Dictionary<long, string> lastSnapshotContentMap = new Dictionary<long, string>();
        private Dictionary<long, DateTime> lastSnapshotTimeMap = new Dictionary<long, DateTime>();
        private object cloudWriteLock = new object();
        public event Action<int, bool> OnCloudSaveCompleted;
        public event Action<bool> OnCloudStatusChanged;
        public event Action OnRow101Changed;

        private int totalBeds = 30;
        public int TotalBeds {
            get { return totalBeds; }
            set {
                int clamped = Math.Max(1, Math.Min(60, value));
                bool changed = (clamped != totalBeds);
                totalBeds = clamped;
                if (supabaseClient != null) {
                    supabaseClient.TotalBeds = totalBeds;
                    if (changed) supabaseClient.InvalidateBedCache();
                }
                if (changed) {
                    lock (syncLock) {
                        for (int i = 1; i <= totalBeds; i++) {
                            if (!cache.ContainsKey(i)) {
                                string file = GetLocalFilePath(i);
                                cache[i] = File.Exists(file) ? ReadFileSafe(file) : "";
                            }
                        }
                    }
                }
            }
        }

        public BedNotesManager(string localPath, string sharedPath, string supaUrl = "", string supaKey = "", bool supaEnabled = false, int initialBeds = 30, bool deferInitialSync = false) {
            localDir = localPath;
            sharedDir = sharedPath;
            historyDir = Path.Combine(localDir, "history");
            totalBeds = Math.Max(1, Math.Min(60, initialBeds));
            supabaseClient = new SupabaseSyncClient(supaEnabled ? supaUrl : "", supaKey, totalBeds);
            EnsureDirectories();
            CheckSharedDirectoryStatus();
            CheckSupabaseStatus();
            if (!deferInitialSync) {
                LoadAll();
                SetupWatcher();
                StartBackgroundSync();
            }
        }

        public void StartBackgroundSync() {
            SetupWatcher();
            if (networkStatusTimer == null) {
                // Periodic background check of network status (every 20s) without blocking UI thread
                networkStatusTimer = new System.Threading.Timer(_ => CheckSharedDirectoryStatus(), null, 15000, 20000);
            }
            if (cloudSyncTimer == null) {
                // Periodic Supabase Cloud Polling (every 15 seconds) for real-time sync across ward PCs & mobile
                cloudSyncTimer = new System.Threading.Timer(_ => PollSupabaseCloud(), null, 2000, 15000);
            }
        }

        public void Dispose() {
            if (networkStatusTimer != null) {
                try { networkStatusTimer.Dispose(); } catch {}
                networkStatusTimer = null;
            }
            if (cloudSyncTimer != null) {
                try { cloudSyncTimer.Dispose(); } catch {}
                cloudSyncTimer = null;
            }
            if (sharedWatcher != null) {
                try {
                    sharedWatcher.EnableRaisingEvents = false;
                    sharedWatcher.Dispose();
                } catch {}
                sharedWatcher = null;
            }
        }

        public bool IsSupabaseActive {
            get { return supabaseClient != null && supabaseClient.IsEnabled && isSupabaseActiveCached; }
        }

        public string StatusText {
            get {
                if (IsSupabaseActive) {
                    return "🟢 ☁️ Cloud ออนไลน์";
                } else if (IsSharedActive) {
                    return "🟢 🌐 LAN วอร์ด";
                } else {
                    return "🔴 💻 ออฟไลน์";
                }
            }
        }

        public string FullStatusText {
            get {
                if (IsSupabaseActive) {
                    return "🟢 ☁️ เชื่อมต่อฐานข้อมูล Supabase Cloud เรียบร้อย (ออนไลน์ ซิงค์ข้อมูลอัตโนมัติ)";
                } else if (IsSharedActive) {
                    return "🟢 🌐 เชื่อมต่อกับโฟลเดอร์ส่วนกลางของวอร์ดเรียบร้อย (LAN ออนไลน์)";
                } else {
                    return "🔴 💻 โหมดบันทึกในเครื่องนี้ (ออฟไลน์ / ยังไม่ได้เชื่อมต่อระบบคลาวด์)";
                }
            }
        }

        public void CheckSupabaseStatus() {
            if (supabaseClient == null || !supabaseClient.IsEnabled) {
                isSupabaseActiveCached = false;
                if (OnCloudStatusChanged != null) {
                    try { OnCloudStatusChanged(false); } catch {}
                }
                return;
            }
            ThreadPool.QueueUserWorkItem(_ => {
                bool ok = supabaseClient.TestConnection();
                bool changed = (isSupabaseActiveCached != ok);
                isSupabaseActiveCached = ok;
                if (changed && OnCloudStatusChanged != null) {
                    try { OnCloudStatusChanged(ok); } catch {}
                }
            });
        }

        public void UpdateSupabaseConfig(string newUrl, string newKey, bool enabled) {
            supabaseClient = new SupabaseSyncClient(enabled ? newUrl : "", newKey, totalBeds);
            CheckSupabaseStatus();
            if (supabaseClient.IsEnabled) {
                ThreadPool.QueueUserWorkItem(_ => {
                    PollSupabaseCloud();
                });
            }
        }

        public void TriggerCloudPollAsync() {
            if (supabaseClient != null && supabaseClient.IsEnabled) {
                ThreadPool.QueueUserWorkItem(_ => PollSupabaseCloud());
            }
        }

        private int cloudPollBusy;
        private DateTime cloudRetryAt = DateTime.MinValue;
        private int cloudFailures;
        public void PollSupabaseCloud() {
            if (supabaseClient == null || !supabaseClient.IsEnabled || DateTime.UtcNow < cloudRetryAt) return;
            if (Interlocked.CompareExchange(ref cloudPollBusy, 1, 0) != 0) return;
            bool row101Changed = false;
            try {
                int slot = activeUserSlot;
                var cloudNotes = supabaseClient.FetchAllBeds(slot, out row101Changed);
                cloudFailures = 0;
                cloudRetryAt = DateTime.MinValue;
                bool wasActive = isSupabaseActiveCached;
                isSupabaseActiveCached = true;
                if (!wasActive && OnCloudStatusChanged != null) {
                    try { OnCloudStatusChanged(true); } catch {}
                }
                if (cloudNotes == null || cloudNotes.Count == 0) return;

                foreach (var kvp in cloudNotes) {
                    int bed = kvp.Key;
                    string cloudContent = kvp.Value ?? "";

                    // Protect against race condition: don't overwrite if local edit occurred within 6 seconds
                    lock (syncLock) {
                        if (activeUserSlot != slot) return;
                        DateTime lastEdit;
                        if (lastLocalEditTime.TryGetValue(bed, out lastEdit)) {
                            if ((DateTime.UtcNow - lastEdit).TotalSeconds < 6.0) {
                                continue;
                            }
                        }
                    }

                    string currentLocal = "";
                    lock (syncLock) {
                        cache.TryGetValue(bed, out currentLocal);
                    }

                    if (currentLocal != cloudContent) {
                        lock (syncLock) {
                            cache[bed] = cloudContent;
                        }
                        // Save local backup file
                        string path = GetLocalFilePath(bed);
                        WriteFileSafe(path, cloudContent);

                        // Trigger real-time UI notification
                        if (OnBedChanged != null) {
                            try {
                                OnBedChanged(bed, cloudContent);
                            } catch {}
                        }
                    }
                }
            } catch {
                cloudRetryAt = DateTime.UtcNow.AddSeconds(Math.Min(120, 15 * Math.Pow(2, Math.Min(cloudFailures++, 3))));
                bool wasActive = isSupabaseActiveCached;
                isSupabaseActiveCached = false;
                if (wasActive && OnCloudStatusChanged != null) {
                    try { OnCloudStatusChanged(false); } catch {}
                }
            } finally {
                Interlocked.Exchange(ref cloudPollBusy, 0);
            }
            if (row101Changed && OnRow101Changed != null) {
                ThreadPool.QueueUserWorkItem(_ => {
                    try { OnRow101Changed(); } catch {}
                });
            }
        }

        private void CheckSharedDirectoryStatus() {
            try {
                if (string.IsNullOrEmpty(sharedDir)) {
                    isSharedActiveCached = false;
                } else {
                    isSharedActiveCached = Directory.Exists(sharedDir);
                }
            } catch {
                isSharedActiveCached = false;
            }
        }

        public void UpdateSharedPath(string newSharedPath) {
            sharedDir = newSharedPath;
            ThreadPool.QueueUserWorkItem(_ => {
                CheckSharedDirectoryStatus();
                EnsureDirectories();
                SetupWatcher();
                SyncFromShared();
            });
        }

        private void EnsureDirectories() {
            try {
                if (!Directory.Exists(localDir)) {
                    Directory.CreateDirectory(localDir);
                }
                if (!Directory.Exists(historyDir)) {
                    Directory.CreateDirectory(historyDir);
                }
                if (activeUserSlot > 0 && !string.IsNullOrEmpty(activeUsername)) {
                    string uDir = Path.Combine(localDir, "users", activeUsername);
                    if (!Directory.Exists(uDir)) Directory.CreateDirectory(uDir);
                    string uHist = Path.Combine(uDir, "history");
                    if (!Directory.Exists(uHist)) Directory.CreateDirectory(uHist);
                }
            } catch {}
            if (!string.IsNullOrEmpty(sharedDir) && isSharedActiveCached) {
                try {
                    if (!Directory.Exists(sharedDir)) {
                        Directory.CreateDirectory(sharedDir);
                    }
                } catch {}
            }
        }

        public static readonly Encoding SafeUtf8 = new UTF8Encoding(true);

        public static string ReadFileSafe(string path) {
            if (!File.Exists(path)) return "";
            try {
                byte[] bytes = File.ReadAllBytes(path);
                if (bytes.Length == 0) return "";
                string text = "";
                if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) {
                    text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
                } else {
                    try {
                        UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
                        text = strictUtf8.GetString(bytes);
                    } catch {
                        try {
                            text = Encoding.GetEncoding(874).GetString(bytes);
                        } catch {
                            text = Encoding.Default.GetString(bytes);
                        }
                    }
                }
                return NormalizeNewlines(text);
            } catch {
                return "";
            }
        }

        public static void WriteFileSafe(string path, string content) {
            try {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, NormalizeNewlines(content ?? ""), SafeUtf8);
            } catch {}
        }

        public void LoadAll() {
            lock (syncLock) {
                cache.Clear();
                SyncFromShared();

                for (int i = 1; i <= totalBeds; i++) {
                    string file = GetLocalFilePath(i);
                    if (File.Exists(file)) {
                        cache[i] = ReadFileSafe(file);
                    } else {
                        cache[i] = "";
                    }
                }
            }
            if (supabaseClient != null && supabaseClient.IsEnabled) {
                ThreadPool.QueueUserWorkItem(_ => {
                    PollSupabaseCloud();
                });
            }
        }

        public void SyncFromShared() {
            if (activeUserSlot != 0) return;
            if (string.IsNullOrEmpty(sharedDir) || !Directory.Exists(sharedDir)) return;
            try {
                for (int i = 1; i <= totalBeds; i++) {
                    string sharedFile = GetSharedFilePath(i);
                    string localFile = GetLocalFilePath(i);
                    if (File.Exists(sharedFile)) {
                        bool shouldCopy = false;
                        if (!File.Exists(localFile)) {
                            shouldCopy = true;
                        } else {
                            DateTime sharedTime = File.GetLastWriteTimeUtc(sharedFile);
                            DateTime localTime = File.GetLastWriteTimeUtc(localFile);
                            if (sharedTime > localTime) {
                                shouldCopy = true;
                            }
                        }
                        if (shouldCopy) {
                            try { File.Copy(sharedFile, localFile, true); } catch {}
                        }
                    }
                }
            } catch {}
        }

        private void SetupWatcher() {
            if (sharedWatcher != null) {
                try {
                    sharedWatcher.EnableRaisingEvents = false;
                    sharedWatcher.Dispose();
                } catch {}
                sharedWatcher = null;
            }

            if (!string.IsNullOrEmpty(sharedDir) && Directory.Exists(sharedDir)) {
                try {
                    sharedWatcher = new FileSystemWatcher(sharedDir, "bed_*.txt");
                    sharedWatcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName;
                    sharedWatcher.Changed += (s, e) => HandleFileChanged(e.FullPath);
                    sharedWatcher.Created += (s, e) => HandleFileChanged(e.FullPath);
                    sharedWatcher.EnableRaisingEvents = true;
                } catch {}
            }
        }

        private void HandleFileChanged(string fullPath) {
            if (activeUserSlot != 0) return;
            Thread.Sleep(300); // Wait for file write to complete
            int bedNum = ExtractBedNumber(Path.GetFileName(fullPath));
            if (bedNum >= 1 && bedNum <= totalBeds) {
                string content = ReadFileSafe(fullPath);
                string localFile = GetLocalFilePath(bedNum);
                WriteFileSafe(localFile, content);
                lock (syncLock) {
                    cache[bedNum] = content;
                }
                if (OnBedChanged != null) {
                    OnBedChanged(bedNum, content);
                }
            }
        }

        private int ExtractBedNumber(string fileName) {
            try {
                string name = Path.GetFileNameWithoutExtension(fileName).ToLower();
                if (name.StartsWith("bed_")) {
                    int n;
                    if (int.TryParse(name.Substring(4), out n)) {
                        return n;
                    }
                }
            } catch {}
            return -1;
        }

        public string GetBedNote(int bedNum) {
            lock (syncLock) {
                string val;
                if (cache.TryGetValue(bedNum, out val)) {
                    return NormalizeNewlines(val);
                }
                return "";
            }
        }

        public void SaveBedNote(int bedNum, string content) {
            content = NormalizeNewlines(content);
            int slot = activeUserSlot;
            string editor = currentEditorName;
            long versionKey = ((long)slot * 1000L) + bedNum;
            long myVersion = 1;
            string previousContent = "";
            lock (syncLock) {
                string existing;
                if (cache.TryGetValue(bedNum, out existing) && existing != null) {
                    previousContent = existing;
                }
                cache[bedNum] = content;
                lastLocalEditTime[bedNum] = DateTime.UtcNow;
                long prevVer;
                if (bedSaveVersions.TryGetValue(versionKey, out prevVer)) {
                    myVersion = prevVer + 1;
                }
                bedSaveVersions[versionKey] = myVersion;
            }

            // Auto-snapshot whenever existing patient text is erased or significantly deleted
            string prevTrim = (previousContent ?? "").Trim();
            string newTrim = (content ?? "").Trim();
            if (!string.IsNullOrEmpty(prevTrim) && !string.Equals(prevTrim, newTrim, StringComparison.Ordinal)) {
                if (string.IsNullOrEmpty(newTrim)) {
                    SaveHistorySnapshot(bedNum, "🗑️ สำรองอัตโนมัติก่อนข้อความถูกลบทั้งหมด", previousContent);
                } else if (prevTrim.Length - newTrim.Length >= 15) {
                    SaveHistorySnapshot(bedNum, string.Format("✂️ สำรองอัตโนมัติก่อนลบข้อความ (หายไป {0} ตัวอักษร)", prevTrim.Length - newTrim.Length), previousContent);
                }
            }

            // 1. Save local cache (UTF-8 with BOM) - Fast local disk I/O (< 1ms)
            string localFile = GetLocalFilePath(bedNum);
            WriteFileSafe(localFile, content);

            // 2. Supabase Cloud Sync in background thread (serialized + monotonic version guard)
            var clientRef = supabaseClient;
            if (clientRef != null && clientRef.IsEnabled) {
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = false;
                    bool skipped = false;
                    lock (cloudWriteLock) {
                        lock (syncLock) {
                            long latestVer;
                            if (bedSaveVersions.TryGetValue(versionKey, out latestVer) && latestVer != myVersion) {
                                skipped = true;
                            }
                        }
                        if (!skipped) {
                            try {
                                ok = clientRef.SaveBed(bedNum, content, slot, editor);
                            } catch {}
                        }
                    }
                    if (!skipped && OnCloudSaveCompleted != null) {
                        try { OnCloudSaveCompleted(bedNum, ok); } catch {}
                    }
                });
            }

            // 3. Save to network share asynchronously in background thread
            // Never freeze the UI thread waiting for LAN/SMB!
            string sDir = sharedDir;
            if (isSharedActiveCached && !string.IsNullOrEmpty(sDir) && slot == 0) {
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        string sharedFile = GetSharedFilePath(bedNum);
                        WriteFileSafe(sharedFile, content);
                    } catch {}
                });
            }
        }

        public void ClearBedNote(int bedNum) {
            string cur = GetBedNote(bedNum);
            if (!string.IsNullOrEmpty(cur) && !string.IsNullOrEmpty(cur.Trim())) {
                SaveHistorySnapshot(bedNum, "ก่อนล้างข้อมูลเตียง (Clear)", cur);
            }
            SaveBedNote(bedNum, "");
        }

        public bool MoveOrSwapBed(int fromBed, int toBed, bool isSwap, out string message) {
            message = "";
            if (fromBed < 1 || fromBed > totalBeds || toBed < 1 || toBed > totalBeds) {
                message = string.Format("หมายเลขเตียงไม่ถูกต้อง (ต้องอยู่ระหว่างเตียง 1 ถึง {0})", totalBeds);
                return false;
            }
            if (fromBed == toBed) {
                message = "เตียงต้นทางและเตียงปลายทางต้องเป็นคนละเตียงกัน";
                return false;
            }

            string fromNote = GetBedNote(fromBed);
            string toNote = GetBedNote(toBed);

            bool fromHasData = !string.IsNullOrEmpty(fromNote) && !string.IsNullOrEmpty(fromNote.Trim());
            bool toHasData = !string.IsNullOrEmpty(toNote) && !string.IsNullOrEmpty(toNote.Trim());

            if (!fromHasData && !toHasData) {
                message = string.Format("เตียง {0} และเตียง {1} ทั้งสองเตียงยังไม่มีข้อมูลผู้ป่วย", fromBed, toBed);
                return false;
            }

            if (isSwap) {
                if (fromHasData) {
                    SaveHistorySnapshot(fromBed, string.Format("สลับเตียงกับเตียง {0} (ข้อมูลเดิม)", toBed), fromNote);
                }
                if (toHasData) {
                    SaveHistorySnapshot(toBed, string.Format("สลับเตียงกับเตียง {0} (ข้อมูลเดิม)", fromBed), toNote);
                }

                SaveBedNote(fromBed, toNote);
                SaveBedNote(toBed, fromNote);

                if (OnBedChanged != null) {
                    try { OnBedChanged(fromBed, toNote); } catch {}
                    try { OnBedChanged(toBed, fromNote); } catch {}
                }

                message = string.Format("สลับข้อมูลระหว่างเตียง {0} และเตียง {1} เรียบร้อยแล้ว", fromBed, toBed);
            } else {
                if (fromHasData) {
                    SaveHistorySnapshot(fromBed, string.Format("ย้ายข้อมูลไปยังเตียง {0}", toBed), fromNote);
                }
                if (toHasData) {
                    SaveHistorySnapshot(toBed, string.Format("รับย้ายข้อมูลมาจากเตียง {0} (สำรองข้อมูลเดิมของเตียง {1})", fromBed, toBed), toNote);
                }

                SaveBedNote(toBed, fromNote);
                SaveBedNote(fromBed, "");

                if (OnBedChanged != null) {
                    try { OnBedChanged(fromBed, ""); } catch {}
                    try { OnBedChanged(toBed, fromNote); } catch {}
                }

                message = string.Format("ย้ายข้อมูลจากเตียง {0} ไปยังเตียง {1} สำเร็จแล้ว", fromBed, toBed);
            }
            return true;
        }

        public void SaveHistorySnapshot(int bedNum, string reason, string content) {
            if (string.IsNullOrEmpty(content) || string.IsNullOrEmpty(content.Trim())) return;
            content = NormalizeNewlines(content);
            int slot = activeUserSlot;
            long snapKey = ((long)slot * 1000L) + bedNum;
            string trimmed = content.Trim();
            lock (syncLock) {
                string lastContent;
                DateTime lastTime;
                if (lastSnapshotContentMap.TryGetValue(snapKey, out lastContent) &&
                    lastSnapshotTimeMap.TryGetValue(snapKey, out lastTime) &&
                    string.Equals(lastContent, trimmed, StringComparison.Ordinal) &&
                    (DateTime.UtcNow - lastTime).TotalSeconds < 12) {
                    return;
                }
                lastSnapshotContentMap[snapKey] = trimmed;
                lastSnapshotTimeMap[snapKey] = DateTime.UtcNow;
            }
            try {
                string hDir = GetHistoryDir();
                if (!Directory.Exists(hDir)) Directory.CreateDirectory(hDir);
                string histFile = Path.Combine(hDir, string.Format("bed_{0:D2}_history.txt", bedNum));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("=== SNAPSHOT_START ===");
                sb.AppendLine("Timestamp=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
                sb.AppendLine("Reason=" + (reason ?? "บันทึกข้อมูล"));
                sb.AppendLine("=== CONTENT ===");
                sb.AppendLine(content.TrimEnd());
                sb.AppendLine("=== SNAPSHOT_END ===");
                File.AppendAllText(histFile, sb.ToString(), SafeUtf8);

                if (supabaseClient != null && supabaseClient.IsEnabled) {
                    ThreadPool.QueueUserWorkItem(_ => {
                        try {
                            supabaseClient.SaveHistory(bedNum, reason, content, slot);
                        } catch {}
                    });
                }
            } catch {}
        }

        public List<BedHistoryItem> GetBedHistory(int bedNum) {
            int slot = activeUserSlot;
            List<BedHistoryItem> combined = new List<BedHistoryItem>();

            // 1. Read local history file first so recent/offline snapshots are always available
            string hDir = GetHistoryDir();
            string histFile = Path.Combine(hDir, string.Format("bed_{0:D2}_history.txt", bedNum));
            if (File.Exists(histFile)) {
                try {
                    string text = ReadFileSafe(histFile);
                    string[] blocks = text.Split(new string[] { "=== SNAPSHOT_START ===" }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string block in blocks) {
                        int endIdx = block.IndexOf("=== SNAPSHOT_END ===");
                        string b = (endIdx >= 0 ? block.Substring(0, endIdx) : block).Trim();
                        if (string.IsNullOrEmpty(b)) continue;

                        DateTime ts = DateTime.Now;
                        string reason = "บันทึกข้อมูล";
                        string content = "";

                        using (StringReader sr = new StringReader(b)) {
                            string line;
                            bool inContent = false;
                            StringBuilder contentSb = new StringBuilder();
                            while ((line = sr.ReadLine()) != null) {
                                if (!inContent) {
                                    if (line.StartsWith("Timestamp=")) {
                                        DateTime dt;
                                        if (DateTime.TryParse(line.Substring(10).Trim(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt)) {
                                            ts = dt;
                                        }
                                    } else if (line.StartsWith("Reason=")) {
                                        reason = line.Substring(7).Trim();
                                    } else if (line.StartsWith("=== CONTENT ===")) {
                                        inContent = true;
                                    }
                                } else {
                                    contentSb.AppendLine(line);
                                }
                            }
                            content = NormalizeNewlines(contentSb.ToString().TrimEnd());
                        }

                        if (!string.IsNullOrEmpty(content)) {
                            BedHistoryItem item = new BedHistoryItem();
                            item.BedNum = bedNum;
                            item.Timestamp = ts;
                            item.Reason = reason;
                            item.Content = content;
                            combined.Add(item);
                        }
                    }
                } catch {}
            }

            // 2. Merge Supabase Cloud history (from web/mobile or other PCs)
            if (supabaseClient != null && supabaseClient.IsEnabled) {
                try {
                    var cloudHist = supabaseClient.FetchHistory(bedNum, slot);
                    if (cloudHist != null && cloudHist.Count > 0) {
                        foreach (var cItem in cloudHist) {
                            if (cItem == null || string.IsNullOrWhiteSpace(cItem.Content)) continue;
                            cItem.Content = NormalizeNewlines(cItem.Content.TrimEnd());
                            combined.Add(cItem);
                        }
                    }
                } catch {}
            }

            // 3. Sort newest first and deduplicate identical snapshots captured within 90 seconds
            combined.Sort((a, b) => b.Timestamp.CompareTo(a.Timestamp));
            List<BedHistoryItem> result = new List<BedHistoryItem>();
            foreach (var item in combined) {
                bool isDup = false;
                string norm = (item.Content ?? "").Trim();
                for (int i = 0; i < result.Count; i++) {
                    if (Math.Abs((result[i].Timestamp - item.Timestamp).TotalSeconds) <= 90 &&
                        string.Equals((result[i].Content ?? "").Trim(), norm, StringComparison.Ordinal)) {
                        isDup = true;
                        break;
                    }
                }
                if (!isDup) {
                    result.Add(item);
                    if (result.Count >= 80) break;
                }
            }
            return result;
        }

        public string GetLocalFilePath(int bedNum) {
            if (activeUserSlot == 0) {
                return Path.Combine(localDir, string.Format("bed_{0:D2}.txt", bedNum));
            }
            return Path.Combine(localDir, "users", activeUsername, string.Format("bed_{0:D2}.txt", bedNum));
        }

        public string GetSharedFilePath(int bedNum) {
            return Path.Combine(sharedDir, string.Format("bed_{0:D2}.txt", bedNum));
        }

        public bool HasNote(int bedNum) {
            lock (syncLock) {
                string s;
                if (cache.TryGetValue(bedNum, out s)) {
                    return !string.IsNullOrWhiteSpace(s);
                }
                return false;
            }
        }

        public string GetPreview(int bedNum) {
            string note = GetBedNote(bedNum).Trim();
            if (string.IsNullOrEmpty(note)) return "(เตียงว่าง - ยังไม่มีข้อมูล)";
            string[] lines = note.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0) return "(เตียงว่าง)";
            if (lines.Length == 1) return lines[0];
            return lines[0] + " | " + lines[1];
        }

        public string LocalDir { get { return localDir; } }
        public string SharedDir { get { return sharedDir; } }
        public bool IsSharedActive { get { return isSharedActiveCached; } }
    }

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

                string combinedContent = "{\"version\":\"2.3.6\",\"categories\":" + jsonTpl + ",\"raw_text\":\"" + sbRaw.ToString() + "\"}";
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

    public static class BedColorHelper {
        public struct BedTheme {
            public Color Primary;     // Strong badge color / selected header
            public Color SoftBg;      // Soft background for bed button with data
            public Color Border;      // Border color
            public Color TextDark;    // Contrast dark text for soft background
            public string ZoneName;   // Zone description
        }

        private static readonly BedTheme[] Themes = new BedTheme[] {
            // Bed 1, 11, 21 - Sky Blue
            new BedTheme {
                Primary = Color.FromArgb(2, 132, 199),
                SoftBg = Color.FromArgb(240, 249, 255),
                Border = Color.FromArgb(186, 230, 253),
                TextDark = Color.FromArgb(3, 105, 161),
                ZoneName = ""
            },
            // Bed 2, 12, 22 - Emerald Green
            new BedTheme {
                Primary = Color.FromArgb(16, 185, 129),
                SoftBg = Color.FromArgb(236, 253, 245),
                Border = Color.FromArgb(167, 243, 208),
                TextDark = Color.FromArgb(4, 120, 87),
                ZoneName = ""
            },
            // Bed 3, 13, 23 - Royal Indigo
            new BedTheme {
                Primary = Color.FromArgb(99, 102, 241),
                SoftBg = Color.FromArgb(238, 242, 255),
                Border = Color.FromArgb(199, 210, 254),
                TextDark = Color.FromArgb(67, 56, 202),
                ZoneName = ""
            },
            // Bed 4, 14, 24 - Amber Gold
            new BedTheme {
                Primary = Color.FromArgb(217, 119, 6),
                SoftBg = Color.FromArgb(254, 243, 199),
                Border = Color.FromArgb(253, 230, 138),
                TextDark = Color.FromArgb(180, 83, 9),
                ZoneName = ""
            },
            // Bed 5, 15, 25 - Rose Crimson
            new BedTheme {
                Primary = Color.FromArgb(225, 29, 72),
                SoftBg = Color.FromArgb(255, 241, 242),
                Border = Color.FromArgb(254, 205, 211),
                TextDark = Color.FromArgb(190, 18, 60),
                ZoneName = ""
            },
            // Bed 6, 16, 26 - Violet Purple
            new BedTheme {
                Primary = Color.FromArgb(147, 51, 234),
                SoftBg = Color.FromArgb(250, 245, 255),
                Border = Color.FromArgb(233, 213, 255),
                TextDark = Color.FromArgb(126, 34, 206),
                ZoneName = ""
            },
            // Bed 7, 17, 27 - Cyan Turquoise
            new BedTheme {
                Primary = Color.FromArgb(14, 165, 233),
                SoftBg = Color.FromArgb(240, 253, 250),
                Border = Color.FromArgb(153, 246, 228),
                TextDark = Color.FromArgb(15, 118, 110),
                ZoneName = ""
            },
            // Bed 8, 18, 28 - Coral Tangerine
            new BedTheme {
                Primary = Color.FromArgb(234, 88, 12),
                SoftBg = Color.FromArgb(255, 247, 237),
                Border = Color.FromArgb(254, 215, 170),
                TextDark = Color.FromArgb(194, 65, 12),
                ZoneName = ""
            },
            // Bed 9, 19, 29 - Forest Teal
            new BedTheme {
                Primary = Color.FromArgb(13, 148, 136),
                SoftBg = Color.FromArgb(240, 253, 250),
                Border = Color.FromArgb(153, 246, 228),
                TextDark = Color.FromArgb(17, 94, 89),
                ZoneName = ""
            },
            // Bed 10, 20, 30 - Warm Fuchsia
            new BedTheme {
                Primary = Color.FromArgb(192, 38, 211),
                SoftBg = Color.FromArgb(253, 244, 255),
                Border = Color.FromArgb(245, 208, 254),
                TextDark = Color.FromArgb(134, 25, 143),
                ZoneName = ""
            }
        };

        public static BedTheme GetTheme(int bedNum) {
            if (bedNum <= 0) {
                // General / Ward
                return new BedTheme {
                    Primary = Color.FromArgb(71, 85, 105),
                    SoftBg = Color.FromArgb(241, 245, 249),
                    Border = Color.FromArgb(203, 213, 225),
                    TextDark = Color.FromArgb(30, 41, 59),
                    ZoneName = ""
                };
            }
            int index = (bedNum - 1) % Themes.Length;
            return Themes[index];
        }
    }

    
    // ==========================================
    // Mobile & Web Portal QR Code Dialog
    // ==========================================
    public class MobilePortalDialog : Form {
        public MobilePortalDialog() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "📱 ใช้งานบนมือถือ & แท็บเล็ต (Mobile & Web Portal)";
            this.Size = new Size(460, 520);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Segoe UI", 9.5f);

            string portalUrl = "https://oatzilla.github.io/Medical_Text_Expander/";

            Label lblTitle = new Label();
            lblTitle.Text = "สแกน QR Code เพื่อเปิดดูบนมือถือ";
            lblTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(15, 23, 42);
            lblTitle.Location = new Point(20, 16);
            lblTitle.Size = new Size(400, 28);
            lblTitle.TextAlign = ContentAlignment.MiddleCenter;
            this.Controls.Add(lblTitle);

            Label lblDesc = new Label();
            int bedsCount = (Program.CurrentContext != null) ? Program.CurrentContext.TotalBeds : 30;
            lblDesc.Text = string.Format("แพทย์และพยาบาลสามารถเปิดกล้องมือถือสแกนรูปด้านล่าง\nเพื่อดูและลงบันทึกเตียง 1-{0} จากที่บ้านหรือนอก รพ. ได้ทันที", bedsCount);
            lblDesc.Font = new Font("Segoe UI", 9f);
            lblDesc.ForeColor = Color.FromArgb(100, 116, 139);
            lblDesc.Location = new Point(20, 48);
            lblDesc.Size = new Size(400, 40);
            lblDesc.TextAlign = ContentAlignment.MiddleCenter;
            this.Controls.Add(lblDesc);

            PictureBox picQr = new PictureBox();
            picQr.Location = new Point(130, 96);
            picQr.Size = new Size(180, 180);
            picQr.SizeMode = PictureBoxSizeMode.Zoom;
            picQr.BorderStyle = BorderStyle.FixedSingle;
            this.Controls.Add(picQr);

            ThreadPool.QueueUserWorkItem(_ => {
                try {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string qrApi = "https://api.qrserver.com/v1/create-qr-code/?size=180x180&data=" + Uri.EscapeDataString(portalUrl);
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(qrApi);
                    req.Timeout = 6000;
                    using (var resp = req.GetResponse())
                    using (var stream = resp.GetResponseStream())
                    using (Image tmpImg = Image.FromStream(stream)) {
                        Bitmap bmp = new Bitmap(tmpImg);
                        if (this.IsHandleCreated && !this.IsDisposed) {
                            this.BeginInvoke(new Action(() => {
                                if (!this.IsDisposed) {
                                    Image old = picQr.Image;
                                    picQr.Image = bmp;
                                    if (old != null) old.Dispose();
                                } else {
                                    bmp.Dispose();
                                }
                            }));
                        } else {
                            bmp.Dispose();
                        }
                    }
                } catch {}
            });

            TextBox txtUrl = new TextBox();
            txtUrl.Text = portalUrl;
            txtUrl.ReadOnly = true;
            txtUrl.Location = new Point(35, 295);
            txtUrl.Size = new Size(375, 27);
            txtUrl.Font = new Font("Segoe UI", 9.5f);
            txtUrl.TextAlign = HorizontalAlignment.Center;
            this.Controls.Add(txtUrl);

            Button btnCopyLink = new Button();
            btnCopyLink.Text = "📋 คัดลอกลิงก์";
            btnCopyLink.Location = new Point(45, 340);
            btnCopyLink.Size = new Size(160, 38);
            btnCopyLink.BackColor = Color.FromArgb(241, 245, 249);
            btnCopyLink.FlatStyle = FlatStyle.Flat;
            btnCopyLink.Cursor = Cursors.Hand;
            btnCopyLink.Click += (s, e) => {
                try {
                    Clipboard.SetText(portalUrl);
                    MessageBox.Show("คัดลอกลิงก์เรียบร้อยแล้ว ส่งต่อใน LINE กลุ่มวอร์ดได้ทันทีครับ", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                } catch {}
            };
            this.Controls.Add(btnCopyLink);

            Button btnOpenBrowser = new Button();
            btnOpenBrowser.Text = "🌐 เปิดบนเบราว์เซอร์";
            btnOpenBrowser.Location = new Point(225, 340);
            btnOpenBrowser.Size = new Size(185, 38);
            btnOpenBrowser.BackColor = Color.FromArgb(13, 148, 136);
            btnOpenBrowser.ForeColor = Color.White;
            btnOpenBrowser.FlatStyle = FlatStyle.Flat;
            btnOpenBrowser.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnOpenBrowser.Cursor = Cursors.Hand;
            btnOpenBrowser.Click += (s, e) => {
                try { System.Diagnostics.Process.Start(portalUrl); } catch {}
            };
            this.Controls.Add(btnOpenBrowser);

            Button btnClose = new Button();
            btnClose.Text = "ปิดหน้าต่าง";
            btnClose.Location = new Point(165, 410);
            btnClose.Size = new Size(120, 36);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);
        }
    }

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

    [Serializable]
    public class BedDragDropData {
        public int SourceBed { get; set; }
        public BedDragDropData(int sourceBed) {
            SourceBed = sourceBed;
        }
    }

    public class WardUserItem {
        public string Id { get; set; }
        public string Username { get; set; }
        public string PasswordHash { get; set; }
        public string DisplayName { get; set; }
        public string Email { get; set; }
        public string Role { get; set; } // "admin" or "user"
        public int UserSlot { get; set; } // 0 = Admin (beds 1-30), 2..N = Other users
        public bool IsActive { get; set; }
        public string CreatedAt { get; set; }
        public string LastLoginAt { get; set; }
        public string RegisteredVia { get; set; } // "self" or "admin"

        public WardUserItem() {
            Id = "u_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            Username = "";
            PasswordHash = "";
            DisplayName = "";
            Email = "";
            Role = "user";
            UserSlot = 2;
            IsActive = true;
            CreatedAt = DateTime.UtcNow.ToString("o");
            LastLoginAt = "";
            RegisteredVia = "self";
        }
    }

    public static class EmailOtpService {
        public static string MaskEmail(string email) {
            if (string.IsNullOrEmpty(email) || !email.Contains("@")) return email ?? "";
            var parts = email.Split('@');
            string name = parts[0];
            string domain = parts[1];
            if (name.Length <= 2) {
                return name[0] + "***@" + domain;
            }
            return name.Substring(0, 2) + "****" + name.Substring(name.Length - 1) + "@" + domain;
        }

        public static bool SendOtpEmail(string apiKey, string sender, string toEmail, string toName, string otp, out string error) {
            error = "";
            if (string.IsNullOrEmpty(apiKey)) {
                error = "ยังไม่ได้ระบุ Email API Key (Resend / Brevo) ในการตั้งค่าระบบ";
                return false;
            }
            if (string.IsNullOrEmpty(toEmail)) {
                error = "บัญชีนี้ยังไม่ได้ระบุที่อยู่อีเมล";
                return false;
            }

            try {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                string key = apiKey.Trim();
                bool isBrevo = key.StartsWith("xkeysib-", StringComparison.OrdinalIgnoreCase);

                string subject = string.Format("[Medical Text Expander] รหัส OTP รีเซ็ตรหัสผ่าน: {0}", otp);
                string html = string.Format(
                    "<div style=\"font-family:'Segoe UI', Tahoma, Geneva, Verdana, sans-serif; max-width:540px; margin:0 auto; padding:24px; border:1px solid #e2e8f0; border-radius:10px; background-color:#ffffff;\">" +
                    "<div style=\"background:linear-gradient(135deg, #0d9488, #14b8a6); padding:16px 20px; border-radius:8px 8px 0 0; color:#ffffff;\">" +
                    "<h2 style=\"margin:0; font-size:18px;\">🏥 Medical Text Expander</h2>" +
                    "<p style=\"margin:4px 0 0 0; font-size:12px; opacity:0.9;\">ระบบบันทึกและจัดการข้อมูลผู้ป่วยรายเตียง (Ward System)</p>" +
                    "</div>" +
                    "<div style=\"padding:24px 10px;\">" +
                    "<p style=\"font-size:15px; color:#1e293b;\">สวัสดีคุณ <strong>{0}</strong>,</p>" +
                    "<p style=\"font-size:14px; color:#475569;\">ระบบได้รับคำขอรีเซ็ตรหัสผ่านเข้าสู่ระบบของคุณ รหัส OTP สำหรับยืนยันตัวตนคือ:</p>" +
                    "<div style=\"background-color:#f0fdfa; border:2px dashed #0d9488; border-radius:8px; padding:16px; text-align:center; margin:20px 0;\">" +
                    "<span style=\"font-size:32px; font-weight:bold; letter-spacing:6px; color:#0f766e;\">{1}</span>" +
                    "</div>" +
                    "<p style=\"font-size:13px; color:#64748b;\">⏱️ รหัส OTP นี้มีอายุการใช้งาน <strong>10 นาที</strong> นับจากเวลาที่ส่ง</p>" +
                    "<p style=\"font-size:12px; color:#94a3b8; border-top:1px solid #f1f5f9; padding-top:12px; margin-top:20px;\">หากคุณไม่ได้ส่งคำขอนี้ โปรดเพิกเฉยต่ออีเมลฉบับนี้ รหัสผ่านเดิมของคุณจะยังคงปลอดภัย</p>" +
                    "</div>" +
                    "</div>",
                    System.Security.SecurityElement.Escape(toName ?? "ผู้ใช้งาน"),
                    otp
                );

                string senderEmail = "generalorthopedics.tuh@gmail.com";
                string senderName = "Medical Text Expander";
                if (!string.IsNullOrEmpty(sender)) {
                    string s = sender.Trim().Replace("\\u003c", "<").Replace("\\u003e", ">").Replace("\\<", "<").Replace("\\>", ">");
                    Match mEmail = Regex.Match(s, @"[a-zA-Z0-9._%+-]+@[a-zA-Z0-9.-]+\.[a-zA-Z]{2,}");
                    if (mEmail.Success) {
                        senderEmail = mEmail.Value.Trim();
                    }
                    int idx1 = s.IndexOf('<');
                    if (idx1 > 0) {
                        string n = s.Substring(0, idx1).Trim();
                        if (!string.IsNullOrEmpty(n)) senderName = n;
                    }
                }
                if (string.IsNullOrEmpty(senderName)) senderName = "Medical Text Expander";
                if (string.IsNullOrEmpty(senderEmail)) senderEmail = "generalorthopedics.tuh@gmail.com";

                if (isBrevo) {
                    string jsonBody = "{" +
                        "\"sender\":{\"name\":\"" + SupabaseSyncClient.EscapeJson(senderName) + "\",\"email\":\"" + SupabaseSyncClient.EscapeJson(senderEmail) + "\"}," +
                        "\"to\":[{\"email\":\"" + SupabaseSyncClient.EscapeJson(toEmail.Trim()) + "\",\"name\":\"" + SupabaseSyncClient.EscapeJson(toName ?? "User") + "\"}]," +
                        "\"subject\":\"" + SupabaseSyncClient.EscapeJson(subject) + "\"," +
                        "\"htmlContent\":\"" + SupabaseSyncClient.EscapeJson(html) + "\"" +
                        "}";

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.brevo.com/v3/smtp/email");
                    req.Method = "POST";
                    req.ContentType = "application/json; charset=utf-8";
                    req.Headers["api-key"] = key;
                    req.Accept = "application/json";
                    byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                    req.ContentLength = bytes.Length;
                    using (var st = req.GetRequestStream()) {
                        st.Write(bytes, 0, bytes.Length);
                    }
                    using (var resp = (HttpWebResponse)req.GetResponse()) {
                        return ((int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300);
                    }
                } else {
                    string fromAddress = string.Format("{0} <{1}>", senderName, senderEmail);

                    string jsonBody = "{" +
                        "\"from\":\"" + SupabaseSyncClient.EscapeJson(fromAddress) + "\"," +
                        "\"to\":[\"" + SupabaseSyncClient.EscapeJson(toEmail.Trim()) + "\"]," +
                        "\"subject\":\"" + SupabaseSyncClient.EscapeJson(subject) + "\"," +
                        "\"html\":\"" + SupabaseSyncClient.EscapeJson(html) + "\"" +
                        "}";

                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create("https://api.resend.com/emails");
                    req.Method = "POST";
                    req.ContentType = "application/json; charset=utf-8";
                    req.Headers["Authorization"] = "Bearer " + key;
                    byte[] bytes = Encoding.UTF8.GetBytes(jsonBody);
                    req.ContentLength = bytes.Length;
                    using (var st = req.GetRequestStream()) {
                        st.Write(bytes, 0, bytes.Length);
                    }
                    using (var resp = (HttpWebResponse)req.GetResponse()) {
                        return ((int)resp.StatusCode >= 200 && (int)resp.StatusCode < 300);
                    }
                }
            } catch (WebException wex) {
                string respBody = "";
                try {
                    if (wex.Response != null) {
                        using (var reader = new StreamReader(wex.Response.GetResponseStream(), Encoding.UTF8)) {
                            respBody = reader.ReadToEnd();
                        }
                    }
                } catch {}
                error = string.Format("ส่งอีเมลไม่สำเร็จ ({0}): {1}", wex.Message, respBody);
                return false;
            } catch (Exception ex) {
                error = "ส่งอีเมลไม่สำเร็จ: " + ex.Message;
                return false;
            }
        }
    }

    public class WardUserManager {
        private List<WardUserItem> users = new List<WardUserItem>();
        private WardUserItem currentUser;
        private WardUserItem activeWorkspaceUser;
        private string catalogFilePath;
        private string sessionFilePath;
        private SupabaseSyncClient supabase;
        private ExpanderContext context;
        private object userLock = new object();

        public string EmailApiKey { get; set; }
        public string EmailSender { get; set; }

        private string activeOtpUsername = "";
        private string activeOtpCode = "";
        private DateTime activeOtpExpiresAt = DateTime.MinValue;
        private int activeOtpFailedAttempts = 0;

        public void SetSupabaseClient(SupabaseSyncClient client) {
            supabase = client;
        }

        public event Action<WardUserItem> OnUserLoggedIn;
        public event Action<int, string, string> OnWorkspaceChanged;
        public event Action OnUserListChanged;

        public WardUserItem CurrentUser { get { return currentUser; } }
        public WardUserItem ActiveWorkspaceUser { get { return activeWorkspaceUser ?? currentUser; } }
        public bool IsAdminLoggedIn { get { return currentUser != null && currentUser.Role == "admin"; } }
        public bool IsInspectingOtherUser {
            get {
                return activeWorkspaceUser != null && currentUser != null &&
                       !string.Equals(activeWorkspaceUser.Username, currentUser.Username, StringComparison.OrdinalIgnoreCase);
            }
        }

        public WardUserManager(string appBaseDir, SupabaseSyncClient supabaseClient, ExpanderContext ctx = null) {
            catalogFilePath = Path.Combine(appBaseDir, "users_catalog.json");
            sessionFilePath = Path.Combine(appBaseDir, "session_user.json");
            supabase = supabaseClient;
            context = ctx;
            EmailApiKey = "";
            EmailSender = "";
            LoadCatalog();
            RestoreSession();
        }

        public static string HashPassword(string password) {
            if (string.IsNullOrEmpty(password)) return "";
            using (SHA256 sha = SHA256.Create()) {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(password));
                StringBuilder sb = new StringBuilder();
                foreach (byte b in bytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public List<WardUserItem> GetAllUsers() {
            lock (userLock) {
                return new List<WardUserItem>(users);
            }
        }

        public void LoadCatalog() {
            LoadCatalog(true);
        }

        public void LoadCatalog(bool applyWardConfig) {
            string json = "";
            if (supabase != null && supabase.IsEnabled) {
                try {
                    json = supabase.FetchRow101UsersJson();
                } catch {}
            }
            if (!string.IsNullOrEmpty(json) && json.Contains("\"users\"")) {
                var loaded = ParseUsersCatalog(json);
                ParseEmailConfigFromJson(json);
                if (applyWardConfig) ParseWardConfigFromJson(json);
                if (loaded != null && loaded.Count > 0) {
                    lock (userLock) {
                        users = loaded;
                    }
                    try { File.WriteAllText(catalogFilePath, json, BedNotesManager.SafeUtf8); } catch {}
                }
            } else if (File.Exists(catalogFilePath)) {
                try {
                    string localJson = BedNotesManager.ReadFileSafe(catalogFilePath);
                    var loaded = ParseUsersCatalog(localJson);
                    ParseEmailConfigFromJson(localJson);
                    if (applyWardConfig) ParseWardConfigFromJson(localJson);
                    if (loaded != null && loaded.Count > 0) {
                        lock (userLock) {
                            users = loaded;
                        }
                    }
                } catch {}
            }

            lock (userLock) {
                if (users.Count == 0) {
                    var admin = new WardUserItem {
                        Id = "u_admin",
                        Username = "admin",
                        PasswordHash = HashPassword("admin"),
                        DisplayName = "ผู้ดูแลระบบ (Admin)",
                        Role = "admin",
                        UserSlot = 0,
                        IsActive = true,
                        CreatedAt = DateTime.UtcNow.ToString("o"),
                        LastLoginAt = "",
                        RegisteredVia = "admin"
                    };
                    users.Add(admin);
                    SaveCatalogInternal();
                }
            }
        }

        private void ParseEmailConfigFromJson(string json) {
            if (string.IsNullOrEmpty(json)) return;
            Match mCfg = Regex.Match(json, @"""email_config""\s*:\s*\{([^}]+)\}", RegexOptions.Singleline);
            if (mCfg.Success) {
                string c = mCfg.Groups[1].Value;
                string k = ExtractJsonProp(c, "api_key");
                string s = ExtractJsonProp(c, "sender");
                if (!string.IsNullOrEmpty(k)) EmailApiKey = k;
                if (!string.IsNullOrEmpty(s)) EmailSender = s.Replace("\\u003c", "<").Replace("\\u003e", ">").Replace("\\<", "<").Replace("\\>", ">");
            }
        }

        private void ParseWardConfigFromJson(string json) {
            if (string.IsNullOrEmpty(json)) return;
            Match mCfg = Regex.Match(json, @"""ward_config""\s*:\s*\{([^}]+)\}", RegexOptions.Singleline);
            if (mCfg.Success) {
                string c = mCfg.Groups[1].Value;
                string tb = ExtractJsonProp(c, "total_beds");
                int b;
                if (int.TryParse(tb, out b) && b >= 1 && b <= 60) {
                    if (context != null && context.TotalBeds != b) {
                        context.TotalBeds = b;
                    }
                }
            }
        }

        private void RestoreSession() {
            currentUser = null;
            activeWorkspaceUser = null;
            string lastUser = "";
            if (File.Exists(sessionFilePath)) {
                try {
                    lastUser = File.ReadAllText(sessionFilePath).Trim();
                } catch {}
            }
            if (!string.IsNullOrEmpty(lastUser)) {
                lock (userLock) {
                    var found = users.Find(u => string.Equals(u.Username, lastUser, StringComparison.OrdinalIgnoreCase));
                    if (found != null && found.IsActive) {
                        currentUser = found;
                        activeWorkspaceUser = found;
                    } else {
                        ClearSession();
                    }
                }
            }
        }

        public void SaveSession(string username) {
            try {
                File.WriteAllText(sessionFilePath, username ?? "");
            } catch {}
        }

        public void ClearSession() {
            try {
                if (File.Exists(sessionFilePath)) {
                    File.Delete(sessionFilePath);
                }
            } catch {}
        }

        public bool Login(string username, string password, out string error) {
            return Login(username, password, true, out error);
        }

        public bool Login(string username, string password, bool rememberMe, out string error) {
            error = "";
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(password)) {
                error = "กรุณากรอกชื่อผู้ใช้และรหัสผ่าน";
                return false;
            }
            // Refresh Row 101 first so stale clients never clobber ward_config.total_beds back to 30
            LoadCatalog(true);

            string uName = username.Trim().ToLowerInvariant();
            WardUserItem match = null;
            lock (userLock) {
                match = users.Find(u => string.Equals(u.Username, uName, StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrEmpty(u.DisplayName) && string.Equals(u.DisplayName.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase)));
            }
            if (match == null) {
                error = "ไม่พบบัญชีผู้ใช้นี้ในระบบ กรุณาตรวจสอบหรือลงทะเบียนใหม่";
                return false;
            }
            if (!match.IsActive) {
                error = "บัญชีผู้ใช้นี้ถูกระงับการใช้งาน กรุณาติดต่อผู้ดูแลระบบ";
                return false;
            }

            string hash = HashPassword(password);
            bool passValid = string.Equals(match.PasswordHash, hash, StringComparison.OrdinalIgnoreCase);

            // Ward emergency Master PIN fallback for Admin (never mutates stored password_hash in Row 101)
            if (!passValid && match.Role == "admin") {
                string hash9844 = HashPassword("9844");
                string hashAdmin = HashPassword("admin");
                if (string.Equals(hash, hash9844, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hash, hashAdmin, StringComparison.OrdinalIgnoreCase) ||
                    (context != null && context.VerifyAdminPassword(password))) {
                    passValid = true;
                }
            }

            if (!passValid) {
                error = "รหัสผ่านไม่ถูกต้อง";
                return false;
            }

            match.LastLoginAt = DateTime.UtcNow.ToString("o");
            SaveCatalogInternal();

            currentUser = match;
            activeWorkspaceUser = match;
            if (rememberMe) {
                SaveSession(match.Username);
            } else {
                ClearSession();
            }

            if (OnUserLoggedIn != null) {
                try { OnUserLoggedIn(currentUser); } catch {}
            }
            if (OnWorkspaceChanged != null) {
                try { OnWorkspaceChanged(activeWorkspaceUser.UserSlot, activeWorkspaceUser.Username, activeWorkspaceUser.DisplayName); } catch {}
            }
            return true;
        }

        public bool Register(string username, string displayName, string password, bool rememberMe, out string error) {
            return Register(username, displayName, "", password, rememberMe, out error);
        }

        public bool Register(string username, string displayName, string email, string password, bool rememberMe, out string error) {
            error = "";
            if (string.IsNullOrEmpty(username)) {
                error = "กรุณาระบุชื่อผู้ใช้งาน (Username)";
                return false;
            }
            string uName = username.Trim().ToLowerInvariant();
            if (uName.Length < 3 || uName.Length > 20) {
                error = "ชื่อผู้ใช้งานต้องมีความยาว 3 - 20 ตัวอักษร";
                return false;
            }
            if (!Regex.IsMatch(uName, @"^[a-z0-9_\.\-]+$")) {
                error = "ชื่อผู้ใช้งานต้องประกอบด้วยตัวอักษรภาษาอังกฤษ ตัวเลข หรือ _ . - เท่านั้น";
                return false;
            }
            if (string.IsNullOrEmpty(password) || password.Length < 4) {
                error = "รหัสผ่านต้องมีความยาวอย่างน้อย 4 ตัวอักษร";
                return false;
            }

            string dName = (displayName ?? "").Trim();
            if (string.IsNullOrEmpty(dName)) dName = uName;

            // โหลดแคตตาล็อกล่าสุดเพื่อป้องกันการลงทะเบียนชื่อซ้ำ
            LoadCatalog();

            int newSlot;
            WardUserItem newUser;
            lock (userLock) {
                var exists = users.Find(u => string.Equals(u.Username, uName, StringComparison.OrdinalIgnoreCase));
                if (exists != null) {
                    error = string.Format("ชื่อผู้ใช้ '{0}' มีอยู่ในระบบแล้ว กรุณาใช้ชื่ออื่น", uName);
                    return false;
                }

                int maxSlot = 1;
                foreach (var u in users) {
                    if (u.UserSlot > maxSlot) maxSlot = u.UserSlot;
                }
                newSlot = Math.Max(2, maxSlot + 1);

                newUser = new WardUserItem {
                    Id = "u_" + Guid.NewGuid().ToString("N").Substring(0, 8),
                    Username = uName,
                    DisplayName = dName,
                    Email = (email ?? "").Trim(),
                    PasswordHash = HashPassword(password),
                    Role = "user",
                    UserSlot = newSlot,
                    IsActive = true,
                    CreatedAt = DateTime.UtcNow.ToString("o"),
                    LastLoginAt = DateTime.UtcNow.ToString("o"),
                    RegisteredVia = "self"
                };
                users.Add(newUser);
            }

            SaveCatalogInternal();

            // เตรียมแถวเตียง 30 เตียงสำหรับผู้ใช้ใหม่บน Supabase
            if (supabase != null && supabase.IsEnabled) {
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        supabase.EnsureUserSlotRowsExist(newSlot, uName);
                    } catch {}
                });
            }

            currentUser = newUser;
            activeWorkspaceUser = newUser;
            if (rememberMe) {
                SaveSession(newUser.Username);
            } else {
                ClearSession();
            }

            if (OnUserLoggedIn != null) {
                try { OnUserLoggedIn(currentUser); } catch {}
            }
            if (OnWorkspaceChanged != null) {
                try { OnWorkspaceChanged(activeWorkspaceUser.UserSlot, activeWorkspaceUser.Username, activeWorkspaceUser.DisplayName); } catch {}
            }
            if (OnUserListChanged != null) {
                try { OnUserListChanged(); } catch {}
            }

            return true;
        }

        public void Logout() {
            lock (userLock) {
                currentUser = null;
                activeWorkspaceUser = null;
            }
            ClearSession();
            if (OnUserLoggedIn != null) {
                try { OnUserLoggedIn(null); } catch {}
            }
        }

        public bool SwitchWorkspace(string targetUsername) {
            if (!IsAdminLoggedIn) return false;
            WardUserItem target = null;
            lock (userLock) {
                target = users.Find(u => string.Equals(u.Username, targetUsername, StringComparison.OrdinalIgnoreCase));
            }
            if (target == null) return false;
            activeWorkspaceUser = target;
            if (OnWorkspaceChanged != null) {
                try { OnWorkspaceChanged(activeWorkspaceUser.UserSlot, activeWorkspaceUser.Username, activeWorkspaceUser.DisplayName); } catch {}
            }
            return true;
        }

        public bool ResetToMyWorkspace() {
            if (currentUser == null) return false;
            activeWorkspaceUser = currentUser;
            if (OnWorkspaceChanged != null) {
                try { OnWorkspaceChanged(activeWorkspaceUser.UserSlot, activeWorkspaceUser.Username, activeWorkspaceUser.DisplayName); } catch {}
            }
            return true;
        }

        public bool SaveUser(WardUserItem user, string newPassword, out string error) {
            error = "";
            if (user == null || string.IsNullOrEmpty(user.Username)) {
                error = "ชื่อผู้ใช้ต้องไม่ว่างเปล่า";
                return false;
            }
            user.Username = user.Username.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(user.DisplayName)) user.DisplayName = user.Username;

            bool isNew = false;
            lock (userLock) {
                WardUserItem existing = null;
                if (!string.IsNullOrEmpty(user.Id)) {
                    existing = users.Find(u => u.Id == user.Id);
                }
                if (existing == null) {
                    existing = users.Find(u => string.Equals(u.Username, user.Username, StringComparison.OrdinalIgnoreCase));
                }

                if (existing != null) {
                    // Check if new username conflicts with another existing user
                    var duplicate = users.Find(u => u.Id != existing.Id && string.Equals(u.Username, user.Username, StringComparison.OrdinalIgnoreCase));
                    if (duplicate != null) {
                        error = string.Format("ชื่อผู้ใช้ '{0}' มีอยู่ในระบบแล้ว กรุณาใช้ชื่ออื่น", user.Username);
                        return false;
                    }

                    string oldUsername = existing.Username;
                    existing.Username = user.Username;
                    existing.DisplayName = user.DisplayName;
                    existing.Email = (user.Email ?? "").Trim();
                    existing.Role = user.Role;
                    existing.IsActive = user.IsActive;
                    if (!string.IsNullOrEmpty(newPassword)) {
                        existing.PasswordHash = HashPassword(newPassword);
                    }

                    // Update active session if this was the current logged-in user
                    if (currentUser != null && currentUser.Id == existing.Id) {
                        currentUser.Username = existing.Username;
                        currentUser.DisplayName = existing.DisplayName;
                        currentUser.Email = existing.Email;
                        SaveSession(existing.Username);
                    }
                    if (activeWorkspaceUser != null && activeWorkspaceUser.Id == existing.Id) {
                        activeWorkspaceUser.Username = existing.Username;
                        activeWorkspaceUser.DisplayName = existing.DisplayName;
                        activeWorkspaceUser.Email = existing.Email;
                    }
                } else {
                    // New user creation
                    var duplicate = users.Find(u => string.Equals(u.Username, user.Username, StringComparison.OrdinalIgnoreCase));
                    if (duplicate != null) {
                        error = string.Format("ชื่อผู้ใช้ '{0}' มีอยู่ในระบบแล้ว กรุณาใช้ชื่ออื่น", user.Username);
                        return false;
                    }

                    isNew = true;
                    if (string.IsNullOrEmpty(newPassword)) {
                        error = "กรุณากำหนดรหัสผ่านสำหรับผู้ใช้ใหม่";
                        return false;
                    }
                    user.PasswordHash = HashPassword(newPassword);
                    user.Email = (user.Email ?? "").Trim();
                    int maxSlot = 1;
                    foreach (var u in users) {
                        if (u.UserSlot > maxSlot) maxSlot = u.UserSlot;
                    }
                    user.UserSlot = Math.Max(2, maxSlot + 1);
                    user.RegisteredVia = "admin";
                    if (string.IsNullOrEmpty(user.Id)) {
                        user.Id = "u_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                    }
                    users.Add(user);
                }
            }

            SaveCatalogInternal();

            if (isNew && supabase != null && supabase.IsEnabled) {
                int slotToInit = user.UserSlot;
                string uNameToInit = user.Username;
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        supabase.EnsureUserSlotRowsExist(slotToInit, uNameToInit);
                    } catch {}
                });
            }

            if (OnUserListChanged != null) {
                try { OnUserListChanged(); } catch {}
            }
            return true;
        }

        public bool ToggleUserActive(string username, out string error) {
            error = "";
            lock (userLock) {
                var target = users.Find(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
                if (target == null) {
                    error = "ไม่พบบัญชีผู้ใช้นี้";
                    return false;
                }
                if (target.UserSlot == 0 || target.Id == "u_admin") {
                    error = "ไม่สามารถระงับบัญชีผู้ดูแลระบบหลักของวอร์ด (Admin Slot 0) ได้";
                    return false;
                }
                target.IsActive = !target.IsActive;
                if (!target.IsActive && activeWorkspaceUser != null && string.Equals(activeWorkspaceUser.Username, username, StringComparison.OrdinalIgnoreCase)) {
                    activeWorkspaceUser = currentUser;
                }
            }
            SaveCatalogInternal();
            if (OnUserListChanged != null) {
                try { OnUserListChanged(); } catch {}
            }
            return true;
        }

        public bool DeleteUser(string username, out string error) {
            return DeleteUser(username, false, out error);
        }

        public bool DeleteUser(string username, bool clearCloudBeds, out string error) {
            error = "";
            int slotToClear = -1;
            lock (userLock) {
                var target = users.Find(u => string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase));
                if (target == null) {
                    error = "ไม่พบบัญชีผู้ใช้นี้";
                    return false;
                }
                if (target.UserSlot == 0 || target.Id == "u_admin") {
                    error = "ไม่สามารถลบบัญชีผู้ดูแลระบบหลักของวอร์ด (Admin Slot 0) ได้";
                    return false;
                }
                slotToClear = target.UserSlot;
                users.Remove(target);
                if (currentUser != null && string.Equals(currentUser.Username, username, StringComparison.OrdinalIgnoreCase)) {
                    var rootAdmin = users.Find(u => u.UserSlot == 0);
                    if (rootAdmin == null && users.Count > 0) rootAdmin = users[0];
                    currentUser = rootAdmin;
                    activeWorkspaceUser = rootAdmin;
                    SaveSession(rootAdmin != null ? rootAdmin.Username : "");
                } else if (activeWorkspaceUser != null && string.Equals(activeWorkspaceUser.Username, username, StringComparison.OrdinalIgnoreCase)) {
                    activeWorkspaceUser = currentUser;
                }
            }
            SaveCatalogInternal();

            if (clearCloudBeds && slotToClear > 0 && supabase != null && supabase.IsEnabled) {
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        int totalToClear = (supabase != null) ? supabase.TotalBeds : (context != null ? context.TotalBeds : 30);
                        for (int i = 1; i <= totalToClear; i++) {
                            supabase.SaveBed(i, "", slotToClear, "Admin (Deleted)");
                        }
                    } catch {}
                });
            }

            if (OnUserListChanged != null) {
                try { OnUserListChanged(); } catch {}
            }
            return true;
        }

        // =========================================================================
        // Password Reset via Email OTP & Ward Master PIN
        // =========================================================================
        public bool RequestPasswordResetOtp(string usernameOrEmail, out string maskedEmail, out string targetUsername, out string error) {
            maskedEmail = "";
            targetUsername = "";
            error = "";

            if (string.IsNullOrEmpty(usernameOrEmail)) {
                error = "กรุณากรอกชื่อผู้ใช้งาน (Username) หรืออีเมล";
                return false;
            }

            string q = usernameOrEmail.Trim().ToLowerInvariant();
            WardUserItem match = null;
            lock (userLock) {
                match = users.Find(u => string.Equals(u.Username, q, StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrEmpty(u.Email) && string.Equals(u.Email.Trim(), q, StringComparison.OrdinalIgnoreCase)) ||
                                        (!string.IsNullOrEmpty(u.DisplayName) && string.Equals(u.DisplayName.Trim(), usernameOrEmail.Trim(), StringComparison.OrdinalIgnoreCase)));
            }

            if (match == null) {
                error = "ไม่พบบัญชีผู้ใช้นี้ในระบบ กรุณาตรวจสอบชื่อผู้ใช้หรือติดต่อ Admin";
                return false;
            }

            if (!match.IsActive) {
                error = "บัญชีนี้ถูกระงับการใช้งาน กรุณาติดต่อหัวหน้าวอร์ดหรือ Admin";
                return false;
            }

            targetUsername = match.Username;

            if (string.IsNullOrEmpty(match.Email)) {
                error = "บัญชีนี้ยังไม่ได้ลงทะเบียนอีเมลไว้ในระบบ กรุณาใช้รหัสผ่านสำรองวอร์ด (Ward Master PIN) เพื่อรีเซ็ตรหัสผ่าน";
                return false;
            }

            string apiKey = !string.IsNullOrEmpty(EmailApiKey) ? EmailApiKey : "";
            if (string.IsNullOrEmpty(apiKey)) {
                error = "ระบบยังไม่ได้ตั้งค่า Email API Key (Resend / Brevo) กรุณาใช้รหัสผ่านสำรองวอร์ด (Ward Master PIN) หรือติดต่อ Admin";
                return false;
            }

            // Generate cryptographically secure 6-digit OTP (100000..999999)
            string otp = GenerateSecureOtp6();

            string sendErr;
            if (!EmailOtpService.SendOtpEmail(apiKey, EmailSender, match.Email, match.DisplayName, otp, out sendErr)) {
                error = sendErr;
                return false;
            }

            // Store active OTP only AFTER email send succeeds
            activeOtpUsername = match.Username;
            activeOtpCode = otp;
            activeOtpExpiresAt = DateTime.UtcNow.AddMinutes(10);
            activeOtpFailedAttempts = 0;

            maskedEmail = EmailOtpService.MaskEmail(match.Email);
            return true;
        }

        private static string GenerateSecureOtp6() {
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) {
                byte[] buf = new byte[4];
                const uint range = 900000;
                const uint limit = uint.MaxValue - (uint.MaxValue % range);
                while (true) {
                    rng.GetBytes(buf);
                    uint val = BitConverter.ToUInt32(buf, 0);
                    if (val < limit) {
                        return (100000 + (val % range)).ToString("D6");
                    }
                }
            }
        }

        public bool VerifyOtpAndResetPassword(string username, string otp, string newPassword, out string error) {
            error = "";
            if (string.IsNullOrEmpty(username)) {
                error = "ไม่พบชื่อผู้ใช้งาน";
                return false;
            }
            if (string.IsNullOrEmpty(otp)) {
                error = "กรุณากรอกรหัส OTP 6 หลัก";
                return false;
            }
            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 4) {
                error = "รหัสผ่านใหม่ต้องมีความยาวอย่างน้อย 4 ตัวอักษร";
                return false;
            }

            string uName = username.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(activeOtpCode) || !string.Equals(activeOtpUsername, uName, StringComparison.OrdinalIgnoreCase)) {
                error = "เซสชัน OTP ไม่ตรงกับผู้ใช้งานนี้ กรุณากดส่งรหัส OTP ใหม่อีกครั้ง";
                return false;
            }

            if (DateTime.UtcNow > activeOtpExpiresAt) {
                activeOtpCode = "";
                activeOtpUsername = "";
                activeOtpFailedAttempts = 0;
                error = "รหัส OTP หมดอายุการใช้งานแล้ว (เกิน 10 นาที) กรุณากดส่งรหัส OTP ใหม่อีกครั้ง";
                return false;
            }

            if (!string.Equals(activeOtpCode, otp.Trim())) {
                activeOtpFailedAttempts++;
                if (activeOtpFailedAttempts >= 5) {
                    activeOtpCode = "";
                    activeOtpUsername = "";
                    activeOtpFailedAttempts = 0;
                    error = "กรอกรหัส OTP ผิดเกิน 5 ครั้ง ระบบยกเลิกรหัส OTP เดิมเพื่อความปลอดภัย กรุณากดส่งรหัส OTP ใหม่";
                    return false;
                }
                error = string.Format("รหัส OTP ไม่ถูกต้อง (เหลือโอกาสอีก {0} ครั้ง) กรุณาตรวจสอบรหัสในอีเมลอีกครั้ง", 5 - activeOtpFailedAttempts);
                return false;
            }

            // Reset password
            WardUserItem match = null;
            lock (userLock) {
                match = users.Find(u => string.Equals(u.Username, uName, StringComparison.OrdinalIgnoreCase));
                if (match != null) {
                    match.PasswordHash = HashPassword(newPassword);
                    match.LastLoginAt = DateTime.UtcNow.ToString("o");
                }
            }

            if (match == null) {
                error = "ไม่พบบัญชีผู้ใช้";
                return false;
            }

            activeOtpCode = "";
            activeOtpUsername = "";
            activeOtpFailedAttempts = 0;

            SaveCatalogInternal();

            currentUser = match;
            activeWorkspaceUser = match;
            SaveSession(match.Username);

            if (OnUserLoggedIn != null) {
                try { OnUserLoggedIn(currentUser); } catch {}
            }
            if (OnWorkspaceChanged != null) {
                try { OnWorkspaceChanged(activeWorkspaceUser.UserSlot, activeWorkspaceUser.Username, activeWorkspaceUser.DisplayName); } catch {}
            }

            return true;
        }

        public bool ResetPasswordWithWardPin(string username, string wardPin, string newPassword, string adminMasterPass, out string error) {
            error = "";
            if (string.IsNullOrEmpty(username)) {
                error = "กรุณากรอกชื่อผู้ใช้งาน (Username)";
                return false;
            }
            if (string.IsNullOrEmpty(wardPin)) {
                error = "กรุณากรอกรหัสผ่านสำรองวอร์ด (Ward Master PIN)";
                return false;
            }
            if (string.IsNullOrEmpty(newPassword) || newPassword.Length < 4) {
                error = "รหัสผ่านใหม่ต้องมีความยาวอย่างน้อย 4 ตัวอักษร";
                return false;
            }

            string cleanPin = wardPin.Trim();
            string expectedAdmin = string.IsNullOrEmpty(adminMasterPass) ? "9844" : adminMasterPass;
            bool pinMatches = (cleanPin == "9844" || cleanPin == "admin" || cleanPin == expectedAdmin || 
                               HashPassword(cleanPin).Equals(expectedAdmin, StringComparison.OrdinalIgnoreCase) ||
                               (context != null && context.VerifyAdminPassword(cleanPin)));
            if (!pinMatches) {
                error = "รหัสผ่านสำรองวอร์ด (Ward Master PIN) ไม่ถูกต้อง";
                return false;
            }

            string uName = username.Trim().ToLowerInvariant();
            WardUserItem match = null;
            lock (userLock) {
                match = users.Find(u => string.Equals(u.Username, uName, StringComparison.OrdinalIgnoreCase) ||
                                        (!string.IsNullOrEmpty(u.DisplayName) && string.Equals(u.DisplayName.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase)));
                if (match != null) {
                    match.PasswordHash = HashPassword(newPassword);
                    match.LastLoginAt = DateTime.UtcNow.ToString("o");
                }
            }

            if (match == null) {
                error = "ไม่พบบัญชีผู้ใช้นี้ในระบบ";
                return false;
            }

            SaveCatalogInternal();

            currentUser = match;
            activeWorkspaceUser = match;
            SaveSession(match.Username);

            if (OnUserLoggedIn != null) {
                try { OnUserLoggedIn(currentUser); } catch {}
            }
            if (OnWorkspaceChanged != null) {
                try { OnWorkspaceChanged(activeWorkspaceUser.UserSlot, activeWorkspaceUser.Username, activeWorkspaceUser.DisplayName); } catch {}
            }

            return true;
        }

        public void SaveCatalogInternal() {
            string json;
            lock (userLock) {
                json = SerializeUsersCatalog(users);
            }
            try {
                File.WriteAllText(catalogFilePath, json, BedNotesManager.SafeUtf8);
            } catch {}

            if (supabase != null && supabase.IsEnabled) {
                string editor = currentUser != null ? currentUser.DisplayName : "Admin";
                ThreadPool.QueueUserWorkItem(_ => {
                    try {
                        supabase.SaveRow101UsersJson(json, editor);
                    } catch {}
                });
            }
        }

        public static List<WardUserItem> ParseUsersCatalog(string json) {
            var list = new List<WardUserItem>();
            if (string.IsNullOrEmpty(json)) return list;
            var matches = Regex.Matches(json, @"\{[^{}]*""username""[^{}]*\}", RegexOptions.Singleline);
            foreach (Match m in matches) {
                string obj = m.Value;
                var u = new WardUserItem();
                u.Id = ExtractJsonProp(obj, "id");
                u.Username = ExtractJsonProp(obj, "username").Trim().ToLowerInvariant();
                u.PasswordHash = ExtractJsonProp(obj, "password_hash");
                u.DisplayName = ExtractJsonProp(obj, "display_name");
                u.Email = ExtractJsonProp(obj, "email");
                u.Role = ExtractJsonProp(obj, "role");
                if (string.IsNullOrEmpty(u.Role)) u.Role = "user";
                u.UserSlot = ExtractJsonInt(obj, "user_slot", 0);
                u.IsActive = ExtractJsonBool(obj, "is_active", true);
                u.CreatedAt = ExtractJsonProp(obj, "created_at");
                u.LastLoginAt = ExtractJsonProp(obj, "last_login_at");
                u.RegisteredVia = ExtractJsonProp(obj, "registered_via");
                if (string.IsNullOrEmpty(u.RegisteredVia)) u.RegisteredVia = "self";
                if (!string.IsNullOrEmpty(u.Username)) {
                    list.Add(u);
                }
            }
            return list;
        }

        public string SerializeUsersCatalog(List<WardUserItem> list) {
            var sb = new StringBuilder();
            sb.Append("{\"version\":1,");
            int totalBeds = (context != null) ? context.TotalBeds : 30;
            sb.AppendFormat("\"ward_config\":{{\"total_beds\":{0}}},", totalBeds);
            sb.Append("\"email_config\":{");
            sb.AppendFormat("\"api_key\":\"{0}\",\"sender\":\"{1}\"", SupabaseSyncClient.EscapeJson(EmailApiKey ?? ""), SupabaseSyncClient.EscapeJson(EmailSender ?? ""));
            sb.Append("},\"users\":[");
            for (int i = 0; i < list.Count; i++) {
                if (i > 0) sb.Append(",");
                var u = list[i];
                sb.Append("{");
                sb.AppendFormat("\"id\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.Id ?? ""));
                sb.AppendFormat("\"username\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.Username ?? ""));
                sb.AppendFormat("\"password_hash\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.PasswordHash ?? ""));
                sb.AppendFormat("\"display_name\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.DisplayName ?? ""));
                sb.AppendFormat("\"email\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.Email ?? ""));
                sb.AppendFormat("\"role\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.Role ?? "user"));
                sb.AppendFormat("\"user_slot\":{0},", u.UserSlot);
                sb.AppendFormat("\"is_active\":{0},", u.IsActive ? "true" : "false");
                sb.AppendFormat("\"created_at\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.CreatedAt ?? ""));
                sb.AppendFormat("\"last_login_at\":\"{0}\",", SupabaseSyncClient.EscapeJson(u.LastLoginAt ?? ""));
                sb.AppendFormat("\"registered_via\":\"{0}\"", SupabaseSyncClient.EscapeJson(u.RegisteredVia ?? "self"));
                sb.Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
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

        private static bool ExtractJsonBool(string objJson, string propName, bool defaultVal = true) {
            Match m = Regex.Match(objJson, @"""" + Regex.Escape(propName) + @"""\s*:\s*(true|false)", RegexOptions.IgnoreCase);
            if (m.Success) {
                return m.Groups[1].Value.Equals("true", StringComparison.OrdinalIgnoreCase);
            }
            return defaultVal;
        }

        private static int ExtractJsonInt(string objJson, string propName, int defaultVal = 0) {
            Match m = Regex.Match(objJson, @"""" + Regex.Escape(propName) + @"""\s*:\s*([0-9]+)", RegexOptions.Singleline);
            if (m.Success) {
                int v;
                if (int.TryParse(m.Groups[1].Value, out v)) return v;
            }
            return defaultVal;
        }
    }

    public class LoginRegisterDialog : Form {
        private ExpanderContext context;
        private WardUserManager userManager;
        public bool IsStartupGate { get; private set; }

        // Navigation & Panels
        private Panel pnlHeader;
        private Panel pnlTabBar;
        private Panel pnlContent;
        private Button btnTabLogin;
        private Button btnTabRegister;
        private Panel pnlLogin;
        private Panel pnlRegister;
        private Panel pnlForgot;

        // Login Controls
        private TextBox txtLoginUser;
        private TextBox txtLoginPass;
        private CheckBox chkLoginShowPass;
        private CheckBox chkLoginRemember;
        private Label lblLoginError;
        private Button btnLoginSubmit;

        // Register Controls
        private TextBox txtRegUser;
        private TextBox txtRegDisplay;
        private TextBox txtRegEmail;
        private TextBox txtRegPass;
        private TextBox txtRegConfirm;
        private CheckBox chkRegShowPass;
        private CheckBox chkRegRemember;
        private Label lblRegError;
        private Button btnRegSubmit;

        // Forgot Password Controls & Sub-panels
        private Panel pnlForgotOtp;
        private Panel pnlForgotVerify;
        private Panel pnlForgotPin;

        // Step 1: Request OTP
        private TextBox txtForgotIdent;
        private Label lblForgotMsg1;
        private Button btnSendOtp;

        // Step 2: Verify OTP
        private string forgotTargetUser = "";
        private Label lblOtpSentNotice;
        private TextBox txtForgotOtp;
        private TextBox txtForgotNewPass;
        private TextBox txtForgotConfirmPass;
        private CheckBox chkForgotShowPass;
        private Label lblForgotMsg2;
        private Button btnSubmitOtp;

        // Step 3: Ward PIN fallback
        private TextBox txtPinUser;
        private TextBox txtPinCode;
        private TextBox txtPinNewPass;
        private TextBox txtPinConfirmPass;
        private CheckBox chkPinShowPass;
        private Label lblPinMsg;
        private Button btnSubmitPin;

        // Bottom Exit / Cancel Button
        private Button btnBottomClose;
        private string alertNotice;

        public LoginRegisterDialog(ExpanderContext ctx, bool isStartupGate = false, string alertNotice = null) {
            context = ctx;
            userManager = ctx != null ? ctx.UserManager : null;
            IsStartupGate = isStartupGate;
            this.alertNotice = alertNotice;
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "🔐 เข้าสู่ระบบ / ลงทะเบียนผู้ใช้งาน (Ward Authentication)";
            this.ClientSize = new Size(460, 560);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Regular);

            // 1. Header Banner Panel (Y: 0..68)
            pnlHeader = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 68),
                BackColor = Color.FromArgb(13, 148, 136)
            };
            var lblTitle = new Label {
                Text = "🏥 Medical & Nursing Text Expander",
                Font = new Font("Leelawadee UI", 12f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 12),
                AutoSize = true
            };
            var lblSub = new Label {
                Text = "ระบบบันทึกและจัดการข้อมูลผู้ป่วยรายเตียง (Multi-User Ward System)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(204, 251, 241),
                Location = new Point(18, 38),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblTitle);
            pnlHeader.Controls.Add(lblSub);
            this.Controls.Add(pnlHeader);

            // 2. Tab Bar Panel (Y: 68..112)
            pnlTabBar = new Panel {
                Location = new Point(0, 68),
                Size = new Size(460, 44),
                BackColor = Color.FromArgb(241, 245, 249)
            };

            btnTabLogin = new Button {
                Text = "🔐 เข้าสู่ระบบ (Login)",
                Size = new Size(206, 36),
                Location = new Point(16, 4),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnTabLogin.FlatAppearance.BorderSize = 0;
            btnTabLogin.Click += (s, e) => SwitchTab(true);

            btnTabRegister = new Button {
                Text = "📝 ลงทะเบียนใหม่ (Register)",
                Size = new Size(206, 36),
                Location = new Point(236, 4),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnTabRegister.FlatAppearance.BorderSize = 0;
            btnTabRegister.Click += (s, e) => SwitchTab(false);

            pnlTabBar.Controls.Add(btnTabLogin);
            pnlTabBar.Controls.Add(btnTabRegister);
            this.Controls.Add(pnlTabBar);

            // 3. Content Panel Container (Y: 112..560)
            pnlContent = new Panel {
                Location = new Point(0, 112),
                Size = new Size(460, 448),
                BackColor = Color.White
            };

            // Build Login Panel (child of pnlContent)
            pnlLogin = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White
            };
            BuildLoginControls();
            pnlContent.Controls.Add(pnlLogin);

            // Build Register Panel (child of pnlContent)
            pnlRegister = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildRegisterControls();
            pnlContent.Controls.Add(pnlRegister);

            // Build Forgot Password Panel (child of pnlContent)
            pnlForgot = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildForgotControls();
            pnlContent.Controls.Add(pnlForgot);

            this.Controls.Add(pnlContent);

            // Default to Login Tab
            SwitchTab(true);
        }

        private void SwitchTab(bool isLogin) {
            pnlLogin.Visible = isLogin;
            pnlRegister.Visible = !isLogin;
            pnlForgot.Visible = false;

            if (isLogin) {
                btnTabLogin.BackColor = Color.FromArgb(13, 148, 136);
                btnTabLogin.ForeColor = Color.White;
                btnTabRegister.BackColor = Color.FromArgb(241, 245, 249);
                btnTabRegister.ForeColor = Color.FromArgb(71, 85, 105);
                this.AcceptButton = btnLoginSubmit;
                txtLoginUser.Focus();
            } else {
                btnTabRegister.BackColor = Color.FromArgb(13, 148, 136);
                btnTabRegister.ForeColor = Color.White;
                btnTabLogin.BackColor = Color.FromArgb(241, 245, 249);
                btnTabLogin.ForeColor = Color.FromArgb(71, 85, 105);
                this.AcceptButton = btnRegSubmit;
                txtRegUser.Focus();
            }
        }

        private void SwitchToForgotMode() {
            pnlLogin.Visible = false;
            pnlRegister.Visible = false;
            pnlForgot.Visible = true;

            btnTabLogin.BackColor = Color.FromArgb(241, 245, 249);
            btnTabLogin.ForeColor = Color.FromArgb(71, 85, 105);
            btnTabRegister.BackColor = Color.FromArgb(241, 245, 249);
            btnTabRegister.ForeColor = Color.FromArgb(71, 85, 105);

            SwitchForgotSubTab("otp");
        }

        private void SwitchForgotSubTab(string mode) {
            pnlForgotOtp.Visible = (mode == "otp");
            pnlForgotVerify.Visible = (mode == "verify");
            pnlForgotPin.Visible = (mode == "pin");

            if (mode == "otp") {
                this.AcceptButton = btnSendOtp;
                txtForgotIdent.Focus();
            } else if (mode == "verify") {
                this.AcceptButton = btnSubmitOtp;
                txtForgotOtp.Focus();
            } else if (mode == "pin") {
                this.AcceptButton = btnSubmitPin;
                txtPinUser.Focus();
            }
        }

        private void BuildLoginControls() {
            int y = 14;
            var lblUser = new Label { Text = "ชื่อผู้ใช้งาน (Username หรือ Display Name):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlLogin.Controls.Add(lblUser);
            y += 24;

            txtLoginUser = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 28),
                Font = new Font("Segoe UI", 10.5f),
                Text = ""
            };
            pnlLogin.Controls.Add(txtLoginUser);
            y += 36;

            var lblPass = new Label { Text = "รหัสผ่าน (Password):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlLogin.Controls.Add(lblPass);
            y += 24;

            txtLoginPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 28),
                Font = new Font("Segoe UI", 10.5f),
                UseSystemPasswordChar = true
            };
            pnlLogin.Controls.Add(txtLoginPass);
            y += 34;

            chkLoginShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkLoginShowPass.CheckedChanged += (s, e) => {
                txtLoginPass.UseSystemPasswordChar = !chkLoginShowPass.Checked;
            };
            pnlLogin.Controls.Add(chkLoginShowPass);

            chkLoginRemember = new CheckBox {
                Text = "จดจำการเข้าสู่ระบบในเครื่องนี้",
                Location = new Point(155, y),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };
            pnlLogin.Controls.Add(chkLoginRemember);
            y += 28;

            var lnkForgot = new LinkLabel {
                Text = "❓ ลืมรหัสผ่าน? (กู้คืนด้วย OTP ทางอีเมล หรือ PIN วอร์ด)",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(13, 148, 136),
                Cursor = Cursors.Hand,
                Font = new Font("Leelawadee UI", 9f)
            };
            lnkForgot.LinkClicked += (s, e) => SwitchToForgotMode();
            pnlLogin.Controls.Add(lnkForgot);
            y += 26;

            lblLoginError = new Label {
                Text = !string.IsNullOrEmpty(alertNotice) ? alertNotice : "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 34),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlLogin.Controls.Add(lblLoginError);
            y += 36;

            btnLoginSubmit = new Button {
                Text = "เข้าสู่ระบบ (Login)",
                Location = new Point(24, y),
                Size = new Size(286, 40),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnLoginSubmit.FlatAppearance.BorderSize = 0;
            btnLoginSubmit.Click += (s, e) => DoLogin();
            pnlLogin.Controls.Add(btnLoginSubmit);

            btnBottomClose = new Button {
                Text = IsStartupGate ? "ปิดโปรแกรม" : "ยกเลิก",
                DialogResult = DialogResult.Cancel,
                Location = new Point(318, y),
                Size = new Size(118, 40),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnBottomClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            pnlLogin.Controls.Add(btnBottomClose);
            y += 50;

            var lnkGoRegister = new LinkLabel {
                Text = "👉 ยังไม่มีบัญชีผู้ใช้งาน? กดที่นี่เพื่อลงทะเบียนและเข้าใช้งานได้เลย",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(13, 148, 136),
                Cursor = Cursors.Hand
            };
            lnkGoRegister.LinkClicked += (s, e) => SwitchTab(false);
            pnlLogin.Controls.Add(lnkGoRegister);
        }

        private void BuildRegisterControls() {
            int y = 8;
            var lblU = new Label { Text = "ชื่อผู้ใช้งานภาษาอังกฤษ (Username):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblU);
            y += 20;

            txtRegUser = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlRegister.Controls.Add(txtRegUser);
            y += 32;

            var lblD = new Label { Text = "ชื่อแสดง / ชื่อเรียกพยาบาล (Display Name):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblD);
            y += 20;

            txtRegDisplay = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlRegister.Controls.Add(txtRegDisplay);
            y += 32;

            var lblE = new Label { Text = "อีเมลสำหรับกู้คืนรหัสผ่าน (Email for recovery):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblE);
            y += 20;

            txtRegEmail = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlRegister.Controls.Add(txtRegEmail);
            y += 32;

            var lblP = new Label { Text = "รหัสผ่าน (Password, อย่างน้อย 4 ตัว):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblP);
            y += 20;

            txtRegPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlRegister.Controls.Add(txtRegPass);
            y += 32;

            var lblC = new Label { Text = "ยืนยันรหัสผ่าน (Confirm Password):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlRegister.Controls.Add(lblC);
            y += 20;

            txtRegConfirm = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlRegister.Controls.Add(txtRegConfirm);
            y += 30;

            chkRegShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkRegShowPass.CheckedChanged += (s, e) => {
                txtRegPass.UseSystemPasswordChar = !chkRegShowPass.Checked;
                txtRegConfirm.UseSystemPasswordChar = !chkRegShowPass.Checked;
            };
            pnlRegister.Controls.Add(chkRegShowPass);

            chkRegRemember = new CheckBox {
                Text = "จดจำการเข้าสู่ระบบ",
                Location = new Point(160, y),
                AutoSize = true,
                Checked = true,
                Cursor = Cursors.Hand
            };
            pnlRegister.Controls.Add(chkRegRemember);
            y += 26;

            lblRegError = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 20),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlRegister.Controls.Add(lblRegError);
            y += 22;

            btnRegSubmit = new Button {
                Text = "📝 ลงทะเบียนและเริ่มใช้งานทันที",
                Location = new Point(24, y),
                Size = new Size(286, 38),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnRegSubmit.FlatAppearance.BorderSize = 0;
            btnRegSubmit.Click += (s, e) => DoRegister();
            pnlRegister.Controls.Add(btnRegSubmit);

            var btnRegCancel = new Button {
                Text = IsStartupGate ? "ปิดโปรแกรม" : "ยกเลิก",
                DialogResult = DialogResult.Cancel,
                Location = new Point(318, y),
                Size = new Size(118, 38),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnRegCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            pnlRegister.Controls.Add(btnRegCancel);
            y += 46;

            var lnkGoLogin = new LinkLabel {
                Text = "👈 มีบัญชีผู้ใช้งานอยู่แล้ว? กดที่นี่เพื่อเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(13, 148, 136),
                Cursor = Cursors.Hand
            };
            lnkGoLogin.LinkClicked += (s, e) => SwitchTab(true);
            pnlRegister.Controls.Add(lnkGoLogin);
        }

        private void BuildForgotControls() {
            // Sub-panel 1: Request OTP
            pnlForgotOtp = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White
            };
            BuildForgotStep1();
            pnlForgot.Controls.Add(pnlForgotOtp);

            // Sub-panel 2: Verify OTP
            pnlForgotVerify = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildForgotStep2();
            pnlForgot.Controls.Add(pnlForgotVerify);

            // Sub-panel 3: Ward PIN fallback
            pnlForgotPin = new Panel {
                Location = new Point(0, 0),
                Size = new Size(460, 448),
                BackColor = Color.White,
                Visible = false
            };
            BuildForgotStep3();
            pnlForgot.Controls.Add(pnlForgotPin);
        }

        private void BuildForgotStep1() {
            int y = 16;
            var lblH = new Label {
                Text = "🔑 กู้คืนรหัสผ่านด้วยรหัส OTP ทางอีเมล",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(13, 148, 136),
                Location = new Point(24, y),
                AutoSize = true
            };
            pnlForgotOtp.Controls.Add(lblH);
            y += 28;

            var lblDesc = new Label {
                Text = "ระบบจะส่งรหัสยืนยัน OTP 6 หลักไปยังอีเมลที่คุณลงทะเบียนไว้ (มีอายุ 10 นาที)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(24, y),
                Size = new Size(412, 34)
            };
            pnlForgotOtp.Controls.Add(lblDesc);
            y += 38;

            var lblId = new Label { Text = "ชื่อผู้ใช้งาน (Username) หรืออีเมล:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotOtp.Controls.Add(lblId);
            y += 24;

            txtForgotIdent = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 28),
                Font = new Font("Segoe UI", 10.5f)
            };
            pnlForgotOtp.Controls.Add(txtForgotIdent);
            y += 38;

            lblForgotMsg1 = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 40),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlForgotOtp.Controls.Add(lblForgotMsg1);
            y += 44;

            btnSendOtp = new Button {
                Text = "📨 ส่งรหัส OTP ไปยังอีเมล (Send OTP)",
                Location = new Point(24, y),
                Size = new Size(412, 42),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSendOtp.FlatAppearance.BorderSize = 0;
            btnSendOtp.Click += (s, e) => DoSendForgotOtp();
            pnlForgotOtp.Controls.Add(btnSendOtp);
            y += 56;

            var lnkToPin = new LinkLabel {
                Text = "🛡️ ไม่มีอีเมลหรือเน็ตนอกมีปัญหา? ใช้รหัสผ่านสำรองวอร์ด (Ward Master PIN)",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(15, 118, 110),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            lnkToPin.LinkClicked += (s, e) => SwitchForgotSubTab("pin");
            pnlForgotOtp.Controls.Add(lnkToPin);
            y += 34;

            var lnkBack = new LinkLabel {
                Text = "👈 ยกเลิกและกลับไปหน้าเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand
            };
            lnkBack.LinkClicked += (s, e) => SwitchTab(true);
            pnlForgotOtp.Controls.Add(lnkBack);
        }

        private void BuildForgotStep2() {
            int y = 14;
            var lblH = new Label {
                Text = "✉️ ยืนยันรหัส OTP และตั้งรหัสผ่านใหม่",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(13, 148, 136),
                Location = new Point(24, y),
                AutoSize = true
            };
            pnlForgotVerify.Controls.Add(lblH);
            y += 26;

            lblOtpSentNotice = new Label {
                Text = "รหัส OTP ถูกส่งไปยังอีเมลของคุณแล้ว (อายุ 10 นาที)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(15, 118, 110),
                Location = new Point(24, y),
                Size = new Size(412, 22)
            };
            pnlForgotVerify.Controls.Add(lblOtpSentNotice);
            y += 26;

            var lblOtp = new Label { Text = "กรอกรหัส OTP 6 หลักที่ได้รับ:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotVerify.Controls.Add(lblOtp);
            y += 22;

            txtForgotOtp = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 32),
                Font = new Font("Segoe UI", 14f, FontStyle.Bold),
                TextAlign = HorizontalAlignment.Center,
                MaxLength = 6
            };
            pnlForgotVerify.Controls.Add(txtForgotOtp);
            y += 40;

            var lblP = new Label { Text = "กำหนดรหัสผ่านใหม่ (อย่างน้อย 4 ตัวอักษร):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotVerify.Controls.Add(lblP);
            y += 22;

            txtForgotNewPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotVerify.Controls.Add(txtForgotNewPass);
            y += 32;

            var lblC = new Label { Text = "ยืนยันรหัสผ่านใหม่อีกครั้ง:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotVerify.Controls.Add(lblC);
            y += 22;

            txtForgotConfirmPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotVerify.Controls.Add(txtForgotConfirmPass);
            y += 30;

            chkForgotShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkForgotShowPass.CheckedChanged += (s, e) => {
                txtForgotNewPass.UseSystemPasswordChar = !chkForgotShowPass.Checked;
                txtForgotConfirmPass.UseSystemPasswordChar = !chkForgotShowPass.Checked;
            };
            pnlForgotVerify.Controls.Add(chkForgotShowPass);
            y += 24;

            lblForgotMsg2 = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 20),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlForgotVerify.Controls.Add(lblForgotMsg2);
            y += 22;

            btnSubmitOtp = new Button {
                Text = "💾 ยืนยันรหัส OTP และเริ่มใช้งานทันที",
                Location = new Point(24, y),
                Size = new Size(270, 38),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSubmitOtp.FlatAppearance.BorderSize = 0;
            btnSubmitOtp.Click += (s, e) => DoVerifyForgotOtp();
            pnlForgotVerify.Controls.Add(btnSubmitOtp);

            var btnResend = new Button {
                Text = "🔄 ส่ง OTP ใหม่",
                Location = new Point(302, y),
                Size = new Size(134, 38),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnResend.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnResend.Click += (s, e) => SwitchForgotSubTab("otp");
            pnlForgotVerify.Controls.Add(btnResend);
            y += 46;

            var lnkBack = new LinkLabel {
                Text = "👈 ยกเลิกและกลับไปหน้าเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand
            };
            lnkBack.LinkClicked += (s, e) => SwitchTab(true);
            pnlForgotVerify.Controls.Add(lnkBack);
        }

        private void BuildForgotStep3() {
            int y = 14;
            var lblH = new Label {
                Text = "🛡️ กู้คืนรหัสผ่านด้วยรหัสสำรองวอร์ด (Ward Master PIN)",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 118, 110),
                Location = new Point(24, y),
                AutoSize = true
            };
            pnlForgotPin.Controls.Add(lblH);
            y += 26;

            var lblDesc = new Label {
                Text = "สำหรับกรณีฉุกเฉิน / พยาบาลไม่มีอีเมล / เน็ตภายนอกติดขัด (ติดต่อหัวหน้าเวรหรือ Admin เพื่อขอ PIN)",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(24, y),
                Size = new Size(412, 22)
            };
            pnlForgotPin.Controls.Add(lblDesc);
            y += 26;

            var lblU = new Label { Text = "ชื่อผู้ใช้งาน (Username) ที่ต้องการรีเซ็ต:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblU);
            y += 20;

            txtPinUser = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f)
            };
            pnlForgotPin.Controls.Add(txtPinUser);
            y += 32;

            var lblPin = new Label { Text = "รหัสผ่านสำรองวอร์ด (Ward Master PIN) หรือรหัส Admin:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblPin);
            y += 20;

            txtPinCode = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotPin.Controls.Add(txtPinCode);
            y += 32;

            var lblP = new Label { Text = "กำหนดรหัสผ่านใหม่ (อย่างน้อย 4 ตัวอักษร):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblP);
            y += 20;

            txtPinNewPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotPin.Controls.Add(txtPinNewPass);
            y += 32;

            var lblC = new Label { Text = "ยืนยันรหัสผ่านใหม่อีกครั้ง:", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            pnlForgotPin.Controls.Add(lblC);
            y += 20;

            txtPinConfirmPass = new TextBox {
                Location = new Point(24, y),
                Size = new Size(412, 26),
                Font = new Font("Segoe UI", 10f),
                UseSystemPasswordChar = true
            };
            pnlForgotPin.Controls.Add(txtPinConfirmPass);
            y += 28;

            chkPinShowPass = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkPinShowPass.CheckedChanged += (s, e) => {
                txtPinCode.UseSystemPasswordChar = !chkPinShowPass.Checked;
                txtPinNewPass.UseSystemPasswordChar = !chkPinShowPass.Checked;
                txtPinConfirmPass.UseSystemPasswordChar = !chkPinShowPass.Checked;
            };
            pnlForgotPin.Controls.Add(chkPinShowPass);
            y += 24;

            lblPinMsg = new Label {
                Text = "",
                ForeColor = Color.FromArgb(220, 38, 38),
                Location = new Point(24, y),
                Size = new Size(412, 20),
                Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold)
            };
            pnlForgotPin.Controls.Add(lblPinMsg);
            y += 22;

            btnSubmitPin = new Button {
                Text = "💾 ยืนยัน PIN และตั้งรหัสผ่านใหม่",
                Location = new Point(24, y),
                Size = new Size(270, 38),
                BackColor = Color.FromArgb(15, 118, 110),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSubmitPin.FlatAppearance.BorderSize = 0;
            btnSubmitPin.Click += (s, e) => DoResetWithWardPin();
            pnlForgotPin.Controls.Add(btnSubmitPin);

            var btnToOtp = new Button {
                Text = "📨 ไปใช้ OTP อีเมล",
                Location = new Point(302, y),
                Size = new Size(134, 38),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnToOtp.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnToOtp.Click += (s, e) => SwitchForgotSubTab("otp");
            pnlForgotPin.Controls.Add(btnToOtp);
            y += 46;

            var lnkBack = new LinkLabel {
                Text = "👈 ยกเลิกและกลับไปหน้าเข้าสู่ระบบ",
                Location = new Point(24, y),
                AutoSize = true,
                LinkColor = Color.FromArgb(100, 116, 139),
                Cursor = Cursors.Hand
            };
            lnkBack.LinkClicked += (s, e) => SwitchTab(true);
            pnlForgotPin.Controls.Add(lnkBack);
        }

        private void DoSendForgotOtp() {
            lblForgotMsg1.Text = "";
            if (userManager == null) return;
            string target = txtForgotIdent.Text.Trim();
            if (string.IsNullOrEmpty(target)) {
                lblForgotMsg1.Text = "กรุณากรอก Username หรือ อีเมลของคุณ";
                txtForgotIdent.Focus();
                return;
            }

            btnSendOtp.Enabled = false;
            btnSendOtp.Text = "⏳ กำลังส่งรหัส OTP...";
            string maskedEmail, targetUser, err;
            bool ok = userManager.RequestPasswordResetOtp(target, out maskedEmail, out targetUser, out err);
            btnSendOtp.Enabled = true;
            btnSendOtp.Text = "📨 ส่งรหัส OTP ไปยังอีเมล (Send OTP)";

            if (ok) {
                forgotTargetUser = targetUser;
                lblOtpSentNotice.Text = string.Format("✉️ รหัส OTP ถูกส่งไปยัง: {0} แล้ว (อายุ 10 นาที)", maskedEmail);
                txtForgotOtp.Text = "";
                txtForgotNewPass.Text = "";
                txtForgotConfirmPass.Text = "";
                lblForgotMsg2.Text = "";
                SwitchForgotSubTab("verify");
            } else {
                lblForgotMsg1.Text = err;
                if (err.Contains("Master PIN") || err.Contains("9844")) {
                    txtPinUser.Text = target;
                }
            }
        }

        private void DoVerifyForgotOtp() {
            lblForgotMsg2.Text = "";
            if (userManager == null) return;
            if (string.IsNullOrEmpty(txtForgotOtp.Text.Trim())) {
                lblForgotMsg2.Text = "กรุณากรอกรหัส OTP 6 หลัก";
                txtForgotOtp.Focus();
                return;
            }
            if (txtForgotNewPass.Text != txtForgotConfirmPass.Text) {
                lblForgotMsg2.Text = "รหัสผ่านและการยืนยันรหัสผ่านไม่ตรงกัน";
                txtForgotConfirmPass.Focus();
                return;
            }

            string err;
            if (userManager.VerifyOtpAndResetPassword(forgotTargetUser, txtForgotOtp.Text.Trim(), txtForgotNewPass.Text, out err)) {
                MessageBox.Show(this, "รีเซ็ตรหัสผ่านสำเร็จเรียบร้อยแล้ว!\nยินดีต้อนรับเข้าสู่ระบบ", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblForgotMsg2.Text = err;
                txtForgotOtp.Focus();
            }
        }

        private void DoResetWithWardPin() {
            lblPinMsg.Text = "";
            if (userManager == null) return;
            if (string.IsNullOrEmpty(txtPinUser.Text.Trim())) {
                lblPinMsg.Text = "กรุณากรอกชื่อผู้ใช้งาน (Username)";
                txtPinUser.Focus();
                return;
            }
            if (string.IsNullOrEmpty(txtPinCode.Text.Trim())) {
                lblPinMsg.Text = "กรุณากรอกรหัสผ่านสำรองวอร์ด (Ward Master PIN)";
                txtPinCode.Focus();
                return;
            }
            if (txtPinNewPass.Text != txtPinConfirmPass.Text) {
                lblPinMsg.Text = "รหัสผ่านและการยืนยันรหัสผ่านไม่ตรงกัน";
                txtPinConfirmPass.Focus();
                return;
            }

            string masterPass = (context != null) ? context.AdminPassword : "9844";
            string err;
            if (userManager.ResetPasswordWithWardPin(txtPinUser.Text.Trim(), txtPinCode.Text.Trim(), txtPinNewPass.Text, masterPass, out err)) {
                MessageBox.Show(this, "รีเซ็ตรหัสผ่านด้วย Ward Master PIN สำเร็จ!\nยินดีต้อนรับเข้าสู่ระบบ", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblPinMsg.Text = err;
                txtPinCode.Focus();
            }
        }

        private void DoLogin() {
            lblLoginError.Text = "";
            if (userManager == null) {
                this.DialogResult = DialogResult.Cancel;
                return;
            }
            string err;
            if (userManager.Login(txtLoginUser.Text, txtLoginPass.Text, chkLoginRemember.Checked, out err)) {
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblLoginError.Text = err;
                txtLoginPass.SelectAll();
                txtLoginPass.Focus();
            }
        }

        private void DoRegister() {
            lblRegError.Text = "";
            if (userManager == null) {
                this.DialogResult = DialogResult.Cancel;
                return;
            }
            if (txtRegPass.Text != txtRegConfirm.Text) {
                lblRegError.Text = "รหัสผ่านและการยืนยันรหัสผ่านไม่ตรงกัน";
                txtRegConfirm.Focus();
                return;
            }
            string err;
            if (userManager.Register(txtRegUser.Text, txtRegDisplay.Text, txtRegEmail.Text, txtRegPass.Text, chkRegRemember.Checked, out err)) {
                MessageBox.Show(this, string.Format("ลงทะเบียนสำเร็จ!\nยินดีต้อนรับ {0} เข้าสู่ระบบ", userManager.CurrentUser.DisplayName), "ลงทะเบียนสำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                lblRegError.Text = err;
                txtRegUser.Focus();
            }
        }
    }

    public class UserLoginDialog : LoginRegisterDialog {
        public UserLoginDialog(ExpanderContext ctx, string alertNotice = null) : base(ctx, false, alertNotice) { }
    }

    public class UserManagementDialog : Form {
        private ExpanderContext context;
        private WardUserManager userManager;
        private ListView lvUsers;
        private Button btnAdd;
        private Button btnEdit;
        private Button btnToggleActive;
        private Button btnDelete;
        private Button btnSwitchToUser;
        private Button btnEmailConfig;
        private Button btnClose;

        public UserManagementDialog(ExpanderContext ctx) {
            context = ctx;
            userManager = ctx != null ? ctx.UserManager : null;
            InitializeUI();
            LoadUserList();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "👥 จัดการบัญชีผู้ใช้งานและสิทธิ์ (User Accounts Management)";
            this.Size = new Size(960, 520);
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimumSize = new Size(820, 420);
            this.Font = new Font("Leelawadee UI", 9.5f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            var pnlTop = new Panel {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = Color.FromArgb(15, 118, 110)
            };
            var lblTitle = new Label {
                Text = "👥 จัดการบัญชีผู้ใช้งานและสิทธิ์การเข้าถึง (Ward Users)",
                Font = new Font("Leelawadee UI", 12f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 15),
                AutoSize = true
            };
            pnlTop.Controls.Add(lblTitle);
            this.Controls.Add(pnlTop);

            var pnlToolbar = new Panel {
                Dock = DockStyle.Top,
                Height = 48,
                BackColor = Color.FromArgb(241, 245, 249),
                Padding = new Padding(10, 8, 10, 8)
            };

            btnAdd = new Button {
                Text = "➕ เพิ่มผู้ใช้ใหม่",
                Size = new Size(115, 32),
                Location = new Point(10, 8),
                BackColor = Color.FromArgb(16, 185, 129),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnAdd.FlatAppearance.BorderSize = 0;
            btnAdd.Click += (s, e) => AddUser();
            pnlToolbar.Controls.Add(btnAdd);

            btnEdit = new Button {
                Text = "✏️ แก้ไข / รหัสผ่าน",
                Size = new Size(130, 32),
                Location = new Point(130, 8),
                BackColor = Color.FromArgb(37, 99, 235),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnEdit.FlatAppearance.BorderSize = 0;
            btnEdit.Click += (s, e) => EditSelectedUser();
            pnlToolbar.Controls.Add(btnEdit);

            btnToggleActive = new Button {
                Text = "⛔ ระงับ / เปิดใช้งาน",
                Size = new Size(135, 32),
                Location = new Point(265, 8),
                BackColor = Color.FromArgb(71, 85, 105),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnToggleActive.FlatAppearance.BorderSize = 0;
            btnToggleActive.Click += (s, e) => ToggleSelectedUserActive();
            pnlToolbar.Controls.Add(btnToggleActive);

            btnDelete = new Button {
                Text = "🗑️ ลบผู้ใช้",
                Size = new Size(90, 32),
                Location = new Point(405, 8),
                BackColor = Color.FromArgb(239, 68, 68),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnDelete.FlatAppearance.BorderSize = 0;
            btnDelete.Click += (s, e) => DeleteSelectedUser();
            pnlToolbar.Controls.Add(btnDelete);

            btnSwitchToUser = new Button {
                Text = "👁️ ดูเตียงของผู้ใช้นี้",
                Size = new Size(140, 32),
                Location = new Point(500, 8),
                BackColor = Color.FromArgb(245, 158, 11),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSwitchToUser.FlatAppearance.BorderSize = 0;
            btnSwitchToUser.Click += (s, e) => SwitchToSelectedUser();
            pnlToolbar.Controls.Add(btnSwitchToUser);

            btnEmailConfig = new Button {
                Text = "📧 ตั้งค่า Email API",
                Size = new Size(140, 32),
                Location = new Point(645, 8),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnEmailConfig.FlatAppearance.BorderSize = 0;
            btnEmailConfig.Click += (s, e) => OpenEmailConfig();
            pnlToolbar.Controls.Add(btnEmailConfig);

            this.Controls.Add(pnlToolbar);

            lvUsers = new ListView {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                MultiSelect = false,
                Font = new Font("Leelawadee UI", 9.5f)
            };
            lvUsers.Columns.Add("Username", 100);
            lvUsers.Columns.Add("ชื่อแสดง (Display Name)", 140);
            lvUsers.Columns.Add("อีเมล (Email)", 160);
            lvUsers.Columns.Add("สิทธิ์ (Role)", 100);
            lvUsers.Columns.Add("Slot ข้อมูลเตียง", 100);
            lvUsers.Columns.Add("สถานะ", 90);
            lvUsers.Columns.Add("วิธีสมัคร", 90);
            lvUsers.Columns.Add("เข้าใช้ล่าสุด", 120);
            lvUsers.Columns.Add("วันที่สร้าง", 110);
            lvUsers.DoubleClick += (s, e) => EditSelectedUser();
            this.Controls.Add(lvUsers);

            var pnlBottom = new Panel {
                Dock = DockStyle.Bottom,
                Height = 65,
                BackColor = Color.FromArgb(241, 245, 249)
            };
            int totalBedsCount = (context != null) ? context.TotalBeds : 30;
            var lblInfo = new Label {
                Text = string.Format("ℹ️ หมายเหตุ: ผู้ใช้แอดมิน (admin) ครอบครองข้อมูลเตียง 1-{0} หลักของวอร์ด ส่วนผู้ใช้อื่นจะมีเตียง 1-{0} แยกของตนเอง", totalBedsCount),
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139),
                Location = new Point(14, 10),
                AutoSize = true
            };
            btnClose = new Button {
                Text = "ปิดหน้าต่าง",
                Size = new Size(100, 32),
                Location = new Point(830, 18),
                Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                BackColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(lblInfo);
            pnlBottom.Controls.Add(btnClose);
            this.Controls.Add(pnlBottom);

            pnlTop.SendToBack();
            pnlToolbar.SendToBack();
            pnlBottom.SendToBack();
            lvUsers.BringToFront();
        }

        private void LoadUserList() {
            lvUsers.Items.Clear();
            if (userManager == null) return;
            var list = userManager.GetAllUsers();
            foreach (var u in list) {
                var lvi = new ListViewItem(u.Username);
                lvi.SubItems.Add(u.DisplayName);
                lvi.SubItems.Add(string.IsNullOrEmpty(u.Email) ? "-" : u.Email);
                lvi.SubItems.Add(u.Role == "admin" ? "👑 ผู้ดูแลระบบ" : "👩‍⚕️ พยาบาล/ผู้ใช้");
                int totalBedsCount = (context != null) ? context.TotalBeds : 30;
                lvi.SubItems.Add(u.UserSlot == 0 ? string.Format("เตียง 1-{0} (หลัก)", totalBedsCount) : string.Format("ชุด {0} (เตียง 1-{1})", u.UserSlot, totalBedsCount));
                lvi.SubItems.Add(u.IsActive ? "🟢 ใช้งานได้" : "🔴 ปิดการใช้งาน");
                lvi.SubItems.Add(u.RegisteredVia == "admin" ? "🛠️ แอดมินสร้าง" : "📝 ลงทะเบียนเอง");
                string lastLogin = "-";
                DateTime dtLogin;
                if (!string.IsNullOrEmpty(u.LastLoginAt) && DateTime.TryParse(u.LastLoginAt, out dtLogin)) {
                    lastLogin = dtLogin.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                }
                lvi.SubItems.Add(lastLogin);
                string cDate = "";
                DateTime dt;
                if (DateTime.TryParse(u.CreatedAt, out dt)) cDate = dt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
                lvi.SubItems.Add(cDate);
                lvi.Tag = u;
                lvUsers.Items.Add(lvi);
            }
        }

        private void AddUser() {
            var dlg = new AddEditUserDialog(null);
            if (dlg.ShowDialog(this) == DialogResult.OK) {
                string err;
                if (!userManager.SaveUser(dlg.UserItem, dlg.NewPassword, out err)) {
                    MessageBox.Show(this, "ไม่สามารถบันทึกผู้ใช้ได้: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } else {
                    LoadUserList();
                }
            }
        }

        private void EditSelectedUser() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            var dlg = new AddEditUserDialog(user);
            if (dlg.ShowDialog(this) == DialogResult.OK) {
                string err;
                if (!userManager.SaveUser(dlg.UserItem, dlg.NewPassword, out err)) {
                    MessageBox.Show(this, "ไม่สามารถบันทึกผู้ใช้ได้: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } else {
                    LoadUserList();
                }
            }
        }

        private void ToggleSelectedUserActive() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            if (user.UserSlot == 0 || user.Id == "u_admin") {
                MessageBox.Show(this, "ไม่สามารถระงับบัญชีผู้ดูแลระบบหลักของวอร์ด (Admin Slot 0) ได้", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string err;
            if (!userManager.ToggleUserActive(user.Username, out err)) {
                MessageBox.Show(this, "เกิดข้อผิดพลาด: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            } else {
                LoadUserList();
            }
        }

        private void DeleteSelectedUser() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            if (user.UserSlot == 0 || user.Id == "u_admin") {
                MessageBox.Show(this, "ไม่สามารถลบบัญชีผู้ดูแลระบบหลักของวอร์ด (Admin Slot 0) ได้", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var confirmRes = MessageBox.Show(this, string.Format("คุณต้องการลบบัญชีผู้ใช้ \"{0}\" ({1}) หรือไม่?\n\nกด Yes: ลบบัญชีและล้างเตียงบน Cloud\nกด No: ลบบัญชีแต่เก็บข้อมูลเตียงไว้\nกด Cancel: ยกเลิก", user.DisplayName, user.Username), "ยืนยันการลบ", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (confirmRes == DialogResult.Yes || confirmRes == DialogResult.No) {
                bool clearBeds = (confirmRes == DialogResult.Yes);
                string err;
                if (!userManager.DeleteUser(user.Username, clearBeds, out err)) {
                    MessageBox.Show(this, "ไม่สามารถลบได้: " + err, "ข้อผิดพลาด", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                } else {
                    LoadUserList();
                }
            }
        }

        private void SwitchToSelectedUser() {
            if (lvUsers.SelectedItems.Count == 0) return;
            var user = lvUsers.SelectedItems[0].Tag as WardUserItem;
            if (user == null) return;
            if (userManager != null) {
                userManager.SwitchWorkspace(user.Username);
                this.Close();
            }
        }

        private void OpenEmailConfig() {
            using (var dlg = new EmailApiSettingsDialog(context)) {
                dlg.ShowDialog(this);
            }
        }
    }

    public class EmailApiSettingsDialog : Form {
        private ExpanderContext context;
        private TextBox txtApiKey;
        private TextBox txtSender;
        private TextBox txtTestEmail;
        private Label lblStatus;
        private Button btnTest;
        private Button btnSave;

        public EmailApiSettingsDialog(ExpanderContext ctx) {
            context = ctx;
            if (context != null) {
                context.LoadSettings();
                if (context.UserManager != null) {
                    context.UserManager.LoadCatalog();
                }
            }
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "📧 ตั้งค่า Email API สำหรับส่งรหัส OTP (Resend / Brevo)";
            this.Size = new Size(540, 500);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Leelawadee UI", 9.5f);

            var pnlTop = new Panel {
                Dock = DockStyle.Top,
                Height = 60,
                BackColor = Color.FromArgb(13, 148, 136)
            };
            var lblTitle = new Label {
                Text = "📧 ตั้งค่าบริการส่งอีเมล OTP (Resend / Brevo API)",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(16, 12),
                AutoSize = true
            };
            var lblSub = new Label {
                Text = "ระบบจะซิงค์การตั้งค่านี้ขึ้น Cloud (Row 101) และใช้งานร่วมกันทั้ง Desktop และ Web",
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(204, 251, 241),
                Location = new Point(18, 34),
                AutoSize = true
            };
            pnlTop.Controls.Add(lblTitle);
            pnlTop.Controls.Add(lblSub);
            this.Controls.Add(pnlTop);

            int y = 75;
            var lblKey = new Label {
                Text = "API Key (Resend: re_... หรือ Brevo: xkeysib-...):",
                Location = new Point(20, y),
                AutoSize = true,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold)
            };
            this.Controls.Add(lblKey);
            y += 24;

            txtApiKey = new TextBox {
                Location = new Point(20, y),
                Size = new Size(410, 26),
                Font = new Font("Segoe UI", 9.5f),
                UseSystemPasswordChar = true,
                Text = context != null ? context.EmailApiKey : ""
            };
            this.Controls.Add(txtApiKey);

            var btnShowKey = new Button {
                Text = "👁️",
                Location = new Point(438, y - 1),
                Size = new Size(65, 29),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnShowKey.Click += (s, e) => {
                txtApiKey.UseSystemPasswordChar = !txtApiKey.UseSystemPasswordChar;
            };
            this.Controls.Add(btnShowKey);
            y += 36;

            var lblSnd = new Label {
                Text = "อีเมลผู้ส่ง (Sender Email - Resend: onboarding@resend.dev หรือ Brevo: อีเมลที่ยืนยันแล้ว):",
                Location = new Point(20, y),
                AutoSize = true,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold)
            };
            this.Controls.Add(lblSnd);
            y += 24;

            txtSender = new TextBox {
                Location = new Point(20, y),
                Size = new Size(484, 26),
                Font = new Font("Segoe UI", 9.5f),
                Text = context != null ? context.EmailSender : ""
            };
            if (string.IsNullOrEmpty(txtSender.Text)) {
                txtSender.Text = "Medical Text Expander <generalorthopedics.tuh@gmail.com>";
            }
            this.Controls.Add(txtSender);
            y += 36;

            var grpTest = new GroupBox {
                Text = " 🧪 ทดสอบส่งอีเมล (Test Email) ",
                Location = new Point(20, y),
                Size = new Size(484, 120),
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold),
                ForeColor = Color.FromArgb(15, 118, 110)
            };
            var lblT = new Label {
                Text = "ส่งไปที่อีเมล:",
                Location = new Point(14, 28),
                AutoSize = true,
                ForeColor = Color.FromArgb(30, 41, 59)
            };
            grpTest.Controls.Add(lblT);

            txtTestEmail = new TextBox {
                Location = new Point(95, 25),
                Size = new Size(250, 25),
                Font = new Font("Segoe UI", 9.5f)
            };
            grpTest.Controls.Add(txtTestEmail);

            btnTest = new Button {
                Text = "⚡ ส่งทดสอบ",
                Location = new Point(355, 24),
                Size = new Size(115, 27),
                BackColor = Color.FromArgb(240, 253, 244),
                ForeColor = Color.FromArgb(22, 101, 52),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnTest.Click += (s, e) => {
                string to = txtTestEmail.Text.Trim();
                if (string.IsNullOrEmpty(to) || !to.Contains("@")) {
                    MessageBox.Show(this, "กรุณาระบุที่อยู่อีเมลสำหรับรับการทดสอบ", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                btnTest.Enabled = false;
                btnTest.Text = "กำลังส่ง...";
                lblStatus.Text = "กำลังส่งอีเมลทดสอบ...";
                lblStatus.ForeColor = Color.FromArgb(71, 85, 105);
                string key = txtApiKey.Text.Trim();
                string snd = txtSender.Text.Trim();
                ThreadPool.QueueUserWorkItem(_ => {
                    string err;
                    bool ok = EmailOtpService.SendOtpEmail(key, snd, to, "ผู้ดูแลระบบ (ทดสอบ)", "888999", out err);
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnTest.Enabled = true;
                            btnTest.Text = "⚡ ส่งทดสอบ";
                            if (ok) {
                                lblStatus.Text = "✅ ส่งอีเมลทดสอบสำเร็จ! ตรวจสอบกล่องจดหมายของคุณ";
                                lblStatus.ForeColor = Color.FromArgb(22, 101, 52);
                            } else {
                                lblStatus.Text = "❌ " + err;
                                lblStatus.ForeColor = Color.FromArgb(220, 38, 38);
                            }
                        }));
                    }
                });
            };
            grpTest.Controls.Add(btnTest);

            lblStatus = new Label {
                Text = "สถานะ: พร้อมทดสอบ",
                Location = new Point(14, 65),
                Size = new Size(455, 45),
                Font = new Font("Leelawadee UI", 8.5f),
                ForeColor = Color.FromArgb(100, 116, 139)
            };
            grpTest.Controls.Add(lblStatus);
            this.Controls.Add(grpTest);
            y += 135;

            btnSave = new Button {
                Text = "💾 บันทึกการตั้งค่าและซิงค์ Cloud",
                Location = new Point(20, y),
                Size = new Size(345, 40),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 10f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += (s, e) => {
                string k = txtApiKey.Text.Trim();
                string snd = txtSender.Text.Trim();
                if (context != null) {
                    context.EmailApiKey = k;
                    context.EmailSender = snd;
                    if (context.UserManager != null) {
                        context.UserManager.EmailApiKey = k;
                        context.UserManager.EmailSender = snd;
                        context.UserManager.SaveCatalogInternal();
                    }
                }
                MessageBox.Show(this, "บันทึกการตั้งค่า Email API เรียบร้อยแล้ว!\nระบบได้ซิงค์ขึ้น Cloud (Row 101) และพร้อมส่ง OTP ทันที", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            var btnClose = new Button {
                Text = "ปิด",
                Location = new Point(375, y),
                Size = new Size(128, 40),
                BackColor = Color.FromArgb(241, 245, 249),
                ForeColor = Color.FromArgb(71, 85, 105),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClose.Click += (s, e) => this.Close();
            this.Controls.Add(btnClose);
        }
    }

    public class AddEditUserDialog : Form {
        public WardUserItem UserItem { get; private set; }
        public string NewPassword { get; private set; }
        private bool isEditMode = false;

        private TextBox txtUsername;
        private TextBox txtDisplayName;
        private TextBox txtEmail;
        private ComboBox cboRole;
        private TextBox txtPassword;
        private CheckBox chkIsActive;
        private CheckBox chkShowPassword;

        public AddEditUserDialog(WardUserItem existingUser) {
            isEditMode = (existingUser != null);
            if (existingUser != null) {
                UserItem = new WardUserItem {
                    Id = existingUser.Id,
                    Username = existingUser.Username,
                    PasswordHash = existingUser.PasswordHash,
                    DisplayName = existingUser.DisplayName,
                    Email = existingUser.Email,
                    Role = existingUser.Role,
                    UserSlot = existingUser.UserSlot,
                    IsActive = existingUser.IsActive,
                    CreatedAt = existingUser.CreatedAt
                };
            } else {
                UserItem = new WardUserItem();
            }
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = isEditMode ? "✏️ แก้ไขข้อมูลผู้ใช้" : "➕ เพิ่มผู้ใช้ใหม่";
            this.Size = new Size(420, 470);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.White;
            this.Font = new Font("Leelawadee UI", 9.5f);

            var pnlHeader = new Panel {
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = isEditMode ? Color.FromArgb(37, 99, 235) : Color.FromArgb(16, 185, 129)
            };
            var lblTitle = new Label {
                Text = isEditMode ? "✏️ แก้ไขข้อมูลและสิทธิ์ผู้ใช้" : "➕ สร้างบัญชีผู้ใช้งานใหม่",
                Font = new Font("Leelawadee UI", 11f, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(14, 14),
                AutoSize = true
            };
            pnlHeader.Controls.Add(lblTitle);
            this.Controls.Add(pnlHeader);

            int y = 60;
            var lblU = new Label { Text = "ชื่อผู้ใช้งาน (Username):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblU);
            y += 22;

            txtUsername = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                Text = UserItem.Username,
                Enabled = true
            };
            this.Controls.Add(txtUsername);
            y += 32;

            var lblD = new Label { Text = "ชื่อแสดง / ตำแหน่ง (Display Name):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblD);
            y += 22;

            txtDisplayName = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                Text = UserItem.DisplayName
            };
            this.Controls.Add(txtDisplayName);
            y += 32;

            var lblE = new Label { Text = "อีเมลสำหรับกู้คืนรหัสผ่าน (Email):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblE);
            y += 22;

            txtEmail = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                Text = UserItem.Email ?? ""
            };
            this.Controls.Add(txtEmail);
            y += 32;

            var lblR = new Label { Text = "บทบาท / สิทธิ์ (Role):", Location = new Point(24, y), AutoSize = true, Font = new Font("Leelawadee UI", 9f, FontStyle.Bold) };
            this.Controls.Add(lblR);
            y += 22;

            cboRole = new ComboBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            cboRole.Items.Add("👩‍⚕️ พยาบาล / ผู้ใช้งานทั่วไป (User)");
            cboRole.Items.Add("👑 ผู้ดูแลระบบ (Admin)");
            cboRole.SelectedIndex = (UserItem.Role == "admin") ? 1 : 0;
            bool isPrimaryAdmin = isEditMode && (UserItem.UserSlot == 0 || UserItem.Id == "u_admin");
            cboRole.Enabled = !isPrimaryAdmin;
            this.Controls.Add(cboRole);
            y += 32;

            var lblP = new Label {
                Text = isEditMode ? "รหัสผ่านใหม่ (ปล่อยว่างถ้าไม่เปลี่ยน):" : "รหัสผ่าน (Password):",
                Location = new Point(24, y),
                AutoSize = true,
                Font = new Font("Leelawadee UI", 9f, FontStyle.Bold)
            };
            this.Controls.Add(lblP);
            y += 22;

            txtPassword = new TextBox {
                Location = new Point(24, y),
                Size = new Size(355, 26),
                UseSystemPasswordChar = true
            };
            this.Controls.Add(txtPassword);
            y += 28;

            chkShowPassword = new CheckBox {
                Text = "แสดงรหัสผ่าน",
                Location = new Point(26, y),
                AutoSize = true,
                Cursor = Cursors.Hand
            };
            chkShowPassword.CheckedChanged += (s, e) => {
                txtPassword.UseSystemPasswordChar = !chkShowPassword.Checked;
            };
            this.Controls.Add(chkShowPassword);

            chkIsActive = new CheckBox {
                Text = "เปิดใช้งานบัญชีนี้ (Active)",
                Location = new Point(170, y),
                AutoSize = true,
                Checked = UserItem.IsActive,
                Cursor = Cursors.Hand
            };
            if (isEditMode && (UserItem.UserSlot == 0 || UserItem.Id == "u_admin")) chkIsActive.Enabled = false;
            this.Controls.Add(chkIsActive);
            y += 36;

            var btnOk = new Button {
                Text = "บันทึกข้อมูล",
                Location = new Point(160, y),
                Size = new Size(110, 34),
                BackColor = Color.FromArgb(13, 148, 136),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Click += (s, e) => SaveAndClose();
            this.Controls.Add(btnOk);

            var btnCancel = new Button {
                Text = "ยกเลิก",
                Location = new Point(280, y),
                Size = new Size(99, 34),
                BackColor = Color.FromArgb(241, 245, 249),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnCancel.Click += (s, e) => this.Close();
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        private void SaveAndClose() {
            string u = txtUsername.Text.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(u)) {
                MessageBox.Show(this, "กรุณาระบุชื่อผู้ใช้งาน", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtUsername.Focus();
                return;
            }
            if (!isEditMode && string.IsNullOrEmpty(txtPassword.Text)) {
                MessageBox.Show(this, "กรุณากำหนดรหัสผ่านสำหรับผู้ใช้ใหม่", "คำเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtPassword.Focus();
                return;
            }

            UserItem.Username = u;
            UserItem.DisplayName = string.IsNullOrEmpty(txtDisplayName.Text.Trim()) ? u : txtDisplayName.Text.Trim();
            UserItem.Email = txtEmail.Text.Trim();
            UserItem.Role = (cboRole.SelectedIndex == 1) ? "admin" : "user";
            UserItem.IsActive = chkIsActive.Checked;
            NewPassword = txtPassword.Text;

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }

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
            split.Panel2.Controls.Add(pnlNoteHeader);

            pnlNoteHeader.SendToBack();
            pnlQuickButtons.SendToBack();
            txtNote.BringToFront();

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
            RefreshAllBedButtons();
            try {
                if (txtNote.CanFocus) {
                    txtNote.Focus();
                    txtNote.SelectionStart = txtNote.TextLength;
                    txtNote.SelectionLength = 0;
                }
            } catch {}
        }

        public void RefreshAllBedButtons() {
            int total = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= total; i++) {
                if (i >= bedButtons.Length) break;
                Button btn = bedButtons[i];
                if (btn == null) continue;

                bool hasData = manager.HasNote(i);
                bool isSelected = (i == currentBed);
                BedColorHelper.BedTheme theme = BedColorHelper.GetTheme(i);

                WardReminderItem urgent = null;
                if (context != null && context.ReminderManager != null) {
                    urgent = context.ReminderManager.GetMostUrgentReminder(i);
                }

                if (urgent != null) {
                    TimeSpan diff = urgent.DueTime - DateTime.Now;
                    if (diff.TotalSeconds <= 0) {
                        // ถึงเวลาแล้ว / เกินกำหนด -> กระพริบเตือนสีแดง (Blinking Red Alert)
                        if (isBlinkPhase) {
                            btn.BackColor = Color.FromArgb(239, 68, 68); // Bright red
                            btn.ForeColor = Color.White;
                            btn.FlatStyle = FlatStyle.Flat;
                            btn.FlatAppearance.BorderColor = Color.FromArgb(185, 28, 28);
                            btn.FlatAppearance.BorderSize = 2;
                            if (btn.Font != FontBedBold8) btn.Font = FontBedBold8;
                            btn.Text = string.Format("เตียง {0:D2}\n🚨 ถึงเวลา!", i);
                        } else {
                            btn.BackColor = Color.FromArgb(254, 202, 202); // Soft red
                            btn.ForeColor = Color.FromArgb(185, 28, 28);
                            btn.FlatStyle = FlatStyle.Flat;
                            btn.FlatAppearance.BorderColor = Color.FromArgb(239, 68, 68);
                            btn.FlatAppearance.BorderSize = 2;
                            if (btn.Font != FontBedBold8) btn.Font = FontBedBold8;
                            btn.Text = string.Format("เตียง {0:D2}\n⏱ ถึงเวลา!", i);
                        }
                    } else if (diff.TotalMinutes <= 15) {
                        // ใกล้ถึงเวลาแล้ว (ภายใน 15 นาที) -> สีเหลืองส้มแจ้งเตือน (Amber Warning Alert)
                        int mins = (int)Math.Max(1, Math.Ceiling(diff.TotalMinutes));
                        if (mins <= 5 && isBlinkPhase) {
                            btn.BackColor = Color.FromArgb(254, 215, 170); // Pulse warning when <= 5 min
                        } else {
                            btn.BackColor = Color.FromArgb(254, 243, 199);
                        }
                        btn.ForeColor = Color.FromArgb(180, 83, 9);
                        btn.FlatStyle = FlatStyle.Flat;
                        btn.FlatAppearance.BorderColor = Color.FromArgb(245, 158, 11);
                        btn.FlatAppearance.BorderSize = 2;
                        if (btn.Font != FontBedBold8) btn.Font = FontBedBold8;
                        btn.Text = string.Format("เตียง {0:D2}\n⚠️ อีก {1}น.", i, mins);
                    } else {
                        // มีการตั้งเตือนล่วงหน้า (> 15 นาที)
                        if (isSelected) {
                            btn.BackColor = theme.Primary;
                            btn.ForeColor = Color.White;
                            btn.FlatStyle = FlatStyle.Flat;
                            btn.FlatAppearance.BorderColor = theme.TextDark;
                            btn.FlatAppearance.BorderSize = 2;
                            if (btn.Font != FontBedBold8) btn.Font = FontBedBold8;
                            btn.Text = string.Format("เตียง {0:D2}\n⏱ {1:D2}:{2:D2}", i, urgent.DueTime.Hour, urgent.DueTime.Minute);
                        } else {
                            btn.BackColor = theme.SoftBg;
                            btn.ForeColor = theme.TextDark;
                            btn.FlatStyle = FlatStyle.Flat;
                            btn.FlatAppearance.BorderColor = theme.Border;
                            btn.FlatAppearance.BorderSize = 1;
                            if (btn.Font != FontBedBold8) btn.Font = FontBedBold8;
                            btn.Text = string.Format("เตียง {0:D2}\n⏱ {1:D2}:{2:D2}", i, urgent.DueTime.Hour, urgent.DueTime.Minute);
                        }
                    }
                } else {
                    // ไม่มีเตือนค้าง -> แสดงสีธีมประจำเตียงตามปกติ (Distinct Bed Colors)
                    if (isSelected) {
                        btn.BackColor = theme.Primary;
                        btn.ForeColor = Color.White;
                        btn.FlatStyle = FlatStyle.Flat;
                        btn.FlatAppearance.BorderSize = 2;
                        btn.FlatAppearance.BorderColor = theme.TextDark;
                        if (btn.Font != FontBedBold85) btn.Font = FontBedBold85;
                        btn.Text = string.Format("เตียง {0:D2}\n● เลือก", i);
                    } else if (hasData) {
                        btn.BackColor = theme.SoftBg;
                        btn.ForeColor = theme.TextDark;
                        btn.FlatStyle = FlatStyle.Flat;
                        btn.FlatAppearance.BorderSize = 1;
                        btn.FlatAppearance.BorderColor = theme.Border;
                        if (btn.Font != FontBedBold8) btn.Font = FontBedBold8;
                        btn.Text = string.Format("เตียง {0:D2}\n● มีข้อมูล", i);
                    } else {
                        btn.BackColor = Color.FromArgb(248, 250, 252);
                        btn.ForeColor = Color.FromArgb(148, 163, 184);
                        btn.FlatStyle = FlatStyle.Flat;
                        btn.FlatAppearance.BorderSize = 1;
                        btn.FlatAppearance.BorderColor = theme.Border;
                        if (btn.Font != FontBedRegular8) btn.Font = FontBedRegular8;
                        btn.Text = string.Format("เตียง {0:D2}\n(ว่าง)", i);
                    }
                }

                if (bedToolTip != null) {
                    string remInfo = (urgent != null) 
                        ? string.Format("\n⏱ ตัวเตือนหัตถการ: {0} ({1})", urgent.Title, urgent.RemainingText) 
                        : "";
                    string tipText = string.Format("เตียง {0:D2}: {1}{2}\n(คีย์ลัดใน e-PHIS: พิมพ์ .b{0})", 
                        i, manager.GetPreview(i), remInfo);
                    if (bedToolTip.GetToolTip(btn) != tipText) {
                        bedToolTip.SetToolTip(btn, tipText);
                    }
                }
            }

            UpdateNetworkStatusDisplay();
        }

        private void FilterBeds(string query) {
            string q = query.Trim().ToLower();
            int total = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= total; i++) {
                if (i >= bedButtons.Length) break;
                Button btn = bedButtons[i];
                if (btn == null) continue;

                if (string.IsNullOrEmpty(q)) {
                    btn.Visible = true;
                } else {
                    string bedStr = "เตียง " + i;
                    string note = manager.GetBedNote(i).ToLower();
                    bool match = (i.ToString() == q || bedStr.Contains(q) || note.Contains(q));
                    btn.Visible = match;
                }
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

    // =========================================================================
    // หน้าต่างสลับเตียงและย้ายเตียงผู้ป่วย (Bed Swap & Transfer Dialog)
    // =========================================================================
    public class BedSwapDialog : Form {
        private int sourceBed;
        private BedNotesManager manager;
        private ExpanderContext context;

        private ComboBox cmbTargetBed;
        private Label lblSourceInfo;
        private TextBox txtSourcePreview;
        private Label lblTargetStatus;
        private RadioButton rbSwap;
        private RadioButton rbMove;
        private CheckBox chkSyncReminders;
        private Button btnConfirm;
        private Button btnCancel;

        public int TargetBed {
            get {
                if (cmbTargetBed != null && cmbTargetBed.SelectedItem is BedComboItem) {
                    return ((BedComboItem)cmbTargetBed.SelectedItem).BedNumber;
                }
                return 0;
            }
        }

        public bool IsSwap {
            get {
                return rbSwap != null && rbSwap.Checked;
            }
        }

        private class BedComboItem {
            public int BedNumber { get; set; }
            public string DisplayText { get; set; }
            public bool HasData { get; set; }
            public override string ToString() { return DisplayText; }
        }

        private int defaultTargetBed = 0;

        public BedSwapDialog(int fromBed, BedNotesManager bedMgr, ExpanderContext ctx, int defaultTarget = 0) {
            sourceBed = fromBed;
            manager = bedMgr;
            context = ctx;
            defaultTargetBed = defaultTarget;

            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "🔄 สลับหรือย้ายเตียงผู้ป่วย";
            this.Size = new Size(540, 485);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Segoe UI", 9.25f);

            InitializeComponents();
        }

        private void InitializeComponents() {
            // Header Panel
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 65;
            pnlHeader.BackColor = Color.FromArgb(67, 56, 202);
            pnlHeader.Padding = new Padding(16, 10, 16, 10);

            Label lblTitle = new Label();
            lblTitle.Text = "🔄 ระบบสลับเตียงและย้ายเตียงผู้ป่วย";
            lblTitle.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(14, 10);
            pnlHeader.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "สลับข้อมูลระหว่าง 2 เตียง หรือย้ายผู้ป่วยไปยังเตียงว่าง พร้อมสำรองประวัติอัตโนมัติ";
            lblSub.Font = new Font("Segoe UI", 8.5f);
            lblSub.ForeColor = Color.FromArgb(224, 231, 255);
            lblSub.AutoSize = true;
            lblSub.Location = new Point(16, 36);
            pnlHeader.Controls.Add(lblSub);

            this.Controls.Add(pnlHeader);

            // Body
            Panel pnlBody = new Panel();
            pnlBody.Dock = DockStyle.Fill;
            pnlBody.Padding = new Padding(20, 14, 20, 14);

            string srcContent = manager.GetBedNote(sourceBed);
            bool srcHasData = !string.IsNullOrEmpty(srcContent) && !string.IsNullOrEmpty(srcContent.Trim());

            lblSourceInfo = new Label();
            lblSourceInfo.Text = string.Format("🛏️ เตียงต้นทาง: เตียง {0:D2} ({1})", 
                sourceBed, 
                srcHasData ? string.Format("มีข้อมูลผู้ป่วย {0} ตัวอักษร", srcContent.Length) : "เตียงว่าง");
            lblSourceInfo.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblSourceInfo.ForeColor = Color.FromArgb(15, 23, 42);
            lblSourceInfo.Location = new Point(20, 12);
            lblSourceInfo.AutoSize = true;
            pnlBody.Controls.Add(lblSourceInfo);

            txtSourcePreview = new TextBox();
            txtSourcePreview.Multiline = true;
            txtSourcePreview.ReadOnly = true;
            txtSourcePreview.ScrollBars = ScrollBars.Vertical;
            txtSourcePreview.Text = srcHasData ? srcContent : "(เตียงนี้ยังไม่มีข้อมูลผู้ป่วย)";
            txtSourcePreview.Location = new Point(22, 36);
            txtSourcePreview.Size = new Size(480, 58);
            txtSourcePreview.BackColor = Color.FromArgb(241, 245, 249);
            txtSourcePreview.ForeColor = srcHasData ? Color.FromArgb(30, 41, 59) : Color.FromArgb(148, 163, 184);
            txtSourcePreview.Font = new Font("Segoe UI", 8.5f);
            pnlBody.Controls.Add(txtSourcePreview);

            int maxBeds = (context != null) ? context.TotalBeds : (manager != null ? manager.TotalBeds : 30);
            Label lblTargetPrompt = new Label();
            lblTargetPrompt.Text = string.Format("🎯 เลือกเตียงปลายทาง (1 - {0}):", maxBeds);
            lblTargetPrompt.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTargetPrompt.ForeColor = Color.FromArgb(15, 23, 42);
            lblTargetPrompt.Location = new Point(20, 104);
            lblTargetPrompt.AutoSize = true;
            pnlBody.Controls.Add(lblTargetPrompt);

            cmbTargetBed = new ComboBox();
            cmbTargetBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbTargetBed.Location = new Point(22, 128);
            cmbTargetBed.Size = new Size(480, 26);
            cmbTargetBed.Font = new Font("Segoe UI", 9.5f);

            int firstSelectIdx = 0;
            int curIdx = 0;
            for (int i = 1; i <= maxBeds; i++) {
                if (i == sourceBed) continue;
                string note = manager.GetBedNote(i);
                bool hasData = !string.IsNullOrEmpty(note) && !string.IsNullOrEmpty(note.Trim());
                string txt = string.Format("เตียง {0:D2} {1}", i, hasData ? string.Format("[มีข้อมูล {0} ตัวอักษร]", note.Length) : "[เตียงว่าง ✨]");
                cmbTargetBed.Items.Add(new BedComboItem {
                    BedNumber = i,
                    DisplayText = txt,
                    HasData = hasData
                });
                if (defaultTargetBed > 0 && i == defaultTargetBed) {
                    firstSelectIdx = curIdx;
                } else if (defaultTargetBed == 0 && firstSelectIdx == 0 && !hasData && srcHasData) {
                    firstSelectIdx = curIdx;
                }
                curIdx++;
            }
            if (cmbTargetBed.Items.Count > 0) cmbTargetBed.SelectedIndex = firstSelectIdx;
            cmbTargetBed.SelectedIndexChanged += (s, e) => UpdateTargetStatus();
            pnlBody.Controls.Add(cmbTargetBed);

            lblTargetStatus = new Label();
            lblTargetStatus.Location = new Point(22, 162);
            lblTargetStatus.Size = new Size(480, 36);
            lblTargetStatus.Font = new Font("Segoe UI", 8.75f, FontStyle.Italic);
            pnlBody.Controls.Add(lblTargetStatus);

            // GroupBox for Action Mode
            GroupBox grpAction = new GroupBox();
            grpAction.Text = "รูปแบบการดำเนินการ";
            grpAction.Location = new Point(22, 202);
            grpAction.Size = new Size(480, 95);
            grpAction.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);

            rbSwap = new RadioButton();
            rbSwap.Text = "🔄 สลับเตียงกัน (Swap) — แลกเปลี่ยนข้อมูลระหว่าง 2 เตียง";
            rbSwap.Font = new Font("Segoe UI", 9f);
            rbSwap.Location = new Point(16, 24);
            rbSwap.Size = new Size(450, 24);
            rbSwap.Cursor = Cursors.Hand;
            grpAction.Controls.Add(rbSwap);

            rbMove = new RadioButton();
            rbMove.Text = "➡️ ย้ายเตียง (Move / Transfer) — ย้ายข้อมูลไปเตียงปลายทาง (เตียงต้นทางจะว่างลง)";
            rbMove.Font = new Font("Segoe UI", 9f);
            rbMove.Location = new Point(16, 54);
            rbMove.Size = new Size(450, 24);
            rbMove.Cursor = Cursors.Hand;
            grpAction.Controls.Add(rbMove);

            pnlBody.Controls.Add(grpAction);

            chkSyncReminders = new CheckBox();
            chkSyncReminders.Text = "⏰ ย้าย/สลับรายการแจ้งเตือนหัตถการ (Ward Reminders) ของเตียงไปด้วย";
            chkSyncReminders.Checked = true;
            chkSyncReminders.Location = new Point(22, 308);
            chkSyncReminders.Size = new Size(480, 24);
            chkSyncReminders.Font = new Font("Segoe UI", 9f);
            chkSyncReminders.Cursor = Cursors.Hand;
            pnlBody.Controls.Add(chkSyncReminders);

            // Bottom Buttons
            Panel pnlDlgBottom = new Panel();
            pnlDlgBottom.Dock = DockStyle.Bottom;
            pnlDlgBottom.Height = 56;
            pnlDlgBottom.BackColor = Color.FromArgb(241, 245, 249);

            btnConfirm = new Button();
            btnConfirm.Text = "🔄 ยืนยันดำเนินการ";
            btnConfirm.Size = new Size(150, 36);
            btnConfirm.Location = new Point(245, 10);
            btnConfirm.BackColor = Color.FromArgb(67, 56, 202);
            btnConfirm.ForeColor = Color.White;
            btnConfirm.FlatStyle = FlatStyle.Flat;
            btnConfirm.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnConfirm.Cursor = Cursors.Hand;
            btnConfirm.Click += BtnConfirm_Click;
            pnlDlgBottom.Controls.Add(btnConfirm);

            btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Size = new Size(95, 36);
            btnCancel.Location = new Point(405, 10);
            btnCancel.BackColor = Color.FromArgb(226, 232, 240);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.Font = new Font("Segoe UI", 9f);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            pnlDlgBottom.Controls.Add(btnCancel);

            this.Controls.Add(pnlBody);
            this.Controls.Add(pnlDlgBottom);

            pnlHeader.SendToBack();
            pnlDlgBottom.SendToBack();
            pnlBody.BringToFront();

            UpdateTargetStatus();
        }

        private void UpdateTargetStatus() {
            BedComboItem item = cmbTargetBed.SelectedItem as BedComboItem;
            if (item == null) return;

            if (item.HasData) {
                rbSwap.Enabled = true;
                rbSwap.Checked = true;
                lblTargetStatus.Text = string.Format("⚠️ เตียง {0:D2} มีข้อมูลอยู่แล้ว: สามารถเลือก 'สลับเตียง' หรือ 'ย้ายทับ' (ระบบสำรองประวัติให้อัตโนมัติ)", item.BedNumber);
                lblTargetStatus.ForeColor = Color.FromArgb(180, 83, 9);
            } else {
                rbSwap.Enabled = false;
                rbMove.Checked = true;
                lblTargetStatus.Text = string.Format("✨ เตียง {0:D2} เป็นเตียงว่าง: ระบบจะย้ายข้อมูลทั้งหมดไป และเตียงต้นทางจะว่างเปล่า", item.BedNumber);
                lblTargetStatus.ForeColor = Color.FromArgb(15, 118, 110);
            }
        }

        private void BtnConfirm_Click(object sender, EventArgs e) {
            BedComboItem item = cmbTargetBed.SelectedItem as BedComboItem;
            if (item == null) return;
            int targetBed = item.BedNumber;
            bool isSwap = rbSwap.Checked;

            string confirmMsg = isSwap 
                ? string.Format("ยืนยันการ 'สลับเตียง' ระหว่าง เตียง {0} และ เตียง {1} ใช่หรือไม่?\n\n💡 ระบบจะแลกเปลี่ยนข้อมูลของทั้งสองเตียง และสำรองประวัติย้อนหลังให้อัตโนมัติ", sourceBed, targetBed)
                : string.Format("ยืนยันการ 'ย้ายข้อมูล' จาก เตียง {0} ไปยัง เตียง {1} ใช่หรือไม่?\n\n💡 ข้อมูลเดิมจะถูกย้ายไปเตียง {1} และเตียง {0} จะกลายเป็นเตียงว่าง", sourceBed, targetBed);

            if (MessageBox.Show(this, confirmMsg, "ยืนยันการสลับ/ย้ายเตียง", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) {
                return;
            }

            string resultMsg;
            bool ok = manager.MoveOrSwapBed(sourceBed, targetBed, isSwap, out resultMsg);
            if (!ok) {
                MessageBox.Show(this, resultMsg, "ไม่สามารถดำเนินการได้", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (chkSyncReminders.Checked && context != null && context.ReminderManager != null) {
                try {
                    context.ReminderManager.MoveOrSwapBedReminders(sourceBed, targetBed, isSwap);
                } catch {}
            }

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }

    // =========================================================================
    // ระบบกรองและช่วยจัดการเวรพยาบาล (Shift Nursing Action Helper)
    // =========================================================================
    public static class ShiftHelper {
        public static bool HasShiftTags(string content) {
            if (string.IsNullOrEmpty(content)) return false;
            return content.Contains("เวรเช้า") || content.Contains("เวรบ่าย") || content.Contains("เวรดึก");
        }

        public static string GetCurrentShift() {
            int hour = DateTime.Now.Hour;
            if (hour >= 8 && hour < 16) return "morning";
            if (hour >= 16 && hour <= 23) return "afternoon";
            return "night";
        }

        public static string StripTrailingBackslashes(string text) {
            if (string.IsNullOrEmpty(text)) return "";
            string cleaned = text.Replace("\\\r\n", "\r\n").Replace("\\\n", "\r\n").Replace("\\\r", "\r\n");
            string[] lines = cleaned.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++) {
                string l = lines[i];
                if (l.Trim() == "\\") {
                    lines[i] = "";
                } else if (l.EndsWith("\\")) {
                    lines[i] = l.TrimEnd('\\').TrimEnd();
                }
            }
            return BedNotesManager.NormalizeNewlines(string.Join("\r\n", lines));
        }

        public static string FilterContentByShift(string content, string shift) {
            content = StripTrailingBackslashes(content);
            if (string.IsNullOrEmpty(content) || shift == "all" || !HasShiftTags(content)) {
                return StripTrailingBackslashes(content);
            }

            string[] lines = content.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            List<string> result = new List<string>();
            bool inAction = false;
            string curActionShift = "";
            List<string> filteredActions = new List<string>();
            List<string> nonShiftActions = new List<string>();

            string shiftTag = "";
            if (shift == "morning") shiftTag = " (☀️ เวรเช้า 08:00-16:00)";
            else if (shift == "afternoon") shiftTag = " (⛅ เวรบ่าย 16:00-24:00)";
            else if (shift == "night") shiftTag = " (🌙 เวรดึก 24:00-08:00)";

            for (int i = 0; i < lines.Length; i++) {
                string line = lines[i];
                string trimmed = line.Trim();

                if (trimmed.StartsWith("Focus:") || trimmed.StartsWith("Goal:") || trimmed.StartsWith("Data:") || trimmed.StartsWith("Response:")) {
                    if (inAction) {
                        result.Add("Action:" + shiftTag);
                        if (filteredActions.Count > 0) {
                            result.AddRange(filteredActions);
                        } else if (nonShiftActions.Count > 0) {
                            result.AddRange(nonShiftActions);
                        }
                        inAction = false;
                        curActionShift = "";
                    }
                    result.Add(line);
                    continue;
                }

                if (trimmed.StartsWith("Action:")) {
                    inAction = true;
                    curActionShift = "";
                    filteredActions.Clear();
                    nonShiftActions.Clear();
                    continue;
                }

                if (inAction) {
                    if (trimmed.Contains("เวรเช้า")) {
                        curActionShift = "morning";
                        continue;
                    } else if (trimmed.Contains("เวรบ่าย")) {
                        curActionShift = "afternoon";
                        continue;
                    } else if (trimmed.Contains("เวรดึก")) {
                        curActionShift = "night";
                        continue;
                    }

                    if (!string.IsNullOrEmpty(curActionShift)) {
                        if (curActionShift == shift) {
                            filteredActions.Add(line);
                        }
                    } else {
                        nonShiftActions.Add(line);
                    }
                    continue;
                }

                result.Add(line);
            }

            if (inAction) {
                result.Add("Action:" + shiftTag);
                if (filteredActions.Count > 0) {
                    result.AddRange(filteredActions);
                } else if (nonShiftActions.Count > 0) {
                    result.AddRange(nonShiftActions);
                }
            }

            return StripTrailingBackslashes(string.Join("\r\n", result.ToArray()));
        }
    }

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

    // =========================================================================
    // หน้าต่างยืนยันรหัสผ่านผู้ดูแลระบบ (Admin Password Security Dialog)
    // =========================================================================
    public class AdminPasswordDialog : Form {
        private ExpanderContext context;
        private string correctPassword;
        private string customPromptText;
        private TextBox txtPassword;
        private Label lblError;
        private Button btnOk;
        private Button btnCancel;
        private Button btnTogglePass;

        public AdminPasswordDialog(ExpanderContext ctx, string promptText = null) {
            context = ctx;
            customPromptText = promptText;
            if (ctx != null) correctPassword = ctx.AdminPassword;
            InitializeUI();
        }

        public AdminPasswordDialog(string targetPassword, string promptText = null) {
            correctPassword = targetPassword;
            customPromptText = promptText;
            InitializeUI();
        }

        private void InitializeUI() {
            try { this.Icon = Program.GetAppIcon(); } catch {}
            this.Text = "🔒 ยืนยันสิทธิ์ผู้ดูแลระบบ (Admin Security)";
            this.Size = new Size(420, 240);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Regular);

            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 52;
            pnlHeader.BackColor = Color.FromArgb(15, 23, 42);

            Label lblTitle = new Label();
            lblTitle.Text = "🔒 ความปลอดภัยของระบบ (Access Control)";
            lblTitle.ForeColor = Color.White;
            lblTitle.Font = new Font("Leelawadee UI", 10.5f, FontStyle.Bold);
            lblTitle.Location = new Point(14, 14);
            lblTitle.AutoSize = true;
            pnlHeader.Controls.Add(lblTitle);
            this.Controls.Add(pnlHeader);

            Label lblPrompt = new Label();
            lblPrompt.Text = string.IsNullOrEmpty(customPromptText) ? "กรุณากรอกรหัสผ่านเพื่อเข้าสู่การตั้งค่าโปรแกรม:" : customPromptText;
            lblPrompt.Location = new Point(20, 65);
            lblPrompt.AutoSize = true;
            lblPrompt.ForeColor = Color.FromArgb(51, 65, 85);
            this.Controls.Add(lblPrompt);

            txtPassword = new TextBox();
            txtPassword.Location = new Point(24, 92);
            txtPassword.Size = new Size(295, 32);
            txtPassword.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            txtPassword.PasswordChar = '●';
            txtPassword.TextAlign = HorizontalAlignment.Center;
            this.Controls.Add(txtPassword);

            btnTogglePass = new Button();
            btnTogglePass.Text = "👁️";
            btnTogglePass.Location = new Point(325, 92);
            btnTogglePass.Size = new Size(45, 30);
            btnTogglePass.Font = new Font("Segoe UI", 10f);
            btnTogglePass.Cursor = Cursors.Hand;
            btnTogglePass.Click += (s, e) => {
                txtPassword.PasswordChar = (txtPassword.PasswordChar == '●') ? '\0' : '●';
            };
            this.Controls.Add(btnTogglePass);

            lblError = new Label();
            lblError.Location = new Point(24, 127);
            lblError.Size = new Size(356, 20);
            lblError.ForeColor = Color.FromArgb(225, 29, 72);
            lblError.Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold);
            lblError.TextAlign = ContentAlignment.MiddleCenter;
            lblError.Visible = false;
            this.Controls.Add(lblError);

            btnOk = new Button();
            btnOk.Text = "ยืนยันรหัสผ่าน (OK)";
            btnOk.Location = new Point(155, 155);
            btnOk.Size = new Size(140, 34);
            btnOk.BackColor = Color.FromArgb(13, 148, 136);
            btnOk.ForeColor = Color.White;
            btnOk.FlatStyle = FlatStyle.Flat;
            btnOk.FlatAppearance.BorderSize = 0;
            btnOk.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnOk.Cursor = Cursors.Hand;
            btnOk.Click += (s, e) => ValidatePassword();
            this.Controls.Add(btnOk);

            btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(302, 155);
            btnCancel.Size = new Size(80, 34);
            btnCancel.BackColor = Color.FromArgb(226, 232, 240);
            btnCancel.ForeColor = Color.FromArgb(71, 85, 105);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.FlatAppearance.BorderSize = 0;
            btnCancel.Font = new Font("Leelawadee UI", 9f);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;

            this.Shown += (s, e) => {
                txtPassword.Focus();
            };
        }

        private void ValidatePassword() {
            string entered = txtPassword.Text.Trim();
            bool valid = false;
            if (context != null) {
                valid = context.VerifyAdminPassword(entered);
            } else if (!string.IsNullOrEmpty(correctPassword)) {
                valid = (entered == correctPassword || WardUserManager.HashPassword(entered).Equals(correctPassword, StringComparison.OrdinalIgnoreCase));
            }
            if (valid) {
                this.DialogResult = DialogResult.OK;
                this.Close();
            } else {
                try { System.Media.SystemSounds.Hand.Play(); } catch {}
                lblError.Text = "❌ รหัสผ่านไม่ถูกต้อง! กรุณาลองใหม่อีกครั้ง";
                lblError.Visible = true;
                txtPassword.SelectAll();
                txtPassword.Focus();
            }
        }
    }

    public class SyncSettingsForm : Form {
        private ExpanderContext context;
        private CheckBox chkEnableSupabase;
        private TextBox txtSupabaseUrl;
        private TextBox txtSupabaseKey;
        private Label lblSupabaseStatus;
        private Button btnTestSupabase;

        private TextBox txtGitHubRepo;
        private TextBox txtAdminPassword;
        private Label lblStatus;
        private Button btnTest;
        private Button btnSave;
        private Button btnClear;

        public SyncSettingsForm(ExpanderContext ctx, string currentTemplatePath, string currentBedNotesPath) {
            context = ctx;
            InitializeUI(currentTemplatePath, currentBedNotesPath);
        }

        private void InitializeUI(string currentTemplatePath, string currentBedNotesPath) {
            this.Text = "การเชื่อมต่อข้อมูลส่วนกลางของวอร์ด (Cloud & Network Sync)";
            this.Size = new System.Drawing.Size(650, 750);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(246, 247, 250);
            this.Font = new Font("Segoe UI", 10f);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            // ----------------------------------------------------
            // Section 1: Supabase Cloud Realtime Sync (Recommended)
            // ----------------------------------------------------
            GroupBox grpSupabase = new GroupBox();
            grpSupabase.Text = " ☁️ ระบบซิงค์ข้อมูลผ่าน Supabase Cloud (แนะนำที่สุด - ทั่วโลก & นอก รพ.) ";
            grpSupabase.Location = new Point(16, 12);
            grpSupabase.Size = new Size(602, 230);
            grpSupabase.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            grpSupabase.ForeColor = Color.FromArgb(13, 148, 136);

            chkEnableSupabase = new CheckBox();
            chkEnableSupabase.Text = "เปิดใช้งานระบบซิงค์ Supabase Cloud (ทำงานได้ทั้งในวอร์ดและนอก รพ.)";
            chkEnableSupabase.Location = new Point(16, 26);
            chkEnableSupabase.Size = new Size(560, 26);
            chkEnableSupabase.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            chkEnableSupabase.ForeColor = Color.FromArgb(30, 41, 59);
            chkEnableSupabase.Checked = context.GetSupabaseEnabled();
            grpSupabase.Controls.Add(chkEnableSupabase);

            Label lblSupaUrl = new Label();
            lblSupaUrl.Text = "Project URL:";
            lblSupaUrl.Location = new Point(16, 58);
            lblSupaUrl.AutoSize = true;
            lblSupaUrl.Font = new Font("Segoe UI", 9f);
            lblSupaUrl.ForeColor = Color.FromArgb(71, 85, 105);
            grpSupabase.Controls.Add(lblSupaUrl);

            txtSupabaseUrl = new TextBox();
            txtSupabaseUrl.Location = new Point(16, 80);
            txtSupabaseUrl.Size = new Size(570, 27);
            txtSupabaseUrl.Font = new Font("Segoe UI", 9.5f);
            txtSupabaseUrl.Text = context.GetSupabaseUrl();
            grpSupabase.Controls.Add(txtSupabaseUrl);

            Label lblSupaKey = new Label();
            lblSupaKey.Text = "Anon Public API Key:";
            lblSupaKey.Location = new Point(16, 114);
            lblSupaKey.AutoSize = true;
            lblSupaKey.Font = new Font("Segoe UI", 9f);
            lblSupaKey.ForeColor = Color.FromArgb(71, 85, 105);
            grpSupabase.Controls.Add(lblSupaKey);

            txtSupabaseKey = new TextBox();
            txtSupabaseKey.Location = new Point(16, 136);
            txtSupabaseKey.Size = new Size(490, 27);
            txtSupabaseKey.Font = new Font("Segoe UI", 9.5f);
            txtSupabaseKey.PasswordChar = '●';
            txtSupabaseKey.Text = context.GetSupabaseKey();
            grpSupabase.Controls.Add(txtSupabaseKey);

            Button btnToggleSupaKey = new Button();
            btnToggleSupaKey.Text = "👁️ แสดง";
            btnToggleSupaKey.Location = new Point(512, 135);
            btnToggleSupaKey.Size = new Size(74, 29);
            btnToggleSupaKey.Font = new Font("Segoe UI", 8.5f);
            btnToggleSupaKey.Cursor = Cursors.Hand;
            btnToggleSupaKey.Click += (s, e) => {
                txtSupabaseKey.PasswordChar = (txtSupabaseKey.PasswordChar == '●') ? '\0' : '●';
            };
            grpSupabase.Controls.Add(btnToggleSupaKey);

            btnTestSupabase = new Button();
            btnTestSupabase.Text = "⚡ ทดสอบการเชื่อมต่อ Cloud";
            btnTestSupabase.Location = new Point(16, 175);
            btnTestSupabase.Size = new Size(210, 36);
            btnTestSupabase.BackColor = Color.FromArgb(240, 253, 244);
            btnTestSupabase.ForeColor = Color.FromArgb(22, 101, 52);
            btnTestSupabase.FlatStyle = FlatStyle.Flat;
            btnTestSupabase.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnTestSupabase.Cursor = Cursors.Hand;
            btnTestSupabase.Click += (s, e) => {
                btnTestSupabase.Enabled = false;
                lblSupabaseStatus.Text = "กำลังทดสอบการเชื่อมต่อ...";
                lblSupabaseStatus.ForeColor = Color.FromArgb(100, 100, 100);
                string url = txtSupabaseUrl.Text.Trim();
                string key = txtSupabaseKey.Text.Trim();
                ThreadPool.QueueUserWorkItem(_ => {
                    var client = new SupabaseSyncClient(url, key);
                    bool ok = client.TestConnection();
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnTestSupabase.Enabled = true;
                            if (ok) {
                                lblSupabaseStatus.Text = "✅ เชื่อมต่อกับ Supabase Cloud สำเร็จ 100%!";
                                lblSupabaseStatus.ForeColor = Color.DarkGreen;
                            } else {
                                lblSupabaseStatus.Text = "❌ ไม่สามารถเชื่อมต่อได้ กรุณาตรวจสอบ URL/Key";
                                lblSupabaseStatus.ForeColor = Color.Red;
                            }
                        }));
                    }
                });
            };
            grpSupabase.Controls.Add(btnTestSupabase);

            lblSupabaseStatus = new Label();
            lblSupabaseStatus.Location = new Point(236, 183);
            lblSupabaseStatus.Size = new Size(350, 24);
            lblSupabaseStatus.Text = "สถานะ: พร้อมเชื่อมต่อ";
            lblSupabaseStatus.Font = new Font("Segoe UI", 9f);
            lblSupabaseStatus.ForeColor = Color.FromArgb(100, 100, 100);
            grpSupabase.Controls.Add(lblSupabaseStatus);

            this.Controls.Add(grpSupabase);

            // ----------------------------------------------------
            // Section 2: Cloud Templates & Ward Data (Supabase & GitHub)
            // ----------------------------------------------------
            GroupBox grpCloudTpl = new GroupBox();
            grpCloudTpl.Text = " ☁️ คลังเทมเพลตและข้อมูลวอร์ดบน Cloud (ยกเลิกการแชร์ผ่าน SMB LAN แล้ว 100%) ";
            grpCloudTpl.Location = new Point(16, 252);
            grpCloudTpl.Size = new Size(602, 142);
            grpCloudTpl.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            grpCloudTpl.ForeColor = Color.FromArgb(30, 64, 175);

            Label lblCloudNotice = new Label();
            lblCloudNotice.Text = "ℹ️ ระบบได้ยกเลิกการแชร์ผ่านโฟลเดอร์วงแลน (\\192.168.134.1) แล้วอย่างถาวร\nเทมเพลต 142 หัวข้อและข้อมูลเตียงจะเชื่อมต่อผ่านระบบ Supabase Cloud ปลอดภัยและรวดเร็วกว่า";
            lblCloudNotice.Location = new Point(16, 24);
            lblCloudNotice.Size = new Size(570, 38);
            lblCloudNotice.Font = new Font("Segoe UI", 9f);
            lblCloudNotice.ForeColor = Color.FromArgb(71, 85, 105);
            grpCloudTpl.Controls.Add(lblCloudNotice);

            Button btnSyncTplNow = new Button();
            btnSyncTplNow.Text = "☁️ ซิงค์คลัง 142 เทมเพลตจาก Cloud ทันที";
            btnSyncTplNow.Location = new Point(16, 66);
            btnSyncTplNow.Size = new Size(320, 36);
            btnSyncTplNow.BackColor = Color.FromArgb(238, 242, 255);
            btnSyncTplNow.ForeColor = Color.FromArgb(67, 56, 202);
            btnSyncTplNow.FlatStyle = FlatStyle.Flat;
            btnSyncTplNow.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnSyncTplNow.Cursor = Cursors.Hand;
            btnSyncTplNow.Click += (s, e) => {
                btnSyncTplNow.Enabled = false;
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = context.SyncTemplatesFromCloudDirect(true);
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnSyncTplNow.Enabled = true;
                        }));
                    }
                });
            };
            grpCloudTpl.Controls.Add(btnSyncTplNow);

            Button btnUploadTplNow = new Button();
            btnUploadTplNow.Text = "⬆️ อัปโหลดขึ้น Cloud (Row 102)";
            btnUploadTplNow.Location = new Point(346, 66);
            btnUploadTplNow.Size = new Size(240, 36);
            btnUploadTplNow.BackColor = Color.FromArgb(240, 253, 244);
            btnUploadTplNow.ForeColor = Color.FromArgb(22, 101, 52);
            btnUploadTplNow.FlatStyle = FlatStyle.Flat;
            btnUploadTplNow.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnUploadTplNow.Cursor = Cursors.Hand;
            btnUploadTplNow.Click += (s, e) => {
                btnUploadTplNow.Enabled = false;
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = context.UploadTemplatesToCloud(true);
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            btnUploadTplNow.Enabled = true;
                        }));
                    }
                });
            };
            grpCloudTpl.Controls.Add(btnUploadTplNow);

            Label lblTplCount = new Label();
            lblTplCount.Text = "📊 สถานะปัจจุบันในเครื่องนี้: " + context.GetTemplates().Count + " เทมเพลต (24 หมวด: ฟื้นฟูสภาพ, ล้างไต, วิกฤต, มะเร็งกระดูก)";
            lblTplCount.Location = new Point(16, 110);
            lblTplCount.Size = new Size(570, 22);
            lblTplCount.Font = new Font("Segoe UI", 8.5f, FontStyle.Italic);
            lblTplCount.ForeColor = Color.FromArgb(100, 116, 139);
            grpCloudTpl.Controls.Add(lblTplCount);

            this.Controls.Add(grpCloudTpl);

            // 3. GitHub Auto-Update Repository
            Label lblGit = new Label();
            lblGit.Text = "3. ที่อยู่ GitHub Repository สำหรับตรวจอัปเดตอัตโนมัติ:";
            lblGit.Location = new Point(16, 408);
            lblGit.AutoSize = true;
            lblGit.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            this.Controls.Add(lblGit);

            txtGitHubRepo = new TextBox();
            txtGitHubRepo.Location = new Point(18, 433);
            txtGitHubRepo.Size = new Size(375, 29);
            txtGitHubRepo.Font = new Font("Segoe UI", 9.5f);
            txtGitHubRepo.Text = context.GetGitHubRepo();
            this.Controls.Add(txtGitHubRepo);

            Button btnCheckNow = new Button();
            btnCheckNow.Text = "🚀 ตรวจสอบอัปเดตเดี๋ยวนี้";
            btnCheckNow.Location = new Point(405, 431);
            btnCheckNow.Size = new Size(210, 32);
            btnCheckNow.BackColor = Color.FromArgb(224, 231, 255);
            btnCheckNow.ForeColor = Color.FromArgb(67, 56, 202);
            btnCheckNow.FlatStyle = FlatStyle.Flat;
            btnCheckNow.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnCheckNow.Cursor = Cursors.Hand;
            btnCheckNow.Click += (s, e) => {
                AppUpdater.CheckForUpdatesAsync(txtGitHubRepo.Text.Trim(), true, this, context.GetGitHubToken());
            };
            this.Controls.Add(btnCheckNow);

            // 4. Admin Security Password
            Label lblAdminPass = new Label();
            lblAdminPass.Text = "4. 🔒 ตั้งรหัสผ่าน Admin ใหม่ (เว้นว่างไว้หากไม่เปลี่ยน):";
            lblAdminPass.Location = new Point(16, 472);
            lblAdminPass.AutoSize = true;
            lblAdminPass.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblAdminPass.ForeColor = Color.FromArgb(15, 118, 110);
            this.Controls.Add(lblAdminPass);

            txtAdminPassword = new TextBox();
            txtAdminPassword.Location = new Point(18, 497);
            txtAdminPassword.Size = new Size(200, 29);
            txtAdminPassword.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            txtAdminPassword.PasswordChar = '●';
            txtAdminPassword.Text = "";
            this.Controls.Add(txtAdminPassword);

            Button btnTogglePass = new Button();
            btnTogglePass.Text = "👁️ แสดง";
            btnTogglePass.Location = new Point(225, 496);
            btnTogglePass.Size = new Size(80, 30);
            btnTogglePass.Font = new Font("Segoe UI", 8.5f);
            btnTogglePass.Cursor = Cursors.Hand;
            btnTogglePass.Click += (s, e) => {
                txtAdminPassword.PasswordChar = (txtAdminPassword.PasswordChar == '●') ? '\0' : '●';
            };
            this.Controls.Add(btnTogglePass);

            // 5. Idle Session Timeout
            Label lblTimeout = new Label();
            lblTimeout.Text = "5. ⏱️ พักหน้าจออัตโนมัติ (Idle Timeout):";
            lblTimeout.Location = new Point(330, 472);
            lblTimeout.AutoSize = true;
            lblTimeout.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTimeout.ForeColor = Color.FromArgb(15, 118, 110);
            this.Controls.Add(lblTimeout);

            ComboBox cboIdleTimeout = new ComboBox();
            cboIdleTimeout.Location = new Point(330, 497);
            cboIdleTimeout.Size = new Size(285, 29);
            cboIdleTimeout.Font = new Font("Segoe UI", 9.5f);
            cboIdleTimeout.DropDownStyle = ComboBoxStyle.DropDownList;
            cboIdleTimeout.Items.Add("5 นาที");
            cboIdleTimeout.Items.Add("10 นาที");
            cboIdleTimeout.Items.Add("15 นาที (แนะนำ)");
            cboIdleTimeout.Items.Add("30 นาที");
            cboIdleTimeout.Items.Add("60 นาที (1 ชั่วโมง)");
            cboIdleTimeout.Items.Add("ปิดการใช้งาน (ไม่ตัดเซสชัน)");

            int curTo = context.IdleTimeoutMinutes;
            int customTimeoutVal = curTo;
            if (curTo == 5) cboIdleTimeout.SelectedIndex = 0;
            else if (curTo == 10) cboIdleTimeout.SelectedIndex = 1;
            else if (curTo == 15) cboIdleTimeout.SelectedIndex = 2;
            else if (curTo == 30) cboIdleTimeout.SelectedIndex = 3;
            else if (curTo == 60) cboIdleTimeout.SelectedIndex = 4;
            else if (curTo == 0) cboIdleTimeout.SelectedIndex = 5;
            else {
                cboIdleTimeout.Items.Add(curTo + " นาที");
                cboIdleTimeout.SelectedIndex = cboIdleTimeout.Items.Count - 1;
            }
            this.Controls.Add(cboIdleTimeout);

            // 6. Ward Bed Count
            Label lblTotalBeds = new Label();
            lblTotalBeds.Text = "6. 🛏️ จำนวนเตียงผู้ป่วยในวอร์ด (Ward Beds 1 - 60):";
            lblTotalBeds.Location = new Point(16, 535);
            lblTotalBeds.AutoSize = true;
            lblTotalBeds.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblTotalBeds.ForeColor = Color.FromArgb(15, 118, 110);
            this.Controls.Add(lblTotalBeds);

            NumericUpDown numTotalBeds = new NumericUpDown();
            numTotalBeds.Location = new Point(18, 560);
            numTotalBeds.Size = new Size(110, 29);
            numTotalBeds.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            numTotalBeds.Minimum = 1;
            numTotalBeds.Maximum = 60;
            numTotalBeds.Value = (context.TotalBeds >= 1 && context.TotalBeds <= 60) ? context.TotalBeds : 30;
            this.Controls.Add(numTotalBeds);

            Label lblTotalBedsHint = new Label();
            lblTotalBedsHint.Text = "ปรับเพิ่ม/ลดเตียงตามความจุจริงของวอร์ด (ค่าเริ่มต้นคือ 30 เตียง รองรับสูงสุด 60 เตียง)";
            lblTotalBedsHint.Location = new Point(138, 562);
            lblTotalBedsHint.Size = new Size(475, 26);
            lblTotalBedsHint.Font = new Font("Segoe UI", 8.5f, FontStyle.Italic);
            lblTotalBedsHint.ForeColor = Color.FromArgb(100, 116, 139);
            this.Controls.Add(lblTotalBedsHint);

            lblStatus = new Label();
            lblStatus.Location = new Point(18, 595);
            lblStatus.Size = new Size(600, 36);
            lblStatus.Text = context.GetSupabaseEnabled() 
                ? "สถานะ Cloud: ระบบเชื่อมต่อ Supabase Cloud เรียบร้อยแล้ว (ออนไลน์ 24 ชม.)" 
                : "สถานะ Cloud: ยังไม่ได้เปิดใช้งาน Cloud (โหมดข้อมูลในเครื่อง)";
            lblStatus.ForeColor = Color.FromArgb(100, 100, 100);
            this.Controls.Add(lblStatus);

            btnTest = new Button();
            btnTest.Text = "🔍 ทดสอบเชื่อมต่อ Cloud";
            btnTest.Location = new System.Drawing.Point(18, 640);
            btnTest.Size = new Size(180, 40);
            btnTest.Font = new Font("Segoe UI", 9.5f);
            btnTest.Click += (s, e) => {
                if (!chkEnableSupabase.Checked) {
                    lblStatus.Text = "⚠️ ระบบทำงานในโหมดข้อมูลในเครื่อง (ไม่ได้เปิดใช้งาน Supabase Cloud)";
                    lblStatus.ForeColor = Color.FromArgb(200, 100, 0);
                    return;
                }
                btnTest.Enabled = false;
                lblStatus.Text = "⏳ กำลังทดสอบการเชื่อมต่อ Supabase Cloud จริง...";
                lblStatus.ForeColor = Color.FromArgb(100, 100, 100);
                string testUrl = txtSupabaseUrl.Text.Trim();
                string testKey = txtSupabaseKey.Text.Trim();
                int testBeds = (int)numTotalBeds.Value;
                ThreadPool.QueueUserWorkItem(_ => {
                    bool ok = false;
                    try {
                        var client = new SupabaseSyncClient(testUrl, testKey, testBeds);
                        ok = client.TestConnection();
                    } catch {}
                    if (this.IsHandleCreated && !this.IsDisposed) {
                        this.BeginInvoke(new Action(() => {
                            if (this.IsDisposed) return;
                            btnTest.Enabled = true;
                            if (ok) {
                                lblStatus.Text = "✅ เชื่อมต่อ Supabase Cloud สำเร็จ! ข้อมูลเตียงและเทมเพลตพร้อมซิงค์";
                                lblStatus.ForeColor = Color.DarkGreen;
                            } else {
                                lblStatus.Text = "❌ ไม่สามารถเชื่อมต่อ Supabase Cloud ได้ กรุณาตรวจสอบ URL / API Key หรืออินเทอร์เน็ต";
                                lblStatus.ForeColor = Color.Red;
                            }
                        }));
                    }
                });
            };
            this.Controls.Add(btnTest);

            btnSave = new Button();
            btnSave.Text = "💾 บันทึกการตั้งค่าทั้งหมด";
            btnSave.Location = new System.Drawing.Point(210, 640);
            btnSave.Size = new Size(220, 40);
            btnSave.BackColor = Color.FromArgb(13, 148, 136);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnSave.Click += (s, e) => {
                if (!string.IsNullOrEmpty(txtAdminPassword.Text.Trim())) {
                    context.AdminPassword = txtAdminPassword.Text.Trim();
                }
                int selectedTo = 15;
                if (cboIdleTimeout.SelectedIndex == 0) selectedTo = 5;
                else if (cboIdleTimeout.SelectedIndex == 1) selectedTo = 10;
                else if (cboIdleTimeout.SelectedIndex == 2) selectedTo = 15;
                else if (cboIdleTimeout.SelectedIndex == 3) selectedTo = 30;
                else if (cboIdleTimeout.SelectedIndex == 4) selectedTo = 60;
                else if (cboIdleTimeout.SelectedIndex == 5) selectedTo = 0;
                else if (cboIdleTimeout.SelectedIndex == 6) selectedTo = customTimeoutVal;
                context.IdleTimeoutMinutes = selectedTo;

                context.SaveSettings("", "");
                context.SetGitHubRepo(txtGitHubRepo.Text.Trim());
                // 1. Update Supabase config FIRST (preserves TotalBeds & updates UserManager client)
                context.SetSupabaseConfig(txtSupabaseUrl.Text.Trim(), txtSupabaseKey.Text.Trim(), chkEnableSupabase.Checked);

                // 2. Apply & Cloud-sync Ward Bed Count change (Row 101 + immediate pull for new beds)
                int newBeds = (int)numTotalBeds.Value;
                if (newBeds >= 1 && newBeds <= 60 && newBeds != context.TotalBeds) {
                    if (context.UserManager != null) {
                        context.UserManager.LoadCatalog(false); // pull latest users without reverting newBeds
                    }
                    context.TotalBeds = newBeds;
                    if (context.BedNotesFormInstance != null && !context.BedNotesFormInstance.IsDisposed) {
                        context.BedNotesFormInstance.ReloadBedButtons();
                    }
                    if (context.UserManager != null) {
                        context.UserManager.SaveCatalogInternal(); // push ward_config.total_beds to Row 101
                    }
                    if (context.BedNotesManager != null) {
                        context.BedNotesManager.TriggerCloudPollAsync(); // pull any existing cloud data for new beds
                    }
                }

                MessageBox.Show("บันทึกการตั้งค่าเรียบร้อยแล้ว! ระบบความปลอดภัย จำนวนเตียง และ Cloud พร้อมทำงานทันที", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.Close();
            };
            this.Controls.Add(btnSave);

            btnClear = new Button();
            btnClear.Text = "ใช้ในเครื่องนี้เท่านั้น";
            btnClear.Location = new System.Drawing.Point(442, 640);
            btnClear.Size = new Size(175, 40);
            btnClear.Font = new Font("Segoe UI", 9.5f);
            btnClear.Click += (s, e) => {
                chkEnableSupabase.Checked = false;
                context.SaveSettings("", "");
                context.SetSupabaseConfig("", "", false);
                MessageBox.Show("ยกเลิกการเชื่อมต่อ Cloud แล้ว ระบบจะกลับมาใช้ข้อมูลเฉพาะในเครื่องนี้", "สำเร็จ", MessageBoxButtons.OK, MessageBoxIcon.Information);
                this.Close();
            };
            this.Controls.Add(btnClear);
        }
    }

    // =========================================================================
    // ประวัติเตียงย้อนหลัง (Bed History Viewer & Recovery)
    // =========================================================================
    public class BedHistoryViewerForm : Form {
        private ExpanderContext context;
        private BedNotesManager manager;
        private int currentBed = 1;
        private ComboBox cmbBed;
        private ListBox lstSnapshots;
        private TextBox txtPreview;
        private Label lblDetails;
        private Label lblStatus;
        private CheckBox chkDeletedOnly;
        private Button btnRestore;
        private Button btnAppendRestore;
        private Button btnCopy;
        private Button btnClose;
        private List<BedHistoryItem> allSnapshots = new List<BedHistoryItem>();
        private List<BedHistoryItem> currentList = new List<BedHistoryItem>();

        public BedHistoryViewerForm(ExpanderContext ctx, BedNotesManager mgr) {
            context = ctx;
            manager = mgr;
            InitializeUI();
        }

        private void InitializeUI() {
            this.Text = "📜 ประวัติข้อมูลเตียงย้อนหลังและการกู้คืน (Bed History & Recovery)";
            this.Size = new Size(940, 620);
            this.MinimumSize = new Size(780, 500);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = new Font("Segoe UI", 9.5f);
            this.BackColor = Color.FromArgb(248, 250, 252);

            try { this.Icon = Program.GetAppIcon(); } catch {}

            // Top Panel
            Panel pnlTop = new Panel();
            pnlTop.Dock = DockStyle.Top;
            pnlTop.Height = 56;
            pnlTop.BackColor = Color.FromArgb(15, 118, 110); // Teal dark

            Label lblTitle = new Label();
            lblTitle.Text = "📜 ประวัติข้อมูลผู้ป่วยย้อนหลัง (ป้องกันข้อมูลสูญหาย 100%)";
            lblTitle.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(14, 8);
            lblTitle.AutoSize = true;
            pnlTop.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "เลือกเตียงเพื่อดูเวอร์ชันที่เคยบันทึกไว้ หรือกู้คืนข้อมูลที่เผลอล้าง/ลบผิดกลับมาได้ทันที";
            lblSub.Font = new Font("Segoe UI", 8.5f);
            lblSub.ForeColor = Color.FromArgb(204, 251, 241);
            lblSub.Location = new Point(16, 31);
            lblSub.AutoSize = true;
            pnlTop.Controls.Add(lblSub);

            Label lblBedSelect = new Label();
            lblBedSelect.Text = "เลือกเตียง:";
            lblBedSelect.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblBedSelect.ForeColor = Color.White;
            lblBedSelect.Location = new Point(560, 16);
            lblBedSelect.AutoSize = true;
            lblBedSelect.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            pnlTop.Controls.Add(lblBedSelect);

            cmbBed = new ComboBox();
            cmbBed.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBed.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= maxBeds; i++) {
                cmbBed.Items.Add(string.Format("เตียง {0}", i));
            }
            cmbBed.Location = new Point(635, 13);
            cmbBed.Size = new Size(110, 28);
            cmbBed.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            cmbBed.SelectedIndexChanged += (s, e) => {
                LoadHistoryForBed(cmbBed.SelectedIndex + 1);
            };
            pnlTop.Controls.Add(cmbBed);

            Button btnRefresh = new Button();
            btnRefresh.Text = "🔄 โหลดใหม่";
            btnRefresh.Size = new Size(85, 30);
            btnRefresh.Location = new Point(755, 12);
            btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRefresh.BackColor = Color.FromArgb(204, 251, 241);
            btnRefresh.ForeColor = Color.FromArgb(15, 118, 110);
            btnRefresh.FlatStyle = FlatStyle.Flat;
            btnRefresh.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnRefresh.Click += (s, e) => LoadHistoryForBed(currentBed);
            pnlTop.Controls.Add(btnRefresh);

            this.Controls.Add(pnlTop);

            // Bottom Status + Action Panel
            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 76;
            pnlBottom.BackColor = Color.FromArgb(241, 245, 249);
            pnlBottom.Padding = new Padding(12, 6, 12, 8);

            lblStatus = new Label();
            lblStatus.Text = "พร้อมใช้งาน";
            lblStatus.Font = new Font("Segoe UI", 8.75f);
            lblStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblStatus.Location = new Point(14, 5);
            lblStatus.Size = new Size(890, 20);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            lblStatus.AutoEllipsis = true;
            pnlBottom.Controls.Add(lblStatus);

            btnRestore = new Button();
            btnRestore.Text = "📥 กู้คืนแทนที่ทั้งเตียง";
            btnRestore.Size = new Size(175, 36);
            btnRestore.BackColor = Color.FromArgb(13, 148, 136);
            btnRestore.ForeColor = Color.White;
            btnRestore.FlatStyle = FlatStyle.Flat;
            btnRestore.FlatAppearance.BorderSize = 0;
            btnRestore.Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
            btnRestore.Cursor = Cursors.Hand;
            btnRestore.Click += (s, e) => RestoreSelectedSnapshot(false);
            pnlBottom.Controls.Add(btnRestore);

            btnAppendRestore = new Button();
            btnAppendRestore.Text = "➕ นำมาต่อท้ายเตียงปัจจุบัน";
            btnAppendRestore.Size = new Size(190, 36);
            btnAppendRestore.BackColor = Color.FromArgb(37, 99, 235);
            btnAppendRestore.ForeColor = Color.White;
            btnAppendRestore.FlatStyle = FlatStyle.Flat;
            btnAppendRestore.FlatAppearance.BorderSize = 0;
            btnAppendRestore.Font = new Font("Segoe UI", 9.25f, FontStyle.Bold);
            btnAppendRestore.Cursor = Cursors.Hand;
            btnAppendRestore.Click += (s, e) => RestoreSelectedSnapshot(true);
            pnlBottom.Controls.Add(btnAppendRestore);

            btnCopy = new Button();
            btnCopy.Text = "📋 คัดลอกข้อความ";
            btnCopy.Size = new Size(135, 36);
            btnCopy.BackColor = Color.FromArgb(226, 232, 240);
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.Font = new Font("Segoe UI", 9f);
            btnCopy.Cursor = Cursors.Hand;
            btnCopy.Click += (s, e) => CopySelectedSnapshot();
            pnlBottom.Controls.Add(btnCopy);

            btnClose = new Button();
            btnClose.Text = "ปิด (Esc)";
            btnClose.Size = new Size(88, 36);
            btnClose.BackColor = Color.FromArgb(226, 232, 240);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.Font = new Font("Segoe UI", 9f);
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Close();
            pnlBottom.Controls.Add(btnClose);

            Action layoutBottomButtons = () => {
                int rx = pnlBottom.ClientSize.Width - 12;
                btnClose.Location = new Point(rx - btnClose.Width, 30);
                rx -= (btnClose.Width + 8);
                btnCopy.Location = new Point(rx - btnCopy.Width, 30);
                rx -= (btnCopy.Width + 8);
                btnAppendRestore.Location = new Point(rx - btnAppendRestore.Width, 30);
                rx -= (btnAppendRestore.Width + 8);
                btnRestore.Location = new Point(Math.Max(12, rx - btnRestore.Width), 30);
            };
            pnlBottom.Resize += (s, e) => layoutBottomButtons();
            layoutBottomButtons();

            this.Controls.Add(pnlBottom);

            // Split Center
            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Vertical;
            split.Panel1MinSize = 100;
            split.Panel2MinSize = 120;

            // Panel 1: List of snapshots
            Panel pnlListHeader = new Panel();
            pnlListHeader.Dock = DockStyle.Top;
            pnlListHeader.Height = 56;
            pnlListHeader.BackColor = Color.FromArgb(226, 232, 240);

            Label lblListHeader = new Label();
            lblListHeader.Text = "🕒 ประวัติและเวอร์ชันย้อนหลัง (ใหม่สุดอยู่บน):";
            lblListHeader.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblListHeader.ForeColor = Color.FromArgb(30, 41, 59);
            lblListHeader.Location = new Point(8, 6);
            lblListHeader.AutoSize = true;
            pnlListHeader.Controls.Add(lblListHeader);

            chkDeletedOnly = new CheckBox();
            chkDeletedOnly.Text = "🗑️ เฉพาะรายการที่ถูกลบ / ล้าง / ก่อนแทรก";
            chkDeletedOnly.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
            chkDeletedOnly.ForeColor = Color.FromArgb(185, 28, 28);
            chkDeletedOnly.Location = new Point(8, 28);
            chkDeletedOnly.AutoSize = true;
            chkDeletedOnly.CheckedChanged += (s, e) => ApplyHistoryFilter();
            pnlListHeader.Controls.Add(chkDeletedOnly);

            lstSnapshots = new ListBox();
            lstSnapshots.Dock = DockStyle.Fill;
            lstSnapshots.Font = new Font("Segoe UI", 9f);
            lstSnapshots.ItemHeight = 22;
            lstSnapshots.SelectedIndexChanged += (s, e) => ShowSelectedSnapshot();

            split.Panel1.Controls.Add(lstSnapshots);
            split.Panel1.Controls.Add(pnlListHeader);

            // Panel 2: Preview
            Panel pnlPreviewHeader = new Panel();
            pnlPreviewHeader.Dock = DockStyle.Top;
            pnlPreviewHeader.Height = 44;
            pnlPreviewHeader.BackColor = Color.FromArgb(241, 245, 249);
            pnlPreviewHeader.Padding = new Padding(8, 6, 8, 4);

            lblDetails = new Label();
            lblDetails.Text = "คลิกเลือกรายการทางซ้ายเพื่อดูเนื้อหาข้อความ";
            lblDetails.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblDetails.ForeColor = Color.FromArgb(15, 23, 42);
            lblDetails.Dock = DockStyle.Fill;
            pnlPreviewHeader.Controls.Add(lblDetails);

            txtPreview = new TextBox();
            txtPreview.Dock = DockStyle.Fill;
            txtPreview.Multiline = true;
            txtPreview.ScrollBars = ScrollBars.Vertical;
            txtPreview.ReadOnly = true;
            txtPreview.BackColor = Color.White;
            txtPreview.ForeColor = Color.FromArgb(15, 23, 42);
            txtPreview.Font = new Font("Segoe UI", 10.5f);

            split.Panel2.Controls.Add(txtPreview);
            split.Panel2.Controls.Add(pnlPreviewHeader);

            this.Controls.Add(split);

            Action setSafePaletteSplit = () => {
                if (split == null) return;
                try {
                    int h = split.ClientSize.Height;
                    if (h > 180) {
                        int dist = 270;
                        int max = h - split.Panel2MinSize - 5;
                        int min = split.Panel1MinSize + 5;
                        if (max > min) {
                            if (dist > max) dist = max;
                            if (dist < min) dist = min;
                            split.SplitterDistance = dist;
                        }
                    }
                } catch {}
            };
            this.Shown += (s, e) => setSafePaletteSplit();
            this.Resize += (s, e) => setSafePaletteSplit();
            setSafePaletteSplit();
            split.BringToFront();

            Action setSafeSplit = () => {
                if (split == null) return;
                try {
                    int w = split.ClientSize.Width;
                    if (w > 260) {
                        int dist = 320;
                        int max = w - split.Panel2MinSize - 5;
                        int min = split.Panel1MinSize + 5;
                        if (max > min) {
                            if (dist > max) dist = max;
                            if (dist < min) dist = min;
                            split.SplitterDistance = dist;
                        }
                    }
                } catch {}
            };

            this.Shown += (s, e) => setSafeSplit();
            this.Resize += (s, e) => setSafeSplit();
            setSafeSplit();

            this.KeyPreview = true;
            this.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Escape) this.Close();
            };
        }

        public void ShowAndFocus(int bedNum = 1) {
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            if (cmbBed != null && cmbBed.Items.Count != maxBeds) {
                cmbBed.Items.Clear();
                for (int i = 1; i <= maxBeds; i++) {
                    cmbBed.Items.Add(string.Format("เตียง {0}", i));
                }
            }
            if (bedNum < 1 || bedNum > maxBeds) bedNum = 1;
            currentBed = bedNum;
            if (cmbBed != null && currentBed - 1 < cmbBed.Items.Count) {
                cmbBed.SelectedIndex = currentBed - 1;
            }
            LoadHistoryForBed(currentBed);
            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
        }

        private void LoadHistoryForBed(int bedNum) {
            currentBed = bedNum;
            lblDetails.Text = string.Format("ประวัติของ เตียง {0}:", currentBed);
            if (manager == null) return;
            allSnapshots = manager.GetBedHistory(bedNum);
            ApplyHistoryFilter();
        }

        private void ApplyHistoryFilter() {
            lstSnapshots.Items.Clear();
            txtPreview.Text = "";
            bool onlyDeleted = (chkDeletedOnly != null && chkDeletedOnly.Checked);
            currentList = new List<BedHistoryItem>();
            foreach (var item in allSnapshots) {
                if (!onlyDeleted) {
                    currentList.Add(item);
                } else {
                    string r = item.Reason ?? "";
                    if (r.Contains("ลบ") || r.Contains("ล้าง") || r.Contains("Clear") || r.Contains("ก่อน") || r.Contains("สำรอง") || r.Contains("ย้าย") || r.Contains("สลับ")) {
                        currentList.Add(item);
                    }
                }
            }

            if (currentList.Count == 0) {
                lstSnapshots.Items.Add(onlyDeleted ? "(ไม่พบรายการที่ถูกลบ/ล้างของเตียงนี้)" : "(ยังไม่มีประวัติย้อนหลังของเตียงนี้)");
                lblStatus.Text = string.Format("เตียง {0}: ไม่พบประวัติสำรอง (ระบบจะสำรองอัตโนมัติทันทีเมื่อมีการลบข้อความ ล้างเตียง หรือแทรกข้อมูล)", currentBed);
                lblStatus.ForeColor = Color.FromArgb(100, 116, 139);
                btnRestore.Enabled = false;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = false;
                btnCopy.Enabled = false;
            } else {
                foreach (BedHistoryItem item in currentList) {
                    lstSnapshots.Items.Add(item.DisplayText);
                }
                lstSnapshots.SelectedIndex = 0;
                lblStatus.Text = string.Format("เตียง {0}: พบประวัติย้อนหลัง {1} รายการ (ทั้งหมด {2} รายการ)", currentBed, currentList.Count, allSnapshots.Count);
                lblStatus.ForeColor = Color.FromArgb(15, 118, 110);
                btnRestore.Enabled = true;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = true;
                btnCopy.Enabled = true;
            }
        }

        private void ShowSelectedSnapshot() {
            int idx = lstSnapshots.SelectedIndex;
            if (idx >= 0 && idx < currentList.Count) {
                BedHistoryItem item = currentList[idx];
                txtPreview.Text = item.Content;
                lblDetails.Text = string.Format("📌 บันทึกเมื่อ: {0:dd/MM/yyyy HH:mm:ss} | สาเหตุ: {1} | ขนาด: {2} ตัวอักษร", 
                    item.Timestamp, item.Reason, item.CharCount);
                btnRestore.Enabled = true;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = true;
                btnCopy.Enabled = true;
            } else {
                txtPreview.Text = "";
                btnRestore.Enabled = false;
                if (btnAppendRestore != null) btnAppendRestore.Enabled = false;
                btnCopy.Enabled = false;
            }
        }

        private void RestoreSelectedSnapshot(bool appendMode) {
            int idx = lstSnapshots.SelectedIndex;
            if (idx < 0 || idx >= currentList.Count) return;

            BedHistoryItem item = currentList[idx];
            string promptMsg = appendMode
                ? string.Format("ต้องการนำข้อมูลเวอร์ชัน '{0}'\nไปต่อท้ายข้อมูลปัจจุบันของ 'เตียง {1}' หรือไม่?\n\n(ข้อมูลปัจจุบันจะยังคงอยู่ครบทั้งหมด)",
                    item.Timestamp.ToString("dd/MM/yyyy HH:mm:ss"), currentBed)
                : string.Format("ต้องการกู้คืนข้อมูลเวอร์ชัน '{0}'\nกลับมาแทนที่ข้อมูลปัจจุบันของ 'เตียง {1}' หรือไม่?\n\n(ข้อมูลปัจจุบันจะถูกบันทึกสำรองไว้ในประวัติก่อนกู้คืน เพื่อป้องกันข้อมูลสูญหาย)",
                    item.Timestamp.ToString("dd/MM/yyyy HH:mm:ss"), currentBed);

            DialogResult dr = MessageBox.Show(
                promptMsg,
                appendMode ? "ยืนยันการนำประวัติมาต่อท้ายเตียง" : "ยืนยันการกู้คืนข้อมูล",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (dr == DialogResult.Yes) {
                string currentNote = manager.GetBedNote(currentBed);
                if (!string.IsNullOrEmpty(currentNote)) {
                    manager.SaveHistorySnapshot(currentBed, appendMode ? "ก่อนนำข้อมูลประวัติมาต่อท้าย" : "ก่อนกู้คืนข้อมูลย้อนหลัง", currentNote);
                }

                string finalContent = appendMode && !string.IsNullOrWhiteSpace(currentNote)
                    ? currentNote.TrimEnd() + "\r\n\r\n" + item.Content
                    : item.Content;

                manager.SaveBedNote(currentBed, finalContent);
                context.RefreshBedNotesView(currentBed);
                context.ShowNotification(appendMode
                    ? string.Format("นำข้อมูลประวัติมาต่อท้ายเตียง {0} เรียบร้อยแล้ว", currentBed)
                    : string.Format("กู้คืนข้อมูลเตียง {0} สำเร็จเรียบร้อยแล้ว", currentBed));
                LoadHistoryForBed(currentBed);
            }
        }

        private void CopySelectedSnapshot() {
            int idx = lstSnapshots.SelectedIndex;
            if (idx < 0 || idx >= currentList.Count) return;

            BedHistoryItem item = currentList[idx];
            try {
                Clipboard.SetDataObject(item.Content, true, 5, 50);
                context.ShowNotification(string.Format("คัดลอกข้อมูลประวัติเตียง {0} เรียบร้อยแล้ว", currentBed));
            } catch (Exception ex) {
                MessageBox.Show("ไม่สามารถคัดลอกได้: " + ex.Message);
            }
        }
    }

    // =========================================================================
    // ระบบตัวเตือนเวลาทำหัตถการรายเตียง (Ward Care & Task Reminders)
    // =========================================================================
    public class WardReminderItem {
        public string Id { get; set; }
        public int BedNum { get; set; }
        public string Title { get; set; }
        public DateTime DueTime { get; set; }
        public DateTime CreatedTime { get; set; }
        public bool IsCompleted { get; set; }
        public bool HasAlerted { get; set; }

        public WardReminderItem() {
            Id = Guid.NewGuid().ToString("N");
            CreatedTime = DateTime.Now;
            DueTime = DateTime.Now.AddMinutes(30);
            IsCompleted = false;
            HasAlerted = false;
        }

        public string BedText {
            get {
                return BedNum > 0 ? string.Format("เตียง {0:D2}", BedNum) : "ทั่วไป";
            }
        }

        public string RemainingText {
            get {
                if (IsCompleted) return "เสร็จสิ้นแล้ว";
                TimeSpan diff = DueTime - DateTime.Now;
                if (diff.TotalSeconds <= 0) {
                    int overMin = (int)Math.Abs(diff.TotalMinutes);
                    return overMin == 0 ? "🚨 ถึงเวลาแล้ว!" : string.Format("⚠️ เลยเวลา {0} นาที", overMin);
                }
                if (diff.TotalHours >= 1) {
                    return string.Format("⏳ อีก {0} ชม. {1} นาที", (int)diff.TotalHours, diff.Minutes);
                }
                int min = (int)Math.Ceiling(diff.TotalMinutes);
                if (min <= 1) return "⏳ อีกไม่ถึง 1 นาที";
                return string.Format("⏳ อีก {0} นาที", min);
            }
        }

        public bool IsDue {
            get {
                return !IsCompleted && DateTime.Now >= DueTime;
            }
        }
    }

    public class WardReminderManager : IDisposable {
        private string filePath;
        private List<WardReminderItem> reminders = new List<WardReminderItem>();
        private object syncLock = new object();
        private System.Windows.Forms.Timer checkTimer;
        public event Action<WardReminderItem> OnReminderDue;
        public event Action OnRemindersChanged;

        public WardReminderManager(string baseDir, string localBedNotesDir) {
            filePath = Path.Combine(baseDir, "ward_reminders.txt");
            Load();

            checkTimer = new System.Windows.Forms.Timer();
            checkTimer.Interval = 4000;
            checkTimer.Tick += (s, e) => CheckDueItems();
            checkTimer.Start();
        }

        public void Dispose() {
            if (checkTimer != null) {
                try {
                    checkTimer.Stop();
                    checkTimer.Dispose();
                } catch {}
                checkTimer = null;
            }
        }

        public void Load() {
            lock (syncLock) {
                reminders.Clear();
                if (File.Exists(filePath)) {
                    try {
                        string[] lines = File.ReadAllLines(filePath, Encoding.UTF8);
                        foreach (string line in lines) {
                            string t = line.Trim();
                            if (string.IsNullOrEmpty(t) || t.StartsWith("#")) continue;
                            string[] parts = t.Split(new char[] { '|' }, 6);
                            if (parts.Length >= 6) {
                                WardReminderItem item = new WardReminderItem();
                                item.Id = parts[0];
                                int b; if (int.TryParse(parts[1], out b)) item.BedNum = b;
                                DateTime dt;
                                if (DateTime.TryParse(parts[2], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out dt)) {
                                    item.DueTime = dt;
                                }
                                item.IsCompleted = (parts[3] == "1" || parts[3].ToLower() == "true");
                                item.HasAlerted = (parts[4] == "1" || parts[4].ToLower() == "true");
                                item.Title = parts[5];
                                reminders.Add(item);
                            }
                        }
                    } catch {}
                }
            }
        }

        public void Save() {
            lock (syncLock) {
                try {
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("# Ward Reminders: Id|BedNum|DueTime|IsCompleted|HasAlerted|Title");
                    foreach (WardReminderItem item in reminders) {
                        sb.AppendLine(string.Format("{0}|{1}|{2}|{3}|{4}|{5}",
                            item.Id,
                            item.BedNum,
                            item.DueTime.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture),
                            item.IsCompleted ? "1" : "0",
                            item.HasAlerted ? "1" : "0",
                            (item.Title ?? "").Replace("\r", " ").Replace("\n", " ").Replace("|", "/")));
                    }
                    File.WriteAllText(filePath, sb.ToString(), Encoding.UTF8);
                } catch {}
            }
        }

        public List<WardReminderItem> GetActive() {
            lock (syncLock) {
                List<WardReminderItem> list = new List<WardReminderItem>();
                foreach (WardReminderItem it in reminders) {
                    if (!it.IsCompleted) list.Add(it);
                }
                list.Sort((a, b) => a.DueTime.CompareTo(b.DueTime));
                return list;
            }
        }

        public List<WardReminderItem> GetAll() {
            lock (syncLock) {
                List<WardReminderItem> list = new List<WardReminderItem>(reminders);
                list.Sort((a, b) => {
                    if (a.IsCompleted != b.IsCompleted) return a.IsCompleted.CompareTo(b.IsCompleted);
                    return a.DueTime.CompareTo(b.DueTime);
                });
                return list;
            }
        }

        public void MoveOrSwapBedReminders(int fromBed, int toBed, bool isSwap) {
            lock (syncLock) {
                bool changed = false;
                foreach (WardReminderItem item in reminders) {
                    if (isSwap) {
                        if (item.BedNum == fromBed) {
                            item.BedNum = toBed;
                            changed = true;
                        } else if (item.BedNum == toBed) {
                            item.BedNum = fromBed;
                            changed = true;
                        }
                    } else {
                        if (item.BedNum == fromBed) {
                            item.BedNum = toBed;
                            changed = true;
                        }
                    }
                }
                if (changed) {
                    Save();
                    if (OnRemindersChanged != null) {
                        try { OnRemindersChanged(); } catch {}
                    }
                }
            }
        }

        public void Add(int bedNum, string title, DateTime dueTime) {
            WardReminderItem item = new WardReminderItem();
            item.BedNum = bedNum;
            item.Title = title;
            item.DueTime = new DateTime(dueTime.Year, dueTime.Month, dueTime.Day, dueTime.Hour, dueTime.Minute, 0);
            item.IsCompleted = false;
            item.HasAlerted = (DateTime.Now >= item.DueTime);
            lock (syncLock) {
                reminders.Add(item);
            }
            Save();
            if (OnRemindersChanged != null) OnRemindersChanged();
        }

        public void Update(string id, int bedNum, string title, DateTime dueTime) {
            lock (syncLock) {
                foreach (WardReminderItem it in reminders) {
                    if (it.Id == id) {
                        it.BedNum = bedNum;
                        it.Title = title;
                        it.DueTime = new DateTime(dueTime.Year, dueTime.Month, dueTime.Day, dueTime.Hour, dueTime.Minute, 0);
                        if (DateTime.Now < it.DueTime) {
                            it.HasAlerted = false;
                        }
                        break;
                    }
                }
            }
            Save();
            if (OnRemindersChanged != null) OnRemindersChanged();
        }

        public void Postpone(string id, int additionalMinutes) {
            lock (syncLock) {
                foreach (WardReminderItem it in reminders) {
                    if (it.Id == id) {
                        DateTime baseTime = it.DueTime > DateTime.Now ? it.DueTime : DateTime.Now;
                        DateTime target = baseTime.AddMinutes(additionalMinutes);
                        it.DueTime = new DateTime(target.Year, target.Month, target.Day, target.Hour, target.Minute, 0);
                        it.HasAlerted = false;
                        it.IsCompleted = false;
                        break;
                    }
                }
            }
            Save();
            if (OnRemindersChanged != null) OnRemindersChanged();
        }

        public void MarkCompleted(string id, bool completed) {
            lock (syncLock) {
                foreach (WardReminderItem it in reminders) {
                    if (it.Id == id) {
                        it.IsCompleted = completed;
                        break;
                    }
                }
            }
            Save();
            if (OnRemindersChanged != null) OnRemindersChanged();
        }

        public void Delete(string id) {
            lock (syncLock) {
                reminders.RemoveAll(it => it.Id == id);
            }
            Save();
            if (OnRemindersChanged != null) OnRemindersChanged();
        }

        public void ClearCompleted() {
            lock (syncLock) {
                reminders.RemoveAll(it => it.IsCompleted);
            }
            Save();
            if (OnRemindersChanged != null) OnRemindersChanged();
        }

        public WardReminderItem GetMostUrgentReminder(int bedNum) {
            lock (syncLock) {
                WardReminderItem mostUrgent = null;
                foreach (WardReminderItem it in reminders) {
                    if (it.BedNum == bedNum && !it.IsCompleted) {
                        if (mostUrgent == null || it.DueTime < mostUrgent.DueTime) {
                            mostUrgent = it;
                        }
                    }
                }
                return mostUrgent;
            }
        }

        private void CheckDueItems() {
            List<WardReminderItem> dueToAlert = new List<WardReminderItem>();
            lock (syncLock) {
                DateTime now = DateTime.Now;
                foreach (WardReminderItem it in reminders) {
                    if (!it.IsCompleted && !it.HasAlerted && now >= it.DueTime) {
                        it.HasAlerted = true;
                        dueToAlert.Add(it);
                    }
                }
            }
            if (dueToAlert.Count > 0) {
                Save();
                if (OnRemindersChanged != null) OnRemindersChanged();
                foreach (WardReminderItem it in dueToAlert) {
                    if (OnReminderDue != null) OnReminderDue(it);
                }
            }
        }
    }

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

    // ==========================================================================
    // International Standard NANDA-I, NIC, NOC Models, Catalog & Form (v1.9.6)
    // ==========================================================================
    public class NicNocActivityItem {
        public string Text { get; set; }
        public string Shift { get; set; } // "all", "morning", "afternoon", "night"
        public bool IsChecked { get; set; }

        public NicNocActivityItem(string text, string shift = "all", bool isChecked = true) {
            Text = text;
            Shift = shift;
            IsChecked = isChecked;
        }
    }

    public class NicNocDiagnosisItem {
        public string Code { get; set; }
        public string Name { get; set; }
        public string Domain { get; set; }
        public string Category { get; set; }
        public string RelatedTo { get; set; }
        public string DefaultSubjective { get; set; }
        public string DefaultObjective { get; set; }
        public string DefaultGoal { get; set; }
        public List<NicNocActivityItem> Interventions { get; set; }
        public string DefaultResponse { get; set; }

        public NicNocDiagnosisItem(string code, string name, string domain, string category, string relatedTo,
                                   string subj, string obj, string goal, List<NicNocActivityItem> acts, string resp) {
            Code = code;
            Name = name;
            Domain = domain;
            Category = category;
            RelatedTo = relatedTo;
            DefaultSubjective = subj;
            DefaultObjective = obj;
            DefaultGoal = goal;
            Interventions = acts ?? new List<NicNocActivityItem>();
            DefaultResponse = resp;
        }
    }

    public static class NicNocCatalog {
        private static List<NicNocDiagnosisItem> items;
        public static List<NicNocDiagnosisItem> GetAll() {
            if (items == null) {
                items = InitializeCatalog();
            }
            return items;
        }

        private static List<NicNocDiagnosisItem> InitializeCatalog() {
            var list = new List<NicNocDiagnosisItem>();
            list.Add(new NicNocDiagnosisItem(
                @"00132",
                @"ปวดเฉียบพลัน (Acute Pain)",
                @"12. Comfort (ความสุขสบาย)",
                @"ความปวดและการบรรเทา",
                @"การบาดเจ็บของเนื้อเยื่อจากการผ่าตัด / กระดูกหัก / การอักเสบเฉียบพลัน",
                @"ผู้ป่วยบ่นปวดแผลผ่าตัด Pain score 7/10 ลักษณะปวดตึงแน่นและแปล๊บๆ บริเวณรอยโรค",
                @"สีหน้าหน้านิ่วคิ้วขมวด มีอาการกระสับกระส่าย V/S: BP 138/85 mmHg, PR 92 bpm",
                @"ระดับความปวดลดลง (Pain Level: NOC 2102) - Pain score ≤ 3/10 ภายใน 30-60 นาที, สีหน้าผ่อนคลาย, สามารถนอนหลับพักผ่อนได้",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินระดับความปวด ตำแหน่ง ลักษณะ และ Pain score (0-10) ทุก 4 ชั่วโมง และประเมินซ้ำหลังให้ยาบรรเทาปวด 30-60 นาที", @"all", true),
                    new NicNocActivityItem(@"จัดท่านอนที่ช่วยลดแรงดึงรั้งของแผลผ่าตัด (Semi-Fowler's position) และหนุนหมอนรองรับส่วนที่บาดเจ็บให้อยู่ในแนวปกติ", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับยาบรรเทาปวดตามแผนการรักษาของแพทย์อย่างตรงเวลา และติดตามอาการข้างเคียง (คลื่นไส้, เวียนศีรษะ, ง่วงซึม)", @"all", true),
                    new NicNocActivityItem(@"สอนและแนะนำเทคนิคการผ่อนคลาย (Deep breathing exercise) และการเบี่ยงเบนความสนใจ (Distraction) ขณะมีอาการปวด", @"morning", true),
                    new NicNocActivityItem(@"ประคบเย็น/อุ่นบริเวณรอบรอยโรคตามข้อบ่งชี้ทางการแพทย์เพื่อลดอาการบวมและลดการส่งสัญญาณความปวด", @"afternoon", false),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมให้เงียบสงบ ลดแสงไฟและเสียงรบกวนในเวลากลางคืนเพื่อส่งเสริมการนอนหลับพักผ่อน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): Pain score ลดลงเหลือ 2/10 หลังได้รับยา 30 นาที นอนหลับพักผ่อนได้ สีหน้าผ่อนคลาย ไม่มีอาการคลื่นไส้อาเจียน"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00085",
                @"การเคลื่อนไหวร่างกายบกพร่อง (Impaired Physical Mobility)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การเคลื่อนไหวและกระดูก",
                @"ภาวะหลังผ่าตัดกระดูกและข้อ / ใส่เฝือก / ความปวด / กล้ามเนื้ออ่อนแรง",
                @"ผู้ป่วยบอกขยับตัวลำบาก กลัวแผลแยก กลัวเจ็บเวลาขยับขาข้างที่ผ่าตัด",
                @"นอนอยู่บนเตียง ต้องพึ่งพาผู้ดูแลในการทำกิจวัตรประจำวัน มีข้อจำกัดในการงอและเหยียดข้อ ใส่เฝือก/Slab",
                @"การเคลื่อนไหว (Mobility: NOC 0208) - สามารถพลิกตะแคงตัวและบริหารกล้ามเนื้อได้ถูกต้อง, ลุกนั่งข้างเตียงและทรงตัวได้ปลอดภัย, ไม่เกิดข้อติดแข็ง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"สอนและกระตุ้นการออกกำลังกล้ามเนื้อแบบเกร็งค้าง (Isometric exercise / Ankle pumping) 10-15 ครั้ง/รอบ วันละ 3-4 รอบ", @"morning", true),
                    new NicNocActivityItem(@"ช่วยเหลือและกระตุ้นการพลิกตะแคงตัวเปลี่ยนท่าอย่างน้อยทุก 2 ชั่วโมง เพื่อป้องกันภาวะแทรกซ้อนจากการนอนนิ่ง", @"all", true),
                    new NicNocActivityItem(@"ช่วยเหลือในการฝึกทำกิจวัตรประจำวันเท่าที่ทำได้ (Self-care assistance) เพื่อส่งเสริมความมั่นใจและการฟื้นตัว", @"all", true),
                    new NicNocActivityItem(@"ประสานงานร่วมกับนักกายภาพบำบัดในการฝึกใช้อุปกรณ์ช่วยเดิน (Walker / Crutches) ตามระดับ Weight bearing ที่แพทย์อนุญาต", @"morning", true),
                    new NicNocActivityItem(@"จัดท่าและแนวลำตัว (Body alignment) ให้อยู่ในท่าที่ถูกต้องเพื่อป้องกันการหดรั้งของข้อและกล้ามเนื้อ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถทำ Ankle pumping exercises ได้ถูกต้อง ลุกนั่งข้างเตียงได้โดยไม่มีอาการหน้ามืดเวียนศีรษะ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00155",
                @"เสี่ยงต่อการพลัดตกหกล้ม (Risk for Falls)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ความปลอดภัยของผู้ป่วย",
                @"ภาวะหลังผ่าตัด, ได้รับยาแก้ปวด/ยานอนหลับ, อายุมาก, แขนขาอ่อนแรง",
                @"ผู้ป่วยบอกขาล้า ทรงตัวยังไม่มั่นคง มีอาการมึนศีรษะเล็กน้อยหลังได้ยา",
                @"ประเมิน Morse Fall Scale = 65 คะแนน (เสี่ยงสูง), มีแผลผ่าตัดขา, สวมชุดผู้ป่วยและมีสายน้ำเกลือ",
                @"พฤติกรรมความปลอดภัย (Fall Prevention Behavior: NOC 1909) - ผู้ป่วยและญาติปฏิบัติตามมาตรการป้องกันการพลัดตกหกล้มได้ถูกต้อง ไม่เกิดอุบัติเหตุหกล้มตลอดเวร",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ยกไม้กั้นเตียงขึ้นทั้ง 2 ข้างตลอดเวลา และตรวจสอบให้แน่ใจว่าล็อกล้อเตียงแน่นหนาเรียบร้อย", @"all", true),
                    new NicNocActivityItem(@"ติดป้ายสัญลักษณ์แจ้งเตือน 'ระวังพลัดตกหกล้ม (Fall Risk)' ที่หัวเตียง และสวมสายรัดข้อมือสีแจ้งเตือน", @"all", true),
                    new NicNocActivityItem(@"จัดวางกริ่งเรียกพยาบาล (Call bell) และของใช้จำเป็นให้อยู่ในระยะที่ผู้ป่วยเอื้อมหยิบถึงได้สะดวก", @"all", true),
                    new NicNocActivityItem(@"ให้สุขศึกษาแก่ผู้ป่วยและญาติ: เน้นย้ำไม่ให้ลุกจากเตียงตามลำพัง และให้กดกริ่งเรียกพยาบาลช่วยเหลือทุกครั้งก่อนลุก", @"morning", true),
                    new NicNocActivityItem(@"เปิดไฟส่องสว่างนำทางในห้องพักและทางเดินไปห้องน้ำอย่างเพียงพอ ตรวจสอบพื้นที่ไม่มีน้ำเปียกหรือสิ่งกีดขวาง", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ไม้กั้นเตียงยกขึ้นตลอดเวลา ผู้ป่วยและญาติกดกริ่งเรียกพยาบาลทุกครั้งก่อนลุก ไม่เกิดเหตุการณ์พลัดตกหกล้มในเวร"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00004",
                @"เสี่ยงต่อการติดเชื้อ (Risk for Infection)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"การติดเชื้อและการหายของแผล",
                @"มีแผลผ่าตัด, คาสายสวนปัสสาวะ, มีสายระบายเลือด (Drain), คาสายน้ำเกลือ",
                @"ผู้ป่วยบอกไม่เจ็บแผลเพิ่มขึ้น ไม่มีอาการหนาวสั่น",
                @"แผลผ่าตัดเย็บปิดด้วย Staple ยาว 10 cm, มี Redivac drain ต่อขวดสุญญากาศ, อุณหภูมิกาย 36.8 C, WBC 7,800 /uL",
                @"การควบคุมการติดเชื้อ (Infection Severity: NOC 0702) - ไม่มีไข้ (Body temp 36.5-37.4 C), แผลผ่าตัดแห้งดี ไม่มีเลือดหรือหนองซึม, สัญญาณชีพปกติ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ปฏิบัติตามหลักปราศจากเชื้อ (Aseptic technique) อย่างเคร่งครัดขณะเทสิ่งคัดหลั่งจากสายระบายและดูแลอุปกรณ์คาสายต่างๆ", @"all", true),
                    new NicNocActivityItem(@"สังเกตและประเมินสภาพผ้าปิดแผลและแผลผ่าตัด (เลือด/สารคัดหลั่งซึม อาการปวด บวม แดง ร้อน หรือสัญญาณติดเชื้อ) และรายงานแพทย์เมื่อพบความผิดปกติ", @"morning", true),
                    new NicNocActivityItem(@"ดูแลระบบสายระบายให้อยู่ในระบบปิดสุญญากาศ (Closed vacuum drainage) บันทึกลักษณะและปริมาณสิ่งคัดหลั่งทุกเวร", @"all", true),
                    new NicNocActivityItem(@"ดูแลทำความสะอาดรอบรอยแทงสาย IV และสาย Foley catheter ให้แห้งสะอาด ปราศจากสิ่งสกปรก", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับยาปฏิชีวนะ (Antibiotics) ทางหลอดเลือดดำตามแผนการรักษาตรงเวลาอย่างเคร่งครัด", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): แผลผ่าตัดแห้งดี ไม่มีเลือดหรือหนองซึม อุณหภูมิกาย 36.8 C สัญญาณชีพปกติ สายระบายต่อระบบปิดเรียบร้อย"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00047",
                @"เสี่ยงต่อผิวหนังถูกทำลาย / แผลกดทับ (Risk for Impaired Skin Integrity)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ผิวหนังและแผลกดทับ",
                @"นอนนิ่งบนเตียงเป็นเวลานาน, เคลื่อนไหวร่างกายไม่ได้, มีแรงกดทับและแรงเฉือน",
                @"ผู้ป่วยบอกเมื่อยหลังและสะโพก แต่ไม่มีอาการเจ็บแสบผิวหนัง",
                @"ประเมิน Braden Scale = 13 คะแนน (เสี่ยงปานกลางถึงสูง), นอนบนเตียงตลอดเวลา, ผิวหนังแห้ง",
                @"สภาพความสมบูรณ์ของผิวหนัง (Tissue Integrity: NOC 1101) - ผิวหนังบริเวณปุ่มกระดูกไม่มีรอยแดง (Non-blanchable erythema), ไม่เกิดแผลกดทับตลอดการรักษา",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"พลิกตะแคงตัวเปลี่ยนท่าผู้ป่วยอย่างน้อยทุก 2 ชั่วโมง โดยจัดท่านอนตะแคงกึ่งหงายทำมุม 30 องศา", @"all", true),
                    new NicNocActivityItem(@"ใช้ที่นอนลมลดแรงกดทับ (Alternating pressure air mattress) และใช้หมอนนุ่มรองใต้ขารองรับส้นเท้าให้ลอยพ้นเตียง", @"all", true),
                    new NicNocActivityItem(@"ตรวจประเมินสภาพผิวหนังบริเวณปุ่มกระดูกสำคัญ (ก้นกบ, สะโพก, ส้นเท้า, หัวไหล่) ทุกเวร", @"all", true),
                    new NicNocActivityItem(@"ดูแลผิวหนังให้สะอาดและแห้งอยู่เสมอ ไม่ให้เปียกชื้นจากเหงื่อหรือสิ่งขับถ่าย ทาโลชั่นบำรุงผิว", @"all", true),
                    new NicNocActivityItem(@"กรณีพบแผลกดทับ: ประเมินระยะ ขนาด ลักษณะเนื้อเยื่อ/สารคัดหลั่ง และทำแผลกดทับ (Pressure injury dressing) ด้วยเทคนิคปลอดเชื้อตามแผนการรักษา", @"morning", false),
                    new NicNocActivityItem(@"ดูแลให้ได้รับสารอาหารและโปรตีนอย่างเพียงพอเพื่อส่งเสริมความแข็งแรงของชั้นผิวหนัง", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผิวหนังบริเวณก้นกบและส้นเท้าทั้งสองข้างสีปกติ ไม่มีรอยแดง พลิกตัวสม่ำเสมอทุก 2 ชม. ไม่พบแผลกดทับ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00086",
                @"เสี่ยงต่อระบบไหลเวียนโลหิตและเส้นประสาทส่วนปลายบกพร่อง (Risk for Peripheral Neurovascular Dysfunction)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การเคลื่อนไหวและกระดูก",
                @"กระดูกหัก, ผ่าตัดกระดูกและข้อ, ใส่เฝือก/Slab แน่น, มีอาการบวมของเนื้อเยื่อรอบรอยโรค",
                @"ผู้ป่วยบอกปลายเท้าอุ่นดี กระดิกนิ้วได้ ไม่มีอาการชาหนาหรือปวดตึงแน่นรุนแรง",
                @"หลังผ่าตัดดามกระดูกขาขวา, สวม Elastic bandage / Slab, ปลายเท้าบวมเล็กน้อย, Capillary refill 1.5 วินาที",
                @"การไหลเวียนโลหิตส่วนปลาย (Tissue Perfusion: Peripheral: NOC 0407) - ปลายเท้าสีชมพู อุ่น ชีพจรเต้นชัดเจน, กระดิกนิ้วได้ดี ไม่ชา ไม่เกิด Compartment Syndrome",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ตรวจประเมิน CMS (Color, Motion, Sensation) และ Capillary refill time ปลายแขนขาข้างที่ผ่าตัดทุก 2-4 ชั่วโมง", @"all", true),
                    new NicNocActivityItem(@"คลำตรวจ Peripheral pulse (Dorsalis pedis / Posterior tibial) เปรียบเทียบกับข้างปกติทุกเวร", @"all", true),
                    new NicNocActivityItem(@"จัดยกอวัยวะข้างที่ผ่าตัดให้สูงกว่าระดับหัวใจ (Elevation) ด้วยหมอนหนุนเพื่อลดอาการบวมและส่งเสริมการไหลกลับของเลือดดำ", @"all", true),
                    new NicNocActivityItem(@"เฝ้าระวังอาการแสดงของ Compartment Syndrome (5 Ps: Pain, Pallor, Pulselessness, Paresthesia, Paralysis) รายงานแพทย์ทันทีหากพบ", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบผ้าพัน Elastic bandage หรือเฝือก ไม่ให้รัดแน่นจนเกินไป คลายออกทันทีหากพบอาการบวมแน่นตึง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): CMS check ปลายเท้าขวา: สีผิวชมพู อุ่น Capillary refill 1.5 วินาที กระดิกนิ้วเท้าได้ดี ไม่มีอาการชา ชีพจรเต้นสม่ำเสมอ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00031",
                @"การกำจัดเสมหะไม่มีประสิทธิภาพ (Ineffective Airway Clearance)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ระบบทางเดินหายใจ",
                @"มีเสมหะเหนียวข้นในทางเดินหายใจ, ไอไม่แรงจากความปวดแผลผ่าตัด, ฤทธิ์ยาดมสลบ",
                @"ผู้ป่วยบ่นเหนื่อย ไอไม่ออก มีเสมหะติดค้างในลำคอ",
                @"ฟังปอดได้ยินเสียง Rhonchi ชายปอดทั้งสองข้าง, หายใจตื้น, อัตราการหายใจ 22 ครั้ง/นาที, SpO2 95% room air",
                @"ทางเดินหายใจโล่ง (Respiratory Status: Airway Patency: NOC 0410) - ทางเดินหายใจโล่ง ไม่มีเสียงเสมหะคั่ง, ขับเสมหะได้ดี, SpO2 ≥ 96%",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง 30-45 องศา (Semi-Fowler's position) เพื่อให้กะบังลมหย่อนตัวและปอดขยายตัวได้เต็มที่", @"all", true),
                    new NicNocActivityItem(@"สอนและกระตุ้นการไออย่างมีประสิทธิภาพ (Effective coughing) โดยใช้หมอนกอดประคองแผลผ่าตัด (Splinting) ขณะไอ", @"morning", true),
                    new NicNocActivityItem(@"ส่งเสริมและกระตุ้นการดูดเครื่องบริหารปอด (Triflow / Incentive spirometry) 10 ครั้ง/ชั่วโมง ขณะตื่น", @"morning", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับออกซิเจนตามแผนการรักษา และวัดประเมินความอิ่มตัวของออกซิเจน (SpO2) อย่างต่อเนื่อง", @"all", true),
                    new NicNocActivityItem(@"กระตุ้นให้ดื่มน้ำอุ่นอย่างเพียงพอเพื่อช่วยละลายเสมหะให้ขับออกได้ง่ายขึ้น (หากไม่มีข้อจำกัด)", @"afternoon", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถดูด Triflow ได้ 3 ลูก และไอขับเสมหะสีขาวขุ่นออกมาได้ ฟังปอดเสียงโปร่งขึ้น SpO2 98% on room air"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00027",
                @"การขาดสมดุลสารน้ำในร่างกาย / ปริมาตรสารน้ำพร่อง (Deficient Fluid Volume)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"สารน้ำและเกลือแร่",
                @"เสียเลือดจากการผ่าตัด / เสียสารน้ำทางสายระบาย / งดน้ำและอาหาร (NPO) / รับประทานได้น้อย",
                @"ผู้ป่วยบ่นกระหายน้ำ คอแห้ง อ่อนเพลีย",
                @"ริมฝีปากแห้ง, ชีพจรเร็ว 98 bpm, BP 102/65 mmHg, เลือดออกทางสายระบาย 150 ml, ปัสสาวะออกน้อย",
                @"สมดุลสารน้ำ (Fluid Balance: NOC 0601) - สัญญาณชีพคงที่, ค่า I/O สมดุล, ปัสสาวะออก > 0.5 ml/kg/hr (> 30 ml/hr), ผิวหนังมีความตึงตัวดี",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"บันทึกปริมาณสารน้ำเข้าและออกจากร่างกายอย่างละเอียด (Intake & Output) ทุก 8 ชั่วโมง", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้สารน้ำทางหลอดเลือดดำ (IV Infusion) ตามแผนการรักษา และควบคุมอัตราการหยดอย่างเคร่งครัด", @"all", true),
                    new NicNocActivityItem(@"ติดตามสัญญาณชีพและระดับความรู้สึกตัวทุก 2-4 ชั่วโมง รายงานแพทย์หาก BP ต่ำกว่า 90/60 mmHg หรือชีพจร > 110 bpm", @"all", true),
                    new NicNocActivityItem(@"ติดตามประเมินปริมาณเลือดที่ออกจากสายระบาย (Drain content) บันทึกสีและลักษณะ", @"all", true),
                    new NicNocActivityItem(@"ตรวจติดตามผลตรวจทางห้องปฏิบัติการ: Hct, Electrolytes, BUN, Cr และรายงานแพทย์ทันทีเมื่อพบค่าวิกฤต", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สารน้ำ IV หยดสม่ำเสมอตามแผนการรักษา ปัสสาวะออก 350 ml/8 ชม. สีเหลืองใส BP 115/72 mmHg, PR 80 bpm ไม่มีอาการหน้ามืด"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00016",
                @"การขับถ่ายปัสสาวะบกพร่อง / ปัสสาวะคั่ง (Impaired Urinary Elimination / Retention)",
                @"3. Elimination and Exchange (การขับถ่าย)",
                @"ระบบขับถ่าย",
                @"ฤทธิ์ของยาระงับความรู้สึกทางไขสันหลัง (Spinal block) / คาสายสวนปัสสาวะ / ปวดแผล",
                @"ผู้ป่วยบอกปวดตึงท้องน้อย ปัสสาวะไม่ออกหลังถอดสายสวนปัสสาวะ",
                @"คลำพบกระเพาะปัสสาวะโป่งตึงเหนือหัวเหน่า (Bladder distension), ถอด Foley catheter มาแล้ว 6 ชั่วโมง",
                @"การขับถ่ายปัสสาวะ (Urinary Elimination: NOC 0503) - สามารถขับถ่ายปัสสาวะได้เองภายใน 6-8 ชั่วโมงหลังถอดสายสวน, ปัสสาวะออกคล่อง ไม่มีปัสสาวะคั่งค้าง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ดูแลความสะอาดและการระบายของสายสวนปัสสาวะ Foley catheter ให้ไหลสะดวก ไม่หักพับงอ ถุงอยู่ต่ำกว่ากระเพาะปัสสาวะ", @"all", true),
                    new NicNocActivityItem(@"ภายหลังถอดสายสวนปัสสาวะ: กระตุ้นให้ผู้ป่วยลุกปัสสาวะภายใน 6-8 ชั่วโมง", @"morning", true),
                    new NicNocActivityItem(@"ตรวจคลำบริเวณท้องน้อยเพื่อประเมินภาวะกระเพาะปัสสาวะโป่งตึง (Bladder distension)", @"all", true),
                    new NicNocActivityItem(@"แนะนำเทคนิคกระตุ้นการขับถ่ายปัสสาวะ เช่น การเปิดน้ำไหล, การประคบอุ่นบริเวณท้องน้อย, การลุกนั่งปัสสาวะในท่าปกติ", @"afternoon", true),
                    new NicNocActivityItem(@"ปรึกษาแพทย์เพื่อทำการสวนปัสสาวะทิ้ง (In-and-out catheterization) หากไม่สามารถปัสสาวะได้เองเกิน 8 ชั่วโมง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถปัสสาวะได้เองหลังถอดสายสวน ปัสสาวะออก 400 ml สีเหลืองใส ไม่ปวดตึงท้องน้อย"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00011",
                @"ท้องผูก / เสี่ยงต่อท้องผูก (Constipation / Risk for Constipation)",
                @"3. Elimination and Exchange (การขับถ่าย)",
                @"ระบบขับถ่าย",
                @"การนอนนิ่งบนเตียงลดการเคลื่อนไหว / ผลข้างเคียงของยาแก้ปวดกลุ่ม Opioids / รับประทานอาหารและน้ำลดลง",
                @"ผู้ป่วยบอกไม่ได้ถ่ายอุจจาระมา 3 วัน รู้สึกอึดอัดแน่นท้อง",
                @"ท้องอืดเล็กน้อย ฟัง Bowel sound ได้ยินเบาลง (3-4 ครั้ง/นาที), ได้รับยา Morphine/Tramadol บรรเทาปวด",
                @"การขับถ่ายอุจจาระ (Bowel Elimination: NOC 0501) - ขับถ่ายอุจจาระนิ่มอย่างน้อยวันเว้นวัน สบายท้อง ไม่ต้องออกแรงเบ่งรุนแรง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินและบันทึกประวัติการขับถ่ายอุจจาระ ความถี่ ลักษณะ และอาการแน่นอึดอัดท้องทุกเวร", @"all", true),
                    new NicNocActivityItem(@"ฟังเสียงการเคลื่อนไหวของลำไส้ (Bowel sound) ทุกเวร", @"all", true),
                    new NicNocActivityItem(@"แนะนำให้ดื่มน้ำอุ่นอย่างน้อย 2,000 ml/วัน (หากไม่มีข้อห้าม) และรับประทานอาหารที่มีกากใยสูง", @"morning", true),
                    new NicNocActivityItem(@"ส่งเสริมการเคลื่อนไหวร่างกาย การพลิกตัว และการลุกเดินเท่าที่ผู้ป่วยทนได้เพื่อกระตุ้นการบีบตัวของลำไส้", @"morning", true),
                    new NicNocActivityItem(@"ดูแลให้ยาระบาย (Laxatives) หรือเหน็บยาตามแผนการรักษาของแพทย์", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ได้รับยาระบายตามแผนการรักษา ผู้ป่วยถ่ายอุจจาระนิ่มสีน้ำตาล 1 ครั้ง ท้องยุบลง สบายตัวขึ้น"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00146",
                @"ความวิตกกังวล (Anxiety)",
                @"9. Coping/Stress Tolerance (การเผชิญความเครียด)",
                @"จิตสังคมและความรู้",
                @"ความกลัวการผ่าตัด / ความกลัวความพิการ / สภาพแวดล้อมโรงพยาบาลที่ไม่คุ้นเคย",
                @"ผู้ป่วยบ่นกังวล กลัวการผ่าตัด กลัวไม่ฟื้น กลัวเดินไม่ได้เหมือนเดิม",
                @"สีหน้ากระวนกระวาย มือเย็น เหงื่อซึม นอนไม่หลับ ชีพจร 96 bpm",
                @"การควบคุมความวิตกกังวล (Anxiety Level: NOC 1402) - ผู้ป่วยมีสีหน้าสงบลง สามารถบอกความรู้สึกและผ่อนคลายความวิตกกังวลได้ สัญญาณชีพคงที่",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"สร้างสัมพันธภาพที่ดี รับฟังความรู้สึกและความกังวลของผู้ป่วยด้วยความเข้าใจและไม่ตัดสิน", @"all", true),
                    new NicNocActivityItem(@"อธิบายขั้นตอนการผ่าตัด การให้ยาระงับความรู้สึก และการดูแลหลังผ่าตัดด้วยคำพูดที่เข้าใจง่าย", @"morning", true),
                    new NicNocActivityItem(@"เปิดโอกาสให้ผู้ป่วยและญาติซักถามข้อสงสัยและให้ข้อมูลที่ถูกต้องตามความเป็นจริง", @"all", true),
                    new NicNocActivityItem(@"แนะนำและฝึกเทคนิคการผ่อนคลาย (Deep breathing, Guided imagery, ดนตรีบำบัด)", @"afternoon", true),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมให้เงียบสงบ ลดเสียงรบกวนเพื่อให้ผู้ป่วยได้นอนหลับพักผ่อนอย่างเต็มที่", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยมีสีหน้ายิ้มแย้มขึ้น บอกว่าเข้าใจขั้นตอนการรักษาและคลายความกังวลลง นอนหลับพักผ่อนได้ดี"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00126",
                @"พร่องความรู้ในการดูแลตนเอง (Deficient Knowledge)",
                @"5. Perception/Cognition (การรับรู้และความรู้)",
                @"จิตสังคมและความรู้",
                @"ขาดประสบการณ์การผ่าตัด / ไม่คุ้นเคยกับการดูแลแผลและข้อจำกัดการเคลื่อนไหวที่บ้าน",
                @"ผู้ป่วยและญาติถามบ่อยเรื่องกลับบ้านทำอะไรได้บ้าง ไม่แน่ใจเรื่องการกินยาและการดูแลแผลผ่าตัด",
                @"ผู้ป่วยกำลังจะจำหน่ายออกจากโรงพยาบาล (D/C), มีแผลผ่าตัดและอุปกรณ์ช่วยพยุง",
                @"ความรู้: ขั้นตอนและการดูแลหลังการรักษา (Knowledge: Treatment Regimen: NOC 1813) - ผู้ป่วยและญาติอธิบายและสาธิตการดูแลตนเอง การกินยา และข้อห้ามได้ถูกต้อง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ให้คำแนะนำและแจกเอกสารคู่มือการปฏิบัติตัวหลังผ่าตัด (การดูแลแผล, การหลีกเลี่ยงการโดนน้ำ)", @"morning", true),
                    new NicNocActivityItem(@"แนะนำข้อห้ามเฉพาะโรค เช่น ท่าทางที่ห้ามทำหลังผ่าตัดเปลี่ยนข้อสะโพกเทียม (ห้ามงอสะโพก > 90 องศา, ห้ามนั่งไขว่ห้าง)", @"morning", true),
                    new NicNocActivityItem(@"อธิบายการรับประทานยาอย่างต่อเนื่องตามแพทย์สั่ง และเน้นย้ำอาการผิดปกติที่ต้องมาพบแพทย์ทันทีก่อนวันนัด", @"morning", true),
                    new NicNocActivityItem(@"เปิดโอกาสให้ผู้ป่วยและญาติได้ฝึกสาธิตย้อนกลับ (Teach-back method)", @"afternoon", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยและญาติสามารถบอกข้อห้ามหลังผ่าตัดและสาธิตการบริหารกล้ามเนื้อได้อย่างถูกต้อง พร้อมกลับบ้าน"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00095",
                @"แบบแผนการนอนหลับแปรปรวน (Disturbed Sleep Pattern)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"ความปวดและการบรรเทา",
                @"ความปวดแผล / เสียงรบกวนในหอผู้ป่วย / การวัดสัญญาณชีพในเวลากลางคืน / แสงไฟ",
                @"ผู้ป่วยบ่นนอนไม่หลับ หลับๆ ตื่นๆ ทั้งคืน ตื่นมาแล้วรู้สึกเพลีย",
                @"ตาโรย อ่อนล้า หาวบ่อย มีอาการง่วงซึมในเวลากลางวัน",
                @"การนอนหลับ (Sleep: NOC 0004) - นอนหลับได้ต่อเนื่องอย่างน้อย 6-8 ชั่วโมงในเวลากลางคืน ตื่นมาสดชื่น ไม่อ่อนเพลีย",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดกิจกรรมการพยาบาลและการให้ยาให้รวมเป็นช่วงเวลาเดียวกัน (Clustering care) เพื่อลดการรบกวนผู้ป่วยในเวลากลางคืน", @"night", true),
                    new NicNocActivityItem(@"ปรับหรี่แสงไฟในห้องพักผู้ป่วย ปิดประตู และควบคุมระดับเสียงรบกวนจากอุปกรณ์และบุคลากร", @"night", true),
                    new NicNocActivityItem(@"จัดท่านอนที่สบาย หนุนหมอนประคองอวัยวะข้างที่ผ่าตัดเพื่อลดอาการปวดรบกวนการนอน", @"night", true),
                    new NicNocActivityItem(@"ให้ยาบรรเทาปวดก่อนเวลานอนตามแผนการรักษาเพื่อให้ผู้ป่วยพักผ่อนได้อย่างสุขสบาย", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): จัดสิ่งแวดล้อมเงียบสงบ ผู้ป่วยนอนหลับได้ต่อเนื่องตั้งแต่ 23:00 - 05:30 น. ตื่นมาสดชื่นดี"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00134",
                @"คลื่นไส้ อาเจียน (Nausea / Vomiting)",
                @"12. Comfort (ความสุขสบาย)",
                @"ความปวดและการบรรเทา",
                @"ฤทธิ์ของยาดมสลบ / ยาแก้ปวดกลุ่ม Opioids / การระคายเคืองของเยื่อบุกระเพาะอาหาร",
                @"ผู้ป่วยบ่นพะอืดพะอม คลื่นไส้ อยากอาเจียน",
                @"สีหน้าซีด มีอาการขย้อน อาเจียนเป็นเศษอาหาร/น้ำลาย 100 ml",
                @"การควบคุมอาการคลื่นไส้อาเจียน (Nausea & Vomiting Severity: NOC 2106) - อาการคลื่นไส้ลดลง ไม่มีอาการอาเจียน สามารถจิบน้ำ/รับประทานอาหารเหลวได้",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินความถี่ ความรุนแรงของอาการคลื่นไส้ และปริมาณลักษณะของสิ่งขับถ่ายที่อาเจียน", @"all", true),
                    new NicNocActivityItem(@"ให้การดูแลและช่วยเหลือขณะอาเจียน จัดให้นอนตะแคงหน้าเพื่อป้องกันการสำลัก (Aspiration prevention)", @"all", true),
                    new NicNocActivityItem(@"ดูแลบ้วนปากทำความสะอาดช่องปากหลังอาเจียนเพื่อลดกลิ่นและรสชาติไม่พึงประสงค์", @"all", true),
                    new NicNocActivityItem(@"ให้ยาแก้อาเจียน (Antiemetic) เช่น Ondansetron / Dimenhydrinate ตามแผนการรักษาของแพทย์", @"all", true),
                    new NicNocActivityItem(@"แนะนำให้จิบน้ำอุ่นทีละน้อย และหลีกเลี่ยงอาหารที่มีกลิ่นฉุนหรือมันเยิ้ม", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): หลังได้รับยาแก้อาเจียน 30 นาที ผู้ป่วยบอกอาการคลื่นไส้ทุเลาลง สามารถจิบน้ำอุ่นได้ ไม่มีการอาเจียนซ้ำ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00032",
                @"แบบแผนการหายใจไม่มีประสิทธิภาพ (Ineffective Breathing Pattern)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"ระบบทางเดินหายใจ",
                @"ความปวดแผลบริเวณทรวงอก/หน้าท้อง / กล้ามเนื้อช่วยหายใจอ่อนแรง / ผลข้างเคียงยาระงับประสาท",
                @"หายใจตื้น หายใจเหนื่อย กลัวปวดเวลาหายใจลึก",
                @"อัตราการหายใจเร็ว 24 ครั้ง/นาที หายใจตื้น ใช้กล้ามเนื้อหน้าอกช่วยหายใจ SpO2 93%",
                @"สถานะการหายใจ (Respiratory Status: NOC 0415) - อัตราและจังหวะการหายใจสม่ำเสมอ (RR 16-20 bpm), ไม่ใช้กล้ามเนื้อช่วยหายใจ, SpO2 ≥ 96%",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง 45-60 องศา เพื่อเพิ่มปริมาตรช่องอกให้ปอดขยายตัวได้เต็มที่", @"all", true),
                    new NicNocActivityItem(@"ให้การดูแลระงับความปวดให้เพียงพอก่อนฝึกการหายใจลึก เพื่อให้ผู้ป่วยหายใจได้เต็มที่โดยไม่เจ็บแผล", @"all", true),
                    new NicNocActivityItem(@"สอนการหายใจลึกช้าๆ (Pursed-lip breathing & Deep breathing exercises)", @"morning", true),
                    new NicNocActivityItem(@"ให้ออกซิเจนแคนนูลาตามแผนการรักษา และวัด SpO2 ทุก 2-4 ชั่วโมง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): จัดท่านอนศีรษะสูง ผู้ป่วยหายใจลึกได้ดีขึ้น อัตราการหายใจ 18 ครั้ง/นาที สม่ำเสมอ SpO2 99% on O2 cannula 3 LPM"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00206",
                @"เสี่ยงต่อภาวะเลือดออก (Risk for Bleeding)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ความปลอดภัยของผู้ป่วย",
                @"แผลผ่าตัดใหญ่, ได้รับยาต้านการแข็งตัวของเลือด (Anticoagulants / LMWH / Warfarin), เกล็ดเลือดต่ำ",
                @"ผู้ป่วยบอกไม่มีอาการหน้ามืด วิงเวียน หรือใจสั่น",
                @"ผ่าตัดเปลี่ยนข้อเทียม, ได้รับยา Clexane ฉีดใต้ผิวหนัง, มีสายระบายเลือด",
                @"การควบคุมการสูญเสียเลือด (Blood Loss Severity: NOC 0413) - ไม่มีภาวะเลือดออกผิดปกติ, เลือดในสายระบายลดลงเรื่อยๆ, Hct/Hb คงที่",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"สังเกตและตรวจดูผ้าปิดแผลผ่าตัดว่ามีเลือดสดซึมเปื้อนหรือไม่ บันทึกขนาดรอยซึม", @"all", true),
                    new NicNocActivityItem(@"ตรวจวัดปริมาณเลือดในสายระบายสุญญากาศทุก 4-8 ชั่วโมง รายงานแพทย์ทันทีหากออก > 100 ml/hr ติดต่อกัน 2 ชม.", @"all", true),
                    new NicNocActivityItem(@"สังเกตอาการแสดงของภาวะเลือดออกภายใน: ความดันโลหิตตก, ชีพจรเต้นเร็วและเบา, เหงื่อแตก ตัวเย็น, หน้ามืด", @"all", true),
                    new NicNocActivityItem(@"ติดตามผลแล็บ CBC (Hb, Hct, Platelet count) และ Coagulogram (PT, PTT, INR)", @"morning", true),
                    new NicNocActivityItem(@"หลีกเลี่ยงกิจกรรมที่อาจก่อให้เกิดการบาดเจ็บหรือแผลช้ำ", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): แผลผ่าตัดไม่มีเลือดซึม เลือดออกในสายระบาย 40 ml/8 ชม. สีแดงจาง สัญญาณชีพคงที่ BP 120/75 mmHg, PR 76 bpm"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00173",
                @"เสี่ยงต่อความสับสนเฉียบพลัน (Risk for Acute Confusion / Delirium)",
                @"5. Perception/Cognition (การรับรู้และความรู้)",
                @"จิตสังคมและความรู้",
                @"ผู้สูงอายุหลังผ่าตัด, ได้รับยาระงับความรู้สึก, ความไม่สมดุลของเกลือแร่, นอนไม่หลับ",
                @"ญาติบอกผู้ป่วยจำชื่อลูกหลานได้ แต่ช่วงค่ำๆ เริ่มถามซ้ำๆ ว่าอยู่ที่ไหน",
                @"อายุ > 70 ปี, หลังผ่าตัดกระดูกสะโพกหัก, มีประวัติสับสนช่วงกลางคืน (Sundowning)",
                @"ความสามารถในการรับรู้และสติสัมปชัญญะ (Cognition: NOC 0900) - รู้สติ รู้กาลเวลา สถานที่ และบุคคล (Oriented to time, place, person)",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินระดับความรู้สึกตัวและการรับรู้สติสัมปชัญญะ (Orientation to time, place, person) ทุกเวร", @"all", true),
                    new NicNocActivityItem(@"พูดคุยบอกวัน เวลา สถานที่ และบุคคลให้ผู้ป่วยรับทราบเป็นระยะ (Re-orientation)", @"morning", true),
                    new NicNocActivityItem(@"จัดให้มีแสงสว่างในเวลากลางวัน และลดแสงสว่างในเวลากลางคืนเพื่อคงวงจรการตื่น-หลับปกติ", @"all", true),
                    new NicNocActivityItem(@"สนับสนุนให้มีญาติหรือผู้ดูแลที่คุ้นเคยอยู่ข้างเตียงเพื่อช่วยสร้างความอบอุ่นใจ", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบความปลอดภัย จัดของมีคมและสายระบายให้อยู่ในตำแหน่งที่ปลอดภัย ไม่ดึงรั้ง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยตื่นดี พูดคุยตอบคำถามรู้เรื่อง จำญาติและพยาบาลได้ ไม่มีอาการเอะอะโวยวายหรือดึงสายน้ำเกลือ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00195",
                @"เสี่ยงต่อความไม่สมดุลของเกลือแร่ในร่างกาย (Risk for Electrolyte Imbalance)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"สารน้ำและเกลือแร่",
                @"ได้รับยาขับปัสสาวะ, เสียสารน้ำทางสายระบาย, งดอาหารนาน, โรคไตเรื้อรัง, ท้องเสีย/อาเจียน",
                @"ผู้ป่วยบอกไม่มีอาการใจสั่น ไม่มีอาการชาตามปลายมือปลายเท้า",
                @"ผล K = 3.2 mEq/L (Hypokalemia), Na = 133 mEq/L, มีสายระบายทางเดินอาหาร",
                @"สมดุลของอิเล็กโทรไลต์และกรดด่าง (Electrolyte & Acid/Base Balance: NOC 0606) - ค่าผลเลือด Na, K, Cl, Ca อยู่ในเกณฑ์ปกติ ไม่มีอาการกล้ามเนื้ออ่อนแรงหรือหัวใจเต้นผิดจังหวะ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"เฝ้าระวังอาการแสดงของเกลือแร่ผิดปกติ เช่น กล้ามเนื้อกระตุก อ่อนแรง ชา หัวใจเต้นผิดจังหวะ ท้องอืด", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับเกลือแร่ทดแทนทางหลอดเลือดดำ (เช่น KCL in IV fluid) ตามแผนการรักษาของแพทย์อย่างเคร่งครัด", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบอัตราการหยดของ IV ไม่ให้เร็วเกินขนาดที่กำหนด เพื่อความปลอดภัยของหัวใจ", @"all", true),
                    new NicNocActivityItem(@"ตรวจติดตามผลตรวจระดับเกลือแร่ในเลือดซ้ำตามแผนการรักษา", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สารน้ำผสม KCL หยดตามแผนการรักษา ผู้ป่วยไม่มีอาการกล้ามเนื้ออ่อนแรง สัญญาณชีพปกติ ติดตามผลเลือดซ้ำตามนัด"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00026",
                @"ภาวะปริมาตรสารน้ำคั่งเกิน (Excess Fluid Volume)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"สารน้ำและเกลือแร่",
                @"การทำงานของหัวใจหรือไตลดลง / ได้รับสารน้ำทางหลอดเลือดดำปริมาณมากเกิน",
                @"ผู้ป่วยบ่นแน่นอึดอัด หายใจไม่เต็มอิ่มเวลาเอนตัวนอนราบ",
                @"มีอาการบวมกดบุ๋ม (Pitting edema 2+) บริเวณขาทั้งสองข้าง, หายใจเหนื่อยหอบ, ฟังปอดได้ยิน Crepitation ชายปอด, I/O positive +1,200 ml",
                @"ภาวะสารน้ำเกิน (Fluid Overload Severity: NOC 0603) - ไม่มีอาการบวมกดบุ๋ม, ฟังปอดไม่มีเสียง Crepitation, หายใจปกติ SpO2 ≥ 96%",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินอาการบวมกดบุ๋ม (Pitting edema) และฟังเสียงปอดทุกเวร", @"all", true),
                    new NicNocActivityItem(@"บันทึกปริมาณน้ำเข้า-ออก (I/O) อย่างเคร่งครัด ชั่งน้ำหนักตัวทุกเช้า", @"all", true),
                    new NicNocActivityItem(@"ควบคุมปริมาณการดื่มน้ำและจำกัดอัตราการให้สารน้ำทาง IV ตามคำสั่งแพทย์อย่างเข้มงวด", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ยาขับปัสสาวะ (Diuretic) ตามแผนการรักษา และสังเกตปริมาณปัสสาวะที่ออก", @"morning", true),
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง 45 องศาเพื่อลดแรงต้านในปอดและช่วยให้หายใจได้สะดวกขึ้น", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ได้รับยา Lasix 40 mg IV ปัสสาวะออก 800 ml ใน 2 ชม. อาการเหนื่อยลดลง ฟังปอดเสียงใสขึ้น SpO2 98% on room air"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00214",
                @"ความไม่สุขสบายในผู้ป่วยระยะประคับประคอง (Impaired Comfort / Palliative Care)",
                @"12. Comfort (ความสุขสบาย)",
                @"ความปวดและการบรรเทา",
                @"โรคมะเร็งระยะลุกลาม / ความเจ็บปวดจากพยาธิสภาพของโรค / หายใจลำบาก / อ่อนล้า",
                @"ผู้ป่วยบ่นเหนื่อย อ่อนเพลีย ปวดกระดูก ไม่สบายตัว อยากพักผ่อน",
                @"นอนบนเตียง รูปร่างซูบผอม หายใจเหนื่อย มีอาการกระสับกระส่าย",
                @"สถานะความสุขสบาย (Comfort Status: NOC 2008) - ผู้ป่วยมีความสุขสบาย สีหน้าสงบ ปราศจากความเจ็บปวดรุนแรง หายใจราบเรียบขึ้น",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินอาการรบกวนความสุขสบาย (Pain, Dyspnea, Fatigue, Nausea) อย่างสม่ำเสมอ", @"all", true),
                    new NicNocActivityItem(@"ให้ยาบรรเทาปวดและยาขยายหลอดลม/ลดอาการหอบเหนื่อย (Morphine / Bronchodilator) ตามแผนการรักษา", @"all", true),
                    new NicNocActivityItem(@"เช็ดตัว ดูแลสุขวิทยาส่วนบุคคล พลิกตัวอย่างนุ่มนวล และประคองด้วยหมอนหนุนเพื่อความสุขสบาย", @"all", true),
                    new NicNocActivityItem(@"เปิดโอกาสและสนับสนุนให้ครอบครัวได้อยู่ดูแลเคียงข้างอย่างใกล้ชิด", @"all", true),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมให้สงบ อากาศถ่ายเทสะดวก และเปิดดนตรี/สวดมนต์ตามความเชื่อของผู้ป่วย", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): หลังให้การพยาบาล ผู้ป่วยนอนหลับพักผ่อนได้ สีหน้าสงบ ลมหายใจสม่ำเสมอ ญาติได้อยู่ดูแลข้างเตียงด้วยความสบายใจ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00311",
                @"การฟื้นฟูสภาพและสมรรถภาพทางกายในผู้ป่วยโรคหลอดเลือดสมอง (Stroke Rehabilitation & Functional Recovery)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"ระบบประสาทและสมอง",
                @"ความบกพร่องของระบบประสาทสั่งการ (Motor deficit) จากเนื้อสมองขาดเลือดหรือมีเลือดออกในสมอง, แขนขาอ่อนแรงครึ่งซีก (Hemiparesis/Hemiplegia), ภาวะเกร็งของกล้ามเนื้อ (Spasticity), และการสูญเสียการรับความรู้สึก",
                @"ผู้ป่วยและญาติบอกว่า แขนขาข้างที่มีอาการขยับไม่ได้/ยกไม่ขึ้น พลิกตัวลำบาก กลืนน้ำแล้วสำลัก กลัวว่าจะกลับมาเดินไม่ได้ กังวลเรื่องการเป็นภาระของครอบครัว",
                @"ผู้ป่วย Stroke มี Motor power แขนขาข้างซ้าย/ขวา Grade 1-2, ปากเบี้ยว สื่อสารไม่คล่อง (Dysphasia), มีข้อจำกัดในการเคลื่อนไหวบนเตียง Barthel ADL Index < 5 คะแนน (พึ่งพาผู้อื่นทั้งหมด), เสี่ยงต่อข้อไหล่หลุดหลวม (Shoulder subluxation) และปลายเท้าตก (Foot drop)",
                @"การฟื้นฟูสมรรถภาพระบบประสาท (Neuro-rehabilitation & Mobility: NOC 0208 / NOC 0909) - แขนขาข้างที่อ่อนแรงได้รับการจัดท่าถูกต้อง (Functional position) ไม่เกิดภาวะแทรกซ้อน (ข้อติดแข็ง, แผลกดทับ, หัวไหล่หลุดหลวม), สามารถพลิกตะแคงตัวและฝึกนั่งทรงตัวข้างเตียงได้, กลืนอาหารปลอดภัยไม่สำลัก",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดท่าแขนขาข้างที่อ่อนแรงให้อยู่ในท่าที่พร้อมทำงาน (Functional position) หนุนหมอนใต้ต้นแขนและมือเพื่อป้องกันข้อไหล่หลุดหลวม (Shoulder subluxation) และจัดปลายเท้าตั้งฉาก 90 องศาเพื่อป้องกันปลายเท้าตก (Foot drop)", @"all", true),
                    new NicNocActivityItem(@"ทำและสอนญาติทำกายภาพบำบัดฟื้นฟูข้อต่อโดยขยับแขนขาทุกข้ออย่างนุ่มนวล (Passive ROM exercises) อย่างน้อยวันละ 2-3 รอบ รอบละ 10-15 ครั้ง เพื่อป้องกันข้อติดแข็งและกระตุ้นการไหลเวียนโลหิต", @"morning", true),
                    new NicNocActivityItem(@"กระตุ้นและฝึกการพลิกตะแคงตัวบนเตียงทุก 2 ชั่วโมง (Bed mobility) ฝึกการใช้มือข้างดีช่วยพยุงมือข้างที่อ่อนแรง (Bobath concept) และฝึกการยกก้น (Bridging exercise) เตรียมพร้อมสำหรับการลุกนั่ง", @"all", true),
                    new NicNocActivityItem(@"ประเมินความสามารถในการกลืน (Swallowing assessment / Water swallow test) ก่อนให้อาหาร/น้ำ จัดท่านั่งตัวตรง 90 องศา ก้มคอเล็กน้อย (Chin tuck) ขณะกลืน และดูแลอาหารดัดแปลงตามระดับการกลืนเพื่อป้องกันการสำลักลงปอด (Aspiration pneumonia)", @"morning", true),
                    new NicNocActivityItem(@"ประสานงานร่วมกับทีมสหสาขาวิชาชีพ (นักกายภาพบำบัด นักกิจกรรมบำบัด และแพทย์เวชศาสตร์ฟื้นฟู) เพื่อวางแผนฟื้นฟูสมรรถภาพร่างกาย การทรงตัว และการฝึกพูด (Speech therapy)", @"afternoon", true),
                    new NicNocActivityItem(@"ให้กำลังใจ เสริมสร้างแรงจูงใจในการฟื้นฟูสภาพ แนะนำญาติให้มีส่วนร่วมในการทำกิจกรรมบำบัด และจัดสิ่งแวดล้อมเพื่อป้องกันอุบัติเหตุพลัดตกเตียง", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): แขนขาข้างที่อ่อนแรงได้รับการจัดท่า Functional position ถูกต้อง ปลายเท้าไม่ตก ไหล่ไม่หลุดหลวม สามารถฝึกทำ Passive ROM ได้ครบทุกข้อ ไม่มีข้อติดแข็ง เริ่มฝึกพลิกตัวและยกก้นบนเตียงได้ รับประทานอาหารทางสาย/อาหารดัดแปลงได้โดยไม่มีอาการสำลัก"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00205",
                @"การดูแลหลังได้รับสารทึบแสงและรังสีวินิจฉัย/รักษา (Post-Contrast Media & Radiation Nursing Care)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"หัตถการและรังสีวิทยา",
                @"การได้รับสารทึบแสงทางหลอดเลือดดำหรือแดง (Intravascular iodinated contrast media) ในการตรวจ CT Scan / Angiography / Interventional Radiology และผลข้างเคียงจากรังสีวินิจฉัย/รังสีรักษา",
                @"ผู้ป่วยบ่นร้อนวูบวาบตามร่างกาย คลื่นไส้ มีอาการคันตามผิวหนัง หรือบ่นปวดแสบตึงบริเวณที่ฉีดสารทึบแสง/หลอดเลือดดำ",
                @"ผู้ป่วยเพิ่งกลับจากการตรวจทางรังสีวิทยาที่ใช้สารทึบแสง (Contrast-enhanced CT / CAG / PTA / Embolization), มีรอยฉีดสารทึบแสงที่แขน/รอยเจาะหลอดเลือด (Puncture site), ผลเลือดเดิม Scr... mg/dL, eGFR... mL/min, V/S: BP 124/78 mmHg, PR 82 bpm, SpO2 98%",
                @"การทำงานของไตและปฏิกิริยาหลังได้รับสารทึบแสง/รังสี (Renal Function & Contrast Safety: NOC 0504 / NOC 1902) - ไม่เกิดภาวะไตวายเฉียบพลันจากสารทึบแสง (CIN), Urine output > 0.5-1 mL/kg/hr, ไม่เกิดปฏิกิริยาแพ้สารทึบแสงรุนแรง (Anaphylactoid reaction), บริเวณที่ฉีดสารทึบแสงไม่มีการรั่วซึม (Extravasation)",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินและติดตามสัญญาณชีพแรกรับกลับจากห้องรังสีวินิจฉัย/ห้องปฏิบัติการสวนหลอดเลือด และตรวจวัดซ้ำทุก 1-2 ชั่วโมง สังเกตอาการแพ้สารทึบแสง (ผื่นลมพิษ, ตาบวม, แน่นหน้าอก, หายใจมีเสียงหวีด Stridor)", @"all", true),
                    new NicNocActivityItem(@"ส่งเสริมและกระตุ้นการขับสารทึบแสงออกจากร่างกาย (Contrast clearance) โดยดูแลให้สารน้ำทางหลอดเลือดดำ (IV 0.9% NSS / Acetar 1-1.5 mL/kg/hr) ตามแผนการรักษา และกระตุ้นให้ผู้ป่วยดื่มน้ำเปล่ามากๆ 1,500 - 2,000 mL ใน 24 ชั่วโมงแรก (หากไม่มีข้อจำกัดเรื่องโรคหัวใจหรือไตวาย)", @"morning", true),
                    new NicNocActivityItem(@"บันทึกและติดตามปริมาณน้ำเข้า-ออกอย่างเคร่งครัด (Strict I/O) โดยติดตาม Urine output ทุกชั่วโมงหรือทุกเวร (เป้าหมาย ≥ 0.5 mL/kg/hr หรือ > 50 mL/hr) และสังเกตสี/ลักษณะของปัสสาวะ", @"all", true),
                    new NicNocActivityItem(@"ตรวจประเมินตำแหน่งที่ฉีดสารทึบแสงทางหลอดเลือดดำ (IV site) สังเกตอาการบวม แดง ร้อน ปวดตึง หากสงสัยสารทึบแสงรั่วออกนอกหลอดเลือด (Extravasation) ให้หยุดให้สารน้ำทันที ยกแขนสูง ประคบเย็น และรายงานแพทย์", @"all", true),
                    new NicNocActivityItem(@"เฝ้าระวังผลการตรวจการทำงานของไต (Serum Creatinine & eGFR) ซ้ำใน 48-72 ชั่วโมงหลังได้รับสารทึบแสง เพื่อคัดกรองภาวะ Contrast-Induced Nephropathy (CIN)", @"afternoon", true),
                    new NicNocActivityItem(@"สังเกตและบันทึกอาการข้างเคียงทางรังสี (คลื่นไส้ อาเจียน อ่อนเพลีย) จัดท่าศีรษะสูงป้องกันการสำลัก ดูแลให้ยาแก้อาเจียน (Antiemetic) ตามแผนการรักษา และให้ผู้ป่วยนอนหลับพักผ่อนอย่างเพียงพอ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยไม่มีอาการแพ้สารทึบแสง ไม่มีผื่นหรือหายใจขัด สัญญาณชีพคงที่ ปัสสาวะออกดีต่อเนื่อง > 60 mL/hr สีเหลืองใส ตำแหน่งที่ฉีดสารทึบแสงปกติ ไม่บวม ไม่มีการรั่วซึม แขนขาอุ่นดี รับประทานน้ำและอาหารได้"
            ));
            // === หมวด "เวชศาสตร์ฟื้นฟู" (4 แผนการพยาบาล) ===
            list.Add(new NicNocDiagnosisItem(
                @"00103",
                @"การกลืนบกพร่องและเสี่ยงต่อการสำลัก (Impaired Swallowing / Dysphagia Rehabilitation)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"เวชศาสตร์ฟื้นฟู",
                @"ความบกพร่องของระบบประสาทควบคุมการกลืน (Stroke/TBI/Parkinson), กล้ามเนื้อคอหอยอ่อนแรง, การลดลงของ Gag/Cough reflex หรือภาวะหลังถอดท่อช่วยหายใจ",
                @"ผู้ป่วยบอกว่ากลืนน้ำหรืออาหารลำบาก รู้สึกติดคอ มีอาการไอหรือสำลักเวลาดื่มน้ำ น้ำลายไหลซึมมุมปาก",
                @"ประเมินการกลืนข้างเตียง (Bedside Swallow Screen) พบไอ/เสียงพร่าเปียก (Wet/gurgly voice) หลังกลืนน้ำ, มีเศษอาหารค้างในกระพุ้งแก้ม (Pocketing), SpO2 ลดลงขณะกลืน, เสี่ยงต่อปอดอักเสบจากการสำลัก",
                @"ความสามารถในการกลืนและการป้องกันการสำลัก (Swallowing Status: NOC 1010 / Aspiration Prevention: NOC 1918) - ผู้ป่วยสามารถกลืนอาหารดัดแปลงระดับ IDDSI ที่เหมาะสมได้ปลอดภัย ไม่มีอาการไอ/สำลักหรือเสียงพร่าหลังกลืน, SpO2 ≥ 95%, ปอดไม่มีเสียงผิดปกติ และได้รับสารอาหาร/น้ำเพียงพอ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินความพร้อมและความสามารถในการกลืนข้างเตียง (Bedside Swallow Screen / Water Swallow Test) จัดอาหารดัดแปลงและสารเพิ่มความหนืด (Food thickener) ตามระดับมาตรฐาน IDDSI และฝึกท่ากลืนปลอดภัย (Chin tuck / ก้มคางชิดอก)", @"morning", true),
                    new NicNocActivityItem(@"จัดท่านั่งศีรษะและลำตัวตั้งตรง 90 องศาตลอดขณะรับประทานอาหารและคงท่าไว้อย่างน้อย 30-45 นาทีหลังรับประทาน พร้อมดูแลทำความสะอาดช่องปาก (Oral hygiene) ทุกมื้อเพื่อลดแบคทีเรียป้องกัน Aspiration pneumonia", @"all", true),
                    new NicNocActivityItem(@"ป้อนอาหารคำเล็กช้าๆ วางอาหารด้านที่แข็งแรง ตรวจช่องปากไม่ให้มีเศษอาหารค้าง (Oral pocketing) และเตรียมอุปกรณ์ดูดเสมหะพร้อมใช้งานข้างเตียงเสมอ", @"all", true),
                    new NicNocActivityItem(@"ประสานทีมเวชศาสตร์ฟื้นฟู นักแก้ไขการพูด/นักกิจกรรมบำบัด (ST/OT) เพื่อฝึกกล้ามเนื้อการกลืน (Oral motor exercises) และสอนญาติ/ผู้ดูแลเรื่องการเตรียมอาหารดัดแปลงและสัญญาณเตือนการสำลัก", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง ≥ 30 องศาตลอดคืน เฝ้าระวังภาวะสำลักเงียบ (Silent aspiration) เช่น ไข้ต่ำๆ หายใจเร็ว ไอตอนกลางคืน SpO2 ลดลง หรือเสียงปอดมี Crepitation", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยรับประทานอาหารดัดแปลงตามระดับ IDDSI ด้วยท่า Chin tuck ได้อย่างปลอดภัย ไม่ไอ ไม่สำลัก ไม่มีเสียงพร่าเปียกหลังกลืน ช่องปากสะอาด SpO2 97-99% ฟังปอดชัดเจนทั้งสองข้าง"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00009",
                @"ภาวะระบบประสาทอัตโนมัติทำงานผิดปกติและการฟื้นฟูผู้ป่วยบาดเจ็บไขสันหลัง (Autonomic Dysreflexia & SCI Rehabilitation)",
                @"9. Coping/Stress Tolerance (การเผชิญความเครียด)",
                @"เวชศาสตร์ฟื้นฟู",
                @"การบาดเจ็บไขสันหลังระดับ T6 ขึ้นไป (Spinal Cord Injury ≥ T6) ร่วมกับสิ่งกระตุ้นใต้ระดับพยาธิสภาพ เช่น กระเพาะปัสสาวะเต็ม ท้องผูก สายสวนหักพับ หรือแผลกดทับ",
                @"ผู้ป่วยบ่นปวดศีรษะตุบๆ รุนแรงเฉียบพลัน หน้าแดง คัดจมูก เหงื่อออกมากบริเวณใบหน้าและลำตัวส่วนบน รู้สึกใจสั่นหรือกระสับกระส่าย",
                @"ผู้ป่วยบาดเจ็บไขสันหลัง (SCI) พบความดันโลหิตพุ่งสูงเฉียบพลัน (SBP เพิ่มขึ้น > 20-40 mmHg จากค่าพื้นฐาน) ร่วมกับชีพจรช้า (Reflex bradycardia), ผิวหนังเหนือระดับบาดเจ็บแดงร้อนเหงื่อออก แต่ใต้ระดับบาดเจ็บเย็นซีด",
                @"ความสมดุลระบบประสาทอัตโนมัติและการฟื้นฟูการเคลื่อนไหว (Neurological Status: NOC 0909 / Mobility: NOC 0208) - ความดันโลหิตกลับสู่ระดับปกติภายใน 15-30 นาที ไม่มีภาวะแทรกซ้อนจากความดันสูง (Stroke/Seizure), ระบบขับถ่ายและผิวหนังปลอดภัย สามารถฝึกย้ายตัวและฟื้นฟูสภาพได้ตามแผน",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"เฝ้าระวังสัญญาณเตือน Autonomic Dysreflexia (ความดันโลหิตพุ่งสูง ปวดศีรษะตุบๆ หน้าแดง เหงื่อออก) หากเกิดอาการให้รีบจัดท่านั่งตัวตรง 90 องศา คลายเสื้อผ้า/เข็มขัดที่รัดแน่น ตรวจหาและแก้ไขสิ่งกระตุ้นทันที (ตรวจสายสวนปัสสาวะหักพับ/กระเพาะปัสสาวะเต็ม/อุจจาระอัดแน่น) และวัด BP ทุก 2-5 นาที", @"all", true),
                    new NicNocActivityItem(@"ดูแลโปรแกรมขับถ่ายปัสสาวะเป็นเวลา (Clean Intermittent Catheterization: CIC ทุก 4-6 ชม. ไม่ให้ Bladder > 400-500 mL) และโปรแกรมขับถ่ายอุจจาระสม่ำเสมอ (Scheduled Bowel Program) เพื่อป้องกันสิ่งกระตุ้น AD", @"all", true),
                    new NicNocActivityItem(@"ฝึกการย้ายตัวขึ้นรถเข็นอย่างปลอดภัย (Wheelchair transfer) ฝึกยกก้นลดแรงกดทุก 15-30 นาที (Pressure-relief push-ups) และฝึกการไอแบบช่วยกดหน้าท้อง (Assisted / Quad cough) เพื่อขับเสมหะ", @"morning", true),
                    new NicNocActivityItem(@"ทำกายภาพบำบัดขยับข้อต่อ (ROM exercise) ป้องกันข้อติดแข็ง สวมอุปกรณ์พยุงข้อเท้า/มือ (Splint) ตามแผนการฟื้นฟู และประสานทีมเวชศาสตร์ฟื้นฟู PT/OT", @"afternoon", true),
                    new NicNocActivityItem(@"พลิกตะแคงตัวทุก 2 ชั่วโมงตลอดคืน ตรวจประเมินผิวหนังบริเวณปุ่มกระดูก (ก้นกบ ส้นเท้า สะโพก) ไม่ให้เกิดรอยแดงหรือแผลกดทับ และเฝ้าระวังความดันโลหิต/อาการปวดศีรษะ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สัญญาณชีพคงที่ BP อยู่ในเกณฑ์ปกติ ไม่มีอาการปวดศีรษะหรือเหงื่อออกผิดปกติ กระเพาะปัสสาวะและลำไส้ระบายได้ดีตามตาราง ผิวหนังบริเวณปุ่มกระดูกปกติไม่เกิดแผลกดทับ ผู้ป่วยร่วมมือฝึกย้ายตัวและกายภาพบำบัดได้ดี"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00108",
                @"พร่องความสามารถในการดูแลตนเองและภาวะถดถอยของร่างกาย (Self-Care Deficit & Cardiopulmonary/Deconditioning Rehab)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"เวชศาสตร์ฟื้นฟู",
                @"ภาวะถดถอยของสมรรถภาพร่างกายจากการนอนโรงพยาบาลนาน (Hospital-associated deconditioning), ความทนทานต่อกิจกรรมลดลงจากโรคหัวใจและปอด, กล้ามเนื้ออ่อนแรง",
                @"ผู้ป่วยบอกว่าเหนื่อยง่าย อ่อนเพลีย ลุกเดินหรือทำกิจวัตรประจำวันเองไม่ไหว กลัวหน้ามืดหรือหกล้มเมื่อต้องลุกจากเตียง",
                @"คะแนน Barthel ADL Index ลดลง ต้องการความช่วยเหลือในการอาบน้ำ แต่งตัว ลุกยืน/เดิน, ขณะออกแรง HR เพิ่มขึ้นเร็ว SpO2 ลดลง หรือ Borg RPE > 4/10, มีภาวะกล้ามเนื้อลีบอ่อนแรงจากการนอนติดเตียง",
                @"ความสามารถในการทำกิจวัตรประจำวันและความทนทานต่อกิจกรรม (Self-Care: ADL NOC 0300 / Activity Tolerance NOC 0005) - ผู้ป่วยสามารถทำกิจวัตรประจำวันและฝึกเดินตามขั้นบันไดกิจกรรมได้เพิ่มขึ้นอย่างปลอดภัย โดย HR/BP/SpO2 อยู่ในเกณฑ์ปลอดภัย (SpO2 ≥ 92%, Borg RPE ≤ 3-4) และไม่เกิดอุบัติเหตุพลัดตกหกล้ม",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"วางแผนและฝึกกิจกรรมบำบัด/เดินฟื้นฟูแบบค่อยเป็นค่อยไป (Graded ADL & Ambulation) ประเมินระดับความเหนื่อยด้วย Borg RPE scale ร่วมกับวัด HR, BP และ SpO2 ก่อน-ระหว่าง-หลังกิจกรรม ร่วมกับทีม PT/OT", @"morning", true),
                    new NicNocActivityItem(@"สอนเทคนิคสงวนพลังงาน (Energy conservation techniques) การจัดลำดับงานสลับพัก การใช้อุปกรณ์ช่วยเดิน/อุปกรณ์ช่วยทำกิจวัตร (Walker/Adaptive aids) และฝึกการหายใจแบบห่อปาก/ใช้กะบังลม (Pursed-lip & Diaphragmatic breathing)", @"afternoon", true),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมปลอดภัยป้องกันพลัดตกหกล้ม สวมรองเท้ากันลื่น ตรวจประเมินภาวะความดันโลหิตตกเมื่อเปลี่ยนท่า (Orthostatic hypotension) ก่อนลุกยืนทุกครั้ง", @"all", true),
                    new NicNocActivityItem(@"ส่งเสริมการนอนหลับพักผ่อนอย่างเพียงพอในช่วงกลางคืน ลดสิ่งรบกวน และประเมินระดับความอ่อนล้าเพื่อปรับความหนักของโปรแกรมฟื้นฟูในวันถัดไป", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถลุกนั่ง เดินฝึกสมรรถภาพ และมีส่วนร่วมในการทำกิจวัตรประจำวันได้เพิ่มขึ้น สัญญาณชีพและ SpO2 คงที่ตลอดการฝึก Borg RPE อยู่ในระดับ 2-3 ไม่หอบเหนื่อย ไม่มีอาการหน้ามืดหรือหกล้ม"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00040",
                @"เสี่ยงต่อกลุ่มอาการจากการไม่ใช้งาน กล้ามเนื้อเกร็งและข้อติดแข็ง (Risk for Disuse Syndrome: Spasticity & Contracture Prevention)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"เวชศาสตร์ฟื้นฟู",
                @"การเคลื่อนไหวร่างกายลดลงเป็นเวลานาน ภาวะกล้ามเนื้อหดเกร็ง (Spasticity) จากรอยโรคระบบประสาทส่วนกลาง (Stroke/SCI/TBI) หรือการถูกจำกัดการเคลื่อนไหว",
                @"ผู้ป่วยและญาติบอกว่าแขนขาข้างที่อ่อนแรงมีอาการเกร็งแข็ง เหยียดออกยาก รู้สึกตึงปวดเวลาขยับข้อต่อ",
                @"ตรวจพบความตึงตัวกล้ามเนื้อเพิ่มขึ้น Modified Ashworth Scale (MAS) Grade 1+ ถึง 3, พิสัยการเคลื่อนไหวข้อ (ROM) เริ่มลดลงที่ข้อมือ ข้อศอก หรือข้อเท้า เสี่ยงข้อติดแข็ง (Contracture) และผิวหนังเสียดสีใต้เฝือกพยุง",
                @"การป้องกันภาวะแทรกซ้อนจากการไม่ใช้งานและการคงพิสัยข้อต่อ (Immobility Consequences: NOC 0204 / Joint Movement: NOC 0206) - ระดับการเกร็งกล้ามเนื้อ (MAS) ควบคุมได้ พิสัยการเคลื่อนไหวข้อต่อคงเดิมหรือไม่ลดลง ไม่เกิดข้อติดแข็ง (Contracture) และไม่มีแผลกดทับจากการใส่อุปกรณ์พยุง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินระดับความเกร็งของกล้ามเนื้อด้วย Modified Ashworth Scale (MAS) ทำการยืดเหยียดกล้ามเนื้ออย่างช้าๆ ค้างไว้ 20-30 วินาที (Slow sustained stretching) และตรวจผิวหนังทุกครั้งที่ใส่-ถอดอุปกรณ์พยุงข้อ (AFO / Resting hand splint)", @"all", true),
                    new NicNocActivityItem(@"ทำ Passive / Active-assistive ROM exercise ทุกข้อต่ออย่างนุ่มนวลวันละ 2-3 รอบ และประสานการให้ยาลดอาการเกร็ง (เช่น Baclofen/Tizanidine) ให้ตรงช่วงเวลาก่อนทำกายภาพบำบัดเพื่อผลลัพธ์สูงสุด", @"morning", true),
                    new NicNocActivityItem(@"จัดท่าทางเพื่อการฟื้นฟู (Functional / Anti-spasticity positioning) จัดท่านอนคว่ำหรือเหยียดสะโพก-เข่าตามข้อบ่งชี้ และกระตุ้นการลงน้ำหนักที่ข้อต่อตามแผนนักกายภาพบำบัด", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่าหนุนลดแรงกดบริเวณส้นเท้า ข้อศอก และตาตุ่ม (Heel/elbow offloading) ใส่ Resting splint ให้ได้แนวถูกต้องตลอดคืน และตรวจสีผิว/การไหลเวียนปลายมือปลายเท้า", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): อาการกล้ามเนื้อเกร็งลดลง พิสัยการเคลื่อนไหวข้อต่อ (ROM) คงสภาพดีไม่เกิดข้อติดแข็ง สามารถสวมใส่ AFO/Resting splint ได้ถูกต้อง ผิวหนังใต้เฝือกพยุงปกติไม่แดงหรือพอง"
            ));
            // === หมวด "การล้างไตและโรคไต" (4 แผนการพยาบาล) ===
            list.Add(new NicNocDiagnosisItem(
                @"00204",
                @"การไหลเวียนเลือดส่วนปลายไม่มีประสิทธิภาพและการดูแลเส้นฟอกเลือด (Ineffective Peripheral Tissue Perfusion: Dialysis Vascular Access AVF/AVG/DLC)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การล้างไตและโรคไต",
                @"การมีเส้นเลือดสำหรับฟอกเลือด (AVF/AVG) หรือสายสวนหลอดเลือดล้างไต (DLC/Permcath) เสี่ยงต่อการอุดตันจากลิ่มเลือด (Thrombosis), การตีบแคบ, เลือดออกหลังฟอกเลือด, ภาวะขาดเลือดปลายมือ (Steal syndrome) และการติดเชื้อ",
                @"ผู้ป่วยบอกว่ากังวลเรื่องเส้นฟอกเลือดจะตัน หรือบ่นปวดชาเย็นปลายนิ้วมือข้างที่มีเส้นฟอกเลือด / เจ็บบริเวณสายสวนฟอกเลือด",
                @"แขนข้างที่มี AVF/AVG มีรอยเจาะหลังฟอกเลือด ต้องคลำ Thrill และฟัง Bruit ทุกเวร, หรือมีสาย DLC/Permcath ที่คอ/หน้าอก ต้องดูแลแผลปลอดเชื้อและเฝ้าระวังเลือดซึม/บวมแดง",
                @"การไหลเวียนเลือดส่วนปลายและสภาพเส้นฟอกเลือดสมบูรณ์ (Tissue Perfusion: Peripheral NOC 0407 / Infection Severity NOC 0703) - AVF/AVG คลำ Thrill และฟังเสียง Bruit ได้ชัดเจนสม่ำเสมอ ปลายมืออุ่นดีไม่ชาเขียว (ไม่มี Steal syndrome), ไม่มีเลือดออกหรือ Hematoma และแผลสายสวน DLC/Permcath แห้งสะอาดไม่ติดเชื้อ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"คลำการสั่นสะเทือน (Thrill) และฟังเสียงฟู่ (Bruit) ของเส้นฟอกเลือด AVF/AVG ทุกเวร ติดป้ายห้ามวัดความดัน เจาะเลือด หรือเปิดเส้น IV แขนข้างที่มีเส้นฟอกเลือดอย่างเคร่งครัด (No BP / No IV / No Venipuncture)", @"all", true),
                    new NicNocActivityItem(@"ประเมินภาวะ Steal syndrome (มือเย็น ซีด ชา ปวดปลายนิ้ว Capillary refill > 3 วินาที) ตรวจสังเกตเลือดออก ก้อนเลือด (Hematoma) หรือโป่งพอง (Aneurysm) และตรวจความเรียบร้อยของแผลสายสวน DLC/Permcath ป้องกันการติดเชื้อ CLABSI", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบสภาพเส้นฟอกเลือดก่อนส่งไปห้องไตเทียม (Pre-HD access check) ตรวจความพร้อมผลเลือดก่อนฟอก (BUN/Cr/Electrolytes/CBC) และหลีกเลี่ยงการกดรัดแขน", @"morning", true),
                    new NicNocActivityItem(@"หลังกลับจากฟอกเลือด สังเกตจุดกดห้ามเลือดไม่ให้แน่นจนกดปิด Thrill ปลดสายรัดห้ามเลือดตามเวลาที่กำหนด ตรวจเช็กเลือดซึมและคลำ Thrill ซ้ำหลังคลายผ้าก๊อซ", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่าแขนข้างที่มีเส้นฟอกเลือดให้วางพักสบายไม่ถูกนอนทับหรือพับงอเป็นเวลานาน และเฝ้าระวังเลือดออกซ้ำ (Delayed oozing) ในช่วงกลางคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): เส้นฟอกเลือด AVF/AVG คลำ Thrill และฟัง Bruit ได้ชัดเจนดีทั้งเวร ปลายมืออุ่นสีชมพูไม่ชา ไม่มีเลือดออกหรือ Hematoma แผลสายสวน DLC/Permcath แห้งสะอาดไม่มีบวมแดงและไม่พบการติดเชื้อ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00200",
                @"เสี่ยงต่อความดันโลหิตต่ำและภาวะแทรกซ้อนจากการฟอกเลือด (Risk for Decreased Cardiac Tissue Perfusion: IDH & Dialysis Disequilibrium Syndrome)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การล้างไตและโรคไต",
                @"การดึงน้ำออกรวดเร็วระหว่างฟอกเลือด (Ultrafiltration rate สูง), น้ำหนักตัวที่เพิ่มขึ้นระหว่างรอบฟอก (IDWG) สูง, การรับประทานยาลดความดันก่อนฟอก และการลดลงของยูเรียในเลือดอย่างรวดเร็ว (Dialysis Disequilibrium Syndrome: DDS)",
                @"ผู้ป่วยบ่นวิงเวียน หน้ามืด คลื่นไส้ เป็นตะคริวที่น่อง หรือบ่นปวดศีรษะ ตาพร่า กระสับกระส่ายหลังกลับจากฟอกเลือด",
                @"ผู้ป่วยเพิ่งเสร็จสิ้นการฟอกเลือดด้วยเครื่องไตเทียม (Post-HD) หรือเตรียมส่งฟอกเลือด, มีโอกาสเกิดความดันโลหิตตก (IDH: SBP ลดลง ≥ 20 mmHg หรือ SBP < 90 mmHg), ตะคริวกล้ามเนื้อ หรืออาการทางระบบประสาทจาก DDS (ปวดศีรษะ อาเจียน สับสน ซึม ชัก)",
                @"การไหลเวียนโลหิตและสมดุลสารน้ำคงที่หลังฟอกเลือด (Circulation Status: NOC 0401 / Fluid Balance: NOC 0601) - สัญญาณชีพคงที่หลังฟอกเลือด (BP ≥ 100/60 mmHg) ไม่มีอาการหน้ามืด ตะคริว หรือความดันตกขณะเปลี่ยนท่า, ระดับความรู้สึกตัวดี GCS 15 ไม่มีอาการของภาวะ DDS",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ชั่งน้ำหนักก่อนฟอกเลือดเปรียบเทียบกับ Dry weight (ประเมิน IDWG) และตรวจสอบคำสั่งแพทย์เรื่องการงดยาลดความดันโลหิตก่อนฟอกเลือด (Hold antihypertensive medications pre-HD)", @"morning", true),
                    new NicNocActivityItem(@"ติดตามสัญญาณชีพหลังกลับจากฟอกเลือดทุก 15-30 นาทีในช่วง 1-2 ชั่วโมงแรก คัดกรองภาวะความดันตก (IDH) อาการหน้ามืด เหงื่อออก ตะคริว และเฝ้าระวังอาการทางระบบประสาทของภาวะ DDS (ปวดศีรษะ คลื่นไส้อาเจียน สับสน กระสับกระส่าย ชัก)", @"all", true),
                    new NicNocActivityItem(@"ประเมินภาวะความดันตกเมื่อเปลี่ยนท่า (Orthostatic BP) ก่อนอนุญาตให้ผู้ป่วยลุกเดินหลังฟอกเลือด หาก BP ตกให้รีบจัดท่านอนราบยกปลายเท้าสูง (Trendelenburg/Leg raise) ดูแลให้ 0.9% NSS bolus และรายงานแพทย์ทันที", @"afternoon", true),
                    new NicNocActivityItem(@"เฝ้าระวังเลือดออกช้าจากเส้นฟอกเลือด ติดตามสัญญาณชีพ อาการทางระบบประสาท (GCS/Neuro signs) และบันทึก I/O ตลอดคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): หลังฟอกเลือดผู้ป่วยสัญญาณชีพคงที่ BP อยู่ในเกณฑ์ปกติ ไม่มีอาการหน้ามืด ตะคริว หรือ Orthostatic hypotension รู้สึกตัวดี GCS 15 ไม่ปวดศีรษะ ไม่คลื่นไส้อาเจียน ไม่พบภาวะ DDS"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00266",
                @"เสี่ยงต่อการติดเชื้อในช่องท้องและแผลสายล้างไตทางช่องท้อง (Risk for Catheter/Peritoneal Site Infection: CAPD/APD & Peritonitis)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"การล้างไตและโรคไต",
                @"การมีสายล้างไตทางช่องท้อง (Tenckhoff catheter) คาอยู่เป็นทางเข้าของเชื้อโรค การปนเปื้อนระหว่างเปลี่ยนถ่ายน้ำยาล้างไต (Touch contamination) หรือการอักเสบติดเชื้อบริเวณรูเปิดสาย (Exit-site / Tunnel infection)",
                @"ผู้ป่วยบ่นปวดท้อง แน่นท้อง รู้สึกมีไข้ หนาวสั่น คลื่นไส้ หรือบ่นเจ็บแดงมีหนองซึมรอบรูเปิดสายล้างไตทางช่องท้อง",
                @"ผู้ป่วยล้างไตทางช่องท้อง (CAPD/APD) ต้องประเมินความใสของน้ำยากำไรที่ปล่อยออก (Effluent clarity) ทุกครั้ง หากน้ำยาขุ่น มีไฟบริน (Fibrin) ปวดท้องกดเจ็บ (Rebound tenderness) หรือ Exit-site บวมแดงมีหนอง บ่งชี้ภาวะติดเชื้อในช่องท้อง (PD Peritonitis)",
                @"การป้องกันและควบคุมการติดเชื้อในช่องท้องและแผลสายล้างไต (Infection Severity: NOC 0703 / Tissue Integrity: NOC 1101) - น้ำยาล้างไตที่ปล่อยออกใสปกติไม่มีตะกอนหรือไฟบริน ไม่มีอาการปวดท้องหรือไข้, แผลรูเปิดสายล้างไต (Exit-site) แห้งสะอาดไม่มีบวมแดงหนอง และได้สมดุลกำไรน้ำ (UF) ตามเป้าหมาย",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ปฏิบัติตามหลักปราศจากเชื้ออย่างเคร่งครัด (Strict aseptic technique) สวมหน้ากาก ล้างมือ 6 ขั้นตอนขณะเปลี่ยนถ่ายน้ำยา CAPD ตรวจสอบความใส/ขุ่นของน้ำยาที่ปล่อยออก (Effluent clarity), ตะกอนไฟบริน และบันทึกสมดุลกำไรน้ำ (UF balance) ทุกรอบ", @"all", true),
                    new NicNocActivityItem(@"คัดกรองภาวะเยื่อบุช่องท้องอักเสบ (Peritonitis: น้ำยาขุ่น ปวดท้อง ไข้ คลื่นไส้) หากสงสัยให้รีบเก็บน้ำยาส่งตรวจ Cell count/Differential, Gram stain และ Culture ทันที พร้อมบริหารยาปฏิชีวนะเข้าทางช่องท้อง (IP Antibiotics) ตามแผนการรักษา", @"all", true),
                    new NicNocActivityItem(@"ทำแผลรูเปิดสายล้างไตทางช่องท้อง (Sterile exit-site care) ด้วย 0.9% NSS หรือน้ำยาฆ่าเชื้อตามมาตรฐาน ทาครีมยาปฏิชีวนะป้องกันการติดเชื้อ (Mupirocin/Gentamicin cream) และยึดตรึงสาย (Catheter immobilization) ไม่ให้ดึงรั้ง", @"morning", true),
                    new NicNocActivityItem(@"ประเมินและทบทวนขั้นตอนการเปลี่ยนถ่ายน้ำยาและการดูแลแผลแบบสาธิตย้อนกลับ (Teach-back) กับผู้ป่วยและผู้ดูแลเพื่อป้องกันการปนเปื้อนเมื่อกลับบ้าน", @"afternoon", true),
                    new NicNocActivityItem(@"ตรวจสอบข้อต่อ Transfer set และสายเครื่องล้างไตอัตโนมัติ (APD cycler) ไม่ให้หักพับ รั่วซึม หรือเกิดสัญญาณเตือนการระบายน้ำยาขัดข้องตลอดคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): เปลี่ยนถ่ายน้ำยา CAPD/APD ได้เรียบร้อยตามหลักปลอดเชื้อ น้ำยาที่ปล่อยออกสีเหลืองใสไม่ขุ่น ไม่มีไฟบริน ได้กำไรน้ำ (UF) ตามเกณฑ์ ไม่มีไข้ ไม่ปวดท้อง แผล Exit-site แห้งสะอาดไม่บวมแดง"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00025",
                @"เสี่ยงต่อความไม่สมดุลของสารน้ำ เกลือแร่ และภาวะของเสียคั่ง (Risk for Imbalanced Fluid Volume: Uremic Complications & Hyperkalemia)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"การล้างไตและโรคไต",
                @"การทำงานของไตลดลงอย่างรุนแรง (ESRD/AKI) ไม่สามารถขับน้ำ โพแทสเซียม ฟอสเฟต กรด และของเสียยูเรียออกจากร่างกายได้ตามปกติ เสี่ยงน้ำท่วมปอด หัวใจเต้นผิดจังหวะจากโพแทสเซียมสูง และภาวะยูรีเมีย (Uremia)",
                @"ผู้ป่วยบ่นอ่อนเพลีย เบื่ออาหาร คลื่นไส้ คันตามผิวหนัง นอนราบไม่ได้ หรือรู้สึกใจสั่น แขนขาอ่อนแรง",
                @"ผลเลือดพบ BUN/Cr สูง, Serum K+ > 5.5 mEq/L, HCO3- ต่ำ (Metabolic acidosis), ฟอสเฟตสูง, มีอาการบวมกดบุ๋ม (Pitting edema), ฟังปอดมีเสียง Crepitation หรือพบสัญญาณ Uremic encephalopathy (ซึม สับสน Asterixis) / เลือดออกง่าย",
                @"ความสมดุลของสารน้ำ เกลือแร่ และความปลอดภัยจากภาวะยูรีเมีย (Fluid Balance: NOC 0601 / Electrolyte & Acid/Base Balance: NOC 0606) - ระดับโพแทสเซียม (K+ 3.5-5.0 mEq/L) และเกลือแร่อยู่ในเกณฑ์ปลอดภัย คลื่นไฟฟ้าหัวใจปกติ ไม่มีน้ำท่วมปอด (SpO2 ≥ 95%) และไม่เกิดภาวะแทรกซ้อนรุนแรงจากยูรีเมีย (Uremic encephalopathy/pericarditis/bleeding)",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ชั่งน้ำหนักตัวทุกเช้าเวลาเดียวกัน ติดตามผลเลือด BUN, Cr, K+, Na+, HCO3-, Ca2+, PO4 และดูแลอาหารโรคไตจำกัดโซเดียม โพแทสเซียม และฟอสเฟต (Renal low-K/Na/PO4 diet)", @"morning", true),
                    new NicNocActivityItem(@"บันทึก Strict I/O และจำกัดปริมาณน้ำดื่มตามแผนการรักษา เฝ้าระวังภาวะแทรกซ้อนจากของเสียคั่ง (Uremic encephalopathy: ซึม สับสน มือสั่น Asterixis, เยื่อหุ้มหัวใจอักเสบ Pericardial friction rub, เลือดออกง่าย) และติดตาม EKG คัดกรอง Hyperkalemia (Peaked T wave, Widened QRS)", @"all", true),
                    new NicNocActivityItem(@"บริหารยาจับฟอสเฟตพร้อมอาหาร (Phosphate binders), ยาขับโพแทสเซียม (Kalimate/SPS) หรือยาฉุกเฉินลดโพแทสเซียม (10% Calcium gluconate, RI + 50% Glucose) และเตรียมความพร้อมส่งฟอกเลือดฉุกเฉินหากมีข้อบ่งชี้ AEIOU", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูงเฝ้าระวังอาการหอบเหนื่อยตอนกลางคืน (Orthopnea/PND), ติดตาม SpO2 และดูแลผิวหนังชุ่มชื้นบรรเทาอาการคันจากของเสียคั่ง (Uremic pruritus)", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สมดุลน้ำและเกลือแร่ดีขึ้น ค่า K+ ลดลงสู่เกณฑ์ปลอดภัย คลื่นไฟฟ้าหัวใจปกติ หายใจสะดวกไม่มีอาการหอบเหนื่อยหรือน้ำท่วมปอด รู้สึกตัวดีไม่ซึมสับสน ไม่มีเลือดออกผิดปกติ"
            ));
            // === หมวด "วิกฤตและอายุรกรรม" (4 แผนการพยาบาล) ===
            list.Add(new NicNocDiagnosisItem(
                @"00030",
                @"การแลกเปลี่ยนก๊าซบกพร่องจากลิ่มเลือดอุดกั้นในปอด / ภาวะหายใจล้มเหลว (Impaired Gas Exchange: Acute PE / Respiratory Failure)",
                @"3. Elimination and Exchange (การขับถ่ายและการแลกเปลี่ยน)",
                @"วิกฤตและอายุรกรรม",
                @"การอุดกั้นหลอดเลือดแดงปอดจากลิ่มเลือด (Acute Pulmonary Embolism) ทำให้เกิดความไม่สมดุลระหว่างการระบายอากาศและการไหลเวียนเลือด (V/Q mismatch), ภาวะหัวใจห้องล่างขวาทำงานหนัก (RV strain) และเนื้อปอดแลกเปลี่ยนออกซิเจนลดลง",
                @"ผู้ป่วยบ่นหายใจเหนื่อยหอบเฉียบพลัน เจ็บหน้าอกแปลบเวลาหายใจเข้าลึกๆ (Pleuritic chest pain) ใจสั่น รู้สึกหวิวคล้ายจะเป็นลม",
                @"หายใจเร็ว RR > 24-30/min, SpO2 < 92-94% on room air, ชีพจรเต้นเร็ว Tachycardia HR > 100-110/min, ผล CTA chest พบลิ่มเลือดอุดกั้นในปอด (PE) หรือ ABG พบ Hypoxemia, ได้รับยาต้านการแข็งตัวของเลือด (Anticoagulant: Heparin/LMWH/DOAC)",
                @"ประสิทธิภาพการแลกเปลี่ยนก๊าซและความปลอดภัยจากการรักษาด้วยยาต้านการแข็งตัวของเลือด (Respiratory Status: Gas Exchange NOC 0402) - SpO2 ≥ 94-95%, RR 16-22/min, อาการหอบเหนื่อยและเจ็บหน้าอกลดลง สัญญาณชีพคงที่ และไม่เกิดภาวะเลือดออกรุนแรง (Major bleeding) จากยาต้านการแข็งตัวของเลือด",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ติดตามสัญญาณชีพ SpO2 อัตราและลักษณะการหายใจอย่างต่อเนื่อง ดูแลให้ Oxygen therapy ตามแผนการรักษาเพื่อคง SpO2 ≥ 94% จัดท่านอนศีรษะสูง 45 องศา (Semi-Fowler's) และเฝ้าระวังภาวะเลือดออก (Bleeding precautions: จ้ำเลือด ปัสสาวะเป็นเลือด ถ่ายดำ เลือดออกในสมอง) จากยา Anticoagulant/Thrombolytic", @"all", true),
                    new NicNocActivityItem(@"ติดตามผลตรวจ ABG, D-dimer, aPTT/INR (ปรับยา Heparin/Warfarin ตามเป้าหมาย), Troponin/BNP และคลื่นไฟฟ้าหัวใจประเมินภาวะหัวใจห้องล่างขวาทำงานหนัก (RV strain)", @"morning", true),
                    new NicNocActivityItem(@"จำกัดกิจกรรมบนเตียงในช่วงวิกฤตและค่อยๆ เพิ่มกิจกรรมตามความคงที่ของระบบไหลเวียนโลหิต (Hemodynamic stability) พร้อมแนะนำการป้องกันภาวะ DVT ซ้ำ", @"afternoon", true),
                    new NicNocActivityItem(@"เฝ้าระวังอาการทรุดลงเฉียบพลันตลอดคืน เช่น SpO2 ลดต่ำลง หัวใจเต้นเร็วผิดปกติ ความดันตก เจ็บหน้าอกรุนแรง หรือไอเป็นเลือด (Hemoptysis) และเตรียมอุปกรณ์ช่วยหายใจพร้อมใช้", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): การแลกเปลี่ยนก๊าซดีขึ้น SpO2 96-98% หายใจสะดวกขึ้น RR 18-20/min อาการเจ็บหน้าอกลดลง สัญญาณชีพคงที่ ผล aPTT/INR อยู่ในช่วงเป้าหมาย และไม่พบภาวะเลือดออกผิดปกติ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00029",
                @"ปริมาณเลือดที่สูบฉีดออกจากหัวใจลดลงและหัวใจเต้นผิดจังหวะ (Decreased Cardiac Output: Atrial Fibrillation / Arrhythmia)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"วิกฤตและอายุรกรรม",
                @"การนำไฟฟ้าหัวใจผิดปกติ (Atrial Fibrillation with RVR / Supraventricular or Ventricular Arrhythmia) ทำให้หัวใจห้องบนบีบตัวไม่มีประสิทธิภาพ อัตราการเต้นหัวใจเร็วหรือไม่สม่ำเสมอ และเสี่ยงเกิดลิ่มเลือดอุดตันสมอง",
                @"ผู้ป่วยบ่นใจสั่น หวิวๆ แน่นหน้าอก เหนื่อยง่ายเวลาออกแรง หรือมีอาการหน้ามืดวิงเวียนศีรษะ",
                @"Monitor EKG พบจังหวะหัวใจเต้นผิดจังหวะ (AF / Irregularly irregular rhythm) HR > 110-130/min, คลำชีพจรไม่สม่ำเสมอพบ Pulse deficit (Apical > Radial), ความดันโลหิตอาจต่ำลง ปลายมือปลายเท้าเย็น หรือปัสสาวะออกลดลง",
                @"ประสิทธิภาพการสูบฉีดเลือดของหัวใจและการควบคุมจังหวะหัวใจ (Cardiac Pump Effectiveness: NOC 0400) - อัตราการเต้นหัวใจควบคุมได้ในเกณฑ์เป้าหมาย (HR 60-100/min หรือกลับสู่ Sinus rhythm), สัญญาณชีพคงที่ ไม่มีอาการเจ็บหน้าอก หน้ามืด หรือปลายมือเย็น, ปัสสาวะออก ≥ 0.5 mL/kg/hr และไม่เกิดภาวะแทรกซ้อนลิ่มเลือดหรือเลือดออก",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ติดตามคลื่นไฟฟ้าหัวใจต่อเนื่อง (Continuous EKG monitoring) นับชีพจรยอดหัวใจเทียบชีพจรข้อมือ (Apical-Radial pulse deficit) ประเมินสัญญาณชีพและอวัยวะส่วนปลาย (ระดับความรู้สึกตัว สีผิว ปลายมืออุ่น ปัสสาวะ) บริหารยาควบคุมอัตรา/จังหวะหัวใจ (Beta-blocker/CCBs/Digoxin/Amiodarone) และเฝ้าระวังเลือดออกจากยาต้านการแข็งตัวของเลือด", @"all", true),
                    new NicNocActivityItem(@"ตรวจคลื่นไฟฟ้าหัวใจ 12-Lead EKG ตามแผนการรักษา ติดตามผลเกลือแร่ K+, Mg2+ (รักษาระดับ K+ > 4.0, Mg2+ > 2.0 ป้องกัน Arrhythmia) ค่า INR และการทำงานของต่อมไทรอยด์ (TFT)", @"morning", true),
                    new NicNocActivityItem(@"แนะนำหลีกเลี่ยงสิ่งกระตุ้นหัวใจเต้นเร็ว (กาเฟอีน แอลกอฮอล์ ความเครียด) และประเมินอาการหน้ามืดหรือความดันตกขณะเปลี่ยนท่า (Orthostatic check) หลังได้รับยาควบคุมชีพจร", @"afternoon", true),
                    new NicNocActivityItem(@"เฝ้าระวังอาการใจสั่น หอบเหนื่อย อัตราการเต้นหัวใจพุ่งสูง (RVR) และคัดกรองสัญญาณเตือนโรคหลอดเลือดสมองเฉียบพลัน (FAST / Stroke signs) ตลอดช่วงกลางคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): อัตราการเต้นหัวใจควบคุมได้ดี HR 72-88/min สัญญาณชีพคงที่ อาการใจสั่นและเหนื่อยลดลง ปลายมืออุ่นดี ปัสสาวะออกปกติ รู้สึกตัวดีไม่มีอาการทางระบบประสาทหรือภาวะเลือดออกผิดปกติ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00039",
                @"เสี่ยงต่อการสำลักจากการให้อาหารทางสายยาง (Risk for Aspiration: NG Tube / Enteral Feeding Care)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"วิกฤตและอายุรกรรม",
                @"การได้รับอาหารและยาทางสายยางให้อาหาร (Nasogastric / Orogastric tube) ร่วมกับระดับความรู้สึกตัวลดลง กล้ามเนื้อหูรูดหลอดอาหารหย่อน การเคลื่อนไหวของกระเพาะอาหารช้า หรือตำแหน่งสายยางเลื่อนหลุด",
                @"ผู้ป่วยหรือญาติกังวลเรื่องการสำลักอาหารทางสายยาง หรือผู้ป่วยบ่นแน่นท้อง คลื่นไส้ ระคายเคืองจมูกและลำคอ",
                @"ผู้ป่วยคาสาย NG tube เพื่อรับอาหารทางสาย (BD / Continuous enteral feeding), ต้องตรวจสอบตำแหน่งสาย ความลึกที่ขีดกำหนด และปริมาณอาหารค้างในกระเพาะอาหาร (GRV) ก่อนให้ทุกมื้อเพื่อป้องกันการสำลักลงปอด",
                @"การป้องกันการสำลักและภาวะโภชนาการที่เพียงพอ (Aspiration Prevention: NOC 1918 / Nutritional Status: NOC 1008) - รับอาหารและยาทางสายยางได้ครบตามแผนโดยไม่มีอาการไอ สำลัก อาเจียน หรือท้องอืด, GRV อยู่ในเกณฑ์ปลอดภัย (< 200-250 mL), SpO2 ≥ 95%, สาย NG อยู่ในตำแหน่งถูกต้องและไม่มีแผลกดทับที่รูจมูก",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ตรวจสอบตำแหน่งและความลึกของสาย NG tube (ขีดเครื่องหมายที่จมูก/ทดสอบเสียงลมหรือ pH) และประเมินปริมาณอาหารค้างในกระเพาะ (Gastric Residual Volume: GRV) ก่อนให้อาหารทุกมื้อ จัดศีรษะสูง 30-45 องศาตลอดเวลาที่ให้และคงไว้อย่างน้อย 30-60 นาทีหลังให้ พร้อมล้างสายด้วยน้ำสะอาด 30-50 mL ก่อนและหลังให้อาหาร/ยา", @"all", true),
                    new NicNocActivityItem(@"ดูแลความสะอาดช่องปากและฟัน (Oral hygiene) ทุกเช้า-เย็น เปลี่ยนพลาสเตอร์ยึดสายและตรวจผิวหนังบริเวณรูจมูกป้องกันแผลกดทับ (Nasal pressure injury) พร้อมฟังเสียงการทำงานของลำไส้ (Bowel sounds) และประเมินภาวะโภชนาการประจำวัน", @"morning", true),
                    new NicNocActivityItem(@"ติดตามภาวะไม่ทนต่ออาหารทางสายยาง (Feeding intolerance: ท้องเสีย ท้องอืด ปวดมวนท้อง คลื่นไส้อาเจียน หรืออาหารไหลย้อน) ปรับอัตราการหยดอาหารให้ช้าลงและรายงานแพทย์หาก GRV สูงซ้ำ", @"afternoon", true),
                    new NicNocActivityItem(@"ตรวจสอบการยึดตรึงสาย NG tube ให้มั่นคงป้องกันผู้ป่วยดึงสาย คงระดับหัวเตียงสูง ≥ 30 องศาตลอดคืน และสังเกตอาการไอ เสมหะปนอาหาร หรือ SpO2 ลดลง", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สาย NG tube อยู่ในตำแหน่งและความลึกเดิม ไม่มีแผลกดทับที่จมูก รับอาหารและยาทางสายได้ครบตามแผน GRV < 50 mL ไม่มีอาการไอ สำลัก อาเจียน หรือท้องอืด SpO2 97-99% ฟังปอดปกติ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00217",
                @"เสี่ยงต่อปฏิกิริยาแพ้รุนแรง (Risk for Allergic Reaction: Anaphylaxis & Drug/Chemo Hypersensitivity)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"วิกฤตและอายุรกรรม",
                @"การได้รับยาปฏิชีวนะ ยาเคมีบำบัด สารประกอบเลือด สารทึบแสง หรือสารก่อภูมิแพ้ที่มีโอกาสกระตุ้นปฏิกิริยาภูมิไวเกินเฉียบพลันชนิดรุนแรง (Anaphylaxis) และภาวะภูมิแพ้ซ้ำระยะสอง (Biphasic reaction)",
                @"ผู้ป่วยบ่นคันตามตัว ผื่นลมพิษขึ้นเร็ว แน่นหน้าอก กลืนลำบาก รู้สึกปากบวม ตาบวม หายใจไม่อิ่ม หรือหน้ามืดใจสั่นหลังเริ่มให้ยา",
                @"ตรวจพบผื่นลมพิษทั่วตัว (Urticaria), เปลือกตา/ริมฝีปากบวม (Angioedema), เสียงหายใจหวีด (Wheezing / Stridor), SpO2 ลดลง, ความดันโลหิตตกเฉียบพลัน (Anaphylactic shock) หรือปวดแสบแดงบริเวณเส้นเลือดที่ให้ยาเคมีบำบัด",
                @"การควบคุมและป้องกันปฏิกิริยาแพ้รุนแรงทั่วร่างกาย (Allergic Response: Systemic NOC 0705) - ไม่มีภาวะทางเดินหายใจอุดกั้น (Airway patent, SpO2 ≥ 95%), สัญญาณชีพคงที่ BP อยู่ในเกณฑ์ปกติ ผื่นลมพิษและอาการบวมยุบลง ไม่เกิดภาวะ Biphasic anaphylaxis ซ้ำภายใน 4-12 ชั่วโมง และไม่เกิดการรั่วซึมของยาเคมีบำบัด",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ตรวจสอบประวัติแพ้ยาและสายรัดข้อมือแพ้ยาอย่างเคร่งครัดก่อนบริหารยาทุกชนิด เฝ้าระวังสัญญาณแพ้รุนแรง (ผื่นลมพิษ ตาบวม/ปากบวม เสียง Stridor/Wheezing แน่นหน้าอก BP ตก) หากเกิดอาการให้หยุดยาต้นเหตุทันที เรียกทีมแพทย์ ให้ 0.1% Adrenaline IM หน้าขา ให้ออกซิเจนสูง และเปิดเส้นให้สารน้ำ 0.9% NSS ตามแนวทาง Anaphylaxis", @"all", true),
                    new NicNocActivityItem(@"บริหารยาป้องกันการแพ้ล่วงหน้า (Pre-medication: Antihistamine / Corticosteroid) ตรงเวลาตามแผนการรักษา และตรวจประเมินตำแหน่งเส้นเลือด IV site อย่างใกล้ชิดขณะให้ยาเคมีบำบัดเพื่อป้องกันการรั่วซึม (Extravasation)", @"morning", true),
                    new NicNocActivityItem(@"เฝ้าสังเกตอาการต่อเนื่องอย่างน้อย 4-12 ชั่วโมงหลังอาการสงบ เพื่อคัดกรองปฏิกิริยาแพ้ซ้ำระยะที่สอง (Biphasic anaphylactic reaction) พร้อมติดตาม V/S และ SpO2 เป็นระยะ", @"afternoon", true),
                    new NicNocActivityItem(@"ติดตามการเปิดโล่งของทางเดินหายใจ SpO2 ผื่นผิวหนังตลอดคืน บันทึกประวัติยาที่แพ้ลงเวชระเบียน/ระบบ HIS และติดสายรัดข้อมือแพ้ยาพร้อมให้คำแนะนำผู้ป่วย/ญาติ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ทางเดินหายใจโล่งดีไม่มี Stridor/Wheezing, SpO2 97-99%, สัญญาณชีพคงที่ BP ปกติ ผื่นลมพิษและอาการบวมยุบลง ไม่เกิดภาวะ Biphasic reaction ซ้ำ และบันทึกแจ้งเตือนประวัติแพ้ยาในระบบเรียบร้อยแล้ว"
            ));
            return list;
        }
    }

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

    // =========================================================================
    // Local-Only Google Gemini AI Nursing Assistant (v2.3.0 - Desktop Only)
    // =========================================================================
    public class GeminiResult {
        public bool Success { get; set; }
        public string Text { get; set; }
        public string ErrorMessage { get; set; }
        public long ElapsedMs { get; set; }
    }

    public static class GeminiNursingService {
        public const string DefaultModel = "gemini-3.5-flash-lite";

        public static readonly string[] PresetModels = new string[] {
            "gemini-3.5-flash-lite",
            "gemini-flash-lite-latest",
            "gemini-3.1-flash-lite",
            "gemini-3.5-flash",
            "gemini-2.5-flash"
        };

        public static string DetectPossiblePhiWarning(string text) {
            if (string.IsNullOrEmpty(text)) return null;
            List<string> hits = new List<string>();
            if (Regex.IsMatch(text, @"\bHN\s*[:.#\-]?\s*\d{4,}\b", RegexOptions.IgnoreCase)) {
                hits.Add("หมายเลข HN");
            }
            if (Regex.IsMatch(text, @"\b\d{13}\b") || Regex.IsMatch(text, @"\b\d-\d{4}-\d{5}-\d{2}-\d\b")) {
                hits.Add("เลขประจำตัวประชาชน 13 หลัก");
            }
            if (Regex.IsMatch(text, @"\b0[689]\d[- ]?\d{3}[- ]?\d{4}\b")) {
                hits.Add("เบอร์โทรศัพท์");
            }
            if (Regex.IsMatch(text, @"(?:^|[\s,])(?:นาย|นางสาว|นาง|น\.ส\.|ด\.ช\.|ด\.ญ\.)\s*[ก-๙]{2,}")) {
                hits.Add("คำนำหน้าและชื่อผู้ป่วย");
            }
            if (hits.Count == 0) return null;
            return string.Join(", ", hits.ToArray());
        }

        public static string StripPossiblePhi(string text) {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            s = Regex.Replace(s, @"\bHN\s*[:.#\-]?\s*\d{4,}\b", "HN [ซ่อน]", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\b\d-\d{4}-\d{5}-\d{2}-\d\b", "[ซ่อนเลขบัตร]");
            s = Regex.Replace(s, @"\b\d{13}\b", "[ซ่อนเลขบัตร]");
            s = Regex.Replace(s, @"\b0[689]\d[- ]?\d{3}[- ]?\d{4}\b", "[ซ่อนเบอร์โทร]");
            s = Regex.Replace(s, @"(?:^|[\s,])(?:นาย|นางสาว|นาง|น\.ส\.|ด\.ช\.|ด\.ญ\.)\s*[ก-๙]+(?:\s+[ก-๙]+)?", " ผู้ป่วย");
            return s.Trim();
        }

        public static GeminiResult GenerateNursingPlan(string apiKey, string model, string patientProblem, int formatIndex, int detailIndex, int diagCountIndex = 0) {
            Stopwatch sw = Stopwatch.StartNew();
            GeminiResult res = new GeminiResult();

            string key = (apiKey ?? "").Trim();
            if (string.IsNullOrEmpty(key)) {
                res.Success = false;
                res.ErrorMessage = "ยังไม่ได้ตั้งค่า Google Gemini API Key กรุณากดปุ่ม [⚙️ ตั้งค่า API Key] ด้านบนขวาเพื่อใส่คีย์ก่อนใช้งานครับ";
                return res;
            }

            string mdl = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
            string cleanProblem = (patientProblem ?? "").Trim();
            if (string.IsNullOrEmpty(cleanProblem)) {
                res.Success = false;
                res.ErrorMessage = "กรุณาพิมพ์อาการหรือปัญหาของผู้ป่วยก่อนครับ";
                return res;
            }

            string systemPrompt = BuildSystemPrompt(formatIndex, detailIndex, diagCountIndex);
            string scopeInstruction = "กรุณาวิเคราะห์ปัญหาและภาวะเสี่ยงของผู้ป่วยอย่างรอบด้าน แล้วร่างข้อวินิจฉัยทางการพยาบาลแยกทีละข้อให้ครอบคลุมทุกปัญหาสำคัญที่พบ (เรียงตามลำดับความเร่งด่วน)";
            if (diagCountIndex == 1) {
                scopeInstruction = "กรุณาเลือกเฉพาะ 1 ข้อวินิจฉัยทางการพยาบาลหลักที่สำคัญและเร่งด่วนที่สุด แล้วร่างบันทึกตามรูปแบบที่กำหนด";
            } else if (diagCountIndex == 2) {
                scopeInstruction = "กรุณาร่างข้อวินิจฉัยทางการพยาบาล 2-3 ข้อหลักที่สำคัญที่สุด เรียงตามลำดับความเร่งด่วน";
            } else if (diagCountIndex == 3) {
                scopeInstruction = "กรุณาร่างข้อวินิจฉัยทางการพยาบาลอย่างละเอียด 4-6 ข้อ ให้ครอบคลุมทั้งปัญหาที่เกิดขึ้นจริงทั้งหมด (Actual) และภาวะแทรกซ้อน/ความเสี่ยงที่ต้องเฝ้าระวัง (Risk/Potential) เรียงตามลำดับความสำคัญ";
            }
            string userPrompt = "ข้อมูลอาการ/ปัญหาผู้ป่วย:\n" + cleanProblem + "\n\n" + scopeInstruction;

            try {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch {}

                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(mdl) + ":generateContent";
                string payload = BuildRequestJson(systemPrompt, userPrompt, 0.3, 8192);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(payload);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Headers["x-goog-api-key"] = key;
                req.Timeout = 90000;
                req.ReadWriteTimeout = 90000;
                req.ContentLength = bodyBytes.Length;

                using (Stream reqStream = req.GetRequestStream()) {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }

                string respJson = "";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    respJson = sr.ReadToEnd();
                }

                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;

                string extracted = ExtractGeminiResponseText(respJson);
                if (string.IsNullOrWhiteSpace(extracted)) {
                    res.Success = false;
                    res.ErrorMessage = "AI ไม่ได้ส่งข้อความตอบกลับมา (อาจถูกบล็อกโดย Safety Filter หรือรูปแบบตอบกลับผิดพลาด) กรุณาลองปรับข้อความปัญหาแล้วลองใหม่ครับ";
                    return res;
                }

                res.Success = true;
                res.Text = SanitizeClinicalOutput(extracted);
                return res;
            } catch (WebException wex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = FormatWebError(wex, mdl);
                return res;
            } catch (Exception ex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = "เกิดข้อผิดพลาดในการเรียก Google Gemini API: " + ex.Message;
                return res;
            }
        }

        public static GeminiResult TestConnection(string apiKey, string model) {
            Stopwatch sw = Stopwatch.StartNew();
            GeminiResult res = new GeminiResult();
            string key = (apiKey ?? "").Trim();
            string mdl = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();

            if (string.IsNullOrEmpty(key)) {
                res.Success = false;
                res.ErrorMessage = "กรุณากรอก Google Gemini API Key ก่อนทดสอบครับ";
                return res;
            }

            try {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch {}

                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(mdl) + ":generateContent";
                string payload = BuildRequestJson("ตอบสั้นๆ เพียงคำว่า OK", "ทดสอบการเชื่อมต่อ", 0.0, 64);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(payload);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Headers["x-goog-api-key"] = key;
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.ContentLength = bodyBytes.Length;

                using (Stream reqStream = req.GetRequestStream()) {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }

                string respJson = "";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    respJson = sr.ReadToEnd();
                }

                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                string txt = ExtractGeminiResponseText(respJson);
                res.Success = true;
                res.Text = string.IsNullOrWhiteSpace(txt) ? "OK" : txt.Trim();
                return res;
            } catch (WebException wex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = FormatWebError(wex, mdl);
                return res;
            } catch (Exception ex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = "ทดสอบไม่สำเร็จ: " + ex.Message;
                return res;
            }
        }

        private static string BuildSystemPrompt(int formatIndex, int detailIndex, int diagCountIndex) {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("คุณคือพยาบาลวิชาชีพชำนาญการประจำหอผู้ป่วยในโรงพยาบาลไทย ทำหน้าที่ช่วยร่างแผนการพยาบาลและบันทึกทางการพยาบาลอย่างถูกต้องตามหลักวิชาการพยาบาลและมาตรฐานสากล (Focus Charting DAR / NANDA-I / NIC / NOC)");
            sb.AppendLine();
            sb.AppendLine("กฎบังคับที่ต้องปฏิบัติอย่างเคร่งครัด:");
            sb.AppendLine("1. เขียนเป็นภาษาไทยทางการแพทย์-การพยาบาลที่กระชับ เป็นมืออาชีพ และใช้ศัพท์ทางการแพทย์ภาษาอังกฤษในวงเล็บเฉพาะคำมาตรฐาน");
            sb.AppendLine("2. ห้ามใช้สัญลักษณ์ Markdown เช่น **, ##, ###, ``` และห้ามใช้เครื่องหมาย Backslash (\\) โดยเด็ดขาด ให้ใช้ข้อความธรรมดา (Plain Text) ที่วางลงระบบ HIS/e-PHIS ได้ทันที");
            sb.AppendLine("3. ห้ามแต่งเติมหรือสมมติค่าสัญญาณชีพ ผลแล็บ ปริมาณสารน้ำ หรือข้อมูลที่ผู้ใช้ไม่ได้ระบุ หากไม่มีข้อมูลให้เว้นช่องด้วยจุดสามจุด (...) เช่น BP .../... mmHg, T ... °C, Pain score .../10 เพื่อให้พยาบาลกรอกตามจริง");
            sb.AppendLine("4. แยกกิจกรรมการพยาบาลเป็นข้อๆ ทีละบรรทัด ขึ้นต้นด้วย \"- \" เพื่อให้พยาบาลอ่านง่ายและเลือกคัดลอกได้สะดวก");
            sb.AppendLine("5. ไม่ต้องเขียนคำทักทาย คำนำ หรือคำลงท้าย ให้แสดงเฉพาะเนื้อหาบันทึกการพยาบาลที่พร้อมใช้งานทันที");
            sb.AppendLine("6. ขอบเขตหน้าที่พยาบาลด้านการทำแผลของโรงพยาบาล (บังคับเคร่งครัด): พยาบาลไม่ได้เป็นผู้ทำแผลผ่าตัด ห้ามเขียนกิจกรรมให้พยาบาลทำแผลผ่าตัด ล้างแผลผ่าตัด หรือเปลี่ยนผ้าปิดแผลผ่าตัด ให้เขียนเฉพาะการสังเกตและประเมินแผลผ่าตัด (ดูความแห้งสะอาดของผ้าปิดแผล เลือด/สารคัดหลั่งซึม อาการปวด บวม แดง ร้อน กลิ่นผิดปกติ ระวังไม่ให้แผลเปียกน้ำ และรายงานแพทย์เมื่อพบความผิดปกติ) ส่วนการทำแผล (Wound dressing) ให้ระบุเป็นกิจกรรมการพยาบาลเฉพาะกรณีแผลกดทับ (Pressure injury) เท่านั้น");

            if (detailIndex == 1) {
                sb.AppendLine("7. ระดับความละเอียดต่อข้อวินิจฉัย: กระชับสั้น เน้นใจความสำคัญ 3-5 ข้อต่อหัวข้อ เหมาะสำหรับบันทึกด่วนใน e-PHIS");
            } else if (detailIndex == 2) {
                sb.AppendLine("7. ระดับความละเอียดต่อข้อวินิจฉัย: ละเอียดครบถ้วน ครอบคลุมการประเมิน การปฏิบัติการพยาบาล การให้ยา/หัตถการตามแผน การเฝ้าระวังภาวะแทรกซ้อน และการให้ความรู้ผู้ป่วย/ญาติ");
            } else {
                sb.AppendLine("7. ระดับความละเอียดต่อข้อวินิจฉัย: มาตรฐานหอผู้ป่วย ครอบคลุมชัดเจน 5-7 ข้อ อ่านง่ายนำไปใช้ได้จริง");
            }

            if (diagCountIndex == 1) {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: สร้างเฉพาะ 1 ข้อวินิจฉัยหลักที่สำคัญและเร่งด่วนที่สุดเท่านั้น");
            } else if (diagCountIndex == 2) {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: ต้องสร้างแยกเป็น 2-3 ข้อวินิจฉัยทางการพยาบาลสำคัญที่ครอบคลุมอาการหลัก เรียงตามลำดับความเร่งด่วน (ห้ามยุบรวมหลายปัญหาไว้ในข้อเดียว)");
            } else if (diagCountIndex == 3) {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: ต้องสร้างแยกเป็น 4-6 ข้อวินิจฉัยทางการพยาบาลอย่างครอบคลุม ทั้งปัญหาที่เกิดขึ้นจริงทั้งหมด (Actual Diagnoses) และภาวะเสี่ยง/ภาวะแทรกซ้อนที่ต้องเฝ้าระวัง (Risk/Potential Diagnoses เช่น การติดเชื้อ ภาวะช็อก พลัดตกหกล้ม แผลกดทับ สำลัก DVT สมดุลสารน้ำ-เกลือแร่ การเคลื่อนไหว การพร่องความรู้/วิตกกังวล) เรียงตามลำดับความเร่งด่วน ห้ามยุบรวมหลายปัญหาไว้ในข้อเดียว");
            } else {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: ต้องวิเคราะห์ปัญหาผู้ป่วยแบบองค์รวมและสร้างแยกเป็นหลายข้อวินิจฉัยให้ครอบคลุมทุกปัญหาและภาวะเสี่ยงสำคัญที่เกี่ยวข้องกับเคสนี้ (โดยทั่วไป 3-5 ข้อวินิจฉัย หรือตามความเหมาะสมของอาการ) เรียงตามลำดับความเร่งด่วนทางคลินิก (ABC/Hemodynamic -> ปวด/ติดเชื้อ/ภาวะแทรกซ้อนเฉียบพลัน -> ความปลอดภัย/การเคลื่อนไหว/ฟื้นฟู/การดูแลตนเอง/ความรู้) ห้ามยุบรวมหลายปัญหาไว้ในข้อเดียว");
            }

            sb.AppendLine();
            bool multiDiag = (diagCountIndex != 1);
            if (multiDiag) {
                sb.AppendLine("โครงสร้างการแบ่งหลายข้อวินิจฉัย (บังคับใช้กับทุกข้อ):");
                sb.AppendLine("- ขึ้นต้นแต่ละข้อวินิจฉัยด้วยบรรทัดหัวข้อ: [ข้อวินิจฉัยที่ 1], [ข้อวินิจฉัยที่ 2], [ข้อวินิจฉัยที่ 3], ... ตามลำดับ");
                sb.AppendLine("- คั่นระหว่างแต่ละข้อวินิจฉัยด้วยบรรทัดว่างและเส้นคั่น: ----------------------------------------");
                sb.AppendLine();
            }

            if (formatIndex == 1) {
                sb.AppendLine("รูปแบบผลลัพธ์ของแต่ละข้อวินิจฉัย (Focus Charting DAR แยก 3 เวร):");
                if (multiDiag) sb.AppendLine("[ข้อวินิจฉัยที่ 1]");
                sb.AppendLine("Focus: [ระบุข้อวินิจฉัยทางการพยาบาลเป็นภาษาไทย พร้อมชื่อภาษาอังกฤษในวงเล็บ]");
                sb.AppendLine("Goal: [ระบุเป้าหมายและเกณฑ์การประเมินผลที่วัดได้ชัดเจน]");
                sb.AppendLine("Data: [สรุปข้อมูลสนับสนุนที่เกี่ยวข้องกับข้อวินิจฉัยนี้ และเว้น ... สำหรับค่า V/S ที่ไม่ได้ระบุ]");
                sb.AppendLine("Action:");
                sb.AppendLine("[☀️ เวรเช้า]");
                sb.AppendLine("- ...");
                sb.AppendLine("[⛅ เวรบ่าย]");
                sb.AppendLine("- ...");
                sb.AppendLine("[🌙 เวรดึก]");
                sb.AppendLine("- ...");
                sb.AppendLine("Response: [ระบุการประเมินผลการพยาบาลและผลลัพธ์หลังให้การพยาบาล เว้น ... สำหรับค่าที่วัดจริง]");
            } else if (formatIndex == 2) {
                sb.AppendLine("รูปแบบผลลัพธ์ของแต่ละข้อวินิจฉัย (แผนการพยาบาลมาตรฐาน NANDA-I / NIC / NOC):");
                if (multiDiag) sb.AppendLine("[ข้อวินิจฉัยที่ 1]");
                sb.AppendLine("ข้อวินิจฉัยทางการพยาบาล (NANDA-I): [ระบุข้อวินิจฉัยภาษาไทยและภาษาอังกฤษพร้อมรหัส NANDA-I หากทราบ]");
                sb.AppendLine("ข้อมูลสนับสนุน (Defining Characteristics / Risk Factors):");
                sb.AppendLine("- ...");
                sb.AppendLine("เป้าหมายและเกณฑ์ผลลัพธ์ (NOC):");
                sb.AppendLine("- ...");
                sb.AppendLine("กิจกรรมการพยาบาล (NIC):");
                sb.AppendLine("- ...");
                sb.AppendLine("การประเมินผลการพยาบาล (Evaluation / Response):");
                sb.AppendLine("- ...");
            } else {
                sb.AppendLine("รูปแบบผลลัพธ์ของแต่ละข้อวินิจฉัย (Focus Charting DAR มาตรฐาน):");
                if (multiDiag) sb.AppendLine("[ข้อวินิจฉัยที่ 1]");
                sb.AppendLine("Focus: [ระบุข้อวินิจฉัยทางการพยาบาลเป็นภาษาไทย พร้อมชื่อภาษาอังกฤษในวงเล็บ]");
                sb.AppendLine("Goal: [ระบุเป้าหมายและเกณฑ์การประเมินผลที่วัดได้ชัดเจน]");
                sb.AppendLine("Data: [สรุปข้อมูลสนับสนุนที่เกี่ยวข้องกับข้อวินิจฉัยนี้ และเว้น ... สำหรับค่า V/S ที่ไม่ได้ระบุ]");
                sb.AppendLine("Action:");
                sb.AppendLine("- ...");
                sb.AppendLine("Response: [ระบุการประเมินผลการพยาบาลและผลลัพธ์หลังให้การพยาบาล เว้น ... สำหรับค่าที่วัดจริง]");
            }

            return sb.ToString();
        }

        private static string BuildRequestJson(string systemPrompt, string userPrompt, double temperature, int maxTokens) {
            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            if (!string.IsNullOrEmpty(systemPrompt)) {
                sb.Append("\"systemInstruction\":{\"parts\":[{\"text\":\"");
                sb.Append(SupabaseSyncClient.EscapeJson(systemPrompt));
                sb.Append("\"}]},");
            }
            sb.Append("\"contents\":[{\"role\":\"user\",\"parts\":[{\"text\":\"");
            sb.Append(SupabaseSyncClient.EscapeJson(userPrompt));
            sb.Append("\"}]}],");
            sb.Append("\"generationConfig\":{");
            sb.Append("\"temperature\":" + temperature.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ",");
            sb.Append("\"maxOutputTokens\":" + maxTokens.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sb.Append("}}");
            return sb.ToString();
        }

        private static string FormatWebError(WebException wex, string model) {
            int statusCode = 0;
            string errBody = "";
            try {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null) {
                    statusCode = (int)errResp.StatusCode;
                    using (Stream s = errResp.GetResponseStream()) {
                        if (s != null) {
                            using (StreamReader sr = new StreamReader(s, Encoding.UTF8)) {
                                errBody = sr.ReadToEnd();
                            }
                        }
                    }
                }
            } catch {}

            string apiMsg = ExtractJsonStringProperty(errBody, "message");
            if (statusCode == 400 && !string.IsNullOrEmpty(apiMsg) && apiMsg.IndexOf("API key", StringComparison.OrdinalIgnoreCase) >= 0) {
                return "API Key ไม่ถูกต้อง (HTTP 400): กรุณาตรวจสอบ Google Gemini API Key ในหน้าตั้งค่าอีกครั้ง\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode == 401 || statusCode == 403) {
                return "สิทธิ์การใช้งาน API Key ไม่ผ่าน (HTTP " + statusCode + "): กรุณาตรวจสอบว่าเปิดใช้งาน Generative Language API และคีย์ถูกต้อง\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode == 404) {
                return "ไม่พบโมเดล '" + model + "' (HTTP 404): กรุณาลองเปลี่ยนชื่อโมเดลเป็น gemini-3.5-flash-lite ในหน้าตั้งค่า\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode == 429) {
                return "ใช้งานเกินโควตาชั่วคราว (HTTP 429 Rate Limit): กรุณารอสัก 15-30 วินาทีแล้วลองใหม่ หรือสลับไปใช้โมเดล gemini-3.5-flash-lite\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode > 0) {
                return "Google Gemini API ตอบกลับผิดพลาด (HTTP " + statusCode + "): " + (!string.IsNullOrEmpty(apiMsg) ? apiMsg : wex.Message);
            }
            return "ไม่สามารถเชื่อมต่อ Google Gemini API ได้ (ตรวจสอบอินเทอร์เน็ต/Proxy ของโรงพยาบาล): " + wex.Message;
        }

        public static string ExtractGeminiResponseText(string json) {
            if (string.IsNullOrEmpty(json)) return "";
            int candIdx = FindJsonPropertyValueStart(json, "candidates", 0);
            if (candIdx < 0) return "";
            int partsIdx = FindJsonPropertyValueStart(json, "parts", candIdx);
            if (partsIdx < 0) return "";
            int arrStart = json.IndexOf('[', partsIdx);
            if (arrStart < 0) return "";

            StringBuilder result = new StringBuilder();
            int i = arrStart + 1;
            int len = json.Length;
            int arrayDepth = 1;

            while (i < len && arrayDepth > 0) {
                char c = json[i];
                if (c == '"') {
                    i = SkipJsonString(json, i);
                    continue;
                }
                if (c == '[') {
                    arrayDepth++;
                    i++;
                    continue;
                }
                if (c == ']') {
                    arrayDepth--;
                    i++;
                    continue;
                }
                if (c == '{' && arrayDepth == 1) {
                    int objEnd = FindMatchingBrace(json, i);
                    if (objEnd < 0) break;
                    string partObj = json.Substring(i, objEnd - i + 1);
                    if (!IsThoughtPart(partObj)) {
                        string txt = ExtractJsonStringProperty(partObj, "text");
                        if (!string.IsNullOrEmpty(txt)) {
                            if (result.Length > 0) result.Append("\n");
                            result.Append(txt);
                        }
                    }
                    i = objEnd + 1;
                    continue;
                }
                i++;
            }

            return result.ToString().Trim();
        }

        private static bool IsThoughtPart(string partObj) {
            int valIdx = FindJsonPropertyValueStart(partObj, "thought", 0);
            if (valIdx < 0) return false;
            int k = valIdx;
            while (k < partObj.Length && char.IsWhiteSpace(partObj[k])) k++;
            return (k + 4 <= partObj.Length && partObj.Substring(k, 4) == "true");
        }

        private static int FindJsonPropertyValueStart(string json, string propName, int startIndex) {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propName)) return -1;
            int len = json.Length;
            int i = startIndex;
            while (i < len) {
                if (json[i] == '"') {
                    int strStart = i + 1;
                    int strEnd = SkipJsonString(json, i) - 1;
                    if (strEnd < strStart) break;
                    string key = json.Substring(strStart, strEnd - strStart);
                    int next = strEnd + 1;
                    while (next < len && char.IsWhiteSpace(json[next])) next++;
                    if (next < len && json[next] == ':') {
                        if (key == propName) {
                            int valPos = next + 1;
                            while (valPos < len && char.IsWhiteSpace(json[valPos])) valPos++;
                            return valPos;
                        }
                        i = next + 1;
                        continue;
                    }
                    i = strEnd + 1;
                    continue;
                }
                i++;
            }
            return -1;
        }

        public static string ExtractJsonStringProperty(string json, string propName) {
            int valPos = FindJsonPropertyValueStart(json, propName, 0);
            if (valPos < 0 || valPos >= json.Length || json[valPos] != '"') return "";
            int strEnd = SkipJsonString(json, valPos) - 1;
            if (strEnd <= valPos) return "";
            string raw = json.Substring(valPos + 1, strEnd - valPos - 1);
            return SupabaseSyncClient.UnescapeJsonRaw(raw);
        }

        private static int SkipJsonString(string json, int quoteIndex) {
            int i = quoteIndex + 1;
            int len = json.Length;
            while (i < len) {
                char c = json[i];
                if (c == '\\') {
                    i += 2;
                    continue;
                }
                if (c == '"') {
                    return i + 1;
                }
                i++;
            }
            return len;
        }

        private static int FindMatchingBrace(string json, int openBraceIndex) {
            int depth = 0;
            int i = openBraceIndex;
            int len = json.Length;
            while (i < len) {
                char c = json[i];
                if (c == '"') {
                    i = SkipJsonString(json, i);
                    continue;
                }
                if (c == '{') depth++;
                else if (c == '}') {
                    depth--;
                    if (depth == 0) return i;
                }
                i++;
            }
            return -1;
        }

        private static string SanitizeClinicalOutput(string raw) {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            // Strip accidental markdown fences
            if (s.StartsWith("```")) {
                int firstNl = s.IndexOf('\n');
                if (firstNl > 0) s = s.Substring(firstNl + 1);
            }
            if (s.EndsWith("```")) {
                s = s.Substring(0, s.Length - 3);
            }
            // Strip accidental markdown bold markers and backslashes
            s = s.Replace("**", "");
            s = s.Replace("\\", "/");
            s = BedNotesManager.NormalizeNewlines(s.Trim());
            return s;
        }
    }

    public class GeminiApiSettingsDialog : Form {
        private ExpanderContext context;
        private TextBox txtApiKey;
        private CheckBox chkShowKey;
        private ComboBox cmbModel;
        private Label lblTestStatus;
        private Button btnTest;
        private Button btnSave;

        public GeminiApiSettingsDialog(ExpanderContext ctx) {
            this.context = ctx;
            this.Text = "⚙️ ตั้งค่า Google Gemini API (ใช้งานเฉพาะเครื่องนี้)";
            this.Size = new Size(560, 350);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            this.Icon = Program.GetAppIcon();

            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 56;
            pnlHeader.BackColor = Color.FromArgb(91, 33, 182);

            Label lblHead = new Label();
            lblHead.Text = "🤖 ตั้งค่า Google Gemini API (เฉพาะเครื่องนี้)";
            lblHead.Font = new Font("Leelawadee UI", 12f, FontStyle.Bold);
            lblHead.ForeColor = Color.White;
            lblHead.Location = new Point(16, 8);
            lblHead.AutoSize = true;
            pnlHeader.Controls.Add(lblHead);

            Label lblSub = new Label();
            lblSub.Text = "☁️ บันทึกบนเครื่องและซิงค์ Supabase Cloud (Row 103 เฉพาะโปรแกรม Desktop — ไม่แสดงบนเว็บ)";
            lblSub.Font = new Font("Leelawadee UI", 8.5f);
            lblSub.ForeColor = Color.FromArgb(221, 214, 254);
            lblSub.Location = new Point(18, 33);
            lblSub.AutoSize = true;
            pnlHeader.Controls.Add(lblSub);
            this.Controls.Add(pnlHeader);

            Label lblKey = new Label();
            lblKey.Text = "Google Gemini API Key (ขึ้นต้นด้วย AQ. หรือ AIza...):";
            lblKey.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblKey.ForeColor = Color.FromArgb(30, 41, 59);
            lblKey.Location = new Point(20, 72);
            lblKey.AutoSize = true;
            this.Controls.Add(lblKey);

            txtApiKey = new TextBox();
            txtApiKey.Location = new Point(20, 96);
            txtApiKey.Size = new Size(500, 28);
            txtApiKey.Font = new Font("Consolas", 10f);
            txtApiKey.UseSystemPasswordChar = true;
            txtApiKey.Text = (context != null) ? context.GeminiApiKey : "";
            this.Controls.Add(txtApiKey);

            chkShowKey = new CheckBox();
            chkShowKey.Text = "แสดงรหัส API Key";
            chkShowKey.Location = new Point(20, 129);
            chkShowKey.AutoSize = true;
            chkShowKey.ForeColor = Color.FromArgb(71, 85, 105);
            chkShowKey.CheckedChanged += (s, e) => {
                txtApiKey.UseSystemPasswordChar = !chkShowKey.Checked;
            };
            this.Controls.Add(chkShowKey);

            LinkLabel lnkGetKey = new LinkLabel();
            lnkGetKey.Text = "🔗 ขอคีย์ฟรีที่ Google AI Studio (aistudio.google.com)";
            lnkGetKey.Location = new Point(215, 130);
            lnkGetKey.AutoSize = true;
            lnkGetKey.LinkColor = Color.FromArgb(79, 70, 229);
            lnkGetKey.LinkClicked += (s, e) => {
                try { Process.Start(new ProcessStartInfo("https://aistudio.google.com/apikey") { UseShellExecute = true }); } catch {}
            };
            this.Controls.Add(lnkGetKey);

            Label lblModel = new Label();
            lblModel.Text = "โมเดล Gemini ที่ใช้งาน (แนะนำ gemini-3.5-flash-lite):";
            lblModel.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblModel.ForeColor = Color.FromArgb(30, 41, 59);
            lblModel.Location = new Point(20, 162);
            lblModel.AutoSize = true;
            this.Controls.Add(lblModel);

            cmbModel = new ComboBox();
            cmbModel.DropDownStyle = ComboBoxStyle.DropDown;
            cmbModel.Location = new Point(20, 186);
            cmbModel.Size = new Size(340, 28);
            cmbModel.Font = new Font("Segoe UI", 9.5f);
            cmbModel.Items.AddRange(GeminiNursingService.PresetModels);
            string curModel = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            cmbModel.Text = curModel;
            this.Controls.Add(cmbModel);

            btnTest = new Button();
            btnTest.Text = "🧪 ทดสอบเชื่อมต่อ";
            btnTest.Location = new Point(372, 185);
            btnTest.Size = new Size(148, 29);
            btnTest.BackColor = Color.FromArgb(224, 231, 255);
            btnTest.ForeColor = Color.FromArgb(55, 48, 163);
            btnTest.FlatStyle = FlatStyle.Flat;
            btnTest.FlatAppearance.BorderColor = Color.FromArgb(165, 180, 252);
            btnTest.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnTest.Cursor = Cursors.Hand;
            btnTest.Click += (s, e) => RunConnectionTest();
            this.Controls.Add(btnTest);

            lblTestStatus = new Label();
            lblTestStatus.Text = "พร้อมบันทึกค่า — กด 'ทดสอบเชื่อมต่อ' เพื่อตรวจสอบคีย์ก่อนใช้งานได้ทันที";
            lblTestStatus.Location = new Point(20, 224);
            lblTestStatus.Size = new Size(500, 36);
            lblTestStatus.ForeColor = Color.FromArgb(71, 85, 105);
            lblTestStatus.Font = new Font("Leelawadee UI", 8.5f);
            this.Controls.Add(lblTestStatus);

            Button btnPullCloud = new Button();
            btnPullCloud.Text = "☁️ ดึงคีย์จาก Cloud";
            btnPullCloud.Location = new Point(20, 268);
            btnPullCloud.Size = new Size(142, 34);
            btnPullCloud.BackColor = Color.FromArgb(240, 253, 250);
            btnPullCloud.ForeColor = Color.FromArgb(15, 118, 110);
            btnPullCloud.FlatStyle = FlatStyle.Flat;
            btnPullCloud.FlatAppearance.BorderColor = Color.FromArgb(153, 246, 228);
            btnPullCloud.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnPullCloud.Cursor = Cursors.Hand;
            btnPullCloud.Click += (s, e) => {
                if (context == null) return;
                lblTestStatus.ForeColor = Color.FromArgb(30, 64, 175);
                lblTestStatus.Text = "⏳ กำลังดึงคีย์จาก Supabase Cloud (Row 103)...";
                context.SyncAiConfigFromCloudAsync(() => {
                    if (!this.IsDisposed && this.IsHandleCreated) {
                        try {
                            this.BeginInvoke(new MethodInvoker(() => {
                                if (this.IsDisposed) return;
                                txtApiKey.Text = context.GeminiApiKey;
                                cmbModel.Text = context.GeminiModel;
                                if (!string.IsNullOrWhiteSpace(context.GeminiApiKey)) {
                                    lblTestStatus.ForeColor = Color.FromArgb(4, 120, 87);
                                    lblTestStatus.Text = "✅ ดึง Gemini API Key จาก Supabase Cloud เรียบร้อยแล้ว";
                                } else {
                                    lblTestStatus.ForeColor = Color.FromArgb(180, 83, 9);
                                    lblTestStatus.Text = "⚠️ ยังไม่พบคีย์บน Supabase Cloud (Row 103)";
                                }
                            }));
                        } catch {}
                    }
                });
            };
            this.Controls.Add(btnPullCloud);

            btnSave = new Button();
            btnSave.Text = "💾 บันทึก & ซิงค์ Cloud";
            btnSave.Location = new Point(248, 268);
            btnSave.Size = new Size(176, 34);
            btnSave.BackColor = Color.FromArgb(91, 33, 182);
            btnSave.ForeColor = Color.White;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnSave.Cursor = Cursors.Hand;
            btnSave.Click += (s, e) => {
                if (context != null) {
                    string keyVal = txtApiKey.Text.Trim();
                    string mdl = cmbModel.Text.Trim();
                    if (string.IsNullOrEmpty(mdl)) mdl = GeminiNursingService.DefaultModel;
                    bool synced = context.SaveAiConfigToCloud(keyVal, mdl);
                    if (synced) {
                        context.ShowNotification("บันทึกและซิงค์ Gemini API Key ขึ้น Supabase Cloud (Row 103) เรียบร้อยแล้ว");
                    }
                }
                this.DialogResult = DialogResult.OK;
                this.Close();
            };
            this.Controls.Add(btnSave);

            Button btnCancel = new Button();
            btnCancel.Text = "ยกเลิก";
            btnCancel.Location = new Point(432, 268);
            btnCancel.Size = new Size(88, 34);
            btnCancel.BackColor = Color.White;
            btnCancel.ForeColor = Color.FromArgb(51, 65, 85);
            btnCancel.FlatStyle = FlatStyle.Flat;
            btnCancel.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnCancel.Font = new Font("Leelawadee UI", 9.5f);
            btnCancel.Cursor = Cursors.Hand;
            btnCancel.Click += (s, e) => { this.DialogResult = DialogResult.Cancel; this.Close(); };
            this.Controls.Add(btnCancel);
        }

        private void RunConnectionTest() {
            string key = txtApiKey.Text.Trim();
            string mdl = string.IsNullOrWhiteSpace(cmbModel.Text) ? GeminiNursingService.DefaultModel : cmbModel.Text.Trim();
            if (string.IsNullOrEmpty(key)) {
                lblTestStatus.ForeColor = Color.FromArgb(185, 28, 28);
                lblTestStatus.Text = "⚠️ กรุณากรอก Google Gemini API Key ก่อนทดสอบครับ";
                return;
            }
            btnTest.Enabled = false;
            lblTestStatus.ForeColor = Color.FromArgb(30, 64, 175);
            lblTestStatus.Text = "⏳ กำลังทดสอบเชื่อมต่อกับ Google Gemini (" + mdl + ")...";

            ThreadPool.QueueUserWorkItem(_ => {
                GeminiResult res = GeminiNursingService.TestConnection(key, mdl);
                if (!this.IsDisposed && this.IsHandleCreated) {
                    try {
                        this.BeginInvoke(new MethodInvoker(() => {
                            if (this.IsDisposed) return;
                            btnTest.Enabled = true;
                            if (res.Success) {
                                lblTestStatus.ForeColor = Color.FromArgb(4, 120, 87);
                                lblTestStatus.Text = string.Format("✅ เชื่อมต่อสำเร็จ! โมเดล {0} พร้อมใช้งาน ({1:0.0} วินาที)", mdl, res.ElapsedMs / 1000.0);
                            } else {
                                lblTestStatus.ForeColor = Color.FromArgb(185, 28, 28);
                                lblTestStatus.Text = "❌ " + res.ErrorMessage;
                            }
                        }));
                    } catch {}
                }
            });
        }
    }

    public class AiNursingAssistantForm : Form {
        private ExpanderContext context;
        private int currentBed = 1;
        private volatile bool isGenerating = false;

        private Label lblKeyStatus;
        private Button btnConfigKey;
        private TextBox txtProblem;
        private ComboBox cmbFormat;
        private ComboBox cmbDiagCount;
        private ComboBox cmbDetail;
        private Button btnGenerate;
        private Label lblResultStatus;
        private TextBox txtResult;
        private ComboBox cmbBedSelector;
        private Button btnInsertBed;
        private Button btnCopy;
        private Panel pnlInputWrap;

        public AiNursingAssistantForm(ExpanderContext ctx) {
            this.context = ctx;
            InitializeUI();
            RefreshApiKeyStatus();
        }

        private void InitializeUI() {
            this.SuspendLayout();
            this.Text = "🤖 ผู้ช่วย AI สร้างแผนการพยาบาล (Google Gemini — เฉพาะเครื่องนี้)";
            Rectangle wa = (Screen.PrimaryScreen != null) ? Screen.PrimaryScreen.WorkingArea : new Rectangle(0, 0, 1280, 720);
            int initW = Math.Min(960, Math.Max(760, wa.Width - 40));
            int initH = Math.Min(700, Math.Max(540, wa.Height - 40));
            this.Size = new Size(initW, initH);
            this.MinimumSize = new Size(Math.Min(760, initW), Math.Min(520, initH));
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(248, 250, 252);
            this.Font = new Font("Leelawadee UI", 9.5f);
            this.Icon = Program.GetAppIcon();

            this.FormClosing += (s, e) => {
                if (e.CloseReason == CloseReason.UserClosing) {
                    e.Cancel = true;
                    this.Hide();
                }
            };

            // 1. Header Banner
            Panel pnlHeader = new Panel();
            pnlHeader.Dock = DockStyle.Top;
            pnlHeader.Height = 64;
            pnlHeader.BackColor = Color.FromArgb(91, 33, 182);

            Label lblTitle = new Label();
            lblTitle.Text = "🤖 ผู้ช่วย AI สร้างข้อวินิจฉัย กิจกรรม และประเมินผลการพยาบาล";
            lblTitle.Font = new Font("Leelawadee UI", 13f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.Location = new Point(16, 9);
            lblTitle.AutoSize = true;
            pnlHeader.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "Powered by Google Gemini API (ทำงานเฉพาะบนเครื่องนี้เท่านั้น ไม่แสดงบนเว็บ) • กด Ctrl+Enter เพื่อสั่งสร้างทันที";
            lblSub.Font = new Font("Leelawadee UI", 8.75f);
            lblSub.ForeColor = Color.FromArgb(221, 214, 254);
            lblSub.Location = new Point(18, 37);
            lblSub.AutoSize = true;
            pnlHeader.Controls.Add(lblSub);

            btnConfigKey = new Button();
            btnConfigKey.Text = "⚙️ ตั้งค่า API Key";
            btnConfigKey.Size = new Size(135, 34);
            btnConfigKey.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnConfigKey.Location = new Point(pnlHeader.Width - 150, 15);
            btnConfigKey.BackColor = Color.FromArgb(124, 58, 237);
            btnConfigKey.ForeColor = Color.White;
            btnConfigKey.FlatStyle = FlatStyle.Flat;
            btnConfigKey.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);
            btnConfigKey.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnConfigKey.Cursor = Cursors.Hand;
            btnConfigKey.Click += (s, e) => OpenApiSettings();
            pnlHeader.Controls.Add(btnConfigKey);

            lblKeyStatus = new Label();
            lblKeyStatus.AutoSize = true;
            lblKeyStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblKeyStatus.Font = new Font("Leelawadee UI", 8.5f, FontStyle.Bold);
            lblKeyStatus.ForeColor = Color.FromArgb(254, 240, 138);
            lblKeyStatus.Location = new Point(pnlHeader.Width - 335, 24);
            pnlHeader.Controls.Add(lblKeyStatus);

            pnlHeader.Resize += (s, e) => {
                btnConfigKey.Location = new Point(pnlHeader.ClientSize.Width - btnConfigKey.Width - 14, 15);
                lblKeyStatus.Location = new Point(btnConfigKey.Left - lblKeyStatus.Width - 12, 24);
            };

            // 2. PDPA Warning Banner
            Panel pnlPdpa = new Panel();
            pnlPdpa.Dock = DockStyle.Top;
            pnlPdpa.Height = 30;
            pnlPdpa.BackColor = Color.FromArgb(254, 243, 199);

            Label lblPdpa = new Label();
            lblPdpa.Text = "🛡️ ความปลอดภัยข้อมูลผู้ป่วย (PDPA): กรุณาระบุเฉพาะอาการ โรค สัญญาณชีพ หรือปัญหาผู้ป่วย — ห้ามระบุชื่อ-นามสกุล, HN หรือเลขบัตรประชาชน";
            lblPdpa.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblPdpa.ForeColor = Color.FromArgb(146, 64, 14);
            lblPdpa.Location = new Point(16, 6);
            lblPdpa.AutoSize = true;
            pnlPdpa.Controls.Add(lblPdpa);

            // 3. Bottom Action Bar
            Panel pnlBottom = new Panel();
            pnlBottom.Dock = DockStyle.Bottom;
            pnlBottom.Height = 56;
            pnlBottom.BackColor = Color.FromArgb(241, 245, 249);
            pnlBottom.Padding = new Padding(14, 10, 14, 10);

            Label lblBedPrompt = new Label();
            lblBedPrompt.Text = "ปลายทาง:";
            lblBedPrompt.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblBedPrompt.ForeColor = Color.FromArgb(51, 65, 85);
            lblBedPrompt.Location = new Point(12, 17);
            lblBedPrompt.AutoSize = true;
            pnlBottom.Controls.Add(lblBedPrompt);

            cmbBedSelector = new ComboBox();
            cmbBedSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbBedSelector.Location = new Point(76, 13);
            cmbBedSelector.Size = new Size(96, 28);
            cmbBedSelector.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            int maxBeds = (context != null) ? context.TotalBeds : 30;
            for (int i = 1; i <= maxBeds; i++) {
                cmbBedSelector.Items.Add(string.Format("เตียง {0:D2}", i));
            }
            if (cmbBedSelector.Items.Count > 0) cmbBedSelector.SelectedIndex = 0;
            cmbBedSelector.SelectedIndexChanged += (s, e) => {
                currentBed = cmbBedSelector.SelectedIndex + 1;
                UpdateInsertButtonText();
            };
            pnlBottom.Controls.Add(cmbBedSelector);

            btnInsertBed = new Button();
            btnInsertBed.Text = "➕ ต่อท้ายเตียง 01";
            btnInsertBed.Location = new Point(178, 10);
            btnInsertBed.Size = new Size(162, 36);
            btnInsertBed.BackColor = Color.FromArgb(13, 148, 136);
            btnInsertBed.ForeColor = Color.White;
            btnInsertBed.FlatStyle = FlatStyle.Flat;
            btnInsertBed.FlatAppearance.BorderSize = 0;
            btnInsertBed.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnInsertBed.Cursor = Cursors.Hand;
            btnInsertBed.Click += (s, e) => InsertResultToBed();
            pnlBottom.Controls.Add(btnInsertBed);

            btnCopy = new Button();
            btnCopy.Text = "📋 คัดลอก (e-PHIS)";
            btnCopy.Location = new Point(346, 10);
            btnCopy.Size = new Size(136, 36);
            btnCopy.BackColor = Color.FromArgb(37, 99, 235);
            btnCopy.ForeColor = Color.White;
            btnCopy.FlatStyle = FlatStyle.Flat;
            btnCopy.FlatAppearance.BorderSize = 0;
            btnCopy.Font = new Font("Leelawadee UI", 9.25f, FontStyle.Bold);
            btnCopy.Cursor = Cursors.Hand;
            btnCopy.Click += (s, e) => CopyResultToClipboard();
            pnlBottom.Controls.Add(btnCopy);

            Button btnHistoryBed = new Button();
            btnHistoryBed.Text = "📜 ประวัติเตียง";
            btnHistoryBed.Location = new Point(488, 10);
            btnHistoryBed.Size = new Size(102, 36);
            btnHistoryBed.BackColor = Color.White;
            btnHistoryBed.ForeColor = Color.FromArgb(15, 118, 110);
            btnHistoryBed.FlatStyle = FlatStyle.Flat;
            btnHistoryBed.FlatAppearance.BorderColor = Color.FromArgb(153, 246, 228);
            btnHistoryBed.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnHistoryBed.Cursor = Cursors.Hand;
            btnHistoryBed.Click += (s, e) => {
                if (context != null) context.ShowBedHistory(currentBed);
            };
            pnlBottom.Controls.Add(btnHistoryBed);

            Button btnClearAll = new Button();
            btnClearAll.Text = "🧹 ล้าง";
            btnClearAll.Location = new Point(596, 10);
            btnClearAll.Size = new Size(72, 36);
            btnClearAll.BackColor = Color.White;
            btnClearAll.ForeColor = Color.FromArgb(71, 85, 105);
            btnClearAll.FlatStyle = FlatStyle.Flat;
            btnClearAll.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClearAll.Font = new Font("Leelawadee UI", 9f, FontStyle.Bold);
            btnClearAll.Cursor = Cursors.Hand;
            btnClearAll.Click += (s, e) => {
                txtProblem.Clear();
                txtResult.Clear();
                lblResultStatus.Text = "ผลลัพธ์จาก AI จะแสดงที่นี่ — กรุณาตรวจทานและปรับให้ตรงกับผู้ป่วยจริงก่อนบันทึก";
                txtProblem.Focus();
            };
            pnlBottom.Controls.Add(btnClearAll);

            Button btnClose = new Button();
            btnClose.Text = "ปิด";
            btnClose.Size = new Size(64, 36);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Location = new Point(pnlBottom.Width - 76, 10);
            btnClose.BackColor = Color.White;
            btnClose.ForeColor = Color.FromArgb(51, 65, 85);
            btnClose.FlatStyle = FlatStyle.Flat;
            btnClose.FlatAppearance.BorderColor = Color.FromArgb(203, 213, 225);
            btnClose.Font = new Font("Leelawadee UI", 9f);
            btnClose.Cursor = Cursors.Hand;
            btnClose.Click += (s, e) => this.Hide();
            pnlBottom.Controls.Add(btnClose);

            pnlBottom.Resize += (s, e) => {
                btnClose.Location = new Point(pnlBottom.ClientSize.Width - btnClose.Width - 14, 10);
            };

            // 4. Top Input Panel + Draggable Splitter + Bottom Result Panel (no SplitContainer to prevent .NET 4.8 DPI/SplitterDistance crash)
            pnlInputWrap = new Panel();
            pnlInputWrap.Dock = DockStyle.Top;
            pnlInputWrap.Height = Math.Max(225, Math.Min(260, (int)(initH * 0.37)));
            pnlInputWrap.BackColor = Color.FromArgb(248, 250, 252);
            pnlInputWrap.Padding = new Padding(14, 8, 14, 8);

            FlowLayoutPanel pnlExamples = new FlowLayoutPanel();
            pnlExamples.Dock = DockStyle.Top;
            pnlExamples.AutoSize = true;
            pnlExamples.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            pnlExamples.WrapContents = true;
            pnlExamples.Padding = new Padding(0, 0, 0, 4);

            Label lblInputHead = new Label();
            lblInputHead.Text = "1) พิมพ์ปัญหา/อาการผู้ป่วย:";
            lblInputHead.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblInputHead.ForeColor = Color.FromArgb(30, 41, 59);
            lblInputHead.AutoSize = true;
            lblInputHead.Margin = new Padding(0, 4, 8, 2);
            pnlExamples.Controls.Add(lblInputHead);

            AddExampleChip(pnlExamples, "ตัวอย่าง: ปวดหลังผ่าตัด TKA", "ผู้ป่วยหลังผ่าตัด TKA วันที่ 1 บ่นปวดเข่ามาก Pain score 7/10 เข่าบวมตึงเล็กน้อย ยังไม่กล้างอเข่าหรือลงน้ำหนัก ไม่มีเลือดซึมผ้าก๊อซ");
            AddExampleChip(pnlExamples, "ตัวอย่าง: ไข้สูง/สงสัยติดเชื้อ", "ผู้ป่วยมีไข้สูงหนาวสั่น T 38.9 °C, PR 112 /min, RR 24 /min, BP 96/60 mmHg อ่อนเพลีย ปัสสาวะออกน้อย");
            AddExampleChip(pnlExamples, "ตัวอย่าง: ฟอกเลือด/น้ำเกิน", "ผู้ป่วย CKD ระยะสุดท้าย รอฟอกเลือด มีอาการเหนื่อยหอบ นอนราบไม่ได้ SpO2 93% ขาบวม 2+ มีเส้น AVF แขนซ้าย");
            AddExampleChip(pnlExamples, "ตัวอย่าง: ฟื้นฟู Stroke", "ผู้ป่วยหลังเป็น Ischemic stroke อ่อนแรงซีกขวา เกร็งเล็กน้อย กลืนน้ำแล้วไอสำลัก ต้องการฝึกฟื้นฟูและป้องกันแผลกดทับ");

            Panel pnlControls = new Panel();
            pnlControls.Dock = DockStyle.Bottom;
            pnlControls.Height = 76;
            pnlControls.Padding = new Padding(0, 6, 0, 0);

            Label lblFmt = new Label();
            lblFmt.Text = "รูปแบบ:";
            lblFmt.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblFmt.ForeColor = Color.FromArgb(51, 65, 85);
            lblFmt.Location = new Point(0, 10);
            lblFmt.AutoSize = true;
            pnlControls.Controls.Add(lblFmt);

            cmbFormat = new ComboBox();
            cmbFormat.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbFormat.Location = new Point(46, 6);
            cmbFormat.Size = new Size(195, 26);
            cmbFormat.Font = new Font("Leelawadee UI", 8.75f);
            cmbFormat.Items.AddRange(new object[] {
                "Focus Charting (DAR) — รวม 1 ชุด",
                "Focus Charting (DAR) — แยก 3 เวร",
                "แผนการพยาบาล NANDA-I / NIC / NOC"
            });
            cmbFormat.SelectedIndex = 0;
            pnlControls.Controls.Add(cmbFormat);

            Label lblCount = new Label();
            lblCount.Text = "จำนวนข้อ:";
            lblCount.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblCount.ForeColor = Color.FromArgb(51, 65, 85);
            lblCount.Location = new Point(249, 10);
            lblCount.AutoSize = true;
            pnlControls.Controls.Add(lblCount);

            cmbDiagCount = new ComboBox();
            cmbDiagCount.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDiagCount.Location = new Point(307, 6);
            cmbDiagCount.Size = new Size(200, 26);
            cmbDiagCount.Font = new Font("Leelawadee UI", 8.75f);
            cmbDiagCount.Items.AddRange(new object[] {
                "ครอบคลุมทุกปัญหา (3-5 ข้อ — แนะนำ)",
                "เฉพาะ 1 ข้อหลัก (สำคัญที่สุด)",
                "2-3 ข้อวินิจฉัยสำคัญ",
                "ครอบคลุมทั้งหมด + ภาวะเสี่ยง (4-6 ข้อ)"
            });
            cmbDiagCount.SelectedIndex = 0;
            pnlControls.Controls.Add(cmbDiagCount);

            Label lblDet = new Label();
            lblDet.Text = "ความละเอียด:";
            lblDet.Font = new Font("Leelawadee UI", 8.75f, FontStyle.Bold);
            lblDet.ForeColor = Color.FromArgb(51, 65, 85);
            lblDet.Location = new Point(515, 10);
            lblDet.AutoSize = true;
            pnlControls.Controls.Add(lblDet);

            cmbDetail = new ComboBox();
            cmbDetail.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbDetail.Location = new Point(585, 6);
            cmbDetail.Size = new Size(120, 26);
            cmbDetail.Font = new Font("Leelawadee UI", 8.75f);
            cmbDetail.Items.AddRange(new object[] {
                "มาตรฐาน (แนะนำ)",
                "กระชับสั้น (e-PHIS)",
                "ละเอียดครบถ้วน"
            });
            cmbDetail.SelectedIndex = 0;
            pnlControls.Controls.Add(cmbDetail);

            Label lblCtrlHint = new Label();
            lblCtrlHint.Text = "💡 พิมพ์ได้หลายอาการ/โรคพร้อมกัน AI จะแยกข้อวินิจฉัยครบทุกปัญหาตามลำดับความเร่งด่วน (Ctrl+Enter)";
            lblCtrlHint.Font = new Font("Leelawadee UI", 8.25f);
            lblCtrlHint.ForeColor = Color.FromArgb(100, 116, 139);
            lblCtrlHint.Location = new Point(0, 48);
            lblCtrlHint.AutoSize = true;
            pnlControls.Controls.Add(lblCtrlHint);

            btnGenerate = new Button();
            btnGenerate.Text = "✨ ให้ AI สร้างแผนการพยาบาล";
            btnGenerate.Size = new Size(220, 34);
            btnGenerate.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnGenerate.Location = new Point(pnlControls.Width - 220, 39);
            btnGenerate.BackColor = Color.FromArgb(109, 40, 217);
            btnGenerate.ForeColor = Color.White;
            btnGenerate.FlatStyle = FlatStyle.Flat;
            btnGenerate.FlatAppearance.BorderSize = 0;
            btnGenerate.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            btnGenerate.Cursor = Cursors.Hand;
            btnGenerate.Click += (s, e) => TriggerGenerate();
            pnlControls.Controls.Add(btnGenerate);

            pnlControls.Resize += (s, e) => {
                btnGenerate.Location = new Point(Math.Max(0, pnlControls.ClientSize.Width - btnGenerate.Width), 39);
            };

            txtProblem = new TextBox();
            txtProblem.Dock = DockStyle.Fill;
            txtProblem.Multiline = true;
            txtProblem.ScrollBars = ScrollBars.Vertical;
            txtProblem.HideSelection = false;
            txtProblem.Font = new Font("Leelawadee UI", 10.5f);
            txtProblem.BackColor = Color.White;
            txtProblem.ForeColor = Color.FromArgb(15, 23, 42);
            txtProblem.KeyDown += (s, e) => {
                if (e.Control && e.KeyCode == Keys.Enter) {
                    e.SuppressKeyPress = true;
                    TriggerGenerate();
                }
            };

            pnlInputWrap.Controls.Add(txtProblem);
            pnlInputWrap.Controls.Add(pnlControls);
            pnlInputWrap.Controls.Add(pnlExamples);
            pnlExamples.SendToBack();
            pnlControls.SendToBack();
            txtProblem.BringToFront();

            Splitter splitterMain = new Splitter();
            splitterMain.Dock = DockStyle.Top;
            splitterMain.Height = 6;
            splitterMain.MinSize = 140;
            splitterMain.MinExtra = 140;
            splitterMain.BackColor = Color.FromArgb(203, 213, 225);

            // --- Panel 2: AI Output Preview (Editable) ---
            Panel pnlResultWrap = new Panel();
            pnlResultWrap.Dock = DockStyle.Fill;
            pnlResultWrap.BackColor = Color.White;
            pnlResultWrap.Padding = new Padding(14, 8, 14, 10);

            Panel pnlResHead = new Panel();
            pnlResHead.Dock = DockStyle.Top;
            pnlResHead.Height = 28;

            Label lblResTitle = new Label();
            lblResTitle.Text = "2) ผลลัพธ์จาก AI (แก้ไขได้โดยตรงก่อนบันทึก):";
            lblResTitle.Font = new Font("Leelawadee UI", 9.5f, FontStyle.Bold);
            lblResTitle.ForeColor = Color.FromArgb(91, 33, 182);
            lblResTitle.Location = new Point(0, 4);
            lblResTitle.AutoSize = true;
            pnlResHead.Controls.Add(lblResTitle);

            lblResultStatus = new Label();
            lblResultStatus.Text = "ผลลัพธ์จาก AI จะแสดงที่นี่ — กรุณาตรวจทานและปรับให้ตรงกับผู้ป่วยจริงก่อนบันทึก";
            lblResultStatus.Font = new Font("Leelawadee UI", 8.5f);
            lblResultStatus.ForeColor = Color.FromArgb(100, 116, 139);
            lblResultStatus.Location = new Point(285, 5);
            lblResultStatus.AutoSize = true;
            pnlResHead.Controls.Add(lblResultStatus);

            txtResult = new TextBox();
            txtResult.Dock = DockStyle.Fill;
            txtResult.Multiline = true;
            txtResult.ScrollBars = ScrollBars.Vertical;
            txtResult.HideSelection = false;
            txtResult.Font = new Font("Leelawadee UI", 10.5f);
            txtResult.BackColor = Color.FromArgb(250, 250, 255);
            txtResult.ForeColor = Color.FromArgb(15, 23, 42);

            pnlResultWrap.Controls.Add(txtResult);
            pnlResultWrap.Controls.Add(pnlResHead);
            pnlResHead.SendToBack();
            txtResult.BringToFront();

            // Docking order (reverse Z-order: highest index docks first)
            this.Controls.Add(pnlResultWrap);
            this.Controls.Add(splitterMain);
            this.Controls.Add(pnlInputWrap);
            this.Controls.Add(pnlBottom);
            this.Controls.Add(pnlPdpa);
            this.Controls.Add(pnlHeader);

            this.Resize += (s, e) => {
                if (this.WindowState != FormWindowState.Minimized && pnlInputWrap != null) {
                    int available = this.ClientSize.Height - 64 - 30 - 56 - 6;
                    if (available > 280) {
                        int maxInputH = available - 140;
                        if (pnlInputWrap.Height > maxInputH) {
                            pnlInputWrap.Height = maxInputH;
                        }
                    }
                }
            };

            this.ResumeLayout(true);
        }

        private void AddExampleChip(FlowLayoutPanel parent, string label, string sampleText) {
            Button btn = new Button();
            btn.Text = label;
            btn.Font = new Font("Leelawadee UI", 8.25f);
            btn.BackColor = Color.FromArgb(237, 233, 254);
            btn.ForeColor = Color.FromArgb(91, 33, 182);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderColor = Color.FromArgb(196, 181, 253);
            btn.AutoSize = true;
            btn.Height = 24;
            btn.Margin = new Padding(2, 1, 2, 2);
            btn.Cursor = Cursors.Hand;
            btn.Click += (s, e) => {
                txtProblem.Text = sampleText;
                txtProblem.Focus();
                txtProblem.SelectionStart = txtProblem.Text.Length;
            };
            parent.Controls.Add(btn);
        }

        private void RefreshApiKeyStatus() {
            bool hasKey = (context != null && !string.IsNullOrWhiteSpace(context.GeminiApiKey));
            string mdl = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            if (hasKey) {
                lblKeyStatus.ForeColor = Color.FromArgb(167, 243, 208);
                lblKeyStatus.Text = "✅ พร้อมใช้ (" + mdl + ")";
            } else {
                lblKeyStatus.ForeColor = Color.FromArgb(254, 240, 138);
                lblKeyStatus.Text = "⚠️ ยังไม่ได้ใส่ Gemini API Key";
            }
            if (btnConfigKey != null) {
                lblKeyStatus.Location = new Point(btnConfigKey.Left - lblKeyStatus.Width - 12, 24);
            }
        }

        private void OpenApiSettings() {
            using (GeminiApiSettingsDialog dlg = new GeminiApiSettingsDialog(context)) {
                if (dlg.ShowDialog(this) == DialogResult.OK) {
                    RefreshApiKeyStatus();
                }
            }
        }

        private void UpdateInsertButtonText() {
            if (btnInsertBed != null) {
                btnInsertBed.Text = string.Format("➕ ต่อท้ายเตียง {0:D2}", currentBed);
            }
        }

        private void TriggerGenerate() {
            if (isGenerating) return;

            string apiKey = (context != null) ? context.GeminiApiKey : "";
            string model = (context != null && !string.IsNullOrWhiteSpace(context.GeminiModel)) ? context.GeminiModel : GeminiNursingService.DefaultModel;
            if (string.IsNullOrWhiteSpace(apiKey)) {
                DialogResult dr = MessageBox.Show(
                    "ยังไม่ได้ตั้งค่า Google Gemini API Key บนเครื่องนี้ครับ\n\nต้องการเปิดหน้าต่างตั้งค่าเพื่อใส่ API Key ตอนนี้เลยหรือไม่?",
                    "ต้องตั้งค่า Gemini API Key",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information
                );
                if (dr == DialogResult.Yes) {
                    OpenApiSettings();
                }
                return;
            }

            string problem = (txtProblem.Text ?? "").Trim();
            if (string.IsNullOrEmpty(problem)) {
                MessageBox.Show("กรุณาพิมพ์อาการหรือปัญหาของผู้ป่วยก่อนครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtProblem.Focus();
                return;
            }

            // PDPA / PII guard check
            string phiWarning = GeminiNursingService.DetectPossiblePhiWarning(problem);
            if (!string.IsNullOrEmpty(phiWarning)) {
                DialogResult phiDr = MessageBox.Show(
                    "ตรวจพบข้อมูลที่อาจระบุตัวตนผู้ป่วย: " + phiWarning + "\n\n" +
                    "เพื่อความปลอดภัยตาม PDPA ไม่ควรส่งชื่อผู้ป่วย, HN หรือเลขบัตรประชาชนไปยัง AI\n\n" +
                    "• กด [Yes] เพื่อให้ระบบตัดข้อมูลระบุตัวตนออกอัตโนมัติแล้วส่งต่อ\n" +
                    "• กด [No] เพื่อกลับไปแก้ไขข้อความเอง",
                    "คำเตือนความปลอดภัยข้อมูลผู้ป่วย (PDPA)",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning
                );
                if (phiDr == DialogResult.Yes) {
                    problem = GeminiNursingService.StripPossiblePhi(problem);
                    txtProblem.Text = problem;
                } else {
                    txtProblem.Focus();
                    return;
                }
            }

            int formatIdx = cmbFormat.SelectedIndex >= 0 ? cmbFormat.SelectedIndex : 0;
            int diagCountIdx = (cmbDiagCount != null && cmbDiagCount.SelectedIndex >= 0) ? cmbDiagCount.SelectedIndex : 0;
            int detailIdx = cmbDetail.SelectedIndex >= 0 ? cmbDetail.SelectedIndex : 0;

            isGenerating = true;
            btnGenerate.Enabled = false;
            btnGenerate.Text = "⏳ กำลังวิเคราะห์...";
            lblResultStatus.ForeColor = Color.FromArgb(79, 70, 229);
            lblResultStatus.Text = "⏳ กำลังส่งข้อมูลให้ Google Gemini (" + model + ") วิเคราะห์และร่างข้อวินิจฉัยทางการพยาบาล...";

            ThreadPool.QueueUserWorkItem(_ => {
                GeminiResult res = GeminiNursingService.GenerateNursingPlan(apiKey, model, problem, formatIdx, detailIdx, diagCountIdx);
                if (!this.IsDisposed && this.IsHandleCreated) {
                    try {
                        this.BeginInvoke(new MethodInvoker(() => {
                            if (this.IsDisposed) return;
                            isGenerating = false;
                            btnGenerate.Enabled = true;
                            btnGenerate.Text = "✨ ให้ AI สร้างแผนการพยาบาล";

                            if (res.Success) {
                                txtResult.Text = res.Text;
                                txtResult.SelectionStart = 0;
                                txtResult.ScrollToCaret();
                                int diagCount = CountGeneratedDiagnoses(res.Text);
                                lblResultStatus.ForeColor = Color.FromArgb(4, 120, 87);
                                if (diagCount > 0) {
                                    lblResultStatus.Text = string.Format("✅ สร้างเรียบร้อย {0} ข้อวินิจฉัย ด้วย {1} ({2:0.1} วินาที) — กรุณาตรวจทานก่อนบันทึก", diagCount, model, res.ElapsedMs / 1000.0);
                                } else {
                                    lblResultStatus.Text = string.Format("✅ สร้างเรียบร้อยด้วย {0} ({1:0.1} วินาที) — กรุณาตรวจทานก่อนบันทึก", model, res.ElapsedMs / 1000.0);
                                }
                            } else {
                                lblResultStatus.ForeColor = Color.FromArgb(185, 28, 28);
                                lblResultStatus.Text = "❌ สร้างไม่สำเร็จ (ดูรายละเอียดในหน้าต่างแจ้งเตือน)";
                                MessageBox.Show(res.ErrorMessage, "Google Gemini API", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            }
                        }));
                    } catch {}
                }
            });
        }

        private static int CountGeneratedDiagnoses(string text) {
            if (string.IsNullOrEmpty(text)) return 0;
            int count = Regex.Matches(text, @"(?m)^\[ข้อวินิจฉัยที่\s*\d+\]").Count;
            if (count > 0) return count;
            count = Regex.Matches(text, @"(?m)^Focus\s*:").Count;
            if (count > 0) return count;
            count = Regex.Matches(text, @"(?m)^ข้อวินิจฉัยทางการพยาบาล").Count;
            return count;
        }

        private void InsertResultToBed() {
            string text = (txtResult.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) {
                MessageBox.Show("ยังไม่มีข้อความผลลัพธ์จาก AI ให้แทรกลงเตียงครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (context != null) {
                context.InsertToBedNote(
                    currentBed,
                    BedNotesManager.NormalizeNewlines(text),
                    string.Format("ต่อท้ายแผนการพยาบาลจาก AI ลงเตียง {0:D2} เรียบร้อยแล้ว (คงข้อมูลเดิมครบถ้วน)", currentBed),
                    "🤖 สำรองก่อนแทรกแผนการพยาบาลจาก AI (ต่อท้าย)"
                );
            }
            this.Hide();
        }

        private void CopyResultToClipboard() {
            string text = (txtResult.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) {
                MessageBox.Show("ยังไม่มีข้อความผลลัพธ์จาก AI ให้คัดลอกครับ", "แจ้งเตือน", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try {
                Clipboard.SetDataObject(BedNotesManager.NormalizeNewlines(text), true, 5, 50);
                if (context != null) {
                    context.ShowNotification("คัดลอกแผนการพยาบาลจาก AI ลงคลิปบอร์ดเรียบร้อยแล้ว");
                }
            } catch {}
        }

        public void ShowAndFocus(int bedNum = 1) {
            int maxBeds = (context != null) ? context.TotalBeds : 30;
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
            UpdateInsertButtonText();
            RefreshApiKeyStatus();

            if (context != null) {
                context.SyncAiConfigFromCloudAsync(() => {
                    if (!this.IsDisposed && this.IsHandleCreated) {
                        try {
                            this.BeginInvoke(new MethodInvoker(() => {
                                if (!this.IsDisposed) RefreshApiKeyStatus();
                            }));
                        } catch {}
                    }
                });
            }

            this.Show();
            this.WindowState = FormWindowState.Normal;
            this.BringToFront();
            this.Activate();
            if (txtProblem != null) txtProblem.Focus();
        }
    }

}
