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
                BedTagCatalog.ParseBedTagsFromJson(json);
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
                    BedTagCatalog.ParseBedTagsFromJson(localJson);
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

        public void SyncBedTagsToCloud() {
            ThreadPool.QueueUserWorkItem(_ => {
                try { SaveCatalogInternal(); } catch {}
            });
        }

        public string SerializeUsersCatalog(List<WardUserItem> list) {
            var sb = new StringBuilder();
            sb.Append("{\"version\":1,");
            int totalBeds = (context != null) ? context.TotalBeds : 30;
            sb.AppendFormat("\"ward_config\":{{\"total_beds\":{0}}},", totalBeds);
            sb.AppendFormat("\"bed_tags\":{0},", BedTagCatalog.SerializeBedTagsJson());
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
}
