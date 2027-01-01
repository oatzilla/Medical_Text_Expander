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
}
