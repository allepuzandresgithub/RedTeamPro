using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RedTeamPro.Services;

namespace RedTeamPro.Views
{
    public partial class DashboardView : UserControl
    {
        private CancellationTokenSource? _cts;

        public DashboardView()
        {
            InitializeComponent();
            Loaded += DashboardView_Loaded;
        }

        private async void DashboardView_Loaded(object sender, RoutedEventArgs e)
        {
            TxtTarget.Text = App.Config.Target;
            LoadRecentTargets();
            await RefreshWslStatusAsync();
        }

        // ── Target ────────────────────────────────────────────────────
        private void TxtTarget_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) SetTarget();
        }

        private void BtnSetTarget_Click(object sender, RoutedEventArgs e) => SetTarget();

        private void SetTarget()
        {
            var t = TxtTarget.Text.Trim();
            if (string.IsNullOrEmpty(t)) return;
            App.Config.Target = t;
            App.Config.AddRecentTarget(t);
            App.Config.Save();
            LoadRecentTargets();
            MainWindow.Instance.UpdateTargetDisplay();
            AppendOut($"[+] Target set: {t}");
        }

        private void CmbRecent_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (CmbRecent.SelectedItem is string s)
            {
                TxtTarget.Text = s;
                App.Config.Target = s;
                MainWindow.Instance.UpdateTargetDisplay();
                CmbRecent.SelectedIndex = -1;
            }
        }

        private void LoadRecentTargets()
        {
            CmbRecent.Items.Clear();
            foreach (var t in App.Config.RecentTargets)
                CmbRecent.Items.Add(t);
        }

        // ── WSL status ────────────────────────────────────────────────
        private async System.Threading.Tasks.Task RefreshWslStatusAsync()
        {
            TxtWslStatus.Text = "Checking WSL...";
            WslStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0xB8, 0x00));

            bool ok = await System.Threading.Tasks.Task.Run(() => App.Wsl.IsWslAvailable());
            if (ok)
            {
                var distros = await System.Threading.Tasks.Task.Run(() => App.Wsl.GetDistros());
                WslStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x88));
                TxtWslStatus.Text = "WSL Available — " + App.Config.WslDistro;
                TxtWslDistros.Text = "Distros: " + string.Join(", ", distros);
                var info = await App.Wsl.RunAsync("uname -sr && whoami 2>&1");
                TxtWslSysInfo.Text = WslService.StripAnsi(info).Trim();
            }
            else
            {
                WslStatusDot.Fill = new SolidColorBrush(Color.FromRgb(0xFF, 0x33, 0x55));
                TxtWslStatus.Text = "WSL NOT available";
                TxtWslDistros.Text = "Install with: wsl --install";
            }
        }

        private async void BtnRefreshWsl_Click(object sender, RoutedEventArgs e) =>
            await RefreshWslStatusAsync();

        // ── Quick actions ─────────────────────────────────────────────
        private async void BtnQuickNmap_Click(object sender, RoutedEventArgs e)
        {
            var t = App.Config.Target;
            if (string.IsNullOrEmpty(t)) { AppendOut("[!] Set a target first."); return; }
            AppendOut($"[*] Quick Nmap: {t}\n");
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            try
            {
                await App.Tools.NmapQuick(t,
                    l => Dispatcher.BeginInvoke(() => AppendOut(l)), _cts.Token);
                AppendOut("\n[+] Done.");
            }
            catch (System.OperationCanceledException) { AppendOut("[!] Cancelled."); }
        }

        private async void BtnPing_Click(object sender, RoutedEventArgs e)
        {
            var t = App.Config.Target;
            if (string.IsNullOrEmpty(t)) { AppendOut("[!] Set a target first."); return; }
            AppendOut($"[*] Ping {t}\n");
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            try
            {
                await App.Tools.Ping(t, 4,
                    l => Dispatcher.BeginInvoke(() => AppendOut(l)), _cts.Token);
            }
            catch (System.OperationCanceledException) { AppendOut("[!] Cancelled."); }
        }

        private async void BtnWhois_Click(object sender, RoutedEventArgs e)
        {
            var t = App.Config.Target;
            if (string.IsNullOrEmpty(t)) { AppendOut("[!] Set a target first."); return; }
            AppendOut($"[*] Whois {t}\n");
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            try
            {
                await App.Tools.Whois(t,
                    l => Dispatcher.BeginInvoke(() => AppendOut(l)), _cts.Token);
            }
            catch (System.OperationCanceledException) { AppendOut("[!] Cancelled."); }
        }

        private void BtnOpenTerminal_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Instance.FindName("NavTerminal") is RadioButton rb)
                rb.IsChecked = true;
        }

        private async void BtnCheckTools_Click(object sender, RoutedEventArgs e)
        {
            var tools = new[] {
                "nmap","gobuster","nikto","whatweb","hydra","searchsploit",
                "enum4linux","smbclient","curl","whois","dig","theHarvester",
                "sublist3r","ffuf","medusa","snmpwalk","ldapsearch","wafw00f"
            };

            ToolsList.Items.Clear();
            var items = new List<ToolItem>();
            foreach (var tool in tools)
            {
                var out_ = await App.Wsl.RunAsync($"which {tool} 2>/dev/null && echo __OK__ || echo __MISS__");
                bool found = out_.Contains("__OK__");
                items.Add(new ToolItem
                {
                    Name = tool,
                    Color = found
                        ? new SolidColorBrush(Color.FromRgb(0x00, 0x2A, 0x14))
                        : new SolidColorBrush(Color.FromRgb(0x22, 0x00, 0x0C)),
                    TextColor = found
                        ? new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x88))
                        : new SolidColorBrush(Color.FromRgb(0xFF, 0x33, 0x55))
                });
            }
            ToolsList.ItemsSource = items;
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e) => TxtOutput.Text = "";

        private void AppendOut(string line)
        {
            TxtOutput.Text += line + "\n";
            TxtOutput.ScrollToEnd();
        }

        private class ToolItem
        {
            public string Name { get; set; } = "";
            public Brush Color { get; set; } = Brushes.Transparent;
            public Brush TextColor { get; set; } = Brushes.White;
        }
    }
}
