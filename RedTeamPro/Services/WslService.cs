using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace RedTeamPro.Services
{
    public class WslService
    {
        private string _distro = "Debian";

        public void SetDistro(string distro) => _distro = distro;
        public string CurrentDistro => _distro;

        // ── Availability ──────────────────────────────────────────────
        public bool IsWslAvailable()
        {
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "wsl.exe", Arguments = "--status",
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    UseShellExecute = false, CreateNoWindow = true
                })!;
                p.WaitForExit(4000);
                return true;
            }
            catch { return false; }
        }

        public List<string> GetDistros()
        {
            var list = new List<string>();
            try
            {
                using var p = Process.Start(new ProcessStartInfo
                {
                    FileName = "wsl.exe", Arguments = "--list --quiet",
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    UseShellExecute = false, CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.Unicode
                })!;
                string raw = p.StandardOutput.ReadToEnd();
                p.WaitForExit(5000);
                foreach (var line in raw.Split('\n'))
                {
                    var t = line.Trim().Replace("\0", "").Replace("(Default)", "").Trim();
                    if (!string.IsNullOrEmpty(t)) list.Add(t);
                }
            }
            catch { }
            return list;
        }

        // ── One-shot command ──────────────────────────────────────────
        public async Task<string> RunAsync(string command, CancellationToken ct = default)
        {
            var sb = new StringBuilder();
            await RunStreamingAsync(command,
                line => sb.AppendLine(line),
                line => sb.AppendLine(line),
                ct);
            return sb.ToString();
        }

        // ── Streaming command ─────────────────────────────────────────
        public async Task RunStreamingAsync(
            string command,
            Action<string> onStdout,
            Action<string> onStderr,
            CancellationToken ct = default)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "wsl.exe",
                Arguments = $"-d {_distro} -- bash -c {ShellQuote(command)}",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };

            using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) onStdout(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data != null) onStderr(e.Data); };

            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            try
            {
                await p.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(true); } catch { }
                throw;
            }
        }

        // ── Interactive command (stdin piped — for nc reverse shells) ─
        public (Process process, Task completed) StartInteractiveAsync(
            string command,
            Action<string> onOutput,
            CancellationToken ct)
        {
            var psi = new ProcessStartInfo
            {
                FileName               = "wsl.exe",
                Arguments              = $"-d {_distro} -- bash -c {ShellQuote(command)}",
                RedirectStandardInput  = true,
                RedirectStandardOutput = true,
                RedirectStandardError  = true,
                UseShellExecute        = false,
                CreateNoWindow         = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding  = new UTF8Encoding(false),
                StandardInputEncoding  = new UTF8Encoding(false)
            };

            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => { if (e.Data != null) onOutput(e.Data); };
            p.ErrorDataReceived  += (_, e) => { if (e.Data != null) onOutput(e.Data); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            p.StandardInput.AutoFlush = true;

            var completed = Task.Run(async () =>
            {
                try   { await p.WaitForExitAsync(ct); }
                catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
            });

            return (p, completed);
        }

        // ── Interactive shell process ─────────────────────────────────
        public Process StartInteractiveShell()
        {
            var psi = new ProcessStartInfo
            {
                FileName = "wsl.exe",
                Arguments = $"-d {_distro} -- bash --norc --noprofile -i",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false),
                StandardInputEncoding = new UTF8Encoding(false)
            };
            psi.EnvironmentVariables["TERM"] = "xterm-256color";
            psi.EnvironmentVariables["PS1"] = "\\[\\033[01;32m\\]\\u@\\h\\[\\033[00m\\]:\\[\\033[01;34m\\]\\w\\[\\033[00m\\]\\$ ";

            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            return p;
        }

        // ── ANSI helpers ──────────────────────────────────────────────
        private static readonly Regex _ansiStrip =
            new(@"\x1b\[[0-9;]*[A-Za-z]|\x1b\].*?(\x07|\x1b\\)|\x1b[^[m]|\r",
                RegexOptions.Compiled);

        public static string StripAnsi(string s) =>
            _ansiStrip.Replace(s ?? "", "");

        public static AnsiSegment[] ParseAnsi(string input)
        {
            if (string.IsNullOrEmpty(input)) return Array.Empty<AnsiSegment>();

            var stripped = Regex.Replace(input, @"\x1b\[[0-9;]*[A-HJ-Za-z]|\x1b\].*?(\x07|\x1b\\)|\r", "");
            var parts = Regex.Split(stripped, @"(\x1b\[[0-9;]*m)");

            var result = new List<AnsiSegment>();
            var current = DefaultTermColor;

            foreach (var part in parts)
            {
                if (part.StartsWith("\x1b[") && part.EndsWith("m"))
                {
                    var code = part.Substring(2, part.Length - 3);
                    current = ParseSgr(code);
                }
                else if (part.Length > 0)
                {
                    result.Add(new AnsiSegment(part, current));
                }
            }
            return result.ToArray();
        }

        public static readonly Color DefaultTermColor = Color.FromRgb(0x8B, 0xCF, 0xFF);

        private static Color ParseSgr(string codes)
        {
            if (string.IsNullOrEmpty(codes) || codes == "0") return DefaultTermColor;
            foreach (var code in codes.Split(';'))
            {
                var c = SgrToColor(code);
                if (c.HasValue) return c.Value;
            }
            return DefaultTermColor;
        }

        private static Color? SgrToColor(string code) => code switch
        {
            "1"  => Color.FromRgb(0xFF, 0xFF, 0xFF),
            "30" => Color.FromRgb(0x30, 0x30, 0x30),
            "31" => Color.FromRgb(0xFF, 0x55, 0x55),
            "32" => Color.FromRgb(0x55, 0xFF, 0x88),
            "33" => Color.FromRgb(0xFF, 0xD7, 0x55),
            "34" => Color.FromRgb(0x55, 0x88, 0xFF),
            "35" => Color.FromRgb(0xFF, 0x55, 0xFF),
            "36" => Color.FromRgb(0x55, 0xFF, 0xFF),
            "37" => Color.FromRgb(0xD4, 0xE1, 0xF0),
            "90" => Color.FromRgb(0x6B, 0x80, 0x99),
            "91" => Color.FromRgb(0xFF, 0x44, 0x44),
            "92" => Color.FromRgb(0x00, 0xFF, 0x88),
            "93" => Color.FromRgb(0xFF, 0xB8, 0x00),
            "94" => Color.FromRgb(0x00, 0xB4, 0xFF),
            "95" => Color.FromRgb(0xFF, 0x55, 0xCC),
            "96" => Color.FromRgb(0x55, 0xFF, 0xFF),
            "97" => Colors.White,
            _    => (Color?)null
        };

        // ── Helpers ───────────────────────────────────────────────────
        private static string ShellQuote(string cmd)
        {
            return "'" + cmd.Replace("'", "'\\''") + "'";
        }
    }

    public record AnsiSegment(string Text, Color Color);
}
