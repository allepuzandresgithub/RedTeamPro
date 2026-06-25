using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class NetReconView : UserControl
    {
        private CancellationTokenSource? _cts;

        public NetReconView()
        {
            InitializeComponent();
            Loaded += (_, _) => TxtTarget.Text = App.Config.Target;
        }

        private string T => TxtTarget.Text.Trim();

        private async void BtnWhois_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] Whois {T}");
            try { await App.Tools.Whois(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnDig_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            var type = (CmbDnsType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "A";
            Run($"[*] dig {type} {T}");
            try { await App.Tools.Dig(T, type, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnDigAll_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] dig ANY {T}");
            try { await App.Tools.DigAll(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnZoneXfer_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            var ns = TxtNs.Text.Trim();
            if (string.IsNullOrEmpty(ns)) { AppendOut("[!] Enter a nameserver."); return; }
            Run($"[*] Zone transfer {T} @{ns}");
            try { await App.Tools.DigZoneTransfer(T, ns, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnPing_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            var count = int.TryParse(TxtPingCount.Text, out var c) ? c : 4;
            Run($"[*] Ping {T} x{count}");
            try { await App.Tools.Ping(T, count, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnTrace_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] Traceroute {T}");
            try { await App.Tools.Traceroute(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnHarvester_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            var src = TxtSources.Text.Trim();
            Run($"[*] theHarvester {T} [{src}]");
            try { await App.Tools.TheHarvester(T, src, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnSublist3r_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] Sublist3r {T}");
            try { await App.Tools.Sublist3r(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelled"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Text files (*.txt)|*.txt", FileName = $"netrecon_{DateTime.Now:yyyyMMdd_HHmm}.txt" };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void Run(string msg)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = ""; AppendOut(msg + "\n");
            SetStatus(msg.Replace("[*] ", "") + "...");
        }

        private void Done() { SetStatus("Done"); AppendOut("\n[+] Finished."); }
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLine(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); }
    }
}
