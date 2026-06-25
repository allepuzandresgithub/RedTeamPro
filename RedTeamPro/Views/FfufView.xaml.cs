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
    public partial class FfufView : UserControl
    {
        private CancellationTokenSource? _cts;
        private readonly StringBuilder _outBuf = new();
        private DispatcherTimer? _flushTimer;
        private int _hits;
        private bool _installing;

        private const string SeclistsCheck = "/usr/share/seclists/Discovery/Web-Content/common.txt";
        private const string DefaultWordlist = "/usr/share/seclists/Discovery/Web-Content/common.txt";

        private static readonly Regex _ansi =
            new(@"\x1b\[[0-9;]*[A-Za-z]|\x1b\].*?(\x07|\x1b\\)|\r", RegexOptions.Compiled);

        public FfufView()
        {
            InitializeComponent();
            Loaded += async (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t))
                    TxtBaseUrl.Text = $"http://{t}";

                // Check if SecLists is installed
                await CheckSeclistsAsync();
            };
        }

        // ── SecLists check ────────────────────────────────────────────
        private async System.Threading.Tasks.Task CheckSeclistsAsync()
        {
            SetStatus("Comprobando SecLists...");
            try
            {
                var result = await App.Wsl.RunAsync(
                    $"test -f {SeclistsCheck} && echo FOUND || echo MISSING");

                if (result.Contains("FOUND"))
                {
                    SeclistsBanner.Visibility = Visibility.Collapsed;
                    TxtWordlist.Text = DefaultWordlist;
                    SetStatus("Ready");
                }
                else
                {
                    SeclistsBanner.Visibility = Visibility.Visible;
                    TxtWordlist.Text = DefaultWordlist; // keep path, user can install
                    SetStatus("SecLists no instalado — instala para usar las wordlists");
                    AppendOut("[!] SecLists no está instalado en WSL.\n" +
                              "    Pulsa 'Instalar SecLists' en el panel izquierdo para instalarlo.\n\n");
                }
            }
            catch
            {
                SetStatus("Ready");
            }
        }

        // ── Install SecLists ──────────────────────────────────────────
        private async void BtnInstallSeclists_Click(object sender, RoutedEventArgs e)
        {
            if (_installing) return;
            _installing = true;
            BtnInstallSeclists.IsEnabled = false;
            BtnInstallSeclists.Content = "Instalando...";
            TxtOutput.Text = "";
            SetStatus("Instalando SecLists...");

            // Try apt first (Kali/Parrot/Debian), fall back to GitHub clone
            const string cmd =
                "apt-get install -y seclists 2>&1 || " +
                "(echo '[*] apt falló, clonando desde GitHub...' && " +
                "git clone --depth 1 https://github.com/danielmiessler/SecLists.git /usr/share/seclists 2>&1)";

            AppendOut("[*] Instalando SecLists...\n    Esto puede tardar varios minutos.\n\n");

            try
            {
                await App.Tools.RunAsync(cmd, AppendLine, CancellationToken.None);

                // Re-check after install
                var check = await App.Wsl.RunAsync(
                    $"test -f {SeclistsCheck} && echo FOUND || echo MISSING");

                if (check.Contains("FOUND"))
                {
                    SeclistsBanner.Visibility = Visibility.Collapsed;
                    TxtWordlist.Text = DefaultWordlist;
                    AppendOut("\n[+] SecLists instalado correctamente.\n");
                    SetStatus("SecLists instalado — Ready");
                }
                else
                {
                    AppendOut("\n[!] Instalación completada pero el archivo esperado no se encontró.\n" +
                              "    Comprueba la salida de arriba o introduce la ruta manualmente.\n");
                    SetStatus("Revisa la salida");
                    BtnInstallSeclists.IsEnabled = true;
                    BtnInstallSeclists.Content = "Reintentar";
                }
            }
            catch (Exception ex)
            {
                AppendOut($"\n[!] Error: {ex.Message}\n");
                SetStatus("Error durante instalación");
                BtnInstallSeclists.IsEnabled = true;
                BtnInstallSeclists.Content = "Reintentar";
            }
            finally
            {
                _installing = false;
            }
        }

        // ── Wordlist preset selector ───────────────────────────────────
        private void CmbWordlistPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtWordlist == null) return;
            var tag = (CmbWordlistPreset.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            if (tag != "custom")
                TxtWordlist.Text = tag;
        }

        // ── Quick URL builders ────────────────────────────────────────
        private void BtnQuickDir_Click(object sender, RoutedEventArgs e) =>
            TxtFfufUrl.Text = TxtBaseUrl.Text.TrimEnd('/') + "/FUZZ";

        private void BtnQuickParam_Click(object sender, RoutedEventArgs e) =>
            TxtFfufUrl.Text = TxtBaseUrl.Text.TrimEnd('/') + "?FUZZ=1";

        private void BtnQuickVhost_Click(object sender, RoutedEventArgs e)
        {
            // For vhost, the URL stays base but we use ffuf header injection
            // We set the URL to base and the user should add Host header in extensions or extra
            TxtFfufUrl.Text = TxtBaseUrl.Text.Trim();
            AppendOut("[*] Para vhost fuzzing la URL es la base del servidor y ffuf inyecta el Host header.\n" +
                      $"    Usa: ffuf -u {TxtBaseUrl.Text.Trim()} -H \"Host: FUZZ\" -w <wordlist>\n" +
                      "    Puedes añadir '-H \"Host: FUZZ.dominio.htb\"' en el campo extra cuando salga soporte.\n\n");
        }

        // ── Run ffuf ──────────────────────────────────────────────────
        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            var ffufUrl = TxtFfufUrl.Text.Trim();
            if (string.IsNullOrEmpty(ffufUrl) || !ffufUrl.Contains("FUZZ"))
            {
                SetStatus("[!] La URL debe contener FUZZ");
                AppendOut("[!] Pon FUZZ en la URL como placeholder (ej: http://target/FUZZ)\n");
                return;
            }

            var wl = TxtWordlist.Text.Trim();
            if (string.IsNullOrEmpty(wl))
            {
                SetStatus("[!] Wordlist vacía");
                AppendOut("[!] Selecciona una wordlist.\n");
                return;
            }

            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            _hits = 0;
            TxtOutput.Text = "";
            TxtHitCount.Text = "";
            SetStatus("ffuf running...");

            StartFlusher();

            var ext     = TxtExt.Text.Trim();
            var threads = int.TryParse(TxtThreads.Text.Trim(), out var th) ? th : 40;
            var timeout = int.TryParse(TxtTimeout.Text.Trim(), out var to) ? to : 10;
            var mc      = TxtMc.Text.Trim();
            var fs      = TxtFs.Text.Trim();
            var fw      = TxtFw.Text.Trim();
            var follow  = ChkFollow.IsChecked == true ? " -r" : "";
            var recur   = ChkRecursive.IsChecked == true ? " -recursion -recursion-depth 2" : "";

            var extFlag = string.IsNullOrEmpty(ext) ? "" :
                " -e " + string.Join(",",
                    ext.Split(',').Select(x => x.Trim().StartsWith(".") ? x.Trim() : "." + x.Trim()));
            var mcFlag = string.IsNullOrEmpty(mc) ? "" : $" -mc {mc}";
            var fsFlag = string.IsNullOrEmpty(fs) ? "" : $" -fs {fs}";
            var fwFlag = string.IsNullOrEmpty(fw) ? "" : $" -fw {fw}";

            // -s = silent: no banner/progress bar — essential for clean piped output
            var cmd = $"ffuf -u \"{ffufUrl}\" -w {wl} -t {threads} -timeout {timeout}{extFlag}{mcFlag}{fsFlag}{fwFlag}{follow}{recur} -s 2>&1";
            BufAppend($"[CMD] {cmd}\n\n");

            int elapsed = 0;
            var ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ticker.Tick += (_, _) => SetStatus($"ffuf  {++elapsed}s  |  {_hits} hit(s)");
            ticker.Start();

            try
            {
                await App.Tools.RunAsync(cmd, line =>
                {
                    var clean = _ansi.Replace(line ?? "", "").Trim('\r');
                    if (string.IsNullOrEmpty(clean)) return;
                    if (clean.Contains("[Status:") || clean.Contains("[Size:"))
                        Interlocked.Increment(ref _hits);
                    BufAppend(clean + "\n");
                }, _cts.Token);

                ticker.Stop();
                StopFlusher();

                var msg = _hits > 0
                    ? $"\n[+] ffuf finalizado — {_hits} hit(s)"
                    : "\n[-] ffuf sin resultados. Prueba con -fs para filtrar respuestas por tamaño.";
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

        // ── Browse ────────────────────────────────────────────────────
        private void BtnBrowse_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Selecciona wordlist" };
            if (dlg.ShowDialog() == true)
            {
                TxtWordlist.Text = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c");
                // Switch preset to custom
                CmbWordlistPreset.SelectedIndex = CmbWordlistPreset.Items.Count - 1;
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
            TxtHitCount.Text = "";
            SetStatus("Ready");
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"ffuf_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }
}
