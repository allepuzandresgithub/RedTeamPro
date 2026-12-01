using System;
using System.Windows;
using RedTeamPro.Models;
using RedTeamPro.Services;

// WinForms types used explicitly — avoid global conflict with WPF equivalents
using WFNotifyIcon      = System.Windows.Forms.NotifyIcon;
using WFContextMenu     = System.Windows.Forms.ContextMenuStrip;
using WFToolStripItem   = System.Windows.Forms.ToolStripSeparator;
using DrawIcon          = System.Drawing.Icon;
using DrawSystemIcons   = System.Drawing.SystemIcons;

namespace RedTeamPro
{
    public partial class App : Application
    {
        public static AppConfig Config { get; private set; } = new();
        public static WslService Wsl { get; private set; } = new();
        public static ToolsService Tools { get; private set; } = null!;

        private WFNotifyIcon? _trayIcon;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Config = AppConfig.Load();
            Wsl.SetDistro(Config.WslDistro);
            Tools = new ToolsService(Wsl);
            ThemeManager.ApplyVisualTheme(Config.VisualTheme);
            ThemeManager.Apply(Config.IconTheme);
            InitTrayIcon();
        }

        private void InitTrayIcon()
        {
            _trayIcon = new WFNotifyIcon
            {
                Visible = true,
                Text = "RedTeamPro"
            };

            try
            {
                var stream = GetResourceStream(new Uri("Assets/app.ico", UriKind.Relative))?.Stream;
                _trayIcon.Icon = stream != null ? new DrawIcon(stream) : DrawSystemIcons.Shield;
            }
            catch
            {
                _trayIcon.Icon = DrawSystemIcons.Shield;
            }

            var menu = new WFContextMenu();
            menu.Items.Add("Mostrar", null, (_, _) => RestoreWindow());
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("Salir", null, (_, _) =>
            {
                _trayIcon.Visible = false;
                Shutdown();
            });
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (_, _) => RestoreWindow();
        }

        private static void RestoreWindow()
        {
            var win = Current.MainWindow;
            if (win == null) return;
            win.Show();
            win.WindowState = WindowState.Normal;
            win.Activate();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _trayIcon?.Dispose();
            Config.Save();
            base.OnExit(e);
        }
    }
}
