using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class WebReconView : UserControl
    {
        private CancellationTokenSource? _cts;

        public WebReconView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t) && TxtUrl.Text == "http://")
                    TxtUrl.Text = $"http://{t}";
            };
        }

        private string Url => TxtUrl.Text.Trim();

        // ── WhatWeb ───────────────────────────────────────────────────
        private async void BtnRunWhatWeb_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Url)) { AppendOut("[!] Introduce una URL.\n"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus($"WhatWeb scanning {Url}...");
            try
            {
                await App.Tools.WhatWeb(Url, AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── WAF ───────────────────────────────────────────────────────
        private async void BtnRunWaf_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(Url)) { AppendOut("[!] Introduce una URL.\n"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("WAF detection...");
            try
            {
                await App.Tools.WafWoof(Url, AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── Common buttons ────────────────────────────────────────────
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
                FileName = $"webrecon_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }
}
