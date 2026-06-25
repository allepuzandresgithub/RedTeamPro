using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class BruteView : UserControl
    {
        private CancellationTokenSource? _cts;

        public BruteView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                TxtTarget.Text = App.Config.Target;
                TxtWordlist.Text = App.Config.HydraWordlist;
            };
        }

        private string T => TxtTarget.Text.Trim();
        private string U => TxtUser.Text.Trim();
        private string W => TxtWordlist.Text.Trim();
        private int Threads => int.TryParse(TxtThreads.Text, out var t) ? t : 16;

        private bool Validate()
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return false; }
            if (string.IsNullOrEmpty(U)) { AppendOut("[!] Enter username."); return false; }
            if (string.IsNullOrEmpty(W)) { AppendOut("[!] Enter wordlist path."); return false; }
            return true;
        }

        private async void BtnHydraSsh_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            Run($"[*] Hydra SSH {U}@{T}");
            try { await App.Tools.HydraSSH(T, U, W, Threads, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnMedusaSsh_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            Run($"[*] Medusa SSH {U}@{T}");
            try { await App.Tools.Medusa(T, U, W, "ssh", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnHydraFtp_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            Run($"[*] Hydra FTP {U}@{T}");
            try { await App.Tools.HydraFTP(T, U, W, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnHydraSmb_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            Run($"[*] Hydra SMB {U}@{T}");
            try { await App.Tools.HydraSmb(T, U, W, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnHydraRdp_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            Run($"[*] Hydra RDP {U}@{T}");
            try { await App.Tools.HydraRdp(T, U, W, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnHydraHttp_Click(object sender, RoutedEventArgs e)
        {
            if (!Validate()) return;
            var form = TxtFormPath.Text.Trim();
            var fail = TxtFailStr.Text.Trim();
            if (string.IsNullOrEmpty(form)) { AppendOut("[!] Enter form path."); return; }
            Run($"[*] Hydra HTTP Form {T}");
            try { await App.Tools.HydraHTTPForm(T, U, W, form, fail, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Select wordlist" };
            if (dlg.ShowDialog() == true)
            {
                var p = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c");
                TxtWordlist.Text = p;
                App.Config.HydraWordlist = p;
            }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelled"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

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
