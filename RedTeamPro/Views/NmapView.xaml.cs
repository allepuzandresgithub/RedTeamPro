using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class NmapView : UserControl
    {
        private CancellationTokenSource? _cts;

        public NmapView()
        {
            InitializeComponent();
            Loaded += (_, _) => TxtTarget.Text = App.Config.Target;
        }

        private void CmbProfile_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (TxtCustomFlags == null) return;
            var item = (CmbProfile.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
            TxtCustomFlags.IsEnabled = item.StartsWith("Custom");
        }

        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            var target = TxtTarget.Text.Trim();
            if (string.IsNullOrEmpty(target)) { AppendOut("[!] Enter a target first."); return; }

            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            TxtScanStatus.Text = $"Scanning {target}...";

            var profile = (CmbProfile.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
            var ports = TxtPorts.Text.Trim();
            var portArg = !string.IsNullOrEmpty(ports) ? $"-p {ports}" : "";
            var openArg = ChkOpenOnly.IsChecked == true ? "--open" : "";
            var sudo = ChkSudo.IsChecked == true ? "sudo " : "";

            try
            {
                if (profile.StartsWith("Quick"))
                    await App.Tools.NmapQuick(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("Full"))
                    await App.Tools.NmapFull(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("Service"))
                    await App.Tools.NmapServiceVersion(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("Aggressive"))
                    await App.Tools.NmapAggressive(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("OS"))
                    await App.Tools.NmapOs(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("UDP"))
                    await App.Tools.NmapUdpTop(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("Vuln"))
                    await App.Tools.NmapVuln(target, AppendLine, _cts.Token);
                else if (profile.StartsWith("SMB"))
                    await App.Tools.NmapSmbScripts(target, AppendLine, _cts.Token);
                else
                {
                    var flags = TxtCustomFlags.Text.Trim();
                    if (!string.IsNullOrEmpty(portArg)) flags += " " + portArg;
                    if (!string.IsNullOrEmpty(openArg)) flags += " " + openArg;
                    await App.Tools.NmapCustom(target, flags, AppendLine, _cts.Token);
                }

                TxtScanStatus.Text = $"Done — {target}";
                AppendOut("\n[+] Scan completed.");
            }
            catch (OperationCanceledException)
            {
                TxtScanStatus.Text = "Cancelled";
                AppendOut("[!] Scan cancelled.");
            }
            catch (Exception ex)
            {
                AppendOut($"[!] Error: {ex.Message}");
                TxtScanStatus.Text = "Error";
            }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            TxtScanStatus.Text = "Stopping...";
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            TxtScanStatus.Text = "Ready";
        }

        private async void BtnPreset_Click(object sender, RoutedEventArgs e)
        {
            var tag = (sender as Button)?.Tag?.ToString() ?? "";
            var target = TxtTarget.Text.Trim();
            if (string.IsNullOrEmpty(target)) { AppendOut("[!] Set target first."); return; }

            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            TxtScanStatus.Text = $"Running preset on {target}...";

            try
            {
                var cmd = tag switch
                {
                    "allports" => $"nmap -T4 -p- -sV --open {target} 2>&1",
                    "web"      => $"nmap -T4 -p 80,443,8080,8443,8000,3000 -sV -sC --open {target} 2>&1",
                    "vulntop"  => $"nmap -T4 --script vuln --open {target} 2>&1",
                    "smb"      => $"nmap -T4 -p 139,445,389,636,3268,3269 -sV -sC --open {target} 2>&1",
                    _          => $"nmap -T4 {target} 2>&1"
                };
                await App.Tools.RunAsync(cmd, AppendLine, _cts.Token);
                TxtScanStatus.Text = "Done";
            }
            catch (OperationCanceledException) { TxtScanStatus.Text = "Cancelled"; }
        }

        private void BtnSaveOutput_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                FileName = $"nmap_{TxtTarget.Text.Trim()}_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true)
                File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void AppendLine(string line) =>
            Dispatcher.BeginInvoke(() =>
            {
                TxtOutput.Text += line + "\n";
                if (App.Config.AutoScroll) TxtOutput.ScrollToEnd();
            });

        private void AppendOut(string line)
        {
            TxtOutput.Text += line + "\n";
            if (App.Config.AutoScroll) TxtOutput.ScrollToEnd();
        }

        // ── IA → Nmap: parse and pre-fill fields ────────────────────────
        public void LoadFromCommand(string cmd)
        {
            // Last positional arg (not starting with -) is the target
            var tokens = cmd.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var target = tokens.LastOrDefault(t => !t.StartsWith('-') && t != "nmap");
            if (!string.IsNullOrEmpty(target)) TxtTarget.Text = target;

            // Ports: -p 80,443 or -p-
            var pMatch = Regex.Match(cmd, @"-p\s*(\S+)");
            if (pMatch.Success) TxtPorts.Text = pMatch.Groups[1].Value;

            // Strip known prefixes to get custom flags
            var stripRx = Regex.Replace(cmd, @"^nmap\s+", "");
            stripRx = Regex.Replace(stripRx, @"-p\s*\S+\s*", "");
            if (!string.IsNullOrEmpty(target))
                stripRx = stripRx.Replace(target, "").Trim();
            TxtCustomFlags.Text = stripRx.Trim();
        }
    }
}
