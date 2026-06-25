using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class ReaverView : UserControl
    {
        private CancellationTokenSource? _cts;
        private string Iface   => string.IsNullOrWhiteSpace(TxtIface.Text)   ? "wlan0mon" : TxtIface.Text.Trim();
        private string Bssid   => TxtBssid.Text.Trim();
        private string Channel => TxtChannel.Text.Trim();

        public ReaverView() => InitializeComponent();

        // ── Interface ─────────────────────────────────────────────────
        private async void BtnScanIface_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            AppendOut("[*] Wireless interfaces:\n");
            await Run("iw dev 2>&1; echo '---'; iwconfig 2>&1");
            SetStatus("Done");
        }

        private async void BtnMonStart_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var base_iface = Iface.EndsWith("mon") ? Iface[..^3] : Iface;
            var cmd = $"sudo airmon-ng start {base_iface} 2>&1";
            AppendOut($"[CMD] {cmd}\n");
            await Run(cmd);
            SetStatus("Monitor mode — comprueba el nombre en el output");
        }

        private async void BtnMonStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            await Run($"sudo airmon-ng stop {Iface} 2>&1");
            SetStatus("Monitor mode disabled");
        }

        // ── wash ─────────────────────────────────────────────────────
        private async void BtnWash_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = $"sudo timeout 15 wash -i {Iface} 2>&1";
            AppendOut($"[CMD] {cmd}\n[*] Buscando APs con WPS (15s)...\n");
            SetStatus("wash scanning...");
            await Run(cmd);
            SetStatus("wash done — busca APs con WPS Locked: No");
        }

        // ── Reaver ────────────────────────────────────────────────────
        private async void BtnReaver_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Bssid)) { AppendOut("[!] Introduce el BSSID del AP objetivo\n"); return; }

            _cts?.Cancel(); _cts = new CancellationTokenSource();

            var f = $"-i {Iface} -b {Bssid}";
            if (ChkVerbose.IsChecked == true)  f += " -vv";
            if (ChkNoAssoc.IsChecked == true)  f += " -A";
            if (ChkLock.IsChecked == true)     f += " --ignore-locks";

            var delay = TxtDelay.Text.Trim();
            if (!string.IsNullOrEmpty(delay))  f += $" -d {delay}";
            if (!string.IsNullOrEmpty(Channel)) f += $" -c {Channel}";

            var cmd = $"sudo reaver {f} 2>&1";
            AppendOut($"[CMD] {cmd}\n");
            SetStatus($"Reaver → {Bssid}...");
            await Run(cmd);
            SetStatus("Reaver done");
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
}
