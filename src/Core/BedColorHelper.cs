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

}
