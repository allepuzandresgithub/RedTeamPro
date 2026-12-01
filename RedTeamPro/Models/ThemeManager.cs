using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace RedTeamPro.Models
{
    public static class ThemeManager
    {
        // Use exe directory (reliable for single-file publish)
        private static string ExeDir =>
            Path.GetDirectoryName(Environment.ProcessPath) ?? AppDomain.CurrentDomain.BaseDirectory;

        private static string AssetsDir => Path.Combine(ExeDir, "Assets");
        private static string ThemesRoot => Path.Combine(AssetsDir, "themes");

        // ─────────────────────────────────────────────────────────────
        //  ICON THEME  (swaps the sidebar .ico colour set at runtime)
        // ─────────────────────────────────────────────────────────────
        public static void Apply(string theme)
        {
            // Base layer: always load the default icon set (Assets root) first so
            // every referenced ico_* key resolves even if the chosen colour theme
            // is missing some names → no blank sidebar icons.
            LoadIconsFrom(AssetsDir);

            if (theme != "default")
                LoadIconsFrom(Path.Combine(ThemesRoot, theme));
        }

        private static void LoadIconsFrom(string dir)
        {
            if (!Directory.Exists(dir)) return;

            foreach (var file in Directory.GetFiles(dir, "*.ico"))
            {
                var key = ToKey(Path.GetFileNameWithoutExtension(file));
                try
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.UriSource = new Uri(file, UriKind.Absolute);
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.EndInit();
                    img.Freeze();
                    Application.Current.Resources[key] = img;
                }
                catch { }
            }
        }

        // "Wi-Fi Password" → remove hyphen → "WiFi Password" → spaces→_ → "ico_WiFi_Password"
        public static string ToKey(string nameWithoutExt) =>
            "ico_" + nameWithoutExt.Replace("-", "").Replace(" ", "_");

        public static string[] AvailableThemes =>
            new[] { "default", "blue", "orange", "purple", "red", "yellow", "green" };

        // ─────────────────────────────────────────────────────────────
        //  VISUAL THEME  (full re-skin — repaints the whole UI live by
        //  overwriting the C_* Color resources that App.xaml binds to)
        // ─────────────────────────────────────────────────────────────
        public static string[] AvailableVisualThemes =>
            new[] { "default", "havoc" };

        public static string DisplayName(string visualTheme) => visualTheme switch
        {
            "havoc" => "Havoc C2",
            _       => "Default",
        };

        // Classic RedTeamPro look: blue-black background, neon-green + cyan accents.
        private static readonly Dictionary<string, string> DefaultPalette = new()
        {
            ["C_BgPrimary"]   = "#07090E", ["C_BgSecondary"] = "#0C1117",
            ["C_BgCard"]      = "#111820", ["C_BgInput"]     = "#060A10",
            ["C_ViewBg"]      = "#080E16", ["C_PanelBg"]     = "#0A1220",
            ["C_PanelBg2"]    = "#060C18", ["C_InkBg"]       = "#030810", ["C_InkBg2"] = "#060C14",
            ["C_Border"]      = "#1E3048", ["C_BorderHover"] = "#2A4A64",
            ["C_TextPrimary"] = "#E2EEFF", ["C_TextMuted"]   = "#7A90AA",
            ["C_TextTitle"]   = "#D4E1F0", ["C_TextFaint"]   = "#3A5577",
            ["C_TextFaint2"]  = "#3A5060",
            ["C_Accent"]      = "#00FF88", ["C_Accent2"]     = "#00CCFF",
            ["C_Red"]         = "#FF3355", ["C_Yellow"]      = "#FFB800",
            ["C_OutputBg"]    = "#030711", ["C_OutputText"]  = "#A8FFD8",
            ["C_HoverBg"]     = "#1E3A50", ["C_SelBg"]       = "#112A3A",
            ["C_NavHover"]    = "#111D2A", ["C_NavSelTop"]   = "#152234", ["C_NavSelBot"] = "#0C1620",
            ["C_TitleTop"]    = "#0E1622", ["C_TitleBot"]    = "#080E18",
            ["C_SideTop"]     = "#0C1117", ["C_SideBot"]     = "#090D14",
            ["C_StatusTop"]   = "#060C14", ["C_StatusBot"]   = "#040910",
            ["C_ChipBg"]      = "#0D1A2A", ["C_ChipBorder"]  = "#1A2A3A", ["C_ChipHover"] = "#162030",
            ["C_GrpHdrTop"]   = "#131D28", ["C_GrpHdrBot"]   = "#0C1520",
            ["C_GrpBodyTop"]  = "#0D1620", ["C_GrpBodyBot"]  = "#090E18",
            ["C_BtnTop"]      = "#004D2E", ["C_BtnBot"]      = "#001E12",
            ["C_BtnHovTop"]   = "#007048", ["C_BtnHovBot"]   = "#003020",
            ["C_BtnPrsTop"]   = "#009060", ["C_BtnPrsBot"]   = "#004030", ["C_BtnBorder"] = "#006644",
            ["C_Btn2Top"]     = "#002644", ["C_Btn2Bot"]     = "#000F1E",
            ["C_Btn2HovTop"]  = "#003A60", ["C_Btn2HovBot"]  = "#001A30",
            ["C_Btn2PrsTop"]  = "#004E80", ["C_Btn2PrsBot"]  = "#002040", ["C_Btn2Border"] = "#005A7A",
        };

        // Havoc C2 look: the Havoc client ships a dark theme based on Dracula.
        // Palette = official Dracula (bg #282A36, purple #BD93F9, cyan #8BE9FD,
        // green #50FA7B, red #FF5555, comment #6272A4, selection #44475A).
        private static readonly Dictionary<string, string> HavocPalette = new()
        {
            ["C_BgPrimary"]   = "#282A36", ["C_BgSecondary"] = "#21222C",
            ["C_BgCard"]      = "#343746", ["C_BgInput"]     = "#21222C",
            ["C_ViewBg"]      = "#282A36", ["C_PanelBg"]     = "#21222C",
            ["C_PanelBg2"]    = "#343746", ["C_InkBg"]       = "#191A21", ["C_InkBg2"] = "#1E1F28",
            ["C_Border"]      = "#44475A", ["C_BorderHover"] = "#6272A4",
            ["C_TextPrimary"] = "#F8F8F2", ["C_TextMuted"]   = "#6272A4",
            ["C_TextTitle"]   = "#F8F8F2", ["C_TextFaint"]   = "#565B7D",
            ["C_TextFaint2"]  = "#6272A4",
            ["C_Accent"]      = "#BD93F9", ["C_Accent2"]     = "#8BE9FD",
            ["C_Red"]         = "#FF5555", ["C_Yellow"]      = "#F1FA8C",
            ["C_OutputBg"]    = "#191A21", ["C_OutputText"]  = "#50FA7B",
            ["C_HoverBg"]     = "#343746", ["C_SelBg"]       = "#44475A",
            ["C_NavHover"]    = "#343746", ["C_NavSelTop"]   = "#3B3D51", ["C_NavSelBot"] = "#2C2E3B",
            ["C_TitleTop"]    = "#282A36", ["C_TitleBot"]    = "#21222C",
            ["C_SideTop"]     = "#21222C", ["C_SideBot"]     = "#191A21",
            ["C_StatusTop"]   = "#21222C", ["C_StatusBot"]   = "#191A21",
            ["C_ChipBg"]      = "#21222C", ["C_ChipBorder"]  = "#44475A", ["C_ChipHover"] = "#343746",
            ["C_GrpHdrTop"]   = "#343746", ["C_GrpHdrBot"]   = "#2A2C38",
            ["C_GrpBodyTop"]  = "#282A36", ["C_GrpBodyBot"]  = "#21222C",
            ["C_BtnTop"]      = "#4A3C7A", ["C_BtnBot"]      = "#2E2550",
            ["C_BtnHovTop"]   = "#5D4A9A", ["C_BtnHovBot"]   = "#392F68",
            ["C_BtnPrsTop"]   = "#6E5AB0", ["C_BtnPrsBot"]   = "#46387E", ["C_BtnBorder"] = "#6C5BA0",
            ["C_Btn2Top"]     = "#1D4A52", ["C_Btn2Bot"]     = "#142E34",
            ["C_Btn2HovTop"]  = "#256069", ["C_Btn2HovBot"]  = "#193B41",
            ["C_Btn2PrsTop"]  = "#2E767F", ["C_Btn2PrsBot"]  = "#204E55", ["C_Btn2Border"] = "#2A6670",
        };

        public static void ApplyVisualTheme(string theme)
        {
            var palette = theme == "havoc" ? HavocPalette : DefaultPalette;
            var res = Application.Current.Resources;
            foreach (var kv in palette)
            {
                try
                {
                    var color = (System.Windows.Media.Color)
                        System.Windows.Media.ColorConverter.ConvertFromString(kv.Value);
                    res[kv.Key] = color;
                }
                catch { }
            }
        }
    }
}
