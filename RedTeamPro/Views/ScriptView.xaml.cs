using System;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RedTeamPro.Views
{
    public partial class ScriptView : UserControl
    {
        private CancellationTokenSource? _cts;

        public ScriptView()
        {
            InitializeComponent();
            // Ctrl+Enter to run
            TxtCmd.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Return &&
                    (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                {
                    BtnRun_Click(this, new RoutedEventArgs());
                    e.Handled = true;
                }
            };
        }

        // ── Execute ───────────────────────────────────────────────────
        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            var script = TxtCmd.Text.Trim();
            if (string.IsNullOrEmpty(script)) return;

            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("Ejecutando...");

            // Base64-encode the script → no quoting issues for any character
            var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(script));
            var cmd  = $"echo {b64} | base64 -d | bash 2>&1";

            AppendOut($"[RUN] {script.Split('\n')[0].TrimStart('#', ' ')}\n\n");

            try
            {
                await App.Tools.RunAsync(cmd, AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            SetStatus("Stopped");
        }

        // ── Help ──────────────────────────────────────────────────────
        private async void BtnCurlHelp_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("curl --help ...");
            await App.Tools.RunAsync("curl --help all 2>&1", AppendLine, _cts.Token);
            SetStatus("Done");
        }

        private async void BtnFfufHelp_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("ffuf --help ...");
            await App.Tools.RunAsync("ffuf --help 2>&1 || ffuf -h 2>&1", AppendLine, _cts.Token);
            SetStatus("Done");
        }

        private async void BtnNcHelp_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("nc --help ...");
            await App.Tools.RunAsync("nc --help 2>&1; nc -h 2>&1 | head -40", AppendLine, _cts.Token);
            SetStatus("Done");
        }

        private void BtnClearOutput_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            SetStatus("Ready");
        }

        // ── Templates ─────────────────────────────────────────────────
        private void CmbTemplates_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = (CmbTemplates.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
            var t    = App.Config.Target.IfEmptySc("TARGET");
            string tpl;

            switch (item)
            {
                case "curl básico GET":
                    tpl = $"curl -v http://{t}/"; break;

                case "curl skip SSL + headers":
                    tpl = $"curl -sik --max-time 10 https://{t}/"; break;

                case "curl con --resolve":
                    tpl = $"curl -sk -D - \"https://{t}\"\\\n" +
                          $"  --resolve \"{t}:443:IP_DEL_TARGET\""; break;

                case "curl POST JSON":
                    tpl = $"curl -sk \"http://{t}/api/endpoint\"\\\n" +
                          "  -X POST -H \"Content-Type: application/json\"\\\n" +
                          "  -d '{\"key\": \"value\"}'"; break;

                case "curl multipart upload":
                    tpl = $"curl -sk \"http://{t}/upload\"\\\n" +
                          "  -F \"file=@/tmp/shell.php\"\\\n" +
                          "  -F \"action=upload\""; break;

                case "ffuf vhost fuzzing":
                    tpl = $"ffuf -u \"https://{t}\"\\\n" +
                          $"  -H \"Host: FUZZ.{t}\"\\\n" +
                          "  -w /usr/share/seclists/Discovery/DNS/subdomains-top1million-5000.txt\\\n" +
                          "  -mc all -fs 154 -t 80 -timeout 5 -s"; break;

                case "ffuf directory":
                    tpl = $"ffuf -u \"http://{t}/FUZZ\"\\\n" +
                          "  -w /usr/share/wordlists/dirbuster/directory-list-2.3-medium.txt\\\n" +
                          "  -mc 200,301,302,403 -t 60 -timeout 10"; break;

                case "SSRF port scan loop":
                    tpl = "TARGET_HOST=127.0.0.1\n" +
                          $"SSRF_URL=\"https://{t}/api/connect\"\n" +
                          "for port in 21 22 80 443 3000 5000 8080 8443 9000 8888; do\n" +
                          "  RESP=$(curl -sk \"$SSRF_URL\" \\\n" +
                          "    -X POST -H \"Content-Type: application/json\" \\\n" +
                          "    -d \"{\\\"url\\\":\\\"http://$TARGET_HOST:$port\\\"}\" 2>&1)\n" +
                          "  echo \"PORT $port: $RESP\" | head -1\n" +
                          "done"; break;

                case "SSL cert inspection":
                    tpl = $"echo | openssl s_client -connect {t}:443 2>/dev/null \\\n" +
                          "  | openssl x509 -noout -text \\\n" +
                          "  | grep -E \"DNS:|Subject:|CN=\""; break;

                case "Extract JS endpoints":
                    tpl = $"JS_URL=\"https://{t}/assets/app.js\"\n" +
                          "curl -sk \"$JS_URL\" | python3 -c \"\n" +
                          "import sys, re\n" +
                          "js = sys.stdin.read()\n" +
                          "for m in re.findall(r'\\\"(/[a-zA-Z0-9_/.-]{2,60})\\\"', js):\n" +
                          "    if any(x in m for x in ['api','mcp','sse','connect','auth']):\n" +
                          "        print(m)\n" +
                          "\""; break;

                default: return;
            }

            TxtCmd.Text = tpl;
            TxtCmd.Focus();
            TxtCmd.CaretIndex = tpl.Length;
            // Reset combobox
            CmbTemplates.SelectedIndex = 0;
        }

        // ── Helpers ───────────────────────────────────────────────────
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string s) { TxtOutput.Text += s; TxtOutput.ScrollToEnd(); }
    }

    internal static class ScriptExtensions
    {
        public static string IfEmptySc(this string s, string fallback) =>
            string.IsNullOrWhiteSpace(s) ? fallback : s;
    }
}
