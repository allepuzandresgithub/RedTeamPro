using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;

namespace RedTeamPro.Models
{
    public class KbEntry
    {
        public string MachineName { get; set; } = "";
        public string ImportDate { get; set; } = "";
        public string SourceFile { get; set; } = "";
        [JsonIgnore]
        public string FileName { get; set; } = "";
        public List<KbNode> Nodes { get; set; } = new();
        public string Summary { get; set; } = "";
    }

    public class KbNode
    {
        public string Name { get; set; } = "";
        public string Content { get; set; } = "";
    }

    internal static class KnowledgeBase
    {
        public static readonly string KbDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RedTeamPro", "knowledge");

        public static void EnsureDir()
        {
            if (!Directory.Exists(KbDir)) Directory.CreateDirectory(KbDir);
        }

        public static List<KbEntry> LoadAll()
        {
            EnsureDir();
            var entries = new List<KbEntry>();
            foreach (var file in Directory.GetFiles(KbDir, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    var entry = JsonConvert.DeserializeObject<KbEntry>(json);
                    if (entry != null)
                    {
                        entry.FileName = Path.GetFileName(file);
                        entries.Add(entry);
                    }
                }
                catch { }
            }
            return entries.OrderByDescending(e => e.ImportDate).ToList();
        }

        public static void Save(KbEntry entry)
        {
            EnsureDir();
            var safeName = string.Join("_", entry.MachineName.Split(Path.GetInvalidFileNameChars()));
            var fileName = $"{safeName}_{DateTime.Now:yyyyMMdd_HHmmss}.json";
            var path = Path.Combine(KbDir, fileName);
            File.WriteAllText(path, JsonConvert.SerializeObject(entry, Formatting.Indented));
        }

        public static void Delete(string fileName)
        {
            var path = Path.Combine(KbDir, fileName);
            if (File.Exists(path)) File.Delete(path);
        }

        public static string BuildContext(int maxCharsPerEntry = 3000)
        {
            var entries = LoadAll();
            if (entries.Count == 0) return "[No hay máquinas importadas en la Knowledge Base]";

            var sb = new StringBuilder();
            foreach (var entry in entries.Take(15))
            {
                sb.AppendLine($"\n--- Máquina: {entry.MachineName} ({entry.ImportDate}) ---");
                var summary = !string.IsNullOrEmpty(entry.Summary)
                    ? entry.Summary
                    : string.Join("\n", entry.Nodes.Select(n => $"[{n.Name}]\n{n.Content}"));
                if (summary.Length > maxCharsPerEntry)
                    summary = summary[..maxCharsPerEntry] + "...[truncado]";
                sb.AppendLine(summary);
            }
            return sb.ToString();
        }

        public static int Count()
        {
            EnsureDir();
            return Directory.GetFiles(KbDir, "*.json").Length;
        }
    }
}
