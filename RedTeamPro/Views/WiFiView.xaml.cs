using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class WiFiView : UserControl
    {
        private CancellationTokenSource? _cts;
        private string Iface => string.IsNullOrWhiteSpace(TxtIface.Text) ? "wlan0" : TxtIface.Text.Trim();

        public WiFiView() => InitializeComponent();

        // ── Monitor mode ──────────────────────────────────────────────
        private async void BtnMonStart_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = $"sudo airmon-ng start {Iface} 2>&1";
            AppendOut($"[CMD] {cmd}\n");
            SetStatus("Enabling monitor mode...");
            await Run(cmd);
            SetStatus("Done — comprueba el nombre de la interfaz mon en el output");
        }

        private async void BtnMonStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var mon = Iface.EndsWith("mon") ? Iface : Iface + "mon";
            await Run($"sudo airmon-ng stop {mon} 2>&1");
            SetStatus("Monitor mode disabled");
        }

        private async void BtnScanIface_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            AppendOut("[*] Wireless interfaces:\n");
            await Run("iwconfig 2>&1; echo '---'; iw dev 2>&1");
            SetStatus("Done");
        }

        // ── wifite2 ───────────────────────────────────────────────────
        private async void BtnWifite_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = BuildWifiteCmd(false);
            AppendOut($"[CMD] {cmd}\n");
            SetStatus("wifite2 running...");
            await Run(cmd);
            SetStatus("wifite2 done");
        }

        private async void BtnWifiteVerbose_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = BuildWifiteCmd(true);
            AppendOut($"[CMD] {cmd}\n");
            SetStatus("wifite2 verbose running...");
            await Run(cmd);
            SetStatus("wifite2 done");
        }

        private string BuildWifiteCmd(bool verbose)
        {
            var f = $"--interface {Iface}";
            if (ChkWpa.IsChecked == true)  f += " --wpa";
            if (ChkWps.IsChecked == true)  f += " --wps";
            if (ChkWep.IsChecked == true)  f += " --wep";
            if (ChkKill.IsChecked == true) f += " --kill";
            if (verbose)                   f += " --verbose";

            var bssid = TxtWifiteBssid.Text.Trim();
            if (!string.IsNullOrEmpty(bssid)) f += $" --bssid {bssid}";

            var timeout = TxtTimeout.Text.Trim();
            if (!string.IsNullOrEmpty(timeout)) f += $" --timeout {timeout}";

            return $"sudo wifite {f} 2>&1";
        }

        private async void BtnCheckTools_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = "for t in wifite reaver pixiewps wash airmon-ng airodump-ng aireplay-ng aircrack-ng tshark; do " +
                      "which $t >/dev/null 2>&1 && echo \"[+] $t\" || echo \"[-] $t NOT FOUND\"; done";
            AppendOut("[*] Checking tools...\n");
            await Run(cmd);
            SetStatus("Done");
        }

        // ── Control ───────────────────────────────────────────────────
        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Stopped"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private async System.Threading.Tasks.Task Run(string cmd)
        {
            try   { await App.Tools.RunAsync(cmd, AppendLine, _cts!.Token); }
            catch (System.OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;
        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }

    internal static class WifiExtensions
    {
        public static string IfEmpty(this string s, string fallback) =>
            string.IsNullOrWhiteSpace(s) ? fallback : s;
    }
}
