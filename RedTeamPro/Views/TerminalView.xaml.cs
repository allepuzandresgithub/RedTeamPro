using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using RedTeamPro.Services;

namespace RedTeamPro.Views
{
    public partial class TerminalView : UserControl
    {
        private readonly List<string> _history = new();
        private int _historyIdx = -1;
        private string _cwd = "/root";     // always absolute path
        private string _homeDir = "/root"; // detected at connect
        private bool _running;
        private CancellationTokenSource? _cmdCts;

        // Elimina secuencias ANSI no-color y caracteres de control
        private static readonly Regex _stripOther =
            new(@"\x1b\[[0-9;]*[A-HJ-Za-z]|\x1b\].*?(\x07|\x1b\\)|\r|\x0f|\x1b=|\x1b>",
                RegexOptions.Compiled);
        private static readonly Regex _sgrRx =
            new(@"(\x1b\[[0-9;]*m)", RegexOptions.Compiled);

        public TerminalView()
        {
            InitializeComponent();
            Loaded += TerminalView_Loaded;
        }

        private async void TerminalView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDistrosAsync();
            // Auto-connect on open so user doesn't need to press START manually
            if (CmbDistro.Items.Count > 0 && !_running)
                ConnectShell();
        }

        private async Task LoadDistrosAsync()
        {
            // Run on background thread — GetDistros() does blocking ReadToEnd()
            var distros = await Task.Run(() => App.Wsl.GetDistros());
            CmbDistro.Items.Clear();
            foreach (var d in distros) CmbDistro.Items.Add(d);
            if (CmbDistro.Items.Count > 0)
            {
                var idx = CmbDistro.Items.IndexOf(App.Config.WslDistro);
                CmbDistro.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }

        private void CmbDistro_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbDistro.SelectedItem is string d)
            {
                App.Config.WslDistro = d;
                App.Wsl.SetDistro(d);
            }
        }

        // ── Shell controls ────────────────────────────────────────────
        private void BtnStart_Click(object sender, RoutedEventArgs e) => ConnectShell();
        private void BtnStop_Click(object sender, RoutedEventArgs e) => DisconnectShell();
        private void BtnClearTerm_Click(object sender, RoutedEventArgs e) => TermOutput.Document.Blocks.Clear();

        private async void ConnectShell()
        {
            if (_running) return;
            if (CmbDistro.SelectedItem is string d) App.Wsl.SetDistro(d);

            _running = true;
            TxtInput.IsEnabled = true;
            SetStatus(true);

            // Detect actual home directory (absolute path, no tilde)
            try
            {
                var home = (await App.Wsl.RunAsync("pwd")).Trim();
                if (!string.IsNullOrEmpty(home) && home.StartsWith("/"))
                {
                    _homeDir = home;
                    _cwd = home;
                }
            }
            catch { }

            AppendLine($"[RedTeamPro] Terminal conectado a {App.Config.WslDistro}", Color.FromRgb(0x4D, 0xC0, 0xFF));
            ShowPrompt();
            TxtInput.Focus();
        }

        private void DisconnectShell()
        {
            _cmdCts?.Cancel();
            _running = false;
            TxtInput.IsEnabled = false;
            SetStatus(false);
            AppendLine("[RedTeamPro] Desconectado.", Color.FromRgb(0xFF, 0xB8, 0x00));
        }

        // ── Input ─────────────────────────────────────────────────────
        private void TxtInput_KeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    ExecCommand();
                    e.Handled = true;
                    break;
                case Key.Up:
                    NavHistory(1); e.Handled = true;
                    break;
                case Key.Down:
                    NavHistory(-1); e.Handled = true;
                    break;
            }
        }

        private void BtnSend_Click(object sender, RoutedEventArgs e) => ExecCommand();

        private void BtnCtrlC_Click(object sender, RoutedEventArgs e)
        {
            _cmdCts?.Cancel();
            AppendLine("^C", Color.FromRgb(0xFF, 0x33, 0x55));
            TxtInput.IsEnabled = true;
            TxtInput.Focus();
            ShowPrompt();
        }

        private async void ExecCommand()
        {
            if (!_running) return;
            var cmd = TxtInput.Text;
            TxtInput.Clear();
            TxtInput.IsEnabled = false;

            if (!string.IsNullOrEmpty(cmd))
            {
                _history.Insert(0, cmd);
                if (_history.Count > 200) _history.RemoveAt(_history.Count - 1);
                _historyIdx = -1;
            }

            // Mostrar comando en terminal
            AppendColorLine($"$ {cmd}", Color.FromRgb(0x00, 0xFF, 0x88));

            if (string.IsNullOrWhiteSpace(cmd))
            {
                TxtInput.IsEnabled = true;
                TxtInput.Focus();
                ShowPrompt();
                return;
            }

            // Comandos especiales de cliente
            if (cmd.Trim() == "clear" || cmd.Trim() == "cls")
            {
                TermOutput.Document.Blocks.Clear();
                TxtInput.IsEnabled = true;
                TxtInput.Focus();
                ShowPrompt();
                return;
            }

            _cmdCts?.Cancel();
            _cmdCts = new CancellationTokenSource();

            try
            {
                // cd to stored absolute path, run command, capture new absolute path
                var fullCmd = $"cd {ShellEscape(_cwd)} 2>/dev/null; {cmd}; echo \"__PWD__$(pwd)\"";

                await App.Wsl.RunStreamingAsync(
                    fullCmd,
                    line =>
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            if (line.StartsWith("__PWD__"))
                            {
                                var newPath = line[7..].Trim(); // 7 = "__PWD__".Length
                                if (!string.IsNullOrEmpty(newPath)) _cwd = newPath;
                                ShowPrompt();
                            }
                            else
                            {
                                AppendAnsi(line);
                            }
                        });
                    },
                    line => Dispatcher.BeginInvoke(() => AppendAnsi(line)),
                    _cmdCts.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                AppendLine($"[!] Error: {ex.Message}", Color.FromRgb(0xFF, 0x33, 0x55));
            }

            Dispatcher.BeginInvoke(() =>
            {
                TxtInput.IsEnabled = true;
                TxtInput.Focus();
                ShowPrompt();
            });
        }

        private void NavHistory(int dir)
        {
            if (_history.Count == 0) return;
            _historyIdx = Math.Clamp(_historyIdx + dir, -1, _history.Count - 1);
            TxtInput.Text = _historyIdx >= 0 ? _history[_historyIdx] : "";
            TxtInput.CaretIndex = TxtInput.Text.Length;
        }

        // ── Rendering ────────────────────────────────────────────────
        private void ShowPrompt()
        {
            // Display ~ instead of the absolute home path
            var display = _cwd == _homeDir ? "~" :
                          _cwd.StartsWith(_homeDir + "/") ? "~" + _cwd[_homeDir.Length..] :
                          string.IsNullOrEmpty(_cwd) ? "~" : _cwd;
            TxtPrompt.Text = $"[{App.Config.WslDistro}:{display}]$ ";
        }

        private void AppendAnsi(string raw)
        {
            // Quitar secuencias no-color
            var cleaned = _stripOther.Replace(raw ?? "", "");

            // Ignorar líneas completamente vacías o que solo tengan espacios en blanco
            if (string.IsNullOrWhiteSpace(cleaned)) return;

            // Ignorar líneas que sean solo el prompt bash (artefacto de bash sin PTY)
            if (cleaned.TrimEnd().EndsWith("$ ") || cleaned.TrimEnd().EndsWith("# "))
            {
                // Es solo un prompt, lo ignoramos — nosotros mostramos el nuestro
                if (!cleaned.Contains(" ") || cleaned.Length < 5)
                    return;
            }

            var parts = _sgrRx.Split(cleaned);
            var para  = new Paragraph { Margin = new Thickness(0), LineHeight = 1.4 };
            var color = WslService.DefaultTermColor;

            foreach (var part in parts)
            {
                if (_sgrRx.IsMatch(part))
                {
                    color = ParseSgr(part.Length > 3 ? part.Substring(2, part.Length - 3) : "");
                }
                else if (part.Length > 0)
                {
                    para.Inlines.Add(new Run(part) { Foreground = new SolidColorBrush(color) });
                }
            }

            if (para.Inlines.Count > 0)
            {
                TermOutput.Document.Blocks.Add(para);
                TermScroll.ScrollToBottom();
            }
        }

        private void AppendLine(string text, Color color)
        {
            var para = new Paragraph { Margin = new Thickness(0) };
            para.Inlines.Add(new Run(text) { Foreground = new SolidColorBrush(color) });
            TermOutput.Document.Blocks.Add(para);
            TermScroll.ScrollToBottom();
        }

        private void AppendColorLine(string text, Color color)
        {
            var para = new Paragraph { Margin = new Thickness(0) };
            para.Inlines.Add(new Run(text) { Foreground = new SolidColorBrush(color) });
            TermOutput.Document.Blocks.Add(para);
            TermScroll.ScrollToBottom();
        }

        private void SetStatus(bool on)
        {
            ShellDot.Fill = new SolidColorBrush(on
                ? Color.FromRgb(0x00, 0xFF, 0x88)
                : Color.FromRgb(0xFF, 0x33, 0x55));
            TxtShellStatus.Text = on ? "Conectado — " + App.Config.WslDistro : "Desconectado";
            if (on) ShowPrompt();
            else TxtPrompt.Text = "$ ";
        }

        // ── SGR colors ────────────────────────────────────────────────
        private Color ParseSgr(string codes)
        {
            if (string.IsNullOrEmpty(codes) || codes == "0")
                return WslService.DefaultTermColor;
            foreach (var c in codes.Split(';'))
                if (SgrCode(c) is Color col) return col;
            return WslService.DefaultTermColor;
        }

        private static Color? SgrCode(string c) => c switch
        {
            "1"  => Color.FromRgb(0xFF, 0xFF, 0xFF),
            "30" => Color.FromRgb(0x40, 0x50, 0x60),
            "31" => Color.FromRgb(0xFF, 0x55, 0x55),
            "32" => Color.FromRgb(0x55, 0xCC, 0xFF),  // green → light blue
            "33" => Color.FromRgb(0xFF, 0xD7, 0x55),
            "34" => Color.FromRgb(0x55, 0xA0, 0xFF),
            "35" => Color.FromRgb(0xBB, 0x77, 0xFF),
            "36" => Color.FromRgb(0x55, 0xE0, 0xFF),
            "37" => Color.FromRgb(0xCC, 0xE5, 0xFF),
            "90" => Color.FromRgb(0x55, 0x70, 0x88),
            "91" => Color.FromRgb(0xFF, 0x55, 0x55),
            "92" => Color.FromRgb(0x4D, 0xC0, 0xFF),  // bright green → sky blue
            "93" => Color.FromRgb(0xFF, 0xC8, 0x44),
            "94" => Color.FromRgb(0x00, 0xC4, 0xFF),
            "95" => Color.FromRgb(0xBB, 0x88, 0xFF),
            "96" => Color.FromRgb(0x88, 0xEE, 0xFF),
            "97" => Colors.White,
            _    => (Color?)null
        };

        private static string ShellEscape(string path) =>
            "'" + path.Replace("'", "'\\''") + "'";

        // ── IA → Terminal: pre-load a command (user presses Enter to run) ──
        public void SendCommand(string cmd)
        {
            Dispatcher.BeginInvoke(() =>
            {
                TxtInput.Text = cmd;
                TxtInput.Focus();
                TxtInput.CaretIndex = cmd.Length;
            });
        }
    }
}
