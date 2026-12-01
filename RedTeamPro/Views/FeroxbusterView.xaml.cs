using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RedTeamPro.Views
{
    public partial class FeroxbusterView : UserControl
    {
        private CancellationTokenSource? _cts;
        private readonly StringBuilder _outBuf = new();
        private DispatcherTimer? _flushTimer;
        private int _hits;

        private static readonly Regex _ansi =
            new(@"\x1b\[[0-9;]*[A-Za-z]|\x1b\].*?(\x07|\x1b\\)|\r", RegexOptions.Compiled);

        // Matches feroxbuster result lines: 200  GET  ...
        private static readonly Regex _hitLine =
            new(@"^\d{3}\s+\w+\s+", RegexOptions.Compiled);

        public FeroxbusterView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t))
                    TxtUrl.Text = $"http://{t}";
                TxtWordlistPath.Text = "/usr/share/seclists/Discovery/Web-Content/common.txt";
            };
        }

        // ── Wordlist preset ───────────────────────────────────────────
        private void CmbWordlist_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtWordlistPath == null) return;
            var tag = (CmbWordlist.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            if (tag != "custom")
                TxtWordlistPath.Text = tag;
        }

        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Selecciona wordlist" };
            if (dlg.ShowDialog() == true)
            {
                TxtWordlistPath.Text = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c");
                CmbWordlist.SelectedIndex = CmbWordlist.Items.Count - 1;
            }
        }

        // ── Run ───────────────────────────────────────────────────────
        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            var url = TxtUrl.Text.Trim();
            if (string.IsNullOrEmpty(url) || url == "http://")
            {
                SetStatus("[!] Introduce la URL");
                return;
            }

            var wl = TxtWordlistPath.Text.Trim();
            if (string.IsNullOrEmpty(wl))
            {
                SetStatus("[!] Wordlist vacía");
                return;
            }

            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            _hits = 0;
            TxtOutput.Text = "";
            TxtHitCount.Text = "";
            SetStatus("feroxbuster running...");

            StartFlusher();

            var cmd = BuildCommand(url, wl);
            BufAppend($"[CMD] {cmd}\n\n");

            int elapsed = 0;
            var ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ticker.Tick += (_, _) => SetStatus($"feroxbuster  {++elapsed}s  |  {_hits} hit(s)");
            ticker.Start();

            try
            {
                await App.Tools.RunAsync(cmd, line =>
                {
                    var clean = _ansi.Replace(line ?? "", "").Trim('\r');
                    if (string.IsNullOrEmpty(clean)) return;
                    if (_hitLine.IsMatch(clean))
                        Interlocked.Increment(ref _hits);
                    BufAppend(clean + "\n");
                }, _cts.Token);

                ticker.Stop();
                StopFlusher();
                var msg = _hits > 0
                    ? $"\n[+] Finalizado — {_hits} resultado(s)"
                    : "\n[-] Sin resultados. Prueba con -S para filtrar por tamaño.";
                TxtOutput.Text += msg + "\n";
                TxtOutput.ScrollToEnd();
                SetStatus($"Done — {_hits} hit(s)");
                TxtHitCount.Text = _hits > 0 ? $"[{_hits} hits]" : "";
            }
            catch (OperationCanceledException)
            {
                ticker.Stop();
                StopFlusher();
                SetStatus("Cancelado");
            }
            catch (Exception ex)
            {
                ticker.Stop();
                StopFlusher();
                TxtOutput.Text += $"\n[!] Error: {ex.Message}\n";
                TxtOutput.ScrollToEnd();
                SetStatus("Error");
            }
        }

        private string BuildCommand(string url, string wl)
        {
            var sb = new StringBuilder("feroxbuster");

            sb.Append($" -u \"{url}\"");
            sb.Append($" -w {wl}");

            var threads = int.TryParse(TxtThreads.Text.Trim(), out var t) ? t : 50;
            sb.Append($" -t {threads}");

            var depth = int.TryParse(TxtDepth.Text.Trim(), out var d) ? d : 4;
            sb.Append($" -d {depth}");

            var timeout = int.TryParse(TxtTimeout.Text.Trim(), out var to) ? to : 7;
            sb.Append($" --timeout {timeout}");

            var ext = TxtExtensions.Text.Trim();
            if (!string.IsNullOrEmpty(ext))
            {
                var exts = string.Join(",", ext.Split(',')
                    .Select(x => x.Trim().TrimStart('.')));
                sb.Append($" -x {exts}");
            }

            var codes = TxtStatusCodes.Text.Trim();
            if (!string.IsNullOrEmpty(codes))
                sb.Append($" -s {codes}");

            var filterSize = TxtFilterSize.Text.Trim();
            if (!string.IsNullOrEmpty(filterSize))
                sb.Append($" -S {filterSize}");

            var filterWords = TxtFilterWords.Text.Trim();
            if (!string.IsNullOrEmpty(filterWords))
                sb.Append($" -W {filterWords}");

            var filterLines = TxtFilterLines.Text.Trim();
            if (!string.IsNullOrEmpty(filterLines))
                sb.Append($" -N {filterLines}");

            var rateLimit = TxtRateLimit.Text.Trim();
            if (!string.IsNullOrEmpty(rateLimit) && rateLimit != "0")
                sb.Append($" --rate-limit {rateLimit}");

            var header = TxtHeader.Text.Trim();
            if (!string.IsNullOrEmpty(header))
            {
                foreach (var h in header.Split('|').Select(x => x.Trim()).Where(x => x.Length > 0))
                    sb.Append($" -H \"{h}\"");
            }

            var cookie = TxtCookie.Text.Trim();
            if (!string.IsNullOrEmpty(cookie))
                sb.Append($" -b \"{cookie}\"");

            var ua = TxtUserAgent.Text.Trim();
            if (!string.IsNullOrEmpty(ua))
                sb.Append($" -a \"{ua}\"");

            if (ChkInsecure.IsChecked == true)         sb.Append(" --insecure");
            if (ChkFollowRedirects.IsChecked == true)  sb.Append(" --follow-redirects");
            if (ChkNoRecursion.IsChecked == true)      sb.Append(" --no-recursion");
            else if (ChkForceRecursion.IsChecked == true) sb.Append(" --force-recursion");
            if (ChkSilent.IsChecked == true)           sb.Append(" --silent");
            if (ChkAutoTune.IsChecked == true)         sb.Append(" --auto-tune");
            if (ChkRandomAgent.IsChecked == true)      sb.Append(" --random-agent");

            var extra = TxtExtra.Text.Trim();
            if (!string.IsNullOrEmpty(extra))
                sb.Append($" {extra}");

            sb.Append(" 2>&1");
            return sb.ToString();
        }

        // ── Buffered output ───────────────────────────────────────────
        private void StartFlusher()
        {
            _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _flushTimer.Tick += (_, _) => FlushNow();
            _flushTimer.Start();
        }

        private void StopFlusher()
        {
            _flushTimer?.Stop();
            _flushTimer = null;
            FlushNow();
        }

        private void FlushNow()
        {
            string chunk;
            lock (_outBuf)
            {
                if (_outBuf.Length == 0) return;
                chunk = _outBuf.ToString();
                _outBuf.Clear();
            }
            const int MaxChars = 500_000;
            if (TxtOutput.Text.Length + chunk.Length > MaxChars)
                TxtOutput.Text = TxtOutput.Text[^(MaxChars / 2)..];
            TxtOutput.Text += chunk;
            TxtOutput.ScrollToEnd();
        }

        private void BufAppend(string s) { lock (_outBuf) _outBuf.Append(s); }

        // ── Common ────────────────────────────────────────────────────
        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            SetStatus("Cancelado");
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            TxtHitCount.Text = "";
            SetStatus("Ready");
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"feroxbuster_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }

        // ── IA → Feroxbuster: parse and pre-fill fields ────────────────────
        public void LoadFromCommand(string cmd)
        {
            var urlMatch = Regex.Match(cmd, @"-u\s+(\S+)");
            if (urlMatch.Success) TxtUrl.Text = urlMatch.Groups[1].Value;

            var wlMatch = Regex.Match(cmd, @"-w\s+(\S+)");
            if (wlMatch.Success)
            {
                // Select "Custom" in ComboBox and set path
                foreach (ComboBoxItem item in CmbWordlist.Items)
                    if (item.Content?.ToString() == "Custom")
                    { CmbWordlist.SelectedItem = item; break; }
                TxtWordlistPath.Text = wlMatch.Groups[1].Value;
            }

            var extMatch = Regex.Match(cmd, @"-x\s+(\S+)");
            if (extMatch.Success) TxtExtensions.Text = extMatch.Groups[1].Value;

            var tMatch = Regex.Match(cmd, @"-t\s+(\d+)");
            if (tMatch.Success) TxtThreads.Text = tMatch.Groups[1].Value;

            var dMatch = Regex.Match(cmd, @"-d\s+(\d+)");
            if (dMatch.Success) TxtDepth.Text = dMatch.Groups[1].Value;
        }
    }
}
