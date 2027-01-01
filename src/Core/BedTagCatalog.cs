using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;

namespace MedicalTextExpander {
    // =========================================================================
    // Visual Bed Status Tags Catalog & Cross-Platform Row 101 Storage (v2.6.0)
    // =========================================================================
    public class BedTagDef {
        public string Id { get; set; }
        public string ShortLabel { get; set; }
        public string DisplayLabel { get; set; }
        public string Description { get; set; }
        public Color BgColor { get; set; }
        public Color TextColor { get; set; }
        public Color BorderColor { get; set; }
    }

    public static class BedTagCatalog {
        public static readonly BedTagDef[] AllTags = new BedTagDef[] {
            new BedTagDef {
                Id = "NPO", ShortLabel = "🔴NPO", DisplayLabel = "🔴 NPO",
                Description = "งดน้ำและอาหาร (เตรียมผ่าตัด/หัตถการ)",
                BgColor = Color.FromArgb(254, 226, 226), TextColor = Color.FromArgb(185, 28, 28), BorderColor = Color.FromArgb(248, 113, 113)
            },
            new BedTagDef {
                Id = "FALL", ShortLabel = "🟡Fall", DisplayLabel = "🟡 Fall Risk",
                Description = "เสี่ยงพลัดตกหกล้ม",
                BgColor = Color.FromArgb(254, 243, 199), TextColor = Color.FromArgb(180, 83, 9), BorderColor = Color.FromArgb(251, 191, 36)
            },
            new BedTagDef {
                Id = "POSTOP", ShortLabel = "🔵Op", DisplayLabel = "🔵 Post-Op",
                Description = "ผู้ป่วยหลังผ่าตัด (เฝ้าระวังใกล้ชิด)",
                BgColor = Color.FromArgb(219, 234, 254), TextColor = Color.FromArgb(29, 78, 216), BorderColor = Color.FromArgb(96, 165, 250)
            },
            new BedTagDef {
                Id = "DC", ShortLabel = "🟢D/C", DisplayLabel = "🟢 D/C วันนี้",
                Description = "เตรียมจำหน่ายผู้ป่วยกลับบ้าน",
                BgColor = Color.FromArgb(220, 252, 231), TextColor = Color.FromArgb(21, 128, 61), BorderColor = Color.FromArgb(74, 222, 128)
            },
            new BedTagDef {
                Id = "ISO", ShortLabel = "🟣Iso", DisplayLabel = "🟣 แยกโรค",
                Description = "เฝ้าระวังการติดเชื้อ / Isolation",
                BgColor = Color.FromArgb(243, 232, 255), TextColor = Color.FromArgb(126, 34, 206), BorderColor = Color.FromArgb(192, 132, 252)
            },
            new BedTagDef {
                Id = "LAB", ShortLabel = "🟠Lab", DisplayLabel = "🟠 รอ Lab/XR",
                Description = "รอติดตามผลตรวจทางห้องปฏิบัติการ / X-ray",
                BgColor = Color.FromArgb(255, 237, 213), TextColor = Color.FromArgb(194, 65, 12), BorderColor = Color.FromArgb(251, 146, 60)
            }
        };

        private static readonly object TagLock = new object();
        private static readonly Dictionary<string, List<string>> TagMap = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Regex RxBedTagsBlock = new Regex(@"""bed_tags""\s*:\s*\{([^{}]*)\}", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex RxTagEntry = new Regex(@"""(\d+_\d+)""\s*:\s*\[([^\]]*)\]", RegexOptions.Singleline | RegexOptions.Compiled);
        private static readonly Regex RxQuotedStr = new Regex(@"""([^""]+)""", RegexOptions.Compiled);

        public static event Action OnTagsChanged;

        public static BedTagDef FindDef(string tagId) {
            if (string.IsNullOrEmpty(tagId)) return null;
            for (int i = 0; i < AllTags.Length; i++) {
                if (string.Equals(AllTags[i].Id, tagId, StringComparison.OrdinalIgnoreCase)) return AllTags[i];
            }
            return null;
        }

        public static string MakeKey(int userSlot, int bedNum) {
            return string.Format("{0}_{1}", userSlot, bedNum);
        }

        public static List<string> GetTags(int userSlot, int bedNum) {
            string key = MakeKey(userSlot, bedNum);
            lock (TagLock) {
                List<string> list;
                if (TagMap.TryGetValue(key, out list) && list != null) {
                    return new List<string>(list);
                }
            }
            return new List<string>();
        }

        public static bool HasTag(int userSlot, int bedNum, string tagId) {
            string key = MakeKey(userSlot, bedNum);
            lock (TagLock) {
                List<string> list;
                if (TagMap.TryGetValue(key, out list) && list != null) {
                    for (int i = 0; i < list.Count; i++) {
                        if (string.Equals(list[i], tagId, StringComparison.OrdinalIgnoreCase)) return true;
                    }
                }
            }
            return false;
        }

        public static bool ToggleTag(int userSlot, int bedNum, string tagId) {
            BedTagDef def = FindDef(tagId);
            if (def == null) return false;
            string key = MakeKey(userSlot, bedNum);
            bool added;
            lock (TagLock) {
                List<string> list;
                if (!TagMap.TryGetValue(key, out list) || list == null) {
                    list = new List<string>();
                    TagMap[key] = list;
                }
                int idx = list.FindIndex(t => string.Equals(t, def.Id, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0) {
                    list.RemoveAt(idx);
                    added = false;
                } else {
                    list.Add(def.Id);
                    added = true;
                }
                if (list.Count == 0) TagMap.Remove(key);
            }
            NotifyChanged();
            return added;
        }

        public static void ClearTags(int userSlot, int bedNum) {
            string key = MakeKey(userSlot, bedNum);
            bool removed;
            lock (TagLock) {
                removed = TagMap.Remove(key);
            }
            if (removed) NotifyChanged();
        }

        public static void SwapOrMoveTags(int userSlot, int fromBed, int toBed, bool isSwap) {
            string kFrom = MakeKey(userSlot, fromBed);
            string kTo = MakeKey(userSlot, toBed);
            bool changed = false;
            lock (TagLock) {
                List<string> fromList = TagMap.ContainsKey(kFrom) ? new List<string>(TagMap[kFrom]) : null;
                List<string> toList = TagMap.ContainsKey(kTo) ? new List<string>(TagMap[kTo]) : null;
                if (isSwap) {
                    if (toList != null && toList.Count > 0) TagMap[kFrom] = toList; else TagMap.Remove(kFrom);
                    if (fromList != null && fromList.Count > 0) TagMap[kTo] = fromList; else TagMap.Remove(kTo);
                    changed = (fromList != null || toList != null);
                } else {
                    if (fromList != null && fromList.Count > 0) TagMap[kTo] = fromList; else TagMap.Remove(kTo);
                    TagMap.Remove(kFrom);
                    changed = (fromList != null || toList != null);
                }
            }
            if (changed) NotifyChanged();
        }

        public static string GetCompactBadgeText(int userSlot, int bedNum) {
            var tags = GetTags(userSlot, bedNum);
            if (tags.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            int shown = Math.Min(tags.Count, 2);
            for (int i = 0; i < shown; i++) {
                BedTagDef def = FindDef(tags[i]);
                if (def != null) {
                    if (sb.Length > 0) sb.Append(" ");
                    sb.Append(def.ShortLabel);
                }
            }
            if (tags.Count > 2) sb.Append("+");
            return sb.ToString();
        }

        public static string GetFullTagLabels(int userSlot, int bedNum) {
            var tags = GetTags(userSlot, bedNum);
            if (tags.Count == 0) return "";
            List<string> labels = new List<string>();
            foreach (string id in tags) {
                BedTagDef def = FindDef(id);
                if (def != null) labels.Add(def.DisplayLabel);
            }
            return string.Join(" ", labels.ToArray());
        }

        public static string SerializeBedTagsJson() {
            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            lock (TagLock) {
                bool firstKey = true;
                foreach (var kv in TagMap) {
                    if (kv.Value == null || kv.Value.Count == 0) continue;
                    if (!firstKey) sb.Append(",");
                    firstKey = false;
                    sb.AppendFormat("\"{0}\":[", SupabaseSyncClient.EscapeJson(kv.Key));
                    for (int i = 0; i < kv.Value.Count; i++) {
                        if (i > 0) sb.Append(",");
                        sb.AppendFormat("\"{0}\"", SupabaseSyncClient.EscapeJson(kv.Value[i]));
                    }
                    sb.Append("]");
                }
            }
            sb.Append("}");
            return sb.ToString();
        }

        public static void ParseBedTagsFromJson(string json) {
            if (string.IsNullOrEmpty(json)) return;
            Match mBlock = RxBedTagsBlock.Match(json);
            if (!mBlock.Success) return;

            var parsed = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (Match mEntry in RxTagEntry.Matches(mBlock.Groups[1].Value)) {
                string key = mEntry.Groups[1].Value;
                var list = new List<string>();
                foreach (Match ms in RxQuotedStr.Matches(mEntry.Groups[2].Value)) {
                    BedTagDef def = FindDef(ms.Groups[1].Value);
                    if (def != null && !list.Contains(def.Id)) {
                        list.Add(def.Id);
                    }
                }
                if (list.Count > 0) parsed[key] = list;
            }

            lock (TagLock) {
                TagMap.Clear();
                foreach (var kv in parsed) TagMap[kv.Key] = kv.Value;
            }
            NotifyChanged();
        }

        private static void NotifyChanged() {
            var handler = OnTagsChanged;
            if (handler != null) {
                try { handler(); } catch {}
            }
        }
    }
}
