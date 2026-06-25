using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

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

        private static string ToWslPath(string winPath) =>
            winPath.Replace("\\", "/").Replace("C:", "/mnt/c").Replace("D:", "/mnt/d");
    }
}
