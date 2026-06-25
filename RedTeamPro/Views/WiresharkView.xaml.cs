using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class WiresharkView : UserControl
    {
        private CancellationTokenSource? _cts;

        private string Iface  => string.IsNullOrWhiteSpace(TxtIface.Text)  ? "eth0"             : TxtIface.Text.Trim();
        private string Count  => string.IsNullOrWhiteSpace(TxtCount.Text)  ? "200"              : TxtCount.Text.Trim();
        private string Pcap   => string.IsNullOrWhiteSpace(TxtPcapFile.Text) ? "/tmp/capture.pcap" : TxtPcapFile.Text.Trim();

        public WiresharkView() => InitializeComponent();

        // ── List interfaces ───────────────────────────────────────────
        private async void BtnListIfaces_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "[*] Interfaces disponibles (tshark -D):\n\n";
            SetStatus("Listing interfaces...");
            await Run("tshark -D 2>&1");
            SetStatus("Done — escribe el nombre en el campo Iface");
        }

        // ── Live capture ──────────────────────────────────────────────
        private async void BtnCapture_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();

            var filter  = TxtCapFilter.Text.Trim();
            var outfile = TxtOutFile.Text.Trim();
            var count   = Count;

            var f = $"-i {Iface}";
            if (!string.IsNullOrEmpty(filter))  f += $" -f \"{filter}\"";
            if (count != "0")                   f += $" -c {count}";
            if (!string.IsNullOrEmpty(outfile)) f += $" -w {outfile}";
            // Display to stdout in addition to writing file
            f += " 2>&1";

            var cmd = $"tshark {f}";
            TxtOutput.Text = $"[CMD] {cmd}\n[*] Capturando en {Iface}...\n\n";
            SetStatus($"Capturing on {Iface}...");
            await Run(cmd);
            SetStatus($"Capture done → {(string.IsNullOrEmpty(outfile) ? "only display" : outfile)}");
        }

        // ── Read pcap ─────────────────────────────────────────────────
        private async void BtnReadPcap_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var df  = TxtDisplayFilter.Text.Trim();
            var cmd = string.IsNullOrEmpty(df)
                      ? $"tshark -r {Pcap} 2>&1"
                      : $"tshark -r {Pcap} -Y \"{df}\" 2>&1";
            TxtOutput.Text = $"[CMD] {cmd}\n\n";
            SetStatus("Reading pcap...");
            await Run(cmd);
            SetStatus("Done");
        }

        // ── Quick analysis ────────────────────────────────────────────
        private async void BtnHttpReqs_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = $"tshark -r {Pcap} -Y \"http.request\" " +
                      "-T fields -e ip.src -e http.host -e http.request.method -e http.request.uri 2>&1 | head -100";
            TxtOutput.Text = $"[HTTP Requests from {Pcap}]\n\n";
            SetStatus("HTTP requests...");
            await Run(cmd);
            SetStatus("Done");
        }

        private async void BtnDnsQueries_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = $"tshark -r {Pcap} -Y \"dns.qry.name\" " +
                      "-T fields -e frame.time -e ip.src -e dns.qry.name -e dns.qry.type 2>&1 | head -200";
            TxtOutput.Text = $"[DNS Queries from {Pcap}]\n\n";
            SetStatus("DNS queries...");
            await Run(cmd);
            SetStatus("Done");
        }

        private async void BtnCreds_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            // FTP credentials, HTTP Basic Auth, Telnet data
            var cmd = $"tshark -r {Pcap} -Y " +
                      "\"ftp.request.command == \\\"PASS\\\" or ftp.request.command == \\\"USER\\\" " +
                      "or http.authorization or http.request.method == \\\"POST\\\"\" " +
                      "-T fields -e ip.src -e ip.dst -e ftp.request.arg -e http.authorization -e http.file_data 2>&1 | head -100";
            TxtOutput.Text = $"[Credenciales cleartext from {Pcap}]\n\n";
            SetStatus("Buscando credenciales...");
            await Run(cmd);
            SetStatus("Done");
        }

        private async void BtnTopIps_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = $"tshark -r {Pcap} -T fields -e ip.src -e ip.dst 2>/dev/null " +
                      "| tr '\\t' '\\n' | sort | uniq -c | sort -rn | head -30";
            TxtOutput.Text = $"[Top IPs from {Pcap}]\n\n";
            SetStatus("Top IPs...");
            await Run(cmd);
            SetStatus("Done");
        }

        private async void BtnStrings_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            var cmd = $"tshark -r {Pcap} -Y \"tcp\" -T fields -e data.text 2>/dev/null " +
                      "| grep -iE 'password|passwd|token|secret|key|admin|login|auth|bearer' | head -50";
            TxtOutput.Text = $"[Strings interesantes from {Pcap}]\n\n";
            SetStatus("Buscando strings...");
            await Run(cmd);
            SetStatus("Done");
        }

        // ── Control ───────────────────────────────────────────────────
        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Stopped"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }

        private async System.Threading.Tasks.Task Run(string cmd)
        {
            try   { await App.Tools.RunAsync(cmd, AppendLine, _cts!.Token); }
            catch (System.OperationCanceledException) { SetStatus("Cancelled"); }
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;
        private void AppendLine(string l) =>
            Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }
    }
}
