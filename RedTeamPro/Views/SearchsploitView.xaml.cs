using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class SearchsploitView : UserControl
    {
        private CancellationTokenSource? _cts;

        public SearchsploitView() => InitializeComponent();

        private async void BtnSearch_Click(object sender, RoutedEventArgs e)
        {
            var q = TxtQuery.Text.Trim();
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Enter a query."); return; }
            Run($"[*] searchsploit {q}");
            try { await App.Tools.Searchsploit(q, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnExact_Click(object sender, RoutedEventArgs e)
        {
            var q = TxtQuery.Text.Trim();
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Enter a query."); return; }
            Run($"[*] searchsploit --exact {q}");
            try { await App.Tools.SearchsploitExact(q, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnShowCode_Click(object sender, RoutedEventArgs e)
        {
            var path = TxtExploitPath.Text.Trim();
            if (string.IsNullOrEmpty(path)) { AppendOut("[!] Enter exploit path."); return; }
            Run($"[*] cat exploit");
            try
            {
                await App.Tools.RunAsync($"searchsploit -p {path} 2>&1 && cat $(searchsploit -p {path} 2>/dev/null | grep 'Path:' | awk '{{print $2}}') 2>&1",
                    AppendLine, _cts!.Token);
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnCopyExploit_Click(object sender, RoutedEventArgs e)
        {
            var path = TxtExploitPath.Text.Trim();
            if (string.IsNullOrEmpty(path)) { AppendOut("[!] Enter exploit path."); return; }
            Run("[*] Copying exploit to /tmp/");
            try
            {
                await App.Tools.RunAsync($"searchsploit -m {path} --dest /tmp/ 2>&1", AppendLine, _cts!.Token);
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
        {
            Run("[*] Updating searchsploit database...");
            try { await App.Tools.SearchsploitUpdate(AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelled"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private void Run(string msg)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = ""; AppendOut(msg + "\n"); SetStatus(msg.Replace("[*] ", "") + "...");
        }

        private void Done() { SetStatus("Done"); AppendOut("\n[+] Finished."); }
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLine(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); }
    }
}
