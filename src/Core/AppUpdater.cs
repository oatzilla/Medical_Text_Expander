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
    // ระบบตรวจสอบและอัปเดตโปรแกรมอัตโนมัติผ่าน GitHub (Auto-Updater)
    // =========================================================================
    public class UpdateInfo {
        public string Version { get; set; }
        public string ReleaseDate { get; set; }
        public string Changelog { get; set; }
        public string DownloadUrl { get; set; }
    }

    public static class AppUpdater {
        public const string DefaultVersion = "2.4.3";
        private static string _resolvedVersion = null;

        public static string CurrentVersion {
            get {
                if (_resolvedVersion != null) return _resolvedVersion;
                try {
                    System.Reflection.Assembly asm = typeof(AppUpdater).Assembly;

                    // 1. Primary source of truth: AssemblyInformationalVersion baked into this .exe binary
                    // (Never trust external version.json over the running binary, or stale CDN version.json causes update loops)
                    var infoAttr = Attribute.GetCustomAttribute(asm, typeof(System.Reflection.AssemblyInformationalVersionAttribute))
                        as System.Reflection.AssemblyInformationalVersionAttribute;
                    if (infoAttr != null && !string.IsNullOrEmpty(infoAttr.InformationalVersion)) {
                        _resolvedVersion = infoAttr.InformationalVersion.Trim().TrimStart('v', 'V');
                        return _resolvedVersion;
                    }

                    // 2. Fallback: Assembly Version baked into this .exe binary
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
                NetworkBootstrap.Initialize();

                UpdateInfo info = null;

                // 1. Prefer GitHub Releases API (releases/latest) first so we only offer updates whose .exe asset is actually published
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
                        if (relInfo != null && !string.IsNullOrEmpty(relInfo.Version)) {
                            info = relInfo;
                        }
                    }
                } catch { }

                // 2. Fallback to version.json if Releases API is unavailable or rate-limited
                if (info == null || string.IsNullOrEmpty(info.Version)) {
                    string json = "";
                    using (WebClient client = new WebClient()) {
                        client.Encoding = Encoding.UTF8;
                        client.Headers["User-Agent"] = "MedicalTextExpander-AutoUpdater";
                        client.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                        client.Headers["Pragma"] = "no-cache";
                        if (!string.IsNullOrEmpty(token)) {
                            client.Headers["Authorization"] = "token " + token.Trim();
                        }

                        try {
                            json = client.DownloadString(rawUrl);
                        } catch {
                            try {
                                json = client.DownloadString(ghRawUrl);
                            } catch {
                                client.Headers["Accept"] = "application/vnd.github.v3.raw";
                                json = client.DownloadString(apiUrl);
                            }
                        }
                    }
                    info = ParseVersionJson(json, repo);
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

                    // Also download matching version.json from the release (never overwrite with an older CDN-cached version.json)
                    string tempVersionPath = Path.Combine(currentDir, "version_new.json");
                    string targetVersionPath = Path.Combine(currentDir, "version.json");
                    bool hasNewVersionJson = false;
                    try {
                        using (WebClient vClient = new WebClient()) {
                            vClient.Encoding = Encoding.UTF8;
                            vClient.Headers["User-Agent"] = "MedicalTextExpander-AutoUpdater";
                            vClient.Headers["Cache-Control"] = "no-cache, no-store, must-revalidate";
                            if (!string.IsNullOrEmpty(token)) {
                                vClient.Headers["Authorization"] = "token " + token.Trim();
                            }
                            string vUrl = string.Format("https://github.com/{0}/releases/download/v{1}/version.json", repo.Trim(), targetVersion.TrimStart('v', 'V'));
                            string vJsonContent = "";
                            try {
                                vJsonContent = vClient.DownloadString(vUrl);
                            } catch {
                                string fallbackUrl = string.Format("https://raw.githubusercontent.com/{0}/main/version.json?t={1}", repo.Trim(), DateTime.UtcNow.Ticks);
                                vJsonContent = vClient.DownloadString(fallbackUrl);
                            }
                            string fetchedVer = ExtractJsonValue(vJsonContent, "version");
                            if (!string.IsNullOrEmpty(fetchedVer) && !IsNewerVersion(targetVersion, fetchedVer)) {
                                File.WriteAllText(tempVersionPath, vJsonContent, new UTF8Encoding(false));
                                hasNewVersionJson = true;
                            }
                        }
                    } catch {}

                    int currentPid = Process.GetCurrentProcess().Id;
                    StringBuilder bat = new StringBuilder();
                    bat.AppendLine("@echo off");
                    bat.AppendLine("chcp 65001 >nul");
                    bat.AppendLine("setlocal enabledelayedexpansion");
                    bat.AppendLine("set /a tries=0");
                    bat.AppendLine(":waitpid");
                    bat.AppendLine(string.Format("tasklist /FI \"PID eq {0}\" 2>nul | find \"{0}\" >nul", currentPid));
                    bat.AppendLine("if errorlevel 1 goto copyexe");
                    bat.AppendLine("set /a tries+=1");
                    bat.AppendLine("if !tries! GEQ 8 (");
                    bat.AppendLine(string.Format("  taskkill /F /PID {0} >nul 2>&1", currentPid));
                    bat.AppendLine("  timeout /t 1 /nobreak >nul");
                    bat.AppendLine("  goto copyexe");
                    bat.AppendLine(")");
                    bat.AppendLine("timeout /t 1 /nobreak >nul");
                    bat.AppendLine("goto waitpid");
                    bat.AppendLine(":copyexe");
                    bat.AppendLine("set /a ctry=0");
                    bat.AppendLine(":copyloop");
                    bat.AppendLine(string.Format("copy /y \"{0}\" \"{1}\" >nul 2>&1", tempExePath, currentExePath));
                    bat.AppendLine("if not errorlevel 1 goto copydone");
                    bat.AppendLine("set /a ctry+=1");
                    bat.AppendLine("if !ctry! GEQ 12 goto launch");
                    bat.AppendLine("timeout /t 1 /nobreak >nul");
                    bat.AppendLine("goto copyloop");
                    bat.AppendLine(":copydone");
                    bat.AppendLine(string.Format("del \"{0}\" >nul 2>&1", tempExePath));
                    if (hasNewVersionJson) {
                        bat.AppendLine(string.Format("copy /y \"{0}\" \"{1}\" >nul 2>&1", tempVersionPath, targetVersionPath));
                        bat.AppendLine(string.Format("del \"{0}\" >nul 2>&1", tempVersionPath));
                    }
                    bat.AppendLine(":launch");
                    bat.AppendLine(string.Format("start \"\" \"{0}\" /restart", currentExePath));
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
                        try { Application.Exit(); } catch {}
                        Environment.Exit(0);
                    };
                    if (!progressForm.IsDisposed && progressForm.IsHandleCreated) {
                        progressForm.BeginInvoke(exitAction);
                    } else if (parent != null && !parent.IsDisposed && parent.IsHandleCreated) {
                        parent.BeginInvoke(exitAction);
                    } else {
                        try { Application.Exit(); } catch {}
                        Environment.Exit(0);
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

}
