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
            BedTagCatalog.ClearTags(activeUserSlot, bedNum);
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
                BedTagCatalog.SwapOrMoveTags(activeUserSlot, fromBed, toBed, true);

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
                BedTagCatalog.SwapOrMoveTags(activeUserSlot, fromBed, toBed, false);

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
}
