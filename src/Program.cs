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
            NetworkBootstrap.Initialize();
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
}
