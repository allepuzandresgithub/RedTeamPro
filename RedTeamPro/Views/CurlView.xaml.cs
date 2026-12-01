using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class CurlView : UserControl
    {
        private CancellationTokenSource? _cts;

        public CurlView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t) && TxtUrl.Text == "http://")
                    TxtUrl.Text = $"http://{t}";
            };
        }

        private void CmbMethod_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtPostData == null) return;
            var method = (CmbMethod.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GET";
            TxtPostData.IsEnabled = method is "POST" or "PUT" or "PATCH";
        }

        private void ChkProxy_Checked(object sender, RoutedEventArgs e)   => TxtProxy.IsEnabled = true;
        private void ChkProxy_Unchecked(object sender, RoutedEventArgs e) => TxtProxy.IsEnabled = false;

        // ── Send request ──────────────────────────────────────────────
        private async void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            var url = TxtUrl.Text.Trim();
            if (string.IsNullOrEmpty(url)) { AppendOut("[!] Introduce una URL.\n"); return; }

            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";

            var method   = (CmbMethod.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GET";
            var verbose  = ChkVerbose.IsChecked == true ? " -v" : " -s -S";
            var follow   = ChkFollow.IsChecked == true ? " -L" : "";
            var insecure = ChkInsecure.IsChecked == true ? " -k" : "";
            var proxy    = (ChkProxy.IsChecked == true && !string.IsNullOrEmpty(TxtProxy.Text))
                           ? $" --proxy {TxtProxy.Text.Trim()}" : "";

            // Build header flags
            var headers = TxtHeaders.Text
                .Split('\n')
                .Select(h => h.Trim())
                .Where(h => !string.IsNullOrEmpty(h))
                .Select(h => $" -H \"{h.Replace("\"", "\\\"")}\"")
                .ToList();
            var headerStr = string.Concat(headers);

            // Body
            var body    = TxtPostData.Text.Trim();
            var bodyStr = (method is "POST" or "PUT" or "PATCH" && !string.IsNullOrEmpty(body))
                          ? $" -d \"{body.Replace("\"", "\\\"")}\"" : "";

            var cmd = $"curl -X {method}{verbose}{follow}{insecure}{proxy}{headerStr}{bodyStr} \"{url}\" 2>&1";
            AppendOut($"[CMD] {cmd}\n\n");
            SetStatus($"curl {method} {url}...");

            try
            {
                await App.Tools.RunAsync(cmd, AppendLine, _cts.Token);
                SetStatus("Done");
                AppendOut("\n");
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
                FileName = $"curl_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }

        // ── IA → Curl: parse and pre-fill fields ─────────────────────────
        public void LoadFromCommand(string cmd)
        {
            // Extract URL (first http/https non-flag token)
            var urlMatch = Regex.Match(cmd, @"(https?://\S+)");
            if (urlMatch.Success) TxtUrl.Text = urlMatch.Groups[1].Value;

            // Method: -X POST or --request POST
            var methodMatch = Regex.Match(cmd, @"(?:-X|--request)\s+(\w+)");
            if (methodMatch.Success)
            {
                var m = methodMatch.Groups[1].Value.ToUpper();
                for (int i = 0; i < CmbMethod.Items.Count; i++)
                    if ((CmbMethod.Items[i] as ComboBoxItem)?.Content?.ToString() == m)
                    { CmbMethod.SelectedIndex = i; break; }
            }
            else if (cmd.Contains(" -d ") || cmd.Contains(" --data "))
            {
                for (int i = 0; i < CmbMethod.Items.Count; i++)
                    if ((CmbMethod.Items[i] as ComboBoxItem)?.Content?.ToString() == "POST")
                    { CmbMethod.SelectedIndex = i; break; }
            }

            // Data: -d / --data
            var dataMatch = Regex.Match(cmd, @"(?:-d|--data)\s+[""']?([^""'\s]+)[""']?");
            if (dataMatch.Success) TxtPostData.Text = dataMatch.Groups[1].Value;

            // Headers: -H "Key: Value"
            var headers = Regex.Matches(cmd, @"-H\s+[""']([^""']+)[""']");
            if (headers.Count > 0)
                TxtHeaders.Text = string.Join("\n", headers.Cast<Match>().Select(m2 => m2.Groups[1].Value));

            if (cmd.Contains("-L") || cmd.Contains("--location")) ChkFollow.IsChecked = true;
            if (cmd.Contains("-k") || cmd.Contains("--insecure"))  ChkInsecure.IsChecked = true;
            if (cmd.Contains("-v") || cmd.Contains("--verbose"))   ChkVerbose.IsChecked = true;
        }
    }
}
