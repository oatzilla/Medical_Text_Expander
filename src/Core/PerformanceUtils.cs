using System;
using System.Collections.Generic;
using System.Drawing;
using System.Net;
using System.Reflection;
using System.Windows.Forms;

namespace MedicalTextExpander {
    // =========================================================================
    // Performance, Networking & WinForms Rendering Helpers (v2.4.0)
    // =========================================================================
    public static class NetworkBootstrap {
        private static volatile bool initialized = false;
        private static readonly object initLock = new object();

        public static void Initialize() {
            if (initialized) return;
            lock (initLock) {
                if (initialized) return;
                try {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    // .NET 4.8 defaults to 2 concurrent connections per host; raise to 24 so
                    // background cloud polling, bed saves, history snapshots, and AI calls never queue.
                    if (ServicePointManager.DefaultConnectionLimit < 24) {
                        ServicePointManager.DefaultConnectionLimit = 24;
                    }
                    // Eliminate Expect: 100-continue round-trips and 200ms Nagle delays on small REST payloads.
                    ServicePointManager.Expect100Continue = false;
                    ServicePointManager.UseNagleAlgorithm = false;
                } catch {}
                initialized = true;
            }
        }
    }

    public static class UiPerfHelper {
        private static readonly PropertyInfo DoubleBufferedProp =
            typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);

        public static void EnableDoubleBuffering(Control control) {
            if (control == null || DoubleBufferedProp == null) return;
            try {
                if (!SystemInformation.TerminalServerSession) {
                    DoubleBufferedProp.SetValue(control, true, null);
                }
            } catch {}
        }

        public static void ApplyBedButtonStyle(
            Button btn,
            Color backColor,
            Color foreColor,
            Color borderColor,
            int borderSize,
            Font font,
            string text) {
            if (btn == null) return;
            if (btn.FlatStyle != FlatStyle.Flat) btn.FlatStyle = FlatStyle.Flat;
            if (btn.BackColor != backColor) btn.BackColor = backColor;
            if (btn.ForeColor != foreColor) btn.ForeColor = foreColor;
            if (btn.FlatAppearance.BorderSize != borderSize) btn.FlatAppearance.BorderSize = borderSize;
            if (btn.FlatAppearance.BorderColor != borderColor) btn.FlatAppearance.BorderColor = borderColor;
            if (font != null && btn.Font != font) btn.Font = font;
            if (btn.Text != text) btn.Text = text;
        }
    }

    public static class FontCache {
        private static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>();
        private static readonly object CacheLock = new object();

        public static Font Get(string family, float size, FontStyle style = FontStyle.Regular) {
            string key = string.Concat(family, "|", size.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture), "|", ((int)style).ToString());
            lock (CacheLock) {
                Font f;
                if (Cache.TryGetValue(key, out f)) return f;
                try {
                    f = new Font(family, size, style);
                } catch {
                    f = new Font("Segoe UI", size, style);
                }
                Cache[key] = f;
                return f;
            }
        }
    }
}
