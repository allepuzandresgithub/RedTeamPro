using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace RedTeamPro.Views
{
    public partial class CveSearchView : UserControl
    {
        private CancellationTokenSource? _cts;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
        private string _lastCveId = "";
        private string _lastExploitPath = "";

        public CveSearchView()
        {
            InitializeComponent();
        }

        // ── Key handlers ──────────────────────────────────────────────
        private void TxtCveId_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnSearchCve_Click(sender, new RoutedEventArgs());
        }

        private void TxtKeyword_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) BtnSploitKeyword_Click(sender, new RoutedEventArgs());
        }

        // ── CVE ───────────────────────────────────────────────────────
        private async void BtnSearchCve_Click(object sender, RoutedEventArgs e)
        {
            var id = NormalizeCve(TxtCveId.Text.Trim());
            if (string.IsNullOrEmpty(id)) { AppendOut("[!] Introduce un ID de CVE (ej: CVE-2021-44228)."); return; }
            _lastCveId = id;
            Start($"Buscando {id}...");
            try
            {
                // Run both in parallel: searchsploit + NVD API
                var sploitTask = App.Tools.RunAsync($"searchsploit {id} 2>&1", AppendLine, _cts!.Token);
                var nvdTask    = FetchNvdAsync(id, _cts!.Token);

                await sploitTask;
                await nvdTask;
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSploitCve_Click(object sender, RoutedEventArgs e)
        {
            var id = NormalizeCve(TxtCveId.Text.Trim());
            if (string.IsNullOrEmpty(id)) { AppendOut("[!] Introduce un ID de CVE."); return; }
            _lastCveId = id;
            Start($"searchsploit {id}");
            try { await App.Tools.RunAsync($"searchsploit {id} 2>&1", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnNvdLookup_Click(object sender, RoutedEventArgs e)
        {
            var id = NormalizeCve(TxtCveId.Text.Trim());
            if (string.IsNullOrEmpty(id)) { AppendOut("[!] Introduce un ID de CVE."); return; }
            Start($"Consultando NVD API para {id}...");
            try { await FetchNvdAsync(id, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── Keyword ───────────────────────────────────────────────────
        private async void BtnSploitKeyword_Click(object sender, RoutedEventArgs e)
        {
            var q = BuildKeywordQuery(TxtKeyword.Text.Trim());
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Introduce un término de búsqueda."); return; }
            Start($"searchsploit {q}");
            try { await App.Tools.RunAsync($"searchsploit {q} 2>&1", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSploitExact_Click(object sender, RoutedEventArgs e)
        {
            var q = TxtKeyword.Text.Trim();
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Introduce un término de búsqueda."); return; }
            Start($"searchsploit --exact {q}");
            try { await App.Tools.SearchsploitExact(q, AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnNvdKeyword_Click(object sender, RoutedEventArgs e)
        {
            var q = TxtKeyword.Text.Trim();
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Introduce un término."); return; }
            Start($"NVD API: {q}");
            try { await FetchNvdKeywordAsync(q, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── ExploitDB ─────────────────────────────────────────────────
        private async void BtnShowExploit_Click(object sender, RoutedEventArgs e)
        {
            var q = !string.IsNullOrEmpty(_lastExploitPath) ? _lastExploitPath : _lastCveId;
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Primero busca un CVE o exploit."); return; }
            Start("Mostrando exploit...");
            try { await App.Tools.RunAsync($"searchsploit -x {q} 2>&1", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnCopyExploit_Click(object sender, RoutedEventArgs e)
        {
            var q = !string.IsNullOrEmpty(_lastExploitPath) ? _lastExploitPath : _lastCveId;
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Primero busca un exploit."); return; }
            Start("Copiando exploit a /tmp...");
            try
            {
                await App.Tools.RunAsync($"searchsploit -m {q} 2>&1 && echo '[+] Exploit copiado a directorio actual'", AppendLine, _cts!.Token);
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnUpdateDb_Click(object sender, RoutedEventArgs e)
        {
            Start("Actualizando base de datos de exploits...");
            try { await App.Tools.SearchsploitUpdate(AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnRunFromCard_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(_lastCveId)) return;
            Start($"searchsploit {_lastCveId}");
            try { await App.Tools.RunAsync($"searchsploit {_lastCveId} 2>&1", AppendLine, _cts!.Token); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── NVD API ───────────────────────────────────────────────────
        private async System.Threading.Tasks.Task FetchNvdAsync(string cveId, CancellationToken ct)
        {
            AppendOut($"\n[*] Consultando NVD API para {cveId}...");
            try
            {
                var url = $"https://services.nvd.nist.gov/rest/json/cves/2.0?cveId={cveId}";
                var json = await _http.GetStringAsync(url, ct);
                ParseNvdResponse(json, cveId);
            }
            catch (HttpRequestException ex)
            {
                AppendOut($"[!] NVD API error: {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                AppendOut("[!] NVD API timeout (15s). Verifica la conexión a internet.");
            }
        }

        private async System.Threading.Tasks.Task FetchNvdKeywordAsync(string keyword, CancellationToken ct)
        {
            AppendOut($"\n[*] Consultando NVD API: {keyword}...");
            try
            {
                var encoded = Uri.EscapeDataString(keyword);
                var url = $"https://services.nvd.nist.gov/rest/json/cves/2.0?keywordSearch={encoded}&resultsPerPage=15";
                var json = await _http.GetStringAsync(url, ct);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var total = root.GetProperty("totalResults").GetInt32();
                AppendOut($"[+] {total} CVEs encontrados (mostrando hasta 15):\n");

                if (!root.TryGetProperty("vulnerabilities", out var vulns)) return;
                foreach (var v in vulns.EnumerateArray())
                {
                    var cve = v.GetProperty("cve");
                    var id = cve.GetProperty("id").GetString() ?? "";
                    var desc = GetEnDescription(cve);
                    var cvss = ExtractCvss(cve);
                    var line = cvss > 0
                        ? $"  [{SeverityLabel(cvss)}] {id}  CVSS:{cvss:0.0}  {desc[..Math.Min(desc.Length, 100)]}..."
                        : $"  {id}  {desc[..Math.Min(desc.Length, 110)]}...";

                    // Apply filter
                    if (!PassesFilter(cvss, desc)) continue;

                    AppendOut(line);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                AppendOut($"[!] Error NVD: {ex.Message}");
            }
        }

        private void ParseNvdResponse(string json, string cveId)
        {
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                if (!root.TryGetProperty("vulnerabilities", out var vulns)) { AppendOut("[!] CVE no encontrado en NVD."); return; }

                foreach (var v in vulns.EnumerateArray())
                {
                    var cve = v.GetProperty("cve");
                    var id = cve.GetProperty("id").GetString() ?? cveId;
                    var desc = GetEnDescription(cve);
                    var published = cve.TryGetProperty("published", out var pub) ? pub.GetString()?.Substring(0, 10) ?? "" : "";
                    var modified = cve.TryGetProperty("lastModified", out var mod) ? mod.GetString()?.Substring(0, 10) ?? "" : "";
                    var cvss = ExtractCvss(cve);
                    var severity = SeverityLabel(cvss);

                    AppendOut($"\n{'═'.ToString().PadRight(60, '═')}");
                    AppendOut($"  CVE: {id}");
                    AppendOut($"  CVSS Score: {(cvss > 0 ? $"{cvss:0.0} [{severity}]" : "N/A")}");
                    AppendOut($"  Published: {published}  |  Modified: {modified}");
                    AppendOut($"\n  Description:");
                    AppendOut($"  {desc}");
                    AppendOut($"{'═'.ToString().PadRight(60, '═')}\n");

                    // Update card
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtNvdCveId.Text = id;
                        TxtNvdDesc.Text = desc.Length > 250 ? desc[..250] + "…" : desc;
                        TxtNvdCvss.Text = cvss > 0 ? $"CVSS {cvss:0.0} — {severity}" : "CVSS: N/A";
                        TxtNvdPublished.Text = $"Publicado: {published}";
                        TxtSeverity.Text = severity;
                        NvdCard.Visibility = Visibility.Visible;
                    });
                }
            }
            catch (Exception ex)
            {
                AppendOut($"[!] Error parseando respuesta NVD: {ex.Message}");
            }
        }

        private static string GetEnDescription(JsonElement cve)
        {
            if (!cve.TryGetProperty("descriptions", out var descs)) return "(sin descripción)";
            foreach (var d in descs.EnumerateArray())
                if (d.TryGetProperty("lang", out var lang) && lang.GetString() == "en")
                    return d.TryGetProperty("value", out var val) ? val.GetString() ?? "" : "";
            return "(sin descripción en inglés)";
        }

        private static double ExtractCvss(JsonElement cve)
        {
            try
            {
                if (!cve.TryGetProperty("metrics", out var metrics)) return 0;
                foreach (var prop in new[] { "cvssMetricV31", "cvssMetricV30", "cvssMetricV2" })
                {
                    if (metrics.TryGetProperty(prop, out var arr))
                        foreach (var m in arr.EnumerateArray())
                            if (m.TryGetProperty("cvssData", out var data) && data.TryGetProperty("baseScore", out var score))
                                return score.GetDouble();
                }
            }
            catch { }
            return 0;
        }

        private static string SeverityLabel(double cvss) => cvss switch
        {
            >= 9.0 => "CRITICAL",
            >= 7.0 => "HIGH",
            >= 4.0 => "MEDIUM",
            > 0    => "LOW",
            _      => "UNKNOWN"
        };

        private bool PassesFilter(double cvss, string desc)
        {
            var minCvss = (CmbCvss.SelectedItem as ComboBoxItem)?.Content?.ToString() switch
            {
                "CVSS ≥ 4.0 (Medium+)" => 4.0,
                "CVSS ≥ 7.0 (High+)"   => 7.0,
                "CVSS ≥ 9.0 (Critical)" => 9.0,
                _ => 0.0
            };
            if (cvss < minCvss) return false;
            if (ChkRce.IsChecked == true && !desc.Contains("remote code", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("execute code", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("arbitrary code", StringComparison.OrdinalIgnoreCase)) return false;
            if (ChkPrivesc.IsChecked == true && !desc.Contains("privilege escalation", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("gain privilege", StringComparison.OrdinalIgnoreCase)
                && !desc.Contains("local privilege", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        // ── Helpers ───────────────────────────────────────────────────
        private static string NormalizeCve(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.ToUpperInvariant().Trim();
            if (!s.StartsWith("CVE-")) s = "CVE-" + s;
            return Regex.IsMatch(s, @"^CVE-\d{4}-\d+$") ? s : "";
        }

        private string BuildKeywordQuery(string q)
        {
            if (string.IsNullOrEmpty(q)) return "";
            if (ChkRce.IsChecked == true) q += " remote code execution";
            else if (ChkPrivesc.IsChecked == true) q += " privilege escalation";
            return q;
        }

        private void Start(string msg)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            NvdCard.Visibility = Visibility.Collapsed;
            SetStatus(msg);
            AppendOut($"[*] {msg}\n");
        }

        private void Done() { SetStatus("Done"); AppendOut("\n[+] Completado."); }
        private void SetStatus(string s) => Dispatcher.BeginInvoke(() => TxtStatus.Text = s);
        private void AppendLine(string l) => Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); });
        private void AppendOut(string l) { Dispatcher.BeginInvoke(() => { TxtOutput.Text += l + "\n"; TxtOutput.ScrollToEnd(); }); }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; NvdCard.Visibility = Visibility.Collapsed; TxtSeverity.Text = ""; SetStatus("Ready"); }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"cve_search_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }
    }
}
