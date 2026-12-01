using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class DnsView : UserControl
    {
        private CancellationTokenSource? _cts;
        private int _hitCount;

        private static readonly HttpClient _http = new(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        { Timeout = TimeSpan.FromSeconds(15) };

        public DnsView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                if (!string.IsNullOrEmpty(App.Config.Target))
                    TxtTarget.Text = App.Config.Target;
            };
        }

        private string Target => TxtTarget.Text.Trim();
        private string DnsServer => string.IsNullOrWhiteSpace(TxtDnsServer.Text) ? "8.8.8.8" : TxtDnsServer.Text.Trim();

        // ── DNS Record Lookup ─────────────────────────────────────────
        private async void BtnDnsLookup_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Target)) { SetStatus("Introduce un dominio o IP"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            _hitCount = 0;
            SetStatus($"Consultando DNS para {Target}...");

            AppendLine($"[*] DNS Record Lookup: {Target}", "#00D4AA");
            AppendLine($"    Servidor: {DnsServer}\n", "#3A5060");

            var types = GetSelectedTypes();
            if (types.Count == 0) { AppendLine("[!] Selecciona al menos un tipo de registro.", "#FF3355"); return; }

            foreach (var type in types)
            {
                if (_cts.Token.IsCancellationRequested) break;
                AppendLine($"── {type} ──────────────────────────────", "#1A4A3A");
                SetStatus($"dig {type}...");
                var result = await RunDigAsync(Target, type, DnsServer);
                if (!string.IsNullOrWhiteSpace(result))
                {
                    AppendLine(result, "#C0D8F0");
                    _hitCount += result.Split('\n').Count(l => !string.IsNullOrWhiteSpace(l));
                }
                else
                {
                    AppendLine("  (sin respuesta)", "#3A5060");
                }
                UpdateCount();
            }

            SetStatus($"Done — {_hitCount} registros");
        }

        private List<string> GetSelectedTypes()
        {
            var list = new List<string>();
            if (ChkALL.IsChecked == true) return new List<string> { "ANY" };
            if (ChkA.IsChecked == true)     list.Add("A");
            if (ChkAAAA.IsChecked == true)  list.Add("AAAA");
            if (ChkMX.IsChecked == true)    list.Add("MX");
            if (ChkNS.IsChecked == true)    list.Add("NS");
            if (ChkTXT.IsChecked == true)   list.Add("TXT");
            if (ChkCNAME.IsChecked == true) list.Add("CNAME");
            if (ChkSOA.IsChecked == true)   list.Add("SOA");
            if (ChkSRV.IsChecked == true)   list.Add("SRV");
            if (ChkCAA.IsChecked == true)   list.Add("CAA");
            return list;
        }

        private async Task<string> RunDigAsync(string target, string type, string server)
        {
            try
            {
                var cmd = $"dig @{server} {target} {type} +noall +answer +ttlid 2>&1";
                var sb  = new StringBuilder();
                await App.Tools.RunAsync(cmd,
                    line => { if (!string.IsNullOrWhiteSpace(line)) sb.AppendLine("  " + line); },
                    _cts?.Token ?? CancellationToken.None);
                return sb.ToString().TrimEnd();
            }
            catch (OperationCanceledException) { return ""; }
            catch (Exception ex) { return $"[!] Error: {ex.Message}"; }
        }

        private async Task<string> RunPtrAsync(string ip)
        {
            try
            {
                var cmd = $"dig @{DnsServer} -x {ip} +noall +answer +ttlid 2>&1";
                var sb  = new StringBuilder();
                await App.Tools.RunAsync(cmd,
                    line => { if (!string.IsNullOrWhiteSpace(line)) sb.AppendLine("  " + line); },
                    _cts?.Token ?? CancellationToken.None);
                return sb.ToString().TrimEnd();
            }
            catch (OperationCanceledException) { return ""; }
            catch (Exception ex) { return $"[!] Error: {ex.Message}"; }
        }

        // ── Reverse IP Lookup ─────────────────────────────────────────
        private async void BtnReverseIp_Click(object sender, RoutedEventArgs e)
        {
            var rawTarget = string.IsNullOrWhiteSpace(TxtReverseIp.Text)
                ? Target : TxtReverseIp.Text.Trim();
            if (string.IsNullOrWhiteSpace(rawTarget)) { SetStatus("Introduce un dominio o IP"); return; }

            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            _hitCount = 0;
            SetStatus($"Reverse IP Lookup: {rawTarget}...");

            AppendLine($"[*] Reverse IP Lookup: {rawTarget}", "#00D4AA");
            AppendLine("    Fuente: viewdns.info\n", "#3A5060");

            // If domain given, try to resolve IP first via PTR/A
            var host = rawTarget;
            if (!IsIpAddress(rawTarget))
            {
                AppendLine($"[~] Resolviendo IP de {rawTarget}...", "#4A6080");
                var resolvedIp = await ResolveToIpAsync(rawTarget);
                if (!string.IsNullOrEmpty(resolvedIp))
                {
                    host = resolvedIp;
                    AppendLine($"    IP: {resolvedIp}\n", "#00D4AA");
                }
                else
                {
                    AppendLine($"    (No se pudo resolver — usando dominio directamente)\n", "#FFB800");
                }
            }

            // Primary: viewdns.info
            AppendLine("[1/2] Consultando viewdns.info...", "#4A6080");
            var (domains, rawHtml) = await FetchViewDnsReverseIpAsync(host);

            if (domains.Count > 0)
            {
                _hitCount = domains.Count;
                UpdateCount();
                AppendLine($"\n[+] {domains.Count} dominio(s) en la misma IP ({host}):\n", "#00FF88");
                foreach (var d in domains)
                    AppendLine($"  • {d}", "#C0D8F0");
            }
            else
            {
                AppendLine("    Sin resultados en viewdns.info\n", "#3A5060");

                // Fallback: HackerTarget API
                AppendLine("[2/2] Fallback: HackerTarget API...", "#4A6080");
                var htDomains = await FetchHackerTargetReverseIpAsync(host);
                if (htDomains.Count > 0)
                {
                    _hitCount = htDomains.Count;
                    UpdateCount();
                    AppendLine($"\n[+] {htDomains.Count} dominio(s) (HackerTarget):\n", "#00FF88");
                    foreach (var d in htDomains)
                        AppendLine($"  • {d}", "#C0D8F0");
                }
                else
                {
                    AppendLine("    Sin resultados en HackerTarget", "#3A5060");
                }
            }

            // Also run PTR lookup via dig -x
            AppendLine($"\n── PTR Record ──────────────────────────────", "#1A4A3A");
            var ptr = await RunPtrAsync(host);
            AppendLine(string.IsNullOrWhiteSpace(ptr) ? "  (sin PTR)" : ptr, "#C0D8F0");

            SetStatus($"Done — {_hitCount} dominios encontrados");
        }

        private async Task<(List<string> domains, string html)> FetchViewDnsReverseIpAsync(string host)
        {
            try
            {
                var url = $"https://viewdns.info/reverseip/?host={Uri.EscapeDataString(host)}&t=1";
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("User-Agent",
                    "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/124 Safari/537.36");
                req.Headers.Add("Accept", "text/html,application/xhtml+xml");
                req.Headers.Add("Referer", "https://viewdns.info/");

                var resp = await _http.SendAsync(req, _cts?.Token ?? CancellationToken.None);
                var html = await resp.Content.ReadAsStringAsync();

                var domains = ParseViewDnsHtml(html);
                return (domains, html);
            }
            catch (OperationCanceledException) { return (new List<string>(), ""); }
            catch (Exception ex)
            {
                AppendLine($"    [!] viewdns.info error: {ex.Message}", "#FF3355");
                return (new List<string>(), "");
            }
        }

        private static List<string> ParseViewDnsHtml(string html)
        {
            var domains = new List<string>();
            if (string.IsNullOrEmpty(html)) return domains;

            // viewdns.info table rows: <td>domain.com</td>
            // The result table has rows like: domain | date first seen
            // Find the results table
            var tableMatch = Regex.Match(html,
                @"<table[^>]*border=""1""[^>]*>([\s\S]*?)</table>",
                RegexOptions.IgnoreCase);
            var tableContent = tableMatch.Success ? tableMatch.Groups[1].Value : html;

            // Extract domain names from first TD in each TR
            var rows = Regex.Matches(tableContent,
                @"<tr[^>]*>\s*<td[^>]*>([a-z0-9][a-z0-9\-\.]+\.[a-z]{2,})</td>",
                RegexOptions.IgnoreCase);
            foreach (Match row in rows)
            {
                var domain = row.Groups[1].Value.Trim().ToLower();
                if (!string.IsNullOrEmpty(domain) && !domains.Contains(domain))
                    domains.Add(domain);
            }

            // Fallback: any domain-like text in the page
            if (domains.Count == 0)
            {
                var all = Regex.Matches(html,
                    @"\b([a-z0-9][a-z0-9\-]{1,62}\.[a-z]{2,})\b",
                    RegexOptions.IgnoreCase);
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match m in all)
                {
                    var d = m.Groups[1].Value.ToLower();
                    // Skip known noise
                    if (d.Contains("viewdns") || d.Contains("jquery") ||
                        d.Contains("google") || d.Contains("cloudflare") ||
                        d.EndsWith(".js") || d.EndsWith(".css")) continue;
                    if (seen.Add(d)) domains.Add(d);
                    if (domains.Count >= 50) break;
                }
            }

            return domains;
        }

        private async Task<List<string>> FetchHackerTargetReverseIpAsync(string ip)
        {
            try
            {
                var url  = $"https://api.hackertarget.com/reverseiplookup/?q={Uri.EscapeDataString(ip)}";
                var req  = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("User-Agent", "RedTeamPro/5.0");
                var resp = await _http.SendAsync(req, _cts?.Token ?? CancellationToken.None);
                var text = await resp.Content.ReadAsStringAsync();
                if (text.StartsWith("error") || text.StartsWith("API")) return new List<string>();
                return text.Split('\n')
                    .Select(l => l.Trim())
                    .Where(l => !string.IsNullOrEmpty(l))
                    .Distinct()
                    .ToList();
            }
            catch { return new List<string>(); }
        }

        private async Task<string> ResolveToIpAsync(string domain)
        {
            try
            {
                var result = await App.Wsl.RunAsync($"dig +short {domain} A 2>/dev/null | head -1");
                var ip = Services.WslService.StripAnsi(result).Trim();
                return IsIpAddress(ip) ? ip : "";
            }
            catch { return ""; }
        }

        private static bool IsIpAddress(string s) =>
            Regex.IsMatch(s, @"^\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}$");

        // ── WHOIS ─────────────────────────────────────────────────────
        private async void BtnWhois_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Target)) { SetStatus("Introduce un dominio"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            SetStatus($"whois {Target}...");
            AppendLine($"[*] WHOIS: {Target}\n", "#00D4AA");
            await RunAndAppendAsync($"whois {Target} 2>&1");
            SetStatus("WHOIS completado");
        }

        // ── Zone Transfer (AXFR) ──────────────────────────────────────
        private async void BtnAxfr_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Target)) { SetStatus("Introduce un dominio"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            SetStatus($"Zone Transfer {Target}...");
            AppendLine($"[*] Zone Transfer (AXFR): {Target}\n", "#00D4AA");

            // Get NS records first
            AppendLine("[1/2] Obteniendo servidores NS...", "#4A6080");
            var nsResult = await RunDigAsync(Target, "NS", DnsServer);
            AppendLine(nsResult, "#C0D8F0");

            // Extract NS names
            var nsNames = Regex.Matches(nsResult ?? "", @"\s+([\w\.\-]+\.\w{2,})\s*$", RegexOptions.Multiline)
                .Cast<Match>().Select(m => m.Groups[1].Value.TrimEnd('.'))
                .Distinct().ToList();

            AppendLine("\n[2/2] Intentando transferencia de zona...", "#4A6080");
            if (nsNames.Count == 0)
            {
                await RunAndAppendAsync($"dig @{DnsServer} {Target} AXFR 2>&1");
            }
            else
            {
                foreach (var ns in nsNames)
                {
                    AppendLine($"\n  Probando con NS: {ns}", "#FFB800");
                    await RunAndAppendAsync($"dig @{ns} {Target} AXFR 2>&1");
                }
            }
            SetStatus("AXFR completado");
        }

        // ── Email Security (SPF / DMARC / DKIM) ──────────────────────
        private async void BtnEmailSec_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Target)) { SetStatus("Introduce un dominio"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            SetStatus($"Email security check: {Target}...");
            AppendLine($"[*] Email Security: {Target}\n", "#00D4AA");

            var checks = new (string Label, string Cmd)[]
            {
                ("SPF",   $"dig @{DnsServer} {Target} TXT +short 2>&1"),
                ("DMARC", $"dig @{DnsServer} _dmarc.{Target} TXT +short 2>&1"),
                ("DKIM (selector=default)", $"dig @{DnsServer} default._domainkey.{Target} TXT +short 2>&1"),
                ("DKIM (selector=google)", $"dig @{DnsServer} google._domainkey.{Target} TXT +short 2>&1"),
                ("BIMI",  $"dig @{DnsServer} default._bimi.{Target} TXT +short 2>&1"),
                ("MTA-STS", $"dig @{DnsServer} _mta-sts.{Target} TXT +short 2>&1"),
            };

            foreach (var (label, cmd) in checks)
            {
                if (_cts.Token.IsCancellationRequested) break;
                AppendLine($"\n── {label} ──────────────────────────────", "#1A4A3A");
                await RunAndAppendAsync(cmd);
            }
            SetStatus("Email security check completado");
        }

        // ── Subdomain Enum ────────────────────────────────────────────
        private async void BtnSubdomain_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Target)) { SetStatus("Introduce un dominio base"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            _hitCount = 0;
            SetStatus($"Subdomain enum: {Target}...");
            AppendLine($"[*] Subdomain Enum (dig bruteforce): {Target}\n", "#00D4AA");
            AppendLine("[!] Para enumeración avanzada usa Gobuster/Feroxbuster con -m dns\n", "#FFB800");

            var wordlist = new[]
            {
                "www","mail","ftp","smtp","pop","imap","vpn","remote","dev","staging","api",
                "admin","panel","portal","test","blog","shop","store","cdn","static","img",
                "images","media","assets","m","mobile","app","apps","auth","login","secure",
                "webmail","ns1","ns2","mx1","mx2","mx","support","help","docs","wiki","git",
                "gitlab","jenkins","monitor","backup","db","database","mysql","redis","grafana",
                "k8s","kubernetes","docker","registry","vault","prometheus","elastic"
            };

            foreach (var sub in wordlist)
            {
                if (_cts.Token.IsCancellationRequested) break;
                var fqdn = $"{sub}.{Target}";
                try
                {
                    var result = await App.Wsl.RunAsync(
                        $"dig +short {fqdn} A 2>/dev/null | head -1");
                    var ip = Services.WslService.StripAnsi(result).Trim();
                    if (!string.IsNullOrEmpty(ip) && IsIpAddress(ip))
                    {
                        AppendLine($"  [+] {fqdn,-40} → {ip}", "#00FF88");
                        _hitCount++;
                        UpdateCount();
                    }
                }
                catch (OperationCanceledException) { break; }
                catch { }
            }

            SetStatus($"Done — {_hitCount} subdominios encontrados");
        }

        // ── Full DNS Recon ────────────────────────────────────────────
        private async void BtnFullRecon_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(Target)) { SetStatus("Introduce un dominio"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            ClearOutput();
            _hitCount = 0;
            SetStatus($"Full DNS Recon: {Target}...");

            AppendLine($"╔══════════════════════════════════════════╗", "#00D4AA");
            AppendLine($"  Full DNS Recon — {Target}", "#00D4AA");
            AppendLine($"╚══════════════════════════════════════════╝\n", "#00D4AA");

            // 1. All common record types
            AppendLine("════ [1/5] REGISTROS DNS ════════════════════", "#005544");
            foreach (var type in new[] { "A", "AAAA", "MX", "NS", "TXT", "SOA", "CNAME" })
            {
                if (_cts.Token.IsCancellationRequested) break;
                var r = await RunDigAsync(Target, type, DnsServer);
                if (!string.IsNullOrWhiteSpace(r))
                {
                    AppendLine($"\n── {type} ──", "#1A4A3A");
                    AppendLine(r, "#C0D8F0");
                    _hitCount += r.Split('\n').Count(l => !string.IsNullOrEmpty(l.Trim()));
                    UpdateCount();
                }
            }

            // 2. Reverse IP
            AppendLine("\n════ [2/5] REVERSE IP ════════════════════", "#005544");
            SetStatus("Reverse IP...");
            var ip = await ResolveToIpAsync(Target);
            if (!string.IsNullOrEmpty(ip))
            {
                AppendLine($"\n  IP resuelta: {ip}", "#FFB800");
                var (domains, _) = await FetchViewDnsReverseIpAsync(ip);
                if (domains.Count > 0)
                {
                    AppendLine($"  [+] {domains.Count} dominios en la misma IP:", "#00FF88");
                    foreach (var d in domains.Take(20))
                        AppendLine($"    • {d}", "#C0D8F0");
                    if (domains.Count > 20)
                        AppendLine($"    ... y {domains.Count - 20} más", "#3A5060");
                }
                else AppendLine("  Sin resultados Reverse IP", "#3A5060");
            }

            // 3. Email security
            AppendLine("\n════ [3/5] EMAIL SECURITY ════════════════", "#005544");
            SetStatus("Email security...");
            var spf = await RunDigAsync(Target, "TXT", DnsServer);
            AppendLine(string.IsNullOrWhiteSpace(spf) ? "  Sin TXT records" : spf, "#C0D8F0");
            var dmarc = await RunDigAsync($"_dmarc.{Target}", "TXT", DnsServer);
            AppendLine($"\nDMARC: {(string.IsNullOrWhiteSpace(dmarc) ? "no configurado" : dmarc)}", "#C0D8F0");

            // 4. Zone Transfer attempt
            AppendLine("\n════ [4/5] ZONE TRANSFER ════════════════", "#005544");
            SetStatus("Zone transfer...");
            await RunAndAppendAsync($"dig @{DnsServer} {Target} AXFR 2>&1");

            // 5. Subdomain quick check
            AppendLine("\n════ [5/5] SUBDOMAIN QUICK CHECK ════════", "#005544");
            SetStatus("Subdomain check...");
            var commonSubs = new[] { "www", "mail", "ftp", "vpn", "api", "dev", "staging", "admin", "ns1", "ns2" };
            foreach (var sub in commonSubs)
            {
                if (_cts.Token.IsCancellationRequested) break;
                var fqdn = $"{sub}.{Target}";
                var subResult = await App.Wsl.RunAsync($"dig +short {fqdn} A 2>/dev/null | head -1");
                var subIp = Services.WslService.StripAnsi(subResult).Trim();
                if (!string.IsNullOrEmpty(subIp) && IsIpAddress(subIp))
                    AppendLine($"  [+] {fqdn,-35} → {subIp}", "#00FF88");
            }

            SetStatus($"Full Recon completado — {_hitCount} registros");
        }

        // ── Helpers ───────────────────────────────────────────────────
        private async Task RunAndAppendAsync(string cmd)
        {
            try
            {
                await App.Tools.RunAsync(cmd,
                    line => Dispatcher.BeginInvoke(() => AppendLine("  " + line, "#C0D8F0")),
                    _cts?.Token ?? CancellationToken.None);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { AppendLine($"[!] Error: {ex.Message}", "#FF3355"); }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title    = "Guardar DNS output",
                Filter   = "Texto (*.txt)|*.txt|Todos|*.*",
                FileName = $"dns_{Target.Replace('.', '_')}_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true)
                try { File.WriteAllText(dlg.FileName, TxtOutput.Text, Encoding.UTF8); }
                catch (Exception ex) { MessageBox.Show(ex.Message); }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            SetStatus("Cancelado");
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            _hitCount = 0;
            UpdateCount();
            SetStatus("Ready");
        }

        private void ClearOutput()
        {
            TxtOutput.Text = "";
            _hitCount = 0;
            UpdateCount();
        }

        private void SetStatus(string s) => TxtStatus.Text = s;
        private void UpdateCount() => TxtHitCount.Text = _hitCount.ToString();

        private void AppendLine(string text, string hexColor = "#C0D8F0")
        {
            TxtOutput.Text += text + "\n";
            if (App.Config.AutoScroll) TxtOutput.ScrollToEnd();
        }
    }
}
