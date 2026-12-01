using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace RedTeamPro.Views
{
    public partial class SqlmapView : UserControl
    {
        private CancellationTokenSource? _cts;
        private readonly StringBuilder _outBuf = new();
        private DispatcherTimer? _flushTimer;
        private int _findings;

        private static readonly Regex _ansi =
            new(@"\x1b\[[0-9;]*[A-Za-z]|\x1b\].*?(\x07|\x1b\\)|\r", RegexOptions.Compiled);

        private static readonly Regex _injectable =
            new(@"(injectable|parameter.*is vulnerable|identified the following injection|GET.*POST.*injectable)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public SqlmapView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t))
                    TxtUrl.Text = $"http://{t}";
            };
        }

        // ── Tamper preset selector ────────────────────────────────────
        private void CmbTamperPreset_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TxtTamper == null) return;
            var tag = (CmbTamperPreset.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            if (tag != "custom" && tag != "")
                TxtTamper.Text = tag;
            else if (tag == "")
                TxtTamper.Text = "";
        }

        // ── Browse buttons ────────────────────────────────────────────
        private void BtnBrowseReq_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Selecciona request file" };
            if (dlg.ShowDialog() == true)
                TxtRequestFile.Text = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c");
        }

        private void BtnBrowseWrite_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "Selecciona archivo local a subir" };
            if (dlg.ShowDialog() == true)
                TxtFileWrite.Text = dlg.FileName.Replace("\\", "/").Replace("C:", "/mnt/c");
        }

        // ── Run ───────────────────────────────────────────────────────
        private async void BtnRun_Click(object sender, RoutedEventArgs e)
        {
            var url     = TxtUrl.Text.Trim();
            var reqFile = TxtRequestFile.Text.Trim();

            if ((string.IsNullOrEmpty(url) || url == "http://") && string.IsNullOrEmpty(reqFile))
            {
                SetStatus("[!] Introduce una URL o un request file");
                return;
            }

            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            _findings = 0;
            TxtOutput.Text = "";
            TxtFindCount.Text = "";
            SetStatus("sqlmap running...");
            StartFlusher();

            var cmd = BuildCommand(url, reqFile);
            BufAppend($"[CMD] {cmd}\n\n");

            int elapsed = 0;
            var ticker = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ticker.Tick += (_, _) => SetStatus($"sqlmap  {++elapsed}s  |  {_findings} finding(s)");
            ticker.Start();

            try
            {
                await App.Tools.RunAsync(cmd, line =>
                {
                    var clean = _ansi.Replace(line ?? "", "").Trim('\r');
                    if (string.IsNullOrEmpty(clean)) return;
                    if (_injectable.IsMatch(clean))
                        Interlocked.Increment(ref _findings);
                    BufAppend(clean + "\n");
                }, _cts.Token);

                ticker.Stop();
                StopFlusher();
                var msg = _findings > 0
                    ? $"\n[+] sqlmap finalizado — {_findings} parámetro(s) inyectable(s)"
                    : "\n[-] sqlmap finalizado — no se encontraron inyecciones.";
                TxtOutput.Text += msg + "\n";
                TxtOutput.ScrollToEnd();
                SetStatus($"Done — {_findings} finding(s)");
                TxtFindCount.Text = _findings > 0 ? $"[{_findings} injectable]" : "";
            }
            catch (OperationCanceledException)
            {
                ticker.Stop();
                StopFlusher();
                SetStatus("Cancelado");
            }
            catch (Exception ex)
            {
                ticker.Stop();
                StopFlusher();
                TxtOutput.Text += $"\n[!] Error: {ex.Message}\n";
                TxtOutput.ScrollToEnd();
                SetStatus("Error");
            }
        }

        private string BuildCommand(string url, string reqFile)
        {
            var sb = new StringBuilder("sqlmap");

            // Target
            if (!string.IsNullOrEmpty(reqFile))
                sb.Append($" -r \"{reqFile}\"");
            else if (!string.IsNullOrEmpty(url) && url != "http://")
                sb.Append($" -u \"{url}\"");

            var data = TxtData.Text.Trim();
            if (!string.IsNullOrEmpty(data))
                sb.Append($" --data \"{data}\"");

            var param = TxtParam.Text.Trim();
            if (!string.IsNullOrEmpty(param))
                sb.Append($" -p {param}");

            var method = (CmbMethod.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "GET";
            if (method != "GET")
                sb.Append($" --method {method}");

            var cookie = TxtCookie.Text.Trim();
            if (!string.IsNullOrEmpty(cookie))
                sb.Append($" --cookie \"{cookie}\"");

            var headers = TxtHeaders.Text.Trim();
            if (!string.IsNullOrEmpty(headers))
                sb.Append($" --headers \"{headers.Replace("\n", "\\n")}\"");

            var ua = TxtUserAgent.Text.Trim();
            if (!string.IsNullOrEmpty(ua))
                sb.Append($" --user-agent \"{ua}\"");

            var proxy = TxtProxy.Text.Trim();
            if (!string.IsNullOrEmpty(proxy))
                sb.Append($" --proxy \"{proxy}\"");

            var timeout = TxtTimeout.Text.Trim();
            if (!string.IsNullOrEmpty(timeout) && timeout != "30")
                sb.Append($" --timeout {timeout}");

            var delay = TxtDelay.Text.Trim();
            if (!string.IsNullOrEmpty(delay) && delay != "0")
                sb.Append($" --delay {delay}");

            var retries = TxtRetries.Text.Trim();
            if (!string.IsNullOrEmpty(retries) && retries != "3")
                sb.Append($" --retries {retries}");

            var threads = TxtThreads.Text.Trim();
            if (!string.IsNullOrEmpty(threads) && threads != "1")
                sb.Append($" --threads {threads}");

            if (ChkRandomAgent.IsChecked == true) sb.Append(" --random-agent");
            if (ChkTor.IsChecked == true)         sb.Append(" --tor");
            if (ChkBatch.IsChecked == true)       sb.Append(" --batch");
            if (ChkForms.IsChecked == true)       sb.Append(" --forms");
            if (ChkForce.IsChecked == true)       sb.Append(" --force-ssl");
            if (ChkMobile.IsChecked == true)      sb.Append(" --mobile");
            if (ChkIgnoreCode.IsChecked == true)  sb.Append(" --ignore-code 401");

            var crawl = TxtCrawl.Text.Trim();
            if (!string.IsNullOrEmpty(crawl) && crawl != "0")
                sb.Append($" --crawl {crawl}");

            var secondUrl = TxtSecondUrl.Text.Trim();
            if (!string.IsNullOrEmpty(secondUrl))
                sb.Append($" --second-url \"{secondUrl}\"");

            // Detection
            var level = (CmbLevel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "1";
            if (level != "1") sb.Append($" --level {level}");

            var risk = (CmbRisk.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "1";
            if (risk != "1") sb.Append($" --risk {risk}");

            var dbms = (CmbDbms.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            if (!string.IsNullOrEmpty(dbms))
                sb.Append($" --dbms \"{dbms}\"");

            // Techniques
            var tech = new StringBuilder();
            if (ChkTechB.IsChecked == true) tech.Append('B');
            if (ChkTechE.IsChecked == true) tech.Append('E');
            if (ChkTechU.IsChecked == true) tech.Append('U');
            if (ChkTechS.IsChecked == true) tech.Append('S');
            if (ChkTechT.IsChecked == true) tech.Append('T');
            if (ChkTechQ.IsChecked == true) tech.Append('Q');
            var techStr = tech.ToString();
            if (!string.IsNullOrEmpty(techStr) && techStr != "BEUST")
                sb.Append($" --technique={techStr}");

            var timeSec = TxtTimeSec.Text.Trim();
            if (!string.IsNullOrEmpty(timeSec) && timeSec != "5")
                sb.Append($" --time-sec {timeSec}");

            var unionCols = TxtUnionCols.Text.Trim();
            if (!string.IsNullOrEmpty(unionCols))
                sb.Append($" --union-cols {unionCols}");

            var prefix = TxtPrefix.Text.Trim();
            if (!string.IsNullOrEmpty(prefix))
                sb.Append($" --prefix \"{prefix}\"");

            var suffix = TxtSuffix.Text.Trim();
            if (!string.IsNullOrEmpty(suffix))
                sb.Append($" --suffix \"{suffix}\"");

            var str = TxtString.Text.Trim();
            if (!string.IsNullOrEmpty(str))
                sb.Append($" --string \"{str}\"");

            var notStr = TxtNotString.Text.Trim();
            if (!string.IsNullOrEmpty(notStr))
                sb.Append($" --not-string \"{notStr}\"");

            var regexp = TxtRegexp.Text.Trim();
            if (!string.IsNullOrEmpty(regexp))
                sb.Append($" --regexp \"{regexp}\"");

            var tamper = TxtTamper.Text.Trim();
            if (!string.IsNullOrEmpty(tamper))
                sb.Append($" --tamper {tamper}");

            if (ChkSmart.IsChecked == true)          sb.Append(" --smart");
            if (ChkSkipWaf.IsChecked == true)        sb.Append(" --skip-waf");
            if (ChkIdentifyWaf.IsChecked == true)    sb.Append(" --identify-waf");
            if (ChkTextOnly.IsChecked == true)       sb.Append(" --text-only");
            if (ChkFingerprint.IsChecked == true)    sb.Append(" -f");
            if (ChkHex.IsChecked == true)            sb.Append(" --hex");
            if (ChkNoCast.IsChecked == true)         sb.Append(" --no-cast");
            if (ChkNoEscape.IsChecked == true)       sb.Append(" --no-escape");
            if (ChkInvalidLogical.IsChecked == true) sb.Append(" --invalid-logical");

            // Enumeration
            if (ChkGetBanner.IsChecked == true)     sb.Append(" -b");
            if (ChkGetDbs.IsChecked == true)        sb.Append(" --dbs");
            if (ChkGetTables.IsChecked == true)     sb.Append(" --tables");
            if (ChkGetColumns.IsChecked == true)    sb.Append(" --columns");
            if (ChkGetSchema.IsChecked == true)     sb.Append(" --schema");
            if (ChkCount.IsChecked == true)         sb.Append(" --count");
            if (ChkDump.IsChecked == true)          sb.Append(" --dump");
            if (ChkDumpAll.IsChecked == true)       sb.Append(" --dump-all");
            if (ChkCurrentUser.IsChecked == true)   sb.Append(" --current-user");
            if (ChkCurrentDb.IsChecked == true)     sb.Append(" --current-db");
            if (ChkHostname.IsChecked == true)      sb.Append(" --hostname");
            if (ChkIsDba.IsChecked == true)         sb.Append(" --is-dba");
            if (ChkGetUsers.IsChecked == true)      sb.Append(" --users");
            if (ChkGetPasswds.IsChecked == true)    sb.Append(" --passwords");
            if (ChkGetPrivs.IsChecked == true)      sb.Append(" --privileges");
            if (ChkGetRoles.IsChecked == true)      sb.Append(" --roles");
            if (ChkComments.IsChecked == true)      sb.Append(" --comments");
            if (ChkExcludeSysdbs.IsChecked == true) sb.Append(" --exclude-sysdbs");
            if (ChkCommonTables.IsChecked == true)  sb.Append(" --common-tables");
            if (ChkCommonColumns.IsChecked == true) sb.Append(" --common-columns");
            if (ChkCommonFiles.IsChecked == true)   sb.Append(" --common-files");

            var db = TxtDatabase.Text.Trim();
            if (!string.IsNullOrEmpty(db))
                sb.Append($" -D {db}");

            var tbl = TxtTable.Text.Trim();
            if (!string.IsNullOrEmpty(tbl))
                sb.Append($" -T {tbl}");

            var col = TxtColumn.Text.Trim();
            if (!string.IsNullOrEmpty(col))
                sb.Append($" -C {col}");

            var usr = TxtUser.Text.Trim();
            if (!string.IsNullOrEmpty(usr))
                sb.Append($" -U {usr}");

            var where = TxtWhere.Text.Trim();
            if (!string.IsNullOrEmpty(where))
                sb.Append($" --where \"{where}\"");

            var start = TxtStart.Text.Trim();
            if (!string.IsNullOrEmpty(start))
                sb.Append($" --start {start}");

            var stop = TxtStop.Text.Trim();
            if (!string.IsNullOrEmpty(stop))
                sb.Append($" --stop {stop}");

            var sqlQuery = TxtSqlQuery.Text.Trim();
            if (!string.IsNullOrEmpty(sqlQuery))
                sb.Append($" --sql-query \"{sqlQuery}\"");

            // Advanced
            if (ChkOsShell.IsChecked == true)  sb.Append(" --os-shell");
            if (ChkPrivEsc.IsChecked == true)  sb.Append(" --priv-esc");

            var osCmd = TxtOsCmd.Text.Trim();
            if (!string.IsNullOrEmpty(osCmd))
                sb.Append($" --os-cmd \"{osCmd}\"");

            var fileRead = TxtFileRead.Text.Trim();
            if (!string.IsNullOrEmpty(fileRead))
                sb.Append($" --file-read \"{fileRead}\"");

            var fileWrite = TxtFileWrite.Text.Trim();
            if (!string.IsNullOrEmpty(fileWrite))
                sb.Append($" --file-write \"{fileWrite}\"");

            var fileDest = TxtFileDest.Text.Trim();
            if (!string.IsNullOrEmpty(fileDest))
                sb.Append($" --file-dest \"{fileDest}\"");

            if (ChkRegRead.IsChecked == true) sb.Append(" --reg-read");
            if (ChkRegAdd.IsChecked == true)  sb.Append(" --reg-add");
            if (ChkRegDel.IsChecked == true)  sb.Append(" --reg-del");
            var regKey = TxtRegKey.Text.Trim();
            if (!string.IsNullOrEmpty(regKey)) sb.Append($" --reg-key \"{regKey}\"");
            var regVal = TxtRegValue.Text.Trim();
            if (!string.IsNullOrEmpty(regVal)) sb.Append($" --reg-value \"{regVal}\"");
            var regData = TxtRegData.Text.Trim();
            if (!string.IsNullOrEmpty(regData)) sb.Append($" --reg-data \"{regData}\"");
            var regType = TxtRegType.Text.Trim();
            if (!string.IsNullOrEmpty(regType)) sb.Append($" --reg-type {regType}");

            if (ChkFlushSession.IsChecked == true) sb.Append(" --flush-session");
            if (ChkFreshQueries.IsChecked == true) sb.Append(" --fresh-queries");
            if (ChkParseErrors.IsChecked == true)  sb.Append(" --parse-errors");
            if (ChkEta.IsChecked == true)          sb.Append(" --eta");
            if (ChkBeep.IsChecked == true)         sb.Append(" --beep");
            if (ChkListTampers.IsChecked == true)  sb.Append(" --list-tampers");
            if (ChkCleanup.IsChecked == true)      sb.Append(" --cleanup");
            if (ChkPurge.IsChecked == true)        sb.Append(" --purge");
            if (ChkUpdate.IsChecked == true)       sb.Append(" --update");

            var outDir = TxtOutputDir.Text.Trim();
            if (!string.IsNullOrEmpty(outDir))
                sb.Append($" --output-dir \"{outDir}\"");

            var verb = (CmbVerbosity.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "1";
            if (verb != "1") sb.Append($" -v {verb}");

            var extra = TxtExtra.Text.Trim();
            if (!string.IsNullOrEmpty(extra))
                sb.Append($" {extra}");

            sb.Append(" 2>&1");
            return sb.ToString();
        }

        // ── Buffered output ───────────────────────────────────────────
        private void StartFlusher()
        {
            _flushTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _flushTimer.Tick += (_, _) => FlushNow();
            _flushTimer.Start();
        }

        private void StopFlusher()
        {
            _flushTimer?.Stop();
            _flushTimer = null;
            FlushNow();
        }

        private void FlushNow()
        {
            string chunk;
            lock (_outBuf)
            {
                if (_outBuf.Length == 0) return;
                chunk = _outBuf.ToString();
                _outBuf.Clear();
            }
            const int MaxChars = 500_000;
            if (TxtOutput.Text.Length + chunk.Length > MaxChars)
                TxtOutput.Text = TxtOutput.Text[^(MaxChars / 2)..];
            TxtOutput.Text += chunk;
            TxtOutput.ScrollToEnd();
        }

        private void BufAppend(string s) { lock (_outBuf) _outBuf.Append(s); }

        // ── Common ────────────────────────────────────────────────────
        private void BtnStop_Click(object sender, RoutedEventArgs e)
        {
            _cts?.Cancel();
            SetStatus("Cancelado");
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TxtOutput.Text = "";
            TxtFindCount.Text = "";
            SetStatus("Ready");
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"sqlmap_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }

        private void SetStatus(string msg) => TxtStatus.Text = msg;

        // ── IA → SQLMap: parse command and pre-fill fields ──────────────
        public void LoadFromCommand(string cmd)
        {
            // Extract -u URL
            var uMatch = Regex.Match(cmd, @"-u\s+[""']?([^\s""']+)[""']?");
            if (uMatch.Success) TxtUrl.Text = uMatch.Groups[1].Value;

            // Extract --data / -d
            var dataMatch = Regex.Match(cmd, @"(?:--data|-d)\s+[""']?([^""'\s]+)[""']?");
            if (dataMatch.Success) TxtData.Text = dataMatch.Groups[1].Value;

            // Extract -p parameter
            var pMatch = Regex.Match(cmd, @"-p\s+(\S+)");
            if (pMatch.Success) TxtParam.Text = pMatch.Groups[1].Value;

            // Extract --cookie
            var cookieMatch = Regex.Match(cmd, @"--cookie\s+[""']?([^""'\s]+)[""']?");
            if (cookieMatch.Success) TxtCookie.Text = cookieMatch.Groups[1].Value;

            // Extract --proxy
            var proxyMatch = Regex.Match(cmd, @"--proxy\s+(\S+)");
            if (proxyMatch.Success) TxtProxy.Text = proxyMatch.Groups[1].Value;

            // Batch mode
            if (cmd.Contains("--batch")) ChkBatch.IsChecked   = true;
            if (cmd.Contains("--dbs"))   ChkGetDbs.IsChecked  = true;
            if (cmd.Contains("--dump"))  ChkDump.IsChecked    = true;
            if (cmd.Contains("--forms")) ChkForms.IsChecked   = true;
        }
    }
}
