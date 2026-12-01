using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RedTeamPro.Models;

namespace RedTeamPro.Views
{
    public partial class SettingsView : UserControl
    {
        public SettingsView()
        {
            InitializeComponent();
            Loaded += SettingsView_Loaded;
        }

        private async void SettingsView_Loaded(object sender, RoutedEventArgs e)
        {
            await LoadDistrosAsync();
            TxtGobWordlist.Text = App.Config.GobusterWordlist;
            TxtHydraWordlist.Text = App.Config.HydraWordlist;
            TxtWebExt.Text = App.Config.WebExtensions;
            ChkAutoScroll.IsChecked = App.Config.AutoScroll;
            await LoadHostsAsync();
            BtnLoadWinHosts_Click(this, null!);
            HighlightActiveSwatch(App.Config.IconTheme);
            HighlightActiveVisualSwatch(App.Config.VisualTheme);
        }

        private async Task LoadDistrosAsync()
        {
            var distros = await Task.Run(() => App.Wsl.GetDistros());
            CmbDistro.Items.Clear();
            foreach (var d in distros) CmbDistro.Items.Add(d);
            var idx = CmbDistro.Items.IndexOf(App.Config.WslDistro);
            CmbDistro.SelectedIndex = idx >= 0 ? idx : 0;
        }

        private async void BtnRefreshDistros_Click(object sender, RoutedEventArgs e) =>
            await LoadDistrosAsync();

        private async void BtnTestWsl_Click(object sender, RoutedEventArgs e)
        {
            TxtWslTest.Text = "Testing...";
            TxtWslTest.Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(0xFF, 0xB8, 0x00));

            bool ok = await Task.Run(() => App.Wsl.IsWslAvailable());
            if (ok)
            {
                var info = await App.Wsl.RunAsync("uname -sr && whoami 2>&1");
                TxtWslTest.Text = "OK — " + Services.WslService.StripAnsi(info).Replace("\n", " ").Trim();
                TxtWslTest.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x4D, 0xC0, 0xFF));
            }
            else
            {
                TxtWslTest.Text = "FAILED — WSL not available";
                TxtWslTest.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0xFF, 0x33, 0x55));
            }
        }

        private async void BtnInstallTools_Click(object sender, RoutedEventArgs e)
        {
            TxtInstallLog.Text = "[*] Installing tools via apt...\n";
            var cmd = "sudo apt-get update -qq 2>&1 && " +
                      "sudo apt-get install -y nmap gobuster nikto whatweb curl whois dnsutils " +
                      "hydra medusa enum4linux smbclient smbmap ldap-utils snmp " +
                      "exploitdb traceroute netcat-traditional 2>&1";
            try
            {
                await App.Tools.RunAsync(cmd,
                    l => Dispatcher.BeginInvoke(() => { TxtInstallLog.Text += l + "\n"; TxtInstallLog.ScrollToEnd(); }),
                    System.Threading.CancellationToken.None);
                TxtInstallLog.Text += "\n[+] Done.";
            }
            catch (Exception ex)
            {
                TxtInstallLog.Text += $"\n[!] Error: {ex.Message}";
            }
        }

        private void BtnBrowseGobWl_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Select wordlist" };
            if (dlg.ShowDialog() == true)
                TxtGobWordlist.Text = ToWslPath(dlg.FileName);
        }

        private void BtnBrowseHydraWl_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Select wordlist" };
            if (dlg.ShowDialog() == true)
                TxtHydraWordlist.Text = ToWslPath(dlg.FileName);
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (CmbDistro.SelectedItem is string d)
            {
                App.Config.WslDistro = d;
                App.Wsl.SetDistro(d);
            }
            App.Config.GobusterWordlist = TxtGobWordlist.Text.Trim();
            App.Config.HydraWordlist = TxtHydraWordlist.Text.Trim();
            App.Config.WebExtensions = TxtWebExt.Text.Trim();
            App.Config.AutoScroll = ChkAutoScroll.IsChecked == true;
            App.Config.Save();
            MainWindow.Instance.SetStatus("Settings saved.");
        }

        // ── /etc/hosts ────────────────────────────────────────────────
        private async Task LoadHostsAsync()
        {
            TxtHostsStatus.Text = "Cargando...";
            var content = await App.Wsl.RunAsync("cat /etc/hosts 2>&1");
            TxtHosts.Text = Services.WslService.StripAnsi(content).TrimEnd();
            TxtHostsStatus.Text = "Cargado";
        }

        private async void BtnLoadHosts_Click(object sender, RoutedEventArgs e) =>
            await LoadHostsAsync();

        private async void BtnAddHost_Click(object sender, RoutedEventArgs e)
        {
            var entry = TxtHostsEntry.Text.Trim();
            if (string.IsNullOrEmpty(entry)) { TxtHostsStatus.Text = "Escribe una entrada primero"; return; }
            var current = TxtHosts.Text.TrimEnd();
            if (!current.Contains(entry))
            {
                TxtHosts.Text = current + "\n" + entry;
                TxtHostsEntry.Text = "";
                TxtHostsStatus.Text = $"Entrada añadida (no guardada)";
            }
            else
            {
                TxtHostsStatus.Text = "La entrada ya existe";
            }
            await Task.CompletedTask;
        }

        private async void BtnSaveHosts_Click(object sender, RoutedEventArgs e)
        {
            TxtHostsStatus.Text = "Guardando...";
            var content = TxtHosts.Text.Replace("'", "'\\''");
            var cmd = $"echo '{content}' | sudo tee /etc/hosts > /dev/null 2>&1 && echo __OK__";
            var result = await App.Wsl.RunAsync(cmd);
            if (Services.WslService.StripAnsi(result).Contains("__OK__"))
                TxtHostsStatus.Text = "Guardado correctamente";
            else
                TxtHostsStatus.Text = "Error — puede requerir sudo";
        }

        private async void BtnEditHostsTerminal_Click(object sender, RoutedEventArgs e)
        {
            TxtHostsStatus.Text = "Abriendo editor...";
            // Opens nano in a new WSL window
            await App.Wsl.RunAsync("wt.exe wsl -d " + App.Config.WslDistro + " -- sudo nano /etc/hosts");
            TxtHostsStatus.Text = "Editor abierto";
        }

        // ── Windows hosts file ────────────────────────────────────────
        private const string WinHostsPath = @"C:\Windows\System32\drivers\etc\hosts";

        private void BtnLoadWinHosts_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                TxtWinHosts.Text = File.ReadAllText(WinHostsPath);
                TxtWinHostsStatus.Text = "Cargado";
            }
            catch (Exception ex)
            {
                TxtWinHostsStatus.Text = $"Error: {ex.Message}";
            }
        }

        private void BtnAddWinHost_Click(object sender, RoutedEventArgs e)
        {
            var entry = TxtWinHostsEntry.Text.Trim();
            if (string.IsNullOrEmpty(entry)) { TxtWinHostsStatus.Text = "Escribe una entrada primero"; return; }
            var current = TxtWinHosts.Text.TrimEnd();
            if (!current.Contains(entry))
            {
                TxtWinHosts.Text = current + Environment.NewLine + entry;
                TxtWinHostsEntry.Text = "";
                TxtWinHostsStatus.Text = "Entrada añadida (no guardada)";
            }
            else
            {
                TxtWinHostsStatus.Text = "La entrada ya existe";
            }
        }

        private void BtnSaveWinHosts_Click(object sender, RoutedEventArgs e)
        {
            var content = TxtWinHosts.Text;
            // Try direct write first (works if app is elevated)
            try
            {
                File.WriteAllText(WinHostsPath, content);
                TxtWinHostsStatus.Text = "Guardado correctamente";
                return;
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }

            // Fall back: write to temp and copy via elevated PowerShell
            try
            {
                var tmp = Path.GetTempFileName();
                File.WriteAllText(tmp, content);
                var ps = new ProcessStartInfo
                {
                    FileName  = "powershell.exe",
                    Arguments = $"-NoProfile -Command \"Copy-Item '{tmp}' '{WinHostsPath}' -Force; Remove-Item '{tmp}'\"",
                    Verb      = "runas",
                    UseShellExecute = true,
                    CreateNoWindow  = true
                };
                var proc = Process.Start(ps);
                proc?.WaitForExit(8000);
                TxtWinHostsStatus.Text = proc?.ExitCode == 0
                    ? "Guardado correctamente (elevado)"
                    : "Error al guardar (revisa permisos)";
            }
            catch (Exception ex)
            {
                TxtWinHostsStatus.Text = $"Error: {ex.Message}";
            }
        }

        private void BtnOpenWinHostsNotepad_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName        = "notepad.exe",
                    Arguments       = WinHostsPath,
                    Verb            = "runas",
                    UseShellExecute = true
                });
                TxtWinHostsStatus.Text = "Notepad abierto (admin)";
            }
            catch (Exception ex)
            {
                TxtWinHostsStatus.Text = $"Error: {ex.Message}";
            }
        }

        // ── Theme selector ────────────────────────────────────────────
        private void ThemeSwatch_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Border b || b.Tag is not string theme) return;

            ThemeManager.Apply(theme);
            App.Config.IconTheme = theme;
            App.Config.Save();

            HighlightActiveSwatch(theme);
            TxtThemeStatus.Text = $"Tema aplicado: {theme}";
        }

        private void HighlightActiveSwatch(string theme)
        {
            var swatches = new[] { ThemeDefault, ThemeBlue, ThemeOrange, ThemePurple, ThemeRed, ThemeYellow, ThemeGreen };
            var active   = new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x88));
            var inactive = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A));
            var activeBg = new SolidColorBrush(Color.FromRgb(0x00, 0x22, 0x11));
            var inactiveBg = new SolidColorBrush(Color.FromRgb(0x0D, 0x1A, 0x2A));

            foreach (var s in swatches)
            {
                bool isActive = s.Tag?.ToString() == theme;
                s.BorderBrush = isActive ? active : inactive;
                s.Background  = isActive ? activeBg : inactiveBg;
            }
        }

        // ── Visual theme (full re-skin) selector ──────────────────────
        private void VisualTheme_Click(object sender, MouseButtonEventArgs e)
        {
            if (sender is not Border b || b.Tag is not string theme) return;

            ThemeManager.ApplyVisualTheme(theme);
            App.Config.VisualTheme = theme;
            App.Config.Save();

            HighlightActiveVisualSwatch(theme);
            TxtVisualThemeStatus.Text = $"Estilo aplicado: {ThemeManager.DisplayName(theme)}";
        }

        private void HighlightActiveVisualSwatch(string theme)
        {
            var swatches = new[] { VThemeDefault, VThemeHavoc };
            var inactive = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A));
            var accent   = theme == "havoc"
                ? new SolidColorBrush(Color.FromRgb(0xBD, 0x93, 0xF9))
                : new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x88));

            foreach (var s in swatches)
                s.BorderBrush = s.Tag?.ToString() == theme ? accent : inactive;
        }

        private static string ToWslPath(string winPath) =>
            winPath.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("D:", "/mnt/d");
    }
}
