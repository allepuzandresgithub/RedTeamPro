using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class TunnelsView : UserControl
    {
        private CancellationTokenSource? _cts;

        public TunnelsView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                TxtTargetLabel.Text = string.IsNullOrEmpty(t) ? "—" : t;
                if (!string.IsNullOrEmpty(t)) TxtSshHost.Text = t;
            };
        }

        private string SshUser => TxtSshUser.Text.Trim();
        private string SshHost => TxtSshHost.Text.Trim();
        private string SshPort => string.IsNullOrEmpty(TxtSshPort.Text.Trim()) ? "22" : TxtSshPort.Text.Trim();

        // ── SSH Local forward (-L) ────────────────────────────────────
        private async void BtnLocalFwd_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateSsh()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();

            var lp  = TxtLocalFwdLocalPort.Text.Trim();
            var rh  = TxtLocalFwdRemHost.Text.Trim();
            var rp  = TxtLocalFwdRemPort.Text.Trim();
            var cmd = $"ssh -L {lp}:{rh}:{rp} {SshUser}@{SshHost} -p {SshPort} -N -o StrictHostKeyChecking=no 2>&1";

            AppendOut($"[CMD] {cmd}\n[*] Tunnel activo — Ctrl+C / STOP para cerrar\n");
            SetStatus($"Local tunnel :{lp} → {rh}:{rp}");
            try { await App.Tools.RunAsync(cmd, AppendLine, _cts.Token); }
            catch (OperationCanceledException) { SetStatus("Tunnel cerrado"); }
        }

        // ── SSH Remote forward (-R) ───────────────────────────────────
        private async void BtnRemoteFwd_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateSsh()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();

            var rp  = TxtRemoteFwdRemPort.Text.Trim();
            var lh  = TxtRemoteFwdLocHost.Text.Trim();
            var lp  = TxtRemoteFwdLocPort.Text.Trim();
            var cmd = $"ssh -R {rp}:{lh}:{lp} {SshUser}@{SshHost} -p {SshPort} -N -o StrictHostKeyChecking=no 2>&1";

            AppendOut($"[CMD] {cmd}\n[*] Tunnel activo — Ctrl+C / STOP para cerrar\n");
            SetStatus($"Remote tunnel {SshHost}:{rp} → {lh}:{lp}");
            try { await App.Tools.RunAsync(cmd, AppendLine, _cts.Token); }
            catch (OperationCanceledException) { SetStatus("Tunnel cerrado"); }
        }

        // ── SSH Dynamic SOCKS5 (-D) ───────────────────────────────────
        private async void BtnDynSocks_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateSsh()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();

            var sp  = TxtDynPort.Text.Trim();
            var cmd = $"ssh -D {sp} {SshUser}@{SshHost} -p {SshPort} -N -o StrictHostKeyChecking=no 2>&1";

            AppendOut($"[CMD] {cmd}\n[*] SOCKS5 proxy en 127.0.0.1:{sp} — configura tu browser/proxychains\n");
            SetStatus($"SOCKS5 proxy 127.0.0.1:{sp} vía {SshHost}");
            try { await App.Tools.RunAsync(cmd, AppendLine, _cts.Token); }
            catch (OperationCanceledException) { SetStatus("SOCKS5 cerrado"); }
        }

        // ── ngrok ─────────────────────────────────────────────────────
        private async void BtnNgrok_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var proto = (CmbNgrokProto.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "tcp";
            var port  = TxtNgrokPort.Text.Trim();
            var cmd   = $"ngrok {proto} {port} 2>&1";

            AppendOut($"[CMD] {cmd}\n[*] ngrok iniciando... (puede tardar unos segundos)\n");
            SetStatus($"ngrok {proto} {port}...");
            try
            {
                await App.Tools.RunAsync(cmd, AppendLine, _cts.Token);
                SetStatus("ngrok terminado");
            }
            catch (OperationCanceledException) { SetStatus("ngrok detenido"); }
        }

        private async void BtnNgrokList_Click(object sender, RoutedEventArgs e)
        {
            AppendOut("[*] Consultando ngrok API (http://127.0.0.1:4040/api/tunnels)...\n");
            try
            {
                await App.Tools.RunAsync("curl -s http://127.0.0.1:4040/api/tunnels 2>&1 | python3 -m json.tool", AppendLine, CancellationToken.None);
            }
            catch { AppendOut("[!] No se pudo conectar a ngrok. ¿Está corriendo?\n"); }
        }

        // ── localtonet ────────────────────────────────────────────────
        private async void BtnLocaltonet_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var token = TxtLtnToken.Text.Trim();
            var port  = TxtLtnPort.Text.Trim();
            var type  = (CmbLtnType.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "tcp";

            if (string.IsNullOrEmpty(token)) { AppendOut("[!] Introduce tu token de localtonet\n"); return; }

            var cmd = $"localtonet authtoken {token} && localtonet {type} {port} 2>&1";
            AppendOut($"[CMD] {cmd}\n[*] localtonet iniciando...\n");
            SetStatus($"localtonet {type} {port}...");
            try
            {
                await App.Tools.RunAsync(cmd, AppendLine, _cts.Token);
                SetStatus("localtonet terminado");
            }
            catch (OperationCanceledException) { SetStatus("localtonet detenido"); }
        }

        // ── Control ───────────────────────────────────────────────────
        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            SetStatus("Detenido");
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            SetStatus("Ready");
        }

        private bool ValidateSsh()
        {
            if (string.IsNullOrEmpty(SshHost))
            {
                AppendOut("[!] Introduce el host SSH\n");
                return false;
            }
            return true;
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;
        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }
}
