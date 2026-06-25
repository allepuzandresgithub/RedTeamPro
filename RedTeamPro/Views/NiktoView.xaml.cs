using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class NiktoView : UserControl
    {
        private CancellationTokenSource? _cts;

        public NiktoView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t) && TxtNiktoHost.Text == "http://")
                    TxtNiktoHost.Text = $"http://{t}";
            };
        }

        // ── Parse URL → host + port + ssl ─────────────────────────────
        private void BtnParseUrl_Click(object sender, RoutedEventArgs e)
        {
            ParseUrlToFields(TxtNiktoHost.Text.Trim());
        }

        private void ParseUrlToFields(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            try
            {
                if (!raw.StartsWith("http://") && !raw.StartsWith("https://"))
                    raw = "http://" + raw;
                var uri = new Uri(raw);
                TxtNiktoHost.Text = uri.Host;
                var defaultPort = uri.Scheme == "https" ? 443 : 80;
                TxtNiktoPort.Text = (uri.Port > 0 && uri.Port != defaultPort)
                    ? uri.Port.ToString() : defaultPort.ToString();
                ChkNiktoSsl.IsChecked = uri.Scheme == "https";
            }
            catch { }
        }

        // ── Run Nikto ─────────────────────────────────────────────────
        private async void BtnRunNikto_Click(object sender, RoutedEventArgs e)
        {
            var host = TxtNiktoHost.Text.Trim();
            if (string.IsNullOrEmpty(host)) { AppendOut("[!] Introduce un host o URL.\n"); return; }

            // If user typed a full URL, parse it first
            if (host.StartsWith("http://") || host.StartsWith("https://"))
                ParseUrlToFields(host);

            host = TxtNiktoHost.Text.Trim();
            var port = TxtNiktoPort.Text.Trim();
            if (string.IsNullOrEmpty(port)) port = "80";

            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus($"Nikto scanning {host}:{port}...");

            var ssl      = ChkNiktoSsl.IsChecked == true ? " -ssl" : "";
            var evasion  = ChkNiktoEvasion.IsChecked == true ? " -evasion 1" : "";
            var follow   = ChkNiktoFollowRedirects.IsChecked == true ? " -R" : "";
            var mutate   = ChkNiktoMutate.IsChecked == true ? " -mutate 6" : "";
            var extra    = TxtNiktoExtra.Text.Trim();
            var extraStr = string.IsNullOrEmpty(extra) ? "" : $" {extra}";

            var tuningTag = (CmbNiktoTuning.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            var tuning    = string.IsNullOrEmpty(tuningTag) ? "" : $" -Tuning {tuningTag}";

            // -nointeractive suppresses the update check prompt (nikto 2.5+)
            var cmd = $"nikto -h {host} -p {port}{ssl}{tuning}{evasion}{follow}{mutate}{extraStr} -nointeractive 2>&1";
            AppendOut($"[CMD] {cmd}\n\n");

            try
            {
                await App.Tools.RunAsync(cmd, line =>
                {
                    // Filter the update-check 403 noise — the scan is unaffected
                    if (line.Contains("Failed to check for updates")) return;
                    AppendLine(line);
                }, _cts.Token);
                SetStatus("Done");
                AppendOut("\n[+] Nikto finalizado.");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── Common buttons ────────────────────────────────────────────
        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            SetStatus("Cancelado");
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            SetStatus("Ready");
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"nikto_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }
}
