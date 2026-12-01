using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace RedTeamPro.Models
{
    public class MemMsg
    {
        public string Role { get; set; } = "user";   // "user" | "assistant"
        public string Content { get; set; } = "";
        public string Time { get; set; } = "";
    }

    /// <summary>
    /// Persistent conversation memory for the local AI (Ollama).
    /// Survives app restarts — stored as JSON in %APPDATA%\RedTeamPro\ai_memory.json.
    /// </summary>
    internal static class AiMemory
    {
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RedTeamPro", "ai_memory.json");

        private static List<MemMsg> _cache = LoadFromDisk();

        private static List<MemMsg> LoadFromDisk()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonConvert.DeserializeObject<List<MemMsg>>(File.ReadAllText(FilePath)) ?? new();
            }
            catch { }
            return new();
        }

        public static void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(_cache, Formatting.Indented));
            }
            catch { }
        }

        public static int Count => _cache.Count;

        public static void Append(string role, string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return;
            _cache.Add(new MemMsg
            {
                Role = role,
                Content = content.Trim(),
                Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            });
            // keep the most recent 200 messages on disk
            if (_cache.Count > 200) _cache = _cache.Skip(_cache.Count - 200).ToList();
            Save();
        }

        public static void Clear()
        {
            _cache = new();
            Save();
        }

        /// <summary>Recent conversation, compacted, to feed back as prompt context.</summary>
        public static string BuildContext(int maxChars = 6000)
        {
            if (_cache.Count == 0) return "";
            var sb = new StringBuilder();
            foreach (var m in _cache.TakeLast(30))
                sb.AppendLine($"{(m.Role == "user" ? "Usuario" : "IA")}: {m.Content}");
            var s = sb.ToString();
            if (s.Length > maxChars) s = s[^maxChars..];
            return s;
        }

        /// <summary>Full readable transcript to restore the output box on startup.</summary>
        public static string Transcript(int maxChars = 60000)
        {
            if (_cache.Count == 0) return "";
            var sb = new StringBuilder();
            sb.AppendLine("[Memoria restaurada — conversaciones anteriores]");
            foreach (var m in _cache)
                sb.Append(m.Role == "user" ? $"\n[TÚ] {m.Content}\n\n[IA] " : $"{m.Content}\n");
            var s = sb.ToString();
            if (s.Length > maxChars) s = "…[memoria truncada]\n" + s[^maxChars..];
            return s;
        }
    }
}
