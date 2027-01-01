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
}
