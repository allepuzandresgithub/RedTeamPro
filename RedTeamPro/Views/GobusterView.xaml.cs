using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class GobusterView : UserControl
    {
        private CancellationTokenSource? _cts;

        private const string DnsWordlist =
            "/usr/share/wordlists/seclists/Discovery/DNS/subdomains-top1million-5000.txt";

        public GobusterView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t) && TxtUrl.Text == "http://")
                    TxtUrl.Text = $"http://{t}";
                TxtGobWordlist.Text = App.Config.GobusterWordlist;
                TxtGobExt.Text = App.Config.WebExtensions;
            };
        }

        private string Url => TxtUrl.Text.Trim();

        // ── Mode switch — auto-swap wordlist ──────────────────────────
        private void CmbGobMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtGobWordlist == null) return;
            var mode = (CmbGobMode.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";
            if (mode.StartsWith("dns"))
                TxtGobWordlist.Text = DnsWordlist;
            else if (string.IsNullOrEmpty(TxtGobWordlist.Text) || TxtGobWordlist.Text == DnsWordlist)
                TxtGobWordlist.Text = App.Config.GobusterWordlist;
        }

        private void ChkExcludeLen_Checked(object sender, RoutedEventArgs e) =>
            TxtExcludeLen.IsEnabled = true;

        private void ChkExcludeLen_Unchecked(object sender, RoutedEventArgs e)
        {
            TxtExcludeLen.IsEnabled = false;
            TxtExcludeLen.Text = "";
        }

        // ── Gobuster ──────────────────────────────────────────────────
        private async void BtnRunGobuster_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Url)) { AppendOut("[!] Introduce una URL.\n"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";

            var mode    = (CmbGobMode.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "dir";
            var wl      = TxtGobWordlist.Text.Trim();
            var ext     = TxtGobExt.Text.Trim();
            var threads = int.TryParse(TxtGobThreads.Text.Trim(), out var t) ? t : 50;

            var excl301 = ChkExclude301.IsChecked == true ? " -b 301" : "";
            var exclLen = (ChkExcludeLen.IsChecked == true && !string.IsNullOrWhiteSpace(TxtExcludeLen.Text))
                          ? $" --exclude-length {TxtExcludeLen.Text.Trim()}" : "";
            var noErr   = ChkNoError.IsChecked == true ? " --no-error" : "";
            var extFlag = string.IsNullOrEmpty(ext) ? "" : $" -x {ext}";

            string cmd;
            if (mode.StartsWith("dir"))
                cmd = $"gobuster dir -u {Url} -w {wl}{extFlag} -t {threads}{noErr}{excl301}{exclLen} 2>&1";
            else if (mode.StartsWith("dns"))
            {
                var domain = Url.Replace("http://", "").Replace("https://", "").TrimEnd('/');
                cmd = $"gobuster dns --domain {domain} -w {wl} -t {threads}{noErr} 2>&1";
            }
            else
                cmd = $"gobuster vhost -u {Url} -w {wl} --append-domain{noErr} 2>&1";

            AppendOut($"[CMD] {cmd}\n");
            SetStatus("Gobuster running...");

            int elapsed = 0, found = 0;
            var ticker = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ticker.Tick += (_, _) => SetStatus($"Gobuster {++elapsed}s...");
            ticker.Start();

            try
            {
                await App.Tools.RunAsync(cmd, line =>
                {
                    if (!string.IsNullOrEmpty(line) && (line.Contains("(Status:") || line.StartsWith("Found: ")))
                        found++;
                    AppendLine(line);
                }, _cts.Token);
                ticker.Stop();
                SetStatus($"Done — {found} resultado(s)");
                AppendOut(found > 0
                    ? $"\n[+] Gobuster finalizado — {found} resultado(s)."
                    : "\n[-] Gobuster sin resultados. Prueba otra wordlist o revisa la URL.");
            }
            catch (OperationCanceledException) { ticker.Stop(); SetStatus("Cancelado"); }
            catch (Exception ex)
            {
                ticker.Stop();
                AppendOut($"\n[!] Error: {ex.Message}");
                SetStatus("Error");
            }
        }

        // ── Browse ────────────────────────────────────────────────────
        private void BtnBrowseWordlist_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Selecciona wordlist" };
            if (dlg.ShowDialog() == true)
            {
                var wsl = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c");
                TxtGobWordlist.Text = wsl;
                App.Config.GobusterWordlist = wsl;
            }
        }

        // ── Common ────────────────────────────────────────────────────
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
                FileName = $"gobuster_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }

        // ── IA → Gobuster: parse and pre-fill fields ──────────────────────
        public void LoadFromCommand(string cmd)
        {
            var urlMatch = Regex.Match(cmd, @"-u\s+(\S+)");
            if (urlMatch.Success) TxtUrl.Text = urlMatch.Groups[1].Value;

            var wlMatch = Regex.Match(cmd, @"-w\s+(\S+)");
            if (wlMatch.Success) TxtGobWordlist.Text = wlMatch.Groups[1].Value;

            var extMatch = Regex.Match(cmd, @"-x\s+(\S+)");
            if (extMatch.Success) TxtGobExt.Text = extMatch.Groups[1].Value;

            var tMatch = Regex.Match(cmd, @"-t\s+(\d+)");
            if (tMatch.Success) TxtGobThreads.Text = tMatch.Groups[1].Value;
        }
    }
}
