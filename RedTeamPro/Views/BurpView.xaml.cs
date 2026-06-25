using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class BurpView : UserControl
    {
        private CancellationTokenSource? _cts;
        private string ProxyAddr => $"{TxtProxyHost.Text.Trim()}:{TxtProxyPort.Text.Trim()}";

        public BurpView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                if (!string.IsNullOrEmpty(App.Config.BurpPath))
                    TxtBurpPath.Text = App.Config.BurpPath;
            };
        }

        // ── Launch Burp ───────────────────────────────────────────────
        private void BtnBrowseBurp_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Seleccionar Burp Suite",
                Filter = "Burp Suite|*.jar;*.exe;*.bat|All files|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                TxtBurpPath.Text = dlg.FileName;
                App.Config.BurpPath = dlg.FileName;
                App.Config.Save();
            }
        }

        private void BtnLaunchBurp_Click(object sender, RoutedEventArgs e)
        {
            var path = TxtBurpPath.Text.Trim();
            if (string.IsNullOrEmpty(path)) { AppendOut("[!] Configura el path de Burp Suite primero."); return; }
            LaunchBurp(path);
        }

        private void BtnLaunchBurpAuto_Click(object sender, RoutedEventArgs e)
        {
            // Common install locations
            var candidates = new[]
            {
                @"C:\Program Files\BurpSuiteCommunity\BurpSuiteCommunity.exe",
                @"C:\Program Files\BurpSuitePro\BurpSuitePro.exe",
                @"C:\Program Files (x86)\BurpSuiteCommunity\BurpSuiteCommunity.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"BurpSuiteCommunity\BurpSuiteCommunity.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"BurpSuiteCommunity\BurpSuiteCommunity.exe"),
            };

            foreach (var c in candidates)
            {
                if (File.Exists(c)) { LaunchBurp(c); return; }
            }

            // Try .jar in common paths
            var jarCandidates = new[]
            {
                @"C:\BurpSuite\burpsuite_community.jar",
                @"C:\Tools\burpsuite.jar",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "burpsuite_community.jar"),
            };
            foreach (var j in jarCandidates)
            {
                if (File.Exists(j)) { LaunchBurpJar(j); return; }
            }

            AppendOut("[!] Burp Suite no encontrado automáticamente.\n    Configura el path manualmente.");
        }

        private void LaunchBurp(string path)
        {
            try
            {
                if (path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                { LaunchBurpJar(path); return; }

                var psi = new ProcessStartInfo(path) { UseShellExecute = true };
                Process.Start(psi);
                AppendOut($"[+] Burp Suite lanzado: {path}");
                SetStatus("Burp Suite iniciado");
            }
            catch (Exception ex)
            {
                AppendOut($"[!] Error lanzando Burp: {ex.Message}");
            }
        }

        private void LaunchBurpJar(string jarPath)
        {
            try
            {
                var psi = new ProcessStartInfo("java", $"-jar \"{jarPath}\"") { UseShellExecute = true };
                Process.Start(psi);
                AppendOut($"[+] Burp Suite lanzado (Java): {jarPath}");
                SetStatus("Burp Suite iniciado");
            }
            catch (Exception ex)
            {
                AppendOut($"[!] Error: {ex.Message}\n    Asegúrate de tener Java instalado.");
            }
        }

        // ── Proxy ────────────────────────────────────────────────────
        private async void BtnTestProxy_Click(object sender, RoutedEventArgs e)
        {
            SetStatus($"Probando proxy {ProxyAddr}...");
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            try
            {
                var cmd = $"curl -s --proxy http://{ProxyAddr} --connect-timeout 5 http://httpbin.org/ip 2>&1 || echo '[!] Proxy no accesible - ¿Burp está corriendo?'";
                await App.Tools.RunAsync(cmd, AppendLine, _cts.Token);
                SetStatus("Test completado");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private void BtnSetSystemProxy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var host = TxtProxyHost.Text.Trim();
                var port = TxtProxyPort.Text.Trim();
                // Set WinHTTP proxy
                var psi = new ProcessStartInfo("netsh", $"winhttp set proxy {host}:{port}")
                { UseShellExecute = true, Verb = "runas", CreateNoWindow = true };
                Process.Start(psi);
                AppendOut($"[+] Proxy del sistema configurado: {host}:{port}");
                AppendOut("    Para HTTPS también importa el certificado de Burp en el sistema.");
                SetStatus($"System proxy → {host}:{port}");
            }
            catch (Exception ex)
            {
                AppendOut($"[!] {ex.Message}");
            }
        }

        private void BtnClearProxy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var psi = new ProcessStartInfo("netsh", "winhttp reset proxy")
                { UseShellExecute = true, Verb = "runas", CreateNoWindow = true };
                Process.Start(psi);
                AppendOut("[+] Proxy del sistema limpiado.");
                SetStatus("Proxy cleared");
            }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}"); }
        }

        // ── WSL proxy tools ───────────────────────────────────────────
        private async void BtnCurlProxy_Click(object sender, RoutedEventArgs e)
        {
            var url = TxtProxyCurl.Text.Trim();
            if (string.IsNullOrEmpty(url)) url = $"http://{App.Config.Target}";
            if (string.IsNullOrEmpty(url)) { AppendOut("[!] Introduce una URL."); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            AppendOut($"[*] curl --proxy http://{ProxyAddr} {url}\n");
            SetStatus($"curl via Burp {ProxyAddr}...");
            try
            {
                await App.Tools.RunAsync(
                    $"curl -v --proxy http://{ProxyAddr} -L '{url}' 2>&1",
                    AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnNiktoProxy_Click(object sender, RoutedEventArgs e)
        {
            var url = !string.IsNullOrEmpty(TxtProxyCurl.Text.Trim())
                ? TxtProxyCurl.Text.Trim()
                : (string.IsNullOrEmpty(App.Config.Target) ? "" : $"http://{App.Config.Target}");
            if (string.IsNullOrEmpty(url)) { AppendOut("[!] Introduce una URL en el campo de arriba."); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            AppendOut($"[*] nikto via Burp proxy {ProxyAddr}\n");
            SetStatus("nikto via proxy...");
            try
            {
                await App.Tools.RunAsync(
                    $"nikto -h {url} -useproxy http://{ProxyAddr} 2>&1",
                    AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnWhatwebProxy_Click(object sender, RoutedEventArgs e)
        {
            var url = !string.IsNullOrEmpty(TxtProxyCurl.Text.Trim())
                ? TxtProxyCurl.Text.Trim()
                : (string.IsNullOrEmpty(App.Config.Target) ? "" : $"http://{App.Config.Target}");
            if (string.IsNullOrEmpty(url)) { AppendOut("[!] Introduce una URL."); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            SetStatus("whatweb via proxy...");
            try
            {
                await App.Tools.RunAsync(
                    $"whatweb -v --proxy http://{ProxyAddr} {url} 2>&1",
                    AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSqlmapProxy_Click(object sender, RoutedEventArgs e)
        {
            var url = TxtProxyCurl.Text.Trim();
            if (string.IsNullOrEmpty(url)) { AppendOut("[!] Introduce la URL de destino."); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            AppendOut($"[*] sqlmap via Burp proxy {ProxyAddr}\n");
            SetStatus("sqlmap via proxy...");
            try
            {
                await App.Tools.RunAsync(
                    $"sqlmap -u '{url}' --proxy='http://{ProxyAddr}' --batch --level 1 2>&1",
                    AppendLine, _cts.Token);
                SetStatus("Done");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── Export / Commands ─────────────────────────────────────────
        private void BtnExportScope_Click(object sender, RoutedEventArgs e)
        {
            var t = App.Config.Target;
            if (string.IsNullOrEmpty(t)) { AppendOut("[!] Configura un target primero."); return; }

            var scope = $$"""
{
  "target": {
    "scope": {
      "advanced_mode": false,
      "exclude": [],
      "include": [
        {
          "enabled": true,
          "host": "{{t}}",
          "protocol": "any"
        },
        {
          "enabled": true,
          "host": "{{t}}",
          "port": "80",
          "protocol": "http"
        },
        {
          "enabled": true,
          "host": "{{t}}",
          "port": "443",
          "protocol": "https"
        }
      ]
    }
  }
}
""";
            TxtOutput.Text = scope;
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "JSON|*.json",
                FileName = $"burp_scope_{t}.json"
            };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, scope);
                AppendOut($"\n[+] Scope guardado: {dlg.FileName}");
                AppendOut("    Importa en Burp: Target → Scope → Import from file");
            }
        }

        private void BtnShowProxyCmds_Click(object sender, RoutedEventArgs e)
        {
            var p = ProxyAddr;
            var t = App.Config.Target ?? "TARGET";
            TxtOutput.Text = $@"=== COMANDOS WSL VIA BURP PROXY ({p}) ===

curl (HTTP):
  curl -v --proxy http://{p} http://{t}/ 2>&1

curl (HTTPS - ignora cert):
  curl -v --proxy http://{p} -k https://{t}/ 2>&1

nikto:
  nikto -h http://{t} -useproxy http://{p}

whatweb:
  whatweb --proxy http://{p} -v http://{t}

sqlmap:
  sqlmap -u 'http://{t}/page?id=1' --proxy='http://{p}' --batch

gobuster (via env):
  export https_proxy=http://{p}; gobuster dir -u http://{t} -w /usr/share/wordlists/dirb/common.txt

Para HTTPS: descarga e instala el certificado de Burp en WSL:
  curl -s http://127.0.0.1:8080/cert -o burp_ca.der
  openssl x509 -in burp_ca.der -inform DER -out burp_ca.crt
  sudo cp burp_ca.crt /usr/local/share/ca-certificates/
  sudo update-ca-certificates
";
        }

        // ── Helpers ───────────────────────────────────────────────────
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendLine(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }
    }
}
