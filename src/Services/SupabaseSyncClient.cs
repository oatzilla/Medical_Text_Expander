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

        private static readonly Regex RxMetaObject = new Regex(@"\{[^{}]*\}", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex RxMetaBedNum = new Regex(@"""bed_number""\s*:\s*(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxMetaUpdatedAt = new Regex(@"""updated_at""\s*:\s*""((?:\\.|[^""\\])*)""", RegexOptions.Compiled);
        private static readonly Regex RxBedRow = new Regex(@"\{""bed_number"":\s*(\d+).*?""content"":\s*""((?:\\.|[^""\\])*)""", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex RxHistoryRow = new Regex(@"\{""id"":(\d+),""bed_number"":(\d+),""reason"":""((?:\\.|[^""\\])*)"",""content"":""((?:\\.|[^""\\])*)"",""char_count"":(\d+),""created_at"":""((?:\\.|[^""\\])*)""\}", RegexOptions.Singleline | RegexOptions.Compiled);

        private HttpWebRequest CreateRequest(string endpoint, string method) {
            NetworkBootstrap.Initialize();
            string fullUrl = Url + "/rest/v1/" + endpoint.TrimStart('/');
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(fullUrl);
            req.Method = method;
            req.Headers["apikey"] = ApiKey;
            req.Headers["Authorization"] = "Bearer " + ApiKey;
            req.ContentType = "application/json";
            req.UserAgent = "MedicalTextExpander-Supabase";
            req.KeepAlive = true;
            req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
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
                var metaObjs = RxMetaObject.Matches(rawMeta ?? "");
                foreach (Match om in metaObjs) {
                    string obj = om.Value;
                    Match mNum = RxMetaBedNum.Match(obj);
                    if (mNum.Success && mNum.Groups[1].Value == "101") {
                        Match mUpd = RxMetaUpdatedAt.Match(obj);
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
                    var matches = RxBedRow.Matches(json);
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
                    var matches = RxHistoryRow.Matches(json);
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
}
