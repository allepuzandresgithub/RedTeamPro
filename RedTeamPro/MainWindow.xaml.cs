using System;
using System.Windows;
using System.Windows.Controls;
using RedTeamPro.Views;

namespace RedTeamPro
{
    public partial class MainWindow : Window
    {
        private DashboardView?     _dashboard;
        private TerminalView?      _terminal;
        private NmapView?          _nmap;
        private GobusterView?      _gobuster;
        private FfufView?          _ffuf;
        private NiktoView?         _nikto;
        private WebReconView?      _webRecon;
        private NetReconView?      _netRecon;
        private EnumView?          _enum;
        private SearchsploitView?  _searchsploit;
        private BruteView?         _brute;
        private HashcatView?       _hashcat;
        private PrivEscView?       _privEsc;
        private CherryTreeView?    _cherryTree;
        private OllamaView?       _ollama;
        private ClaudeView?        _claude;
        private CveSearchView?     _cveSearch;
        private BurpView?          _burp;
        private TunnelsView?       _tunnels;
        private WiFiView?          _wifi;
        private ReaverView?        _reaver;
        private PixieView?         _pixie;
        private FeroxbusterView?   _feroxbuster;
        private SqlmapView?        _sqlmap;
        private WindowsAttacksView? _winAttacks;
        private DnsView?           _dns;
        private NetcatView?        _netcat;
        private ScriptView?        _script;
        private WiresharkView?     _wireshark;
        private CurlView?          _curl;
        private NotesView?         _notes;
        private SettingsView?      _settings;

        // Cached on UI thread — safe to read from any background thread
        private static MainWindow? _instance;
        public static MainWindow Instance => _instance!;

        public MainWindow()
        {
            InitializeComponent();
            _instance    = this;
            Loaded       += MainWindow_Loaded;
            StateChanged += MainWindow_StateChanged;
        }

        private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateTargetDisplay();
            ShowView("Dashboard");
            await CheckWslAsync();
        }

        // ── Target display (removed from title bar) ───────────────
        public void UpdateTargetDisplay() { }

        // ── Minimize → ocultar a bandeja del sistema ──────────────────
        private void MainWindow_StateChanged(object sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                // Esconde la ventana y deja solo el icono en la bandeja
                Hide();
                ShowInTaskbar = false;
            }
        }

        // ── WSL check ─────────────────────────────────────────────────
        private async System.Threading.Tasks.Task CheckWslAsync()
        {
            TxtWslInfo.Text = "WSL: checking...";
            bool ok = await System.Threading.Tasks.Task.Run(() => App.Wsl.IsWslAvailable());
            if (ok)
            {
                var distros = await System.Threading.Tasks.Task.Run(() => App.Wsl.GetDistros());
                WslDot.Fill = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x00, 0xFF, 0x88));
                TxtWslInfo.Text = $"WSL: {App.Config.WslDistro}  [{distros.Count} distro(s)]";
            }
            else
            {
                TxtWslInfo.Text = "WSL: NOT AVAILABLE";
                MessageBox.Show(
                    "WSL no está disponible o no está instalado.\n\nInstala WSL con: wsl --install",
                    "RedTeamPro — WSL Required", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        // ── Navigation ────────────────────────────────────────────────
        private void Nav_Click(object sender, RoutedEventArgs e)
        {
            if (sender is RadioButton rb && rb.Tag is string tag)
                ShowView(tag);
        }

        public void NavigateTo(string name) => Dispatcher.BeginInvoke(() => ShowView(name));

        private void ShowView(string name)
        {
            SetStatus($"Module: {name}");
            MainContent.Content = name switch
            {
                "Dashboard"    => _dashboard    ??= new DashboardView(),
                "Terminal"     => _terminal     ??= new TerminalView(),
                "Nmap"         => _nmap         ??= new NmapView(),
                "Gobuster"     => _gobuster     ??= new GobusterView(),
                "Ffuf"         => _ffuf         ??= new FfufView(),
                "Nikto"        => _nikto        ??= new NiktoView(),
                "WebRecon"     => _webRecon     ??= new WebReconView(),
                "NetRecon"     => _netRecon     ??= new NetReconView(),
                "Enum"         => _enum         ??= new EnumView(),
                "Searchsploit" => _searchsploit ??= new SearchsploitView(),
                "Brute"        => _brute        ??= new BruteView(),
                "Hashcat"      => _hashcat      ??= new HashcatView(),
                "PrivEsc"      => _privEsc      ??= new PrivEscView(),
                "CveSearch"    => _cveSearch    ??= new CveSearchView(),
                "Burp"         => _burp         ??= new BurpView(),
                "Tunnels"      => _tunnels      ??= new TunnelsView(),
                "Wifite"       => _wifi         ??= new WiFiView(),
                "Reaver"       => _reaver       ??= new ReaverView(),
                "Pixie"        => _pixie        ??= new PixieView(),
                "Feroxbuster"  => _feroxbuster  ??= new FeroxbusterView(),
                "Sqlmap"       => _sqlmap       ??= new SqlmapView(),
                "WindowsAttacks" => _winAttacks ??= new WindowsAttacksView(),
                "Dns"          => _dns          ??= new DnsView(),
                "Netcat"       => _netcat       ??= new NetcatView(),
                "Wireshark"    => _wireshark    ??= new WiresharkView(),
                "Curl"         => _curl         ??= new CurlView(),
                "CherryTree"   => _cherryTree   ??= new CherryTreeView(),
                "Ollama"       => _ollama       ??= new OllamaView(),
                "Claude"       => _claude        ??= new ClaudeView(),
                "Script"       => _script       ??= new ScriptView(),
                "Notes"        => _notes        ??= new NotesView(),
                "Settings"     => _settings     ??= new SettingsView(),
                _              => MainContent.Content
            };
        }

        // ── Window chrome ─────────────────────────────────────────────
        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
            // StateChanged will hide the window to tray
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal : WindowState.Maximized;
            BtnMaximize.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            App.Config.Save();
            Close();
        }

        // ── Status bar ────────────────────────────────────────────────
        public void SetStatus(string msg) => TxtStatus.Text = msg;

        // ── Default nc listener (status bar) ─────────────────────────
        private CancellationTokenSource? _listenerCts;
        private const string DefaultListenerPort = "4444";

        private void BtnListenerIndicator_Click(object sender, RoutedEventArgs e)
        {
            if (_listenerCts != null)
                StopDefaultListener();
            else
                StartDefaultListener();
        }

        private void StartDefaultListener()
        {
            _listenerCts = new CancellationTokenSource();
            SetListenerStatus(true, DefaultListenerPort);
            _ = RunListenerLoop(_listenerCts);
        }

        public void StopDefaultListener()
        {
            _listenerCts?.Cancel();
            _listenerCts = null;
        }

        private async System.Threading.Tasks.Task RunListenerLoop(CancellationTokenSource cts)
        {
            while (!cts.Token.IsCancellationRequested)
            {
                try
                {
                    Dispatcher.BeginInvoke(() => SetStatus($"nc -lvnp {DefaultListenerPort} — waiting for connection..."));
                    await App.Tools.RunAsync(
                        $"nc -lvnp {DefaultListenerPort} 2>&1",
                        line => Dispatcher.BeginInvoke(() =>
                        {
                            if (!string.IsNullOrWhiteSpace(line))
                                SetStatus($"nc :{DefaultListenerPort} ← {line.Trim()}");
                        }),
                        cts.Token);

                    // Session ended — restart automatically
                    if (!cts.Token.IsCancellationRequested)
                    {
                        Dispatcher.BeginInvoke(() => SetStatus($"nc :{DefaultListenerPort} — session closed, restarting..."));
                        await System.Threading.Tasks.Task.Delay(500, cts.Token);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch { break; }
            }
            Dispatcher.BeginInvoke(() =>
            {
                SetListenerStatus(false);
                _listenerCts = null;
                SetStatus("Ready");
            });
        }

        public void SetListenerStatus(bool active, string port = "")
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (active)
                {
                    ListenerDot.Fill = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x00, 0xFF, 0x88));
                    TxtListenerInfo.Text = $"nc :{port}";
                    TxtListenerInfo.Foreground = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x00, 0xFF, 0x88));
                    BtnListenerIndicator.Background = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x00, 0x22, 0x11));
                    BtnListenerIndicator.BorderBrush = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x00, 0xFF, 0x88));
                }
                else
                {
                    ListenerDot.Fill = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x2A, 0x3A, 0x4A));
                    TxtListenerInfo.Text = "nc :off";
                    TxtListenerInfo.Foreground = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x2A, 0x3A, 0x4A));
                    BtnListenerIndicator.Background = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x0D, 0x1A, 0x2A));
                    BtnListenerIndicator.BorderBrush = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(0x1A, 0x2A, 0x3A));
                }
            });
        }

        // ── Active NC shell session ───────────────────────────────────
        public System.Diagnostics.Process? ActiveShellProcess { get; private set; }
        public Action<string>? ShellOutputTap { get; set; }

        public NetcatView NetcatPanel => _netcat ??= new NetcatView();

        public void SetActiveShell(System.Diagnostics.Process? proc)
        {
            ActiveShellProcess = proc;
        }

        public void SendToActiveShell(string cmd)
        {
            try { ActiveShellProcess?.StandardInput.WriteLine(cmd); }
            catch { }
        }

        // Instance is set in constructor — no WPF thread affinity check needed
        // DO NOT use Application.Current.MainWindow here (calls VerifyAccess() → crashes from background threads)
    }
}
