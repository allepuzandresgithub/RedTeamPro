using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class EnumView : UserControl
    {
        private CancellationTokenSource? _cts;

        public EnumView()
        {
            InitializeComponent();
            Loaded += (_, _) => TxtTarget.Text = App.Config.Target;
        }

        private string T => TxtTarget.Text.Trim();

        private async void BtnEnum4Linux_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] enum4linux -a {T}");
            try { await App.Tools.Enum4Linux(T, true, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnSmbClient_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] smbclient -L //{T}/");
            try { await App.Tools.SmbClient(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnSmbMap_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] smbmap -H {T}");
            try { await App.Tools.SmbMap(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnRpc_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] rpcclient {T}");
            try { await App.Tools.RpcClient(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnSnmpWalk_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            var community = TxtSnmpCommunity.Text.Trim();
            Run($"[*] snmpwalk -c {community} {T}");
            try { await App.Tools.SnmpWalk(T, community, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnSnmpCheck_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] snmp-check {T}");
            try { await App.Tools.SnmpEnum(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnLdap_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] ldapsearch {T}");
            try { await App.Tools.LdapSearch(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnNcBanner_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            var port = TxtPort.Text.Trim();
            Run($"[*] nc -zv {T} {port}");
            try { await App.Tools.NetcatBanner(T, port, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnSshBanner_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] SSH banner {T}");
            try { await App.Tools.SshBanner(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnFtpBanner_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(T)) { AppendOut("[!] Enter target."); return; }
            Run($"[*] FTP banner {T}");
            try { await App.Tools.FtpBanner(T, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelled"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Text files (*.txt)|*.txt", FileName = $"enum_{DateTime.Now:yyyyMMdd_HHmm}.txt" };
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
