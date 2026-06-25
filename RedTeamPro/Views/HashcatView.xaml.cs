using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class HashcatView : UserControl
    {
        private CancellationTokenSource? _cts;

        public HashcatView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                TxtWordlist.Text = App.Config.WordlistPath;
            };
        }

        private string HashType => (CmbHashType.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0";
        private string AttackMode => (CmbAttackMode.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "0";
        private string RulesFile => (CmbRules.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
        private string Workload => (CmbWorkload.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "2";

        private void CmbAttackMode_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (LblMask == null) return;
            var mode = AttackMode;
            bool isMask = mode == "3" || mode == "6" || mode == "7";
            LblMask.Visibility = isMask ? Visibility.Visible : Visibility.Collapsed;
            TxtMask.Visibility = isMask ? Visibility.Visible : Visibility.Collapsed;
            bool needsWordlist = mode != "3";
            LblWordlist.Visibility = needsWordlist ? Visibility.Visible : Visibility.Collapsed;
            TxtWordlist.Visibility = needsWordlist ? Visibility.Visible : Visibility.Collapsed;
        }

        private string GetHashInput()
        {
            var h = TxtHash.Text.Trim();
            if (string.IsNullOrEmpty(h)) return "";
            if (h.Contains('/') || h.Contains('\\'))
                return h.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("A:", "/mnt/a");
            var tmpFile = $"/tmp/rtp_hash_{DateTime.Now:HHmmss}.txt";
            return $"<(echo '{h.Replace("'", "'\\''")}')" ;
        }

        private string BuildHashcatCmd()
        {
            var hash = TxtHash.Text.Trim();
            if (string.IsNullOrEmpty(hash)) return "";

            string hashArg;
            if (hash.Contains('/') || hash.Contains('\\'))
                hashArg = hash.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("A:", "/mnt/a");
            else
            {
                var escaped = hash.Replace("'", "'\\''");
                hashArg = $"/tmp/rtp_hashcat_input.txt";
                return $"echo '{escaped}' > /tmp/rtp_hashcat_input.txt && " + BuildCmd(hashArg);
            }

            return BuildCmd(hashArg);
        }

        private string BuildCmd(string hashArg)
        {
            var mode = AttackMode;
            var cmd = $"hashcat -m {HashType} -a {mode} -w {Workload} --force --status --status-timer=5";

            if (!string.IsNullOrEmpty(RulesFile) && mode == "0")
                cmd += $" -r {RulesFile}";

            var extra = TxtExtraFlags.Text.Trim();
            if (!string.IsNullOrEmpty(extra))
                cmd += $" {extra}";

            cmd += $" {hashArg}";

            if (mode == "3")
            {
                var mask = TxtMask.Text.Trim();
                if (!string.IsNullOrEmpty(mask)) cmd += $" '{mask}'";
            }
            else if (mode == "6")
            {
                var wl = TxtWordlist.Text.Trim();
                var mask = TxtMask.Text.Trim();
                if (!string.IsNullOrEmpty(wl)) cmd += $" {wl}";
                if (!string.IsNullOrEmpty(mask)) cmd += $" '{mask}'";
            }
            else if (mode == "7")
            {
                var mask = TxtMask.Text.Trim();
                var wl = TxtWordlist.Text.Trim();
                if (!string.IsNullOrEmpty(mask)) cmd += $" '{mask}'";
                if (!string.IsNullOrEmpty(wl)) cmd += $" {wl}";
            }
            else
            {
                var wl = TxtWordlist.Text.Trim();
                if (!string.IsNullOrEmpty(wl)) cmd += $" {wl}";
            }

            cmd += " 2>&1";
            return cmd;
        }

        private async void BtnCrack_Click(object sender, RoutedEventArgs e)
        {
            var hash = TxtHash.Text.Trim();
            if (string.IsNullOrEmpty(hash)) { AppendOut("[!] Introduce un hash o ruta a fichero de hashes.\n"); return; }

            var fullCmd = BuildHashcatCmd();
            if (string.IsNullOrEmpty(fullCmd)) return;

            Run($"[*] Hashcat crack — mode {HashType} attack {AttackMode}");
            AppendOut($"[CMD] {fullCmd}\n\n");
            try { await App.Tools.RunAsync(fullCmd, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnShow_Click(object sender, RoutedEventArgs e)
        {
            var hash = TxtHash.Text.Trim();
            if (string.IsNullOrEmpty(hash)) { AppendOut("[!] Introduce un hash o fichero.\n"); return; }

            string hashArg;
            if (hash.Contains('/') || hash.Contains('\\'))
                hashArg = hash.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("A:", "/mnt/a");
            else
            {
                var escaped = hash.Replace("'", "'\\''");
                hashArg = "/tmp/rtp_hashcat_input.txt";
                var writeCmd = $"echo '{escaped}' > /tmp/rtp_hashcat_input.txt";
                await App.Tools.RunAsync(writeCmd, _ => { }, default);
            }

            Run("[*] Mostrando hashes crackeados...");
            try
            {
                await App.Tools.RunAsync($"hashcat -m {HashType} --show --force {hashArg} 2>&1", AppendLine, _cts!.Token);
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnBenchmark_Click(object sender, RoutedEventArgs e)
        {
            Run("[*] Hashcat benchmark...");
            try { await App.Tools.RunAsync($"hashcat -b -m {HashType} --force 2>&1", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnIdentify_Click(object sender, RoutedEventArgs e)
        {
            var hash = TxtHash.Text.Trim();
            if (string.IsNullOrEmpty(hash)) { AppendOut("[!] Introduce un hash para identificar.\n"); return; }

            var escaped = hash.Replace("'", "'\\''");
            Run("[*] Identificando hash...");
            try
            {
                await App.Tools.RunAsync($"echo '{escaped}' | hashid 2>&1 || echo '{escaped}' | hash-identifier 2>&1 || echo '[!] hashid no instalado — sudo apt install hashid'", AppendLine, _cts!.Token);
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnHelp_Click(object sender, RoutedEventArgs e)
        {
            Run("[*] hashcat --help");
            try { await App.Tools.RunAsync("hashcat --help 2>&1 | head -80", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnInstall_Click(object sender, RoutedEventArgs e)
        {
            Run("[*] Instalando hashcat y hashid...");
            try
            {
                await App.Tools.RunAsync("sudo apt-get update && sudo apt-get install -y hashcat hashid 2>&1", AppendLine, _cts!.Token);
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private void BtnBrowseHash_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Seleccionar fichero de hashes",
                Filter = "All files (*.*)|*.*|Text files (*.txt)|*.txt|Hash files (*.hash)|*.hash|PCAP (*.hc22000)|*.hc22000"
            };
            if (dlg.ShowDialog() == true)
            {
                var p = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("A:", "/mnt/a");
                TxtHash.Text = p;
            }
        }

        private void BtnBrowseWordlist_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Seleccionar wordlist" };
            if (dlg.ShowDialog() == true)
            {
                var p = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("A:", "/mnt/a");
                TxtWordlist.Text = p;
            }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private void Run(string msg)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = ""; AppendOut(msg + "\n");
            SetStatus(msg.Replace("[*] ", "") + "...");
        }

        private void Done() { SetStatus("Done"); AppendOut("\n[+] Completado."); }
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLine(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }
}
