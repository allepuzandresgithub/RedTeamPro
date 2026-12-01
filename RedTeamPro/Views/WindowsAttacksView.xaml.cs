using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class WindowsAttacksView : UserControl
    {
        private CancellationTokenSource? _cts;

        public WindowsAttacksView()
        {
            InitializeComponent();
            Loaded += (_, _) => { if (string.IsNullOrEmpty(TxtTarget.Text)) TxtTarget.Text = App.Config.Target; };
        }

        // ── Build a command from a technique template + the credential fields ──
        private void Tech_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string tpl)
            {
                TxtCommand.Text = Fill(tpl);
                SetStatus("Comando listo — revísalo y pulsa  ▶ Run  (o  ⧉ Terminal).");
            }
        }

        private string Fill(string t)
        {
            string dom    = TxtDomain.Text.Trim();
            string dc     = TxtTarget.Text.Trim();
            string dchost = TxtDcHost.Text.Trim();
            string u      = TxtUser.Text.Trim();
            string p      = TxtPass.Text;
            string h      = TxtHash.Text.Trim();
            string users  = string.IsNullOrWhiteSpace(TxtUsers.Text)  ? "users.txt"     : TxtUsers.Text.Trim();
            string passes = string.IsNullOrWhiteSpace(TxtPasses.Text) ? "passwords.txt" : TxtPasses.Text.Trim();

            return t
                .Replace("{DOM}", string.IsNullOrEmpty(dom) ? "DOMAIN" : dom)
                .Replace("{DCHOST}", string.IsNullOrEmpty(dchost) ? dc : dchost)
                .Replace("{DC}", string.IsNullOrEmpty(dc) ? "TARGET" : dc)
                .Replace("{U}", u)
                .Replace("{P}", p)
                .Replace("{H}", h)
                .Replace("{USERS}", users)
                .Replace("{PASSES}", passes)
                .Replace("{DN}", ToDn(dom));
        }

        // corp.local -> DC=corp,DC=local
        private static string ToDn(string domain) =>
            string.IsNullOrWhiteSpace(domain)
                ? "DC=DOMAIN,DC=LOCAL"
                : "DC=" + string.Join(",DC=", domain.Split('.'));

        // ── Run inline (streaming output) ─────────────────────────────────────
        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            var cmd = TxtCommand.Text.Trim();
            if (string.IsNullOrEmpty(cmd)) { AppendOut("[!] No hay comando. Elige una técnica arriba."); return; }

            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            AppendOut("\n$ " + cmd + "\n");
            SetStatus("Ejecutando...");
            try
            {
                await App.Tools.RunAsync(cmd + " 2>&1", AppendLine, _cts.Token);
                SetStatus("Done");
                AppendOut("\n[+] Finalizado.");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
            catch (Exception ex) { AppendOut("[!] " + ex.Message); SetStatus("Error"); }
        }

        // ── Open the command in a real interactive WSL terminal ───────────────
        private void BtnTerminal_Click(object sender, RoutedEventArgs e)
        {
            var cmd = TxtCommand.Text.Trim();
            if (string.IsNullOrEmpty(cmd)) { AppendOut("[!] No hay comando."); return; }
            var distro = App.Config.WslDistro;
            var inner  = $"{cmd}; echo; echo '[proceso terminado — pulsa Enter]'; exec bash";
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "wt.exe",
                    Arguments = $"wsl.exe -d {distro} -- bash -lic \"{inner}\"",
                    UseShellExecute = true
                });
                SetStatus("Abierto en Windows Terminal (WSL).");
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "wsl.exe",
                        Arguments = $"-d {distro} -- bash -lic \"{inner}\"",
                        UseShellExecute = true
                    });
                    SetStatus("Abierto en WSL.");
                }
                catch (Exception ex) { AppendOut("[!] No se pudo abrir terminal: " + ex.Message); }
            }
        }

        private void BtnWad_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://wadcoms.github.io/",
                    UseShellExecute = true
                });
            }
            catch (Exception ex) { AppendOut("[!] " + ex.Message); }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"winattacks_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLine(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); }
    }
}
