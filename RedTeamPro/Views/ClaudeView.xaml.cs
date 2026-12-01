using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RedTeamPro.Models;

namespace RedTeamPro.Views
{
    public partial class ClaudeView : UserControl
    {
        private CancellationTokenSource? _cts;
        private bool _hasConversation;

        public ClaudeView()
        {
            InitializeComponent();
            Loaded += async (_, _) =>
            {
                TxtKbCount.Text = $"KB: {KnowledgeBase.Count()} machines";
                SelectModelFromConfig();
                await DetectSessionAsync();
            };
        }

        private void SelectModelFromConfig()
        {
            for (int i = 0; i < CmbModel.Items.Count; i++)
                if (CmbModel.Items[i] is ComboBoxItem it && it.Tag?.ToString() == App.Config.ClaudeModel)
                { CmbModel.SelectedIndex = i; return; }
        }

        private string SelectedModel => (CmbModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";

        private void CmbModel_Changed(object sender, SelectionChangedEventArgs e)
        {
            App.Config.ClaudeModel = SelectedModel;
        }

        // ── Session detection ─────────────────────────────────────────────────
        private async Task DetectSessionAsync()
        {
            SetSession("Comprobando sesión…", 0x7A, 0x90, 0xAA);
            const string cmd =
                "if ! command -v claude >/dev/null 2>&1; then echo __NOCLI__; else " +
                "ver=$(claude --version 2>/dev/null | head -n1); " +
                "if [ -f \"$HOME/.claude/.credentials.json\" ] || grep -qs oauthAccount \"$HOME/.claude.json\" 2>/dev/null || [ -n \"$ANTHROPIC_API_KEY\" ]; " +
                "then echo \"__SESSION__|$ver\"; else echo \"__NOSESSION__|$ver\"; fi; fi";
            string res;
            try { res = await App.Wsl.RunAsync(cmd); }
            catch { SetSession("No se pudo comprobar (¿WSL activo?)", 0xFF, 0xB8, 0x00); return; }

            res = Services.WslService.StripAnsi(res).Trim();
            if (res.Contains("__NOCLI__"))
                SetSession("✗ Claude Code NO instalado.\nPulsa «Instalar Claude Code».", 0xFF, 0x55, 0x55);
            else if (res.Contains("__SESSION__"))
            {
                var ver = After(res, "__SESSION__|").Trim();
                SetSession($"✓ Sesión activa.\n{ver}", 0x50, 0xFA, 0x7B);
            }
            else if (res.Contains("__NOSESSION__"))
            {
                var ver = After(res, "__NOSESSION__|").Trim();
                SetSession($"✗ Sin sesión iniciada.\n{ver}\nPulsa «Crear sesión (login)».", 0xFF, 0xB8, 0x00);
            }
            else
                SetSession("No se pudo determinar el estado.", 0x7A, 0x90, 0xAA);
        }

        private static string After(string s, string marker)
        {
            var i = s.IndexOf(marker, StringComparison.Ordinal);
            if (i < 0) return "";
            var rest = s[(i + marker.Length)..];
            var nl = rest.IndexOfAny(new[] { '\r', '\n' });
            return nl >= 0 ? rest[..nl] : rest;
        }

        private void SetSession(string text, byte r, byte g, byte b)
        {
            TxtSessionStatus.Text = text;
            TxtSessionStatus.Foreground = new SolidColorBrush(Color.FromRgb(r, g, b));
        }

        private async void BtnCheckSession_Click(object sender, RoutedEventArgs e)
        {
            await DetectSessionAsync();
            AppendOut("\n[*] Probando sesión en vivo (claude -p)…\n");
            SetStatus("Probando sesión…");
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            const string live =
                "command -v claude >/dev/null 2>&1 || { echo '[!] Claude Code no instalado.'; exit 0; }; " +
                "printf '%s' 'responde unicamente con: SESSION_OK' | claude -p 2>&1 | head -n 30";
            try { await App.Tools.RunAsync(live, AppendLineInvoke, _cts.Token); SetStatus("Done"); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
            catch (Exception ex) { AppendOut("[!] " + ex.Message + "\n"); SetStatus("Error"); }
        }

        private void BtnLogin_Click(object sender, RoutedEventArgs e) =>
            OpenInTerminal("echo '>> Para iniciar sesion sigue el enlace del navegador. Dentro de claude usa /login y /exit.'; claude");

        private void BtnInstall_Click(object sender, RoutedEventArgs e) =>
            OpenInTerminal("echo '>> Instalando Claude Code (npm, requiere Node.js)...'; npm install -g @anthropic-ai/claude-code; echo; echo '>> Listo. Vuelve y pulsa Comprobar sesion, luego Crear sesion.'");

        private void OpenInTerminal(string inner)
        {
            var distro = App.Config.WslDistro;
            var full = inner + "; exec bash";
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wt.exe",
                    Arguments = $"wsl.exe -d {distro} -- bash -lic \"{full}\"",
                    UseShellExecute = true
                });
                SetStatus("Abierto en terminal WSL.");
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "wsl.exe",
                        Arguments = $"-d {distro} -- bash -lic \"{full}\"",
                        UseShellExecute = true
                    });
                    SetStatus("Abierto en WSL.");
                }
                catch (Exception ex) { AppendOut("[!] No se pudo abrir terminal: " + ex.Message + "\n"); }
            }
        }

        // ── Quick actions ─────────────────────────────────────────────────────
        private async void BtnAnalyzeScan_Click(object sender, RoutedEventArgs e) =>
            await Send("Analiza el output de escaneo/enumeración más reciente (si no lo tienes, pídemelo). Identifica servicios, versiones vulnerables, vectores de ataque y prioriza los hallazgos con comandos concretos.", "Analizando…");

        private async void BtnNextSteps_Click(object sender, RoutedEventArgs e) =>
            await Send($"Sugiere los próximos pasos de pentesting para el target {Target()}. Comandos específicos, herramientas y técnicas ordenadas por prioridad.", "Sugiriendo pasos…");

        private async void BtnKbSimilarities_Click(object sender, RoutedEventArgs e) =>
            await Send($"Compara el target actual ({Target()}) con las máquinas anteriores de la Knowledge Base e identifica patrones que se repitan (servicios, vulns, explotación, privesc).", "Buscando similitudes…");

        private async void BtnGenReport_Click(object sender, RoutedEventArgs e) =>
            await Send($"Genera un borrador de reporte de pentesting para {Target()}: resumen ejecutivo, hallazgos, severidad, evidencias y recomendaciones.", "Generando reporte…");

        private static string Target()
        {
            var t = App.Config.Target;
            return string.IsNullOrEmpty(t) ? "(sin definir)" : t;
        }

        // ── Chat ──────────────────────────────────────────────────────────────
        private void TxtMessage_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                e.Handled = true;
                BtnSend_Click(sender, e);
            }
        }

        private async void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            var msg = TxtMessage.Text.Trim();
            if (string.IsNullOrEmpty(msg)) { AppendOut("[!] Escribe un mensaje.\n"); return; }
            TxtMessage.Text = "";
            await Send(msg, "Procesando…");
        }

        private async Task Send(string userMsg, string status)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            var prompt = BuildPrompt(userMsg);
            AppendOut($"\n[TÚ] {userMsg}\n\n[CLAUDE] ");
            SetStatus(status);

            var cmd = BuildClaudeCmd(prompt);
            try
            {
                await App.Tools.RunAsync(cmd, AppendLineInvoke, _cts.Token);
                _hasConversation = true;
                AppendOut("\n");
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
            catch (Exception ex) { AppendOut("\n[!] " + ex.Message + "\n"); SetStatus("Error"); }
        }

        private string BuildPrompt(string msg)
        {
            var sb = new StringBuilder();
            // Only inject the role/context when starting a fresh conversation or
            // when the user explicitly wants KB context (keeps -c turns short).
            if (!_hasConversation || ChkIncludeKb.IsChecked == true)
            {
                sb.AppendLine("[Eres un asistente experto en pentesting y red teaming. Responde en español, directo y práctico, con comandos y técnicas concretas.]");
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t)) sb.AppendLine($"[Target actual: {t}]");
                if (ChkIncludeKb.IsChecked == true)
                {
                    var kb = KnowledgeBase.BuildContext();
                    if (!string.IsNullOrWhiteSpace(kb)) sb.AppendLine($"[Máquinas anteriores (KB):\n{kb}]");
                }
                sb.AppendLine();
            }
            sb.Append(msg);
            return sb.ToString();
        }

        private string BuildClaudeCmd(string prompt)
        {
            var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(prompt));
            var flags = "-p";
            var model = SelectedModel;
            if (!string.IsNullOrEmpty(model)) flags += $" --model {model}";
            if (ChkContinue.IsChecked == true && _hasConversation) flags += " -c";
            // base64 avoids any shell-escaping problems with the prompt content
            return $"echo '{b64}' | base64 -d | claude {flags} 2>&1";
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            _hasConversation = false;     // next send starts a fresh Claude conversation (no -c)
            SetStatus("Nueva conversación.");
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"claude_chat_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLineInvoke(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string s) { TxtOutput.Text += s; TxtOutput.ScrollToEnd(); }
    }
}
