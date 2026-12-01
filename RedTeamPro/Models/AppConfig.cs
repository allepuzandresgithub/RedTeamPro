using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace RedTeamPro.Models
{
    public class AppConfig
    {
        public string Target { get; set; } = "";
        public string WslDistro { get; set; } = "Debian";
        public List<string> RecentTargets { get; set; } = new();
        public string WordlistPath { get; set; } = "/usr/share/wordlists/rockyou.txt";
        public string GobusterWordlist { get; set; } = "/usr/share/wordlists/dirbuster/directory-list-2.3-medium.txt";
        public string WebExtensions { get; set; } = "php,html,txt,js,bak";
        public string CustomSshUser { get; set; } = "root";
        public string CustomSshPort { get; set; } = "22";
        public string NotesContent { get; set; } = "";
        public string OutputDirectory { get; set; } = "";
        public bool AutoScroll { get; set; } = true;
        public string HydraWordlist { get; set; } = "/usr/share/wordlists/rockyou.txt";
        public string TharvesterSources { get; set; } = "google,bing,crtsh";
        public string BurpPath { get; set; } = "";
        public double WindowOpacity { get; set; } = 0.80;
        public string OllamaUrl { get; set; } = "http://localhost:11434";
        public string OllamaModel { get; set; } = "llama3";
        public string ClaudeApiKey { get; set; } = "";
        public string ClaudeModel { get; set; } = "claude-sonnet-4-6";
        public string IconTheme { get; set; } = "green";
        public string VisualTheme { get; set; } = "havoc";

        private static readonly string ConfigPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RedTeamPro", "config.json");

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    var json = File.ReadAllText(ConfigPath);
                    return JsonConvert.DeserializeObject<AppConfig>(json) ?? new AppConfig();
                }
            }
            catch { }
            return new AppConfig();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath)!);
                File.WriteAllText(ConfigPath, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch { }
        }

        public void AddRecentTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return;
            RecentTargets.Remove(target);
            RecentTargets.Insert(0, target);
            if (RecentTargets.Count > 20) RecentTargets.RemoveAt(RecentTargets.Count - 1);
        }
    }
}
