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
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;
using RedTeamPro.Models;

namespace RedTeamPro.Views
{
    public partial class OllamaView : UserControl
    {
        private CancellationTokenSource? _cts;
        private bool _listingModels;
        private readonly StringBuilder _streamBuf = new();
        private readonly StringBuilder _respBuf = new();   // full assistant response (for persistent memory)
        private DispatcherTimer? _streamTimer;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };

        private static readonly HttpClient _httpWeb = new(new HttpClientHandler
        {
            AllowAutoRedirect = true,
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate
        })
        { Timeout = TimeSpan.FromSeconds(8) };

        public OllamaView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                TxtUrl.Text = App.Config.OllamaUrl;
                TxtModel.Text = App.Config.OllamaModel;
                TxtKbCount.Text = $"KB: {KnowledgeBase.Count()} machines";
                UpdateMemLabel();
                if (ChkMemory.IsChecked == true)
                {
                    var tr = AiMemory.Transcript();
                    if (!string.IsNullOrWhiteSpace(tr)) TxtOutput.Text = tr;
                }
            };
        }

        private string BaseUrl => TxtUrl.Text.Trim().TrimEnd('/');
        private string Model => TxtModel.Text.Trim();

        private async void BtnTest_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Testing connection...");
            try
            {
                var resp = await _http.GetStringAsync($"{BaseUrl}/api/tags");
                var obj = JObject.Parse(resp);
                var models = obj["models"] as JArray;
                SetStatus($"OK — {models?.Count ?? 0} model(s) available");
                AppendOut($"[+] Conexión OK a {BaseUrl}\n");
                AppendOut($"[+] Modelos disponibles: {models?.Count ?? 0}\n");
                SaveConfig();
            }
            catch (Exception ex)
            {
                SetStatus("Connection failed");
                AppendOut($"[!] Error: {ex.Message}\n");
            }
        }

        private async void BtnPullModel_Click(object sender, RoutedEventArgs e)
        {
            var model = TxtPullModel.Text.Trim();
            if (string.IsNullOrEmpty(model)) return;

            TxtOutput.Text = $"[*] Instalando modelo '{model}'...\n";
            TxtOutput.Text += "    Esto puede tardar varios minutos (varios GB de descarga).\n\n";
            SetStatus($"Descargando {model}...");

            try
            {
                // ollama pull streams JSON progress lines
                var body = new JObject { ["name"] = model, ["stream"] = true };
                var req  = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/pull")
                {
                    Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
                };
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                resp.EnsureSuccessStatusCode();

                using var stream = await resp.Content.ReadAsStreamAsync();
                using var reader = new System.IO.StreamReader(stream);
                string? lastStatus = null;
                while (!reader.EndOfStream)
                {
                    var line = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(line)) continue;
                    try
                    {
                        var obj    = JObject.Parse(line);
                        var status = obj["status"]?.ToString() ?? "";
                        var total  = obj["total"]?.ToObject<long>() ?? 0;
                        var comp   = obj["completed"]?.ToObject<long>() ?? 0;
                        var pct    = total > 0 ? $" {comp * 100 / total}%" : "";
                        var msg    = $"{status}{pct}";
                        if (msg != lastStatus)
                        {
                            lastStatus = msg;
                            Dispatcher.BeginInvoke(() =>
                            {
                                // Update last line instead of spamming
                                var lines = TxtOutput.Text.TrimEnd('\n').Split('\n');
                                if (lines.Length > 0 && lines[^1].StartsWith("  →"))
                                    TxtOutput.Text = string.Join('\n', lines[..^1]) + $"\n  → {msg}\n";
                                else
                                    TxtOutput.Text += $"  → {msg}\n";
                                TxtOutput.ScrollToEnd();
                            });
                        }
                    }
                    catch { }
                }

                Dispatcher.BeginInvoke(() =>
                {
                    TxtModel.Text = model;
                    App.Config.OllamaModel = model;
                    App.Config.Save();
                    AppendOut($"\n[+] '{model}' instalado y seleccionado como modelo activo.\n");
                    SetStatus($"Modelo {model} listo");
                });
            }
            catch (Exception ex)
            {
                AppendOut($"[!] Error: {ex.Message}\n");
                SetStatus("Error en instalación");
            }
        }

        private async void BtnListModels_Click(object sender, RoutedEventArgs e)
        {
            if (_listingModels) return;
            _listingModels = true;
            SetStatus("Listing models...");
            try
            {
                var resp = await _http.GetStringAsync($"{BaseUrl}/api/tags");
                var obj = JObject.Parse(resp);
                var models = obj["models"] as JArray;
                TxtOutput.Text = "[Models]\n" + new string('═', 50) + "\n";
                if (models != null)
                    foreach (var m in models)
                        AppendOut($"  {m["name"]}  ({m["size"]})\n");
                SetStatus($"{models?.Count ?? 0} models");
            }
            catch (Exception ex)
            {
                SetStatus("Error");
                AppendOut($"[!] {ex.Message}\n");
            }
            finally { _listingModels = false; }
        }

        private async void BtnSimilarities_Click(object sender, RoutedEventArgs e)
        {
            var target = App.Config.Target;
            var kb = KnowledgeBase.BuildContext();
            var prompt = $@"Eres un pentester experto. A continuación tienes reportes de máquinas ya completadas. Analiza las similitudes y patrones que podrían aplicar al target actual.

Target actual: {(string.IsNullOrEmpty(target) ? "(no definido)" : target)}

Reportes de máquinas anteriores:
{kb}

Identifica:
1. Servicios/puertos similares encontrados en máquinas anteriores
2. Vectores de ataque que funcionaron antes en setups similares
3. Vulnerabilidades comunes a revisar
4. Paths de escalación de privilegios exitosos

Sé conciso y práctico. Responde en español.";

            await QueryOllama(prompt, "Buscando similitudes...");
        }

        private async void BtnAttackVectors_Click(object sender, RoutedEventArgs e)
        {
            var target = App.Config.Target;
            var kb = KnowledgeBase.BuildContext();
            var prompt = $@"Eres un pentester experto. Basándote en reportes de máquinas anteriores, sugiere vectores de ataque para el target actual.

Target: {(string.IsNullOrEmpty(target) ? "(no definido)" : target)}

Reportes anteriores:
{kb}

Proporciona una lista priorizada de vectores de ataque a probar, basándote en lo que funcionó en máquinas similares. Incluye comandos específicos cuando sea posible. Responde en español.";

            await QueryOllama(prompt, "Sugiriendo vectores de ataque...");
        }

        private async void BtnAnalyze_Click(object sender, RoutedEventArgs e)
        {
            var target = App.Config.Target;
            var kb = KnowledgeBase.BuildContext();
            var prompt = $@"Eres un pentester experto. Analiza el target actual comparándolo con máquinas anteriores.

Target: {(string.IsNullOrEmpty(target) ? "(no definido)" : target)}

Conocimiento de máquinas anteriores:
{kb}

Proporciona:
1. Qué tipo de máquina podría ser (Linux/Windows, servicios probables)
2. Primeros pasos recomendados de reconocimiento
3. Vulnerabilidades más probables según el patrón
4. Herramientas específicas a usar

Responde en español, sé directo y práctico.";

            await QueryOllama(prompt, "Analizando target...");
        }

        private async void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            var userPrompt = TxtPrompt.Text.Trim();
            if (string.IsNullOrEmpty(userPrompt)) { AppendOut("[!] Escribe una consulta.\n"); return; }

            var kb = ChkIncludeKb.IsChecked == true ? KnowledgeBase.BuildContext() : "(Knowledge Base desactivada)";
            var prompt = $@"Eres un asistente de pentesting experto. Tienes acceso a reportes de máquinas anteriores.

Target actual: {App.Config.Target}

Knowledge Base:
{kb}

Consulta del usuario:
{userPrompt}

Responde en español, sé conciso y práctico.";

            AppendOut($"\n[TÚ] {userPrompt}\n\n[IA] ");
            TxtPrompt.Text = "";
            await QueryOllama(prompt, "Procesando consulta...", clearOutput: false, memoryUserText: userPrompt);
        }

        // ── Persistent memory UI ──────────────────────────────────────
        private void UpdateMemLabel()
        {
            if (TxtMemInfo != null) TxtMemInfo.Text = $"Memoria: {AiMemory.Count} mensajes guardados";
        }

        private void BtnViewMemory_Click(object sender, RoutedEventArgs e)
        {
            var tr = AiMemory.Transcript();
            TxtOutput.Text = string.IsNullOrWhiteSpace(tr) ? "[Memoria vacía]" : tr;
            SetStatus($"Memoria: {AiMemory.Count} mensajes");
        }

        private void BtnClearMemory_Click(object sender, RoutedEventArgs e)
        {
            AiMemory.Clear();
            UpdateMemLabel();
            AppendOut("\n[i] Memoria borrada.\n");
            SetStatus("Memoria borrada");
        }

        // ── Knowledge map + search (over imported CherryTree machines) ─
        private void TxtKbSearch_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; BtnKbSearch_Click(sender, e); }
        }

        private void BtnKbMap_Click(object sender, RoutedEventArgs e)
        {
            var entries = KnowledgeBase.LoadAll();
            if (entries.Count == 0)
            {
                TxtOutput.Text = "[Mapa] La Knowledge Base está vacía. Importa CherryTrees primero.";
                SetStatus("KB vacía");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine($"╔══ MAPA DE CONOCIMIENTO — {entries.Count} máquinas ══╗\n");
            int totalNodes = 0;
            foreach (var en in entries)
            {
                totalNodes += en.Nodes.Count;
                sb.AppendLine($"● {en.MachineName}   ({en.ImportDate})   [{en.Nodes.Count} nodos]");
                foreach (var n in en.Nodes)
                    sb.AppendLine($"    └─ {n.Name}");
                sb.AppendLine();
            }

            var portIndex = BuildPortIndex(entries);
            if (portIndex.Count > 0)
            {
                sb.AppendLine("╔══ ÍNDICE DE PUERTOS / SERVICIOS ══╗");
                foreach (var kv in portIndex.OrderBy(k => PortSortKey(k.Key)))
                    sb.AppendLine($"  {kv.Key,-12} → {string.Join(", ", kv.Value)}");
                sb.AppendLine();
            }

            sb.AppendLine($"[Total: {entries.Count} máquinas · {totalNodes} nodos]");
            TxtOutput.Text = sb.ToString();
            SetStatus($"Mapa: {entries.Count} máquinas, {totalNodes} nodos");
        }

        private void BtnKbSearch_Click(object sender, RoutedEventArgs e)
        {
            var term = TxtKbSearch.Text.Trim();
            if (string.IsNullOrEmpty(term)) { AppendOut("[!] Escribe algo que buscar.\n"); return; }

            var entries = KnowledgeBase.LoadAll();
            var sb = new StringBuilder();
            int hits = 0;

            foreach (var en in entries)
            {
                var machineBlock = new StringBuilder();
                foreach (var n in en.Nodes)
                {
                    bool nameHit = n.Name.Contains(term, StringComparison.OrdinalIgnoreCase);
                    var matchLines = n.Content.Split('\n')
                        .Where(l => l.Contains(term, StringComparison.OrdinalIgnoreCase))
                        .Select(l => l.Trim())
                        .Where(l => l.Length > 0)
                        .Take(6).ToList();

                    if (nameHit || matchLines.Count > 0)
                    {
                        machineBlock.AppendLine($"    └─ [{n.Name}]");
                        foreach (var ml in matchLines)
                            machineBlock.AppendLine($"         {(ml.Length > 160 ? ml[..160] + "…" : ml)}");
                        hits += Math.Max(matchLines.Count, nameHit ? 1 : 0);
                    }
                }
                if (machineBlock.Length > 0)
                {
                    sb.AppendLine($"● {en.MachineName}  ({en.ImportDate})");
                    sb.Append(machineBlock);
                    sb.AppendLine();
                }
            }

            var header = $"🔍 \"{term}\" — {hits} coincidencia(s) en {entries.Count} máquinas\n\n";
            TxtOutput.Text = hits == 0 ? header + "  (sin coincidencias)" : header + sb;
            SetStatus($"Buscar '{term}': {hits} coincidencias");
        }

        private static Dictionary<string, List<string>> BuildPortIndex(List<KbEntry> entries)
        {
            var idx = new Dictionary<string, List<string>>();
            var rxPort = new Regex(@"\b\d{1,5}/(?:tcp|udp)\b", RegexOptions.IgnoreCase);
            foreach (var en in entries)
            {
                var text = en.Summary ?? "";
                foreach (Match m in rxPort.Matches(text))
                {
                    var key = m.Value.ToLowerInvariant();
                    if (!idx.TryGetValue(key, out var list)) { list = new(); idx[key] = list; }
                    if (!list.Contains(en.MachineName)) list.Add(en.MachineName);
                }
            }
            return idx;
        }

        private static int PortSortKey(string portProto)
        {
            var num = new string(portProto.TakeWhile(char.IsDigit).ToArray());
            return int.TryParse(num, out var v) ? v : 99999;
        }

        // ── CherryTree recursive import (reads a WSL directory) ───────
        private void BtnBrowseCtbDir_Click(object sender, RoutedEventArgs e)
        {
            var picked = BrowseWslFolder();
            if (picked != null) TxtCtbDir.Text = picked;
        }

        // Windows folder dialog rooted at the WSL filesystem (\\wsl.localhost\<distro>)
        private string? BrowseWslFolder()
        {
            var distro = App.Config.WslDistro;
            var init = $@"\\wsl.localhost\{distro}\";
            if (!Directory.Exists(init)) init = $@"\\wsl$\{distro}\";
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = @"Carpeta con .ctb — entra en el WSL (\\wsl.localhost)"
            };
            try { if (Directory.Exists(init)) dlg.InitialDirectory = init; } catch { }
            return dlg.ShowDialog() == true ? dlg.FolderName : null;
        }

        private async void BtnImportCherryTree_Click(object sender, RoutedEventArgs e)
        {
            var dir = TxtCtbDir.Text.Trim();
            if (string.IsNullOrEmpty(dir))
            {
                var picked = BrowseWslFolder();
                if (picked == null) return;
                dir = picked;
                TxtCtbDir.Text = dir;
            }

            var wslDir = ToWslDir(dir);
            TxtOutput.Text = $"[*] Buscando .ctb (recursivo) en WSL: {wslDir}\n";
            SetStatus("Buscando ficheros .ctb…");
            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            string listRaw;
            try { listRaw = await App.Wsl.RunAsync($"find '{wslDir}' -type f -iname '*.ctb' 2>/dev/null"); }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}\n"); SetStatus("Error"); return; }

            var files = listRaw.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                               .Select(s => s.Trim())
                               .Where(s => s.Length > 0 && !s.EndsWith("~"))
                               .ToList();

            if (files.Count == 0)
            {
                AppendOut($"[!] No se encontraron .ctb en {wslDir}\n" +
                          "    Revisa la ruta WSL (ej: /root/htb  o  /home/kali/notes).\n");
                SetStatus("Sin ficheros .ctb");
                return;
            }

            AppendOut($"[*] {files.Count} ficheros .ctb encontrados. Importando…\n\n");
            int okFiles = 0, okNodes = 0, i = 0;
            foreach (var wslPath in files)
            {
                if (_cts.Token.IsCancellationRequested) { AppendOut("\n[!] Cancelado.\n"); break; }
                i++;
                var name = Path.GetFileNameWithoutExtension(wslPath);
                SetStatus($"Importando {i}/{files.Count}: {name}");
                AppendOut($"[{i}/{files.Count}] {name} … ");
                try
                {
                    var n = await ImportCtbByWslPath(wslPath);
                    if (n > 0) { okFiles++; okNodes += n; AppendOut($"OK ({n} nodos)\n"); }
                    else AppendOut("omitido (sin contenido / no válido)\n");
                }
                catch (Exception ex) { AppendOut($"ERROR: {ex.Message}\n"); }
            }

            TxtKbCount.Text = $"KB: {KnowledgeBase.Count()} machines";
            AppendOut($"\n[+] Importación completada: {okFiles}/{files.Count} ficheros, {okNodes} nodos.\n");
            if (okFiles == 0)
                AppendOut("[!] Nada importado. ¿Está 'sqlite3' en WSL? → sudo apt install -y sqlite3\n");
            else
                AppendOut("[i] Disponible como conocimiento para la IA (checkbox 'Incluir Knowledge Base').\n");
            SetStatus($"Importados {okFiles} ficheros ({okNodes} nodos)");
        }

        private async Task<int> ImportCtbByWslPath(string wsl)
        {
            var name = Path.GetFileNameWithoutExtension(wsl);

            var check = await App.Wsl.RunAsync($"test -f '{wsl}' && echo __OK__ || echo __NO__");
            if (!check.Contains("__OK__")) return 0;

            // One query per file: id | is_richtxt | hex(name) | hex(txt)  — hex avoids newline/escaping issues
            var raw = await App.Wsl.RunAsync(
                $"sqlite3 -separator '|' '{wsl}' \"SELECT node_id, is_richtxt, hex(name), hex(txt) FROM node ORDER BY node_id\" 2>&1");
            if (raw.Contains("no such table") || raw.Contains("Error:") || raw.Contains("not a database"))
                return 0;

            var entry = new KbEntry
            {
                MachineName = name,
                ImportDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                SourceFile = wsl
            };
            var parts = new List<string>();

            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = line.Split('|');
                if (p.Length < 4) continue;
                var isRich = p[1].Trim() == "1";
                var nodeName = FromHex(p[2].Trim());
                var content = FromHex(p[3].Trim());
                content = (isRich ? StripCtbXml(content) : content).Trim();
                if (string.IsNullOrEmpty(content)) continue;
                entry.Nodes.Add(new KbNode { Name = nodeName, Content = content });
                parts.Add($"[{nodeName}]\n{content}");
            }

            if (entry.Nodes.Count == 0) return 0;
            entry.Summary = string.Join("\n\n", parts);
            KnowledgeBase.Save(entry);
            return entry.Nodes.Count;
        }

        private static string FromHex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return "";
            try
            {
                var bytes = new byte[hex.Length / 2];
                for (int i = 0; i < bytes.Length; i++)
                    bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
                return Encoding.UTF8.GetString(bytes);
            }
            catch { return ""; }
        }

        private static string StripCtbXml(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            return System.Net.WebUtility.HtmlDecode(Regex.Replace(xml, "<[^>]+>", ""));
        }

        // Accepts a WSL path (/home/..), UNC WSL path (\\wsl.localhost\distro\..) or Windows path (C:\..)
        private static string ToWslDir(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            path = path.Trim();
            if (path.StartsWith("/")) { var q = path.TrimEnd('/'); return q.Length == 0 ? "/" : q; }
            var p = path.Replace("\\", "/");
            var m = Regex.Match(p, @"^//wsl(?:\.localhost|\$)/[^/]+(/.*)?$");
            if (m.Success) { var r = m.Groups[1].Value.TrimEnd('/'); return string.IsNullOrEmpty(r) ? "/" : r; }
            if (p.Length >= 2 && p[1] == ':') return $"/mnt/{char.ToLower(p[0])}{p[2..]}".TrimEnd('/');
            return p.TrimEnd('/');
        }

        private async Task QueryOllama(string prompt, string statusMsg, bool clearOutput = true, string? memoryUserText = null)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            if (clearOutput) TxtOutput.Text = "";
            SetStatus(statusMsg);
            SaveConfig();

            bool isChat = memoryUserText != null && ChkMemory.IsChecked == true;
            string finalPrompt = prompt;
            if (isChat)
            {
                var mem = AiMemory.BuildContext(6000);
                if (!string.IsNullOrWhiteSpace(mem))
                    finalPrompt = "Memoria de conversaciones anteriores (recuérdalo y mantente coherente):\n" + mem + "\n\n" + prompt;
            }
            lock (_respBuf) _respBuf.Clear();

            StartStreamFlusher();

            try
            {
                var body = new JObject
                {
                    ["model"]  = Model,
                    ["prompt"] = finalPrompt,
                    ["stream"] = true
                };

                var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/api/generate")
                {
                    Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
                };

                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _cts.Token);
                response.EnsureSuccessStatusCode();

                using var stream = await response.Content.ReadAsStreamAsync(_cts.Token);
                using var reader = new StreamReader(stream);

                while (!reader.EndOfStream && !_cts.Token.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(line)) continue;
                    try
                    {
                        var obj   = JObject.Parse(line);
                        var token = obj["response"]?.ToString() ?? "";
                        if (!string.IsNullOrEmpty(token))
                        {
                            lock (_streamBuf) _streamBuf.Append(token);
                            lock (_respBuf) _respBuf.Append(token);
                        }
                        if (obj["done"]?.ToObject<bool>() == true) break;
                    }
                    catch { }
                }

                StopStreamFlusher();
                if (isChat)
                {
                    string resp; lock (_respBuf) resp = _respBuf.ToString();
                    AiMemory.Append("user", memoryUserText!);
                    AiMemory.Append("assistant", resp);
                    Dispatcher.BeginInvoke(UpdateMemLabel);
                }
                Dispatcher.BeginInvoke(() => SetStatus("Done"));
            }
            catch (OperationCanceledException)
            {
                StopStreamFlusher();
                SetStatus("Cancelado");
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                StopStreamFlusher();
                SetStatus("Error: modelo no encontrado");
                AppendOut($"\n[!] Modelo '{Model}' no encontrado en Ollama.\n");
                try
                {
                    var tagsResp = await _http.GetStringAsync($"{BaseUrl}/api/tags");
                    var tagsObj  = JObject.Parse(tagsResp);
                    var names    = (tagsObj["models"] as JArray)
                        ?.Select(m => m["name"]?.ToString())
                        .Where(n => !string.IsNullOrEmpty(n))
                        .ToList();
                    if (names?.Count > 0)
                    {
                        var first = names[0]!;
                        TxtModel.Text = first;
                        App.Config.OllamaModel = first;
                        App.Config.Save();
                        AppendOut($"[i] Modelo cambiado a '{first}'. Vuelve a ejecutar la consulta.\n");
                    }
                    else
                        AppendOut("[i] No hay modelos instalados. Ejecuta: ollama pull llama3\n");
                }
                catch { AppendOut("[i] Comprueba que Ollama está corriendo en " + BaseUrl + "\n"); }
            }
            catch (Exception ex)
            {
                StopStreamFlusher();
                SetStatus("Error");
                AppendOut($"\n[!] Error: {ex.Message}\n");
            }
        }

        // ── Stream buffer flusher ─────────────────────────────────────
        private void StartStreamFlusher()
        {
            _streamTimer?.Stop();
            lock (_streamBuf) _streamBuf.Clear();
            _streamTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            _streamTimer.Tick += (_, _) => FlushStream();
            _streamTimer.Start();
        }

        private void StopStreamFlusher()
        {
            _streamTimer?.Stop();
            _streamTimer = null;
            FlushStream();
        }

        private void FlushStream()
        {
            string chunk;
            lock (_streamBuf)
            {
                if (_streamBuf.Length == 0) return;
                chunk = _streamBuf.ToString();
                _streamBuf.Clear();
            }
            const int MaxChars = 400_000;
            if (TxtOutput.Text.Length + chunk.Length > MaxChars)
                TxtOutput.Text = TxtOutput.Text[^(MaxChars / 2)..];
            TxtOutput.Text += chunk;
            TxtOutput.ScrollToEnd();
        }

        // ── CVE EXPLOIT GUIDE ─────────────────────────────────────────

        private string CveId => TxtCveId.Text.Trim().ToUpper();

        private bool ValidateCve()
        {
            if (string.IsNullOrEmpty(CveId) || !Regex.IsMatch(CveId, @"^CVE-\d{4}-\d+$"))
            {
                AppendOut("[!] Introduce un CVE válido (ej: CVE-2021-44228)\n");
                return false;
            }
            return true;
        }

        private async void BtnCveExploitGuide_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateCve()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus($"Analizando {CveId}...");

            AppendOut($"[*] CVE Exploit Guide: {CveId}\n{new string('═', 55)}\n\n");

            // 1. NVD
            AppendOut("[1/4] Consultando NIST NVD...\n");
            var cveData = await FetchCveDetailsAsync(CveId);
            AppendOut(cveData + "\n");

            // 2. CIRCL CVE (referencias + exploits conocidos)
            AppendOut("[2/4] Consultando CIRCL CVE (referencias y exploits)...\n");
            var circlData = await FetchCirclCveAsync(CveId);
            AppendOut(circlData + "\n");

            // 3. GitHub + DuckDuckGo
            AppendOut("[3/4] Buscando PoCs y exploits en la web...\n");
            AppendOut("  → GitHub repositorios...\n");
            var githubResults = await SearchGitHubAsync(CveId);
            AppendOut(githubResults);
            AppendOut("  → DuckDuckGo exploit-db / PoC...\n");
            var pocResults = await SearchDuckDuckGoAsync($"{CveId} exploit PoC github exploit-db proof-of-concept");
            AppendOut(pocResults);
            AppendOut("  → Writeups y análisis...\n");
            var writeupResults = await SearchDuckDuckGoAsync($"{CveId} writeup how to exploit step by step");
            AppendOut(writeupResults + "\n");

            // 4. IA con TODOS los datos recopilados
            AppendOut("[4/4] Generando guía de explotación por fases con IA...\n");
            AppendOut(new string('─', 55) + "\n\n");

            var prompt = $@"Eres un pentester experto. Genera una guía de explotación COMPLETA Y PRÁCTICA para:

CVE: {CveId}
Target: {(string.IsNullOrEmpty(App.Config.Target) ? "(no definido)" : App.Config.Target)}

=== DATOS NVD / NIST ===
{cveData}

=== REFERENCIAS Y EXPLOITS (CIRCL CVE) ===
{circlData}

=== REPOSITORIOS GITHUB CON PoCs ===
{githubResults}

=== RESULTADOS WEB (exploit-db, PoC, writeups) ===
{pocResults}
{writeupResults}

INSTRUCCIONES IMPORTANTES:
- Usa los repositorios GitHub encontrados arriba (git clone de los más relevantes)
- Incluye comandos REALES y COMPLETOS, no genéricos
- Si el PoC necesita parámetros específicos, ponlos todos
- El target del pentest está autorizado

Responde EXACTAMENTE en este formato (en español):

═══════════════════════════════════════════════
{CveId} — [nombre del software/componente]
Versiones afectadas: [rango exacto]
Tipo de vulnerabilidad: [RCE/SQLi/XSS/LFI/BoF/etc.]
CVSS: [score] | Impacto: [qué consigues]
═══════════════════════════════════════════════

DESCRIPCIÓN TÉCNICA:
[2-3 frases: qué falla y por qué, vector de entrada]

PRERREQUISITO: [acceso mínimo necesario: ninguno / usuario autenticado / red local]

FASE 1 — Reconocimiento y detección
──────────────────────────────────
[descripción de qué buscas]
nmap -sV -p [puerto] {(string.IsNullOrEmpty(App.Config.Target) ? "<TARGET>" : App.Config.Target)}
searchsploit [nombre software]
[otros comandos de enumeración específicos para este CVE]

FASE 2 — Obtener el exploit / PoC
──────────────────────────────────
[usar los repos de GitHub encontrados arriba]
git clone [URL del repositorio más prometedor]
cd [nombre-directorio]
[comandos de instalación: pip install, npm install, etc. si aplica]

FASE 3 — Preparar y ejecutar la explotación
──────────────────────────────────
[configurar el exploit con los parámetros correctos]
[COMANDO PRINCIPAL DE EXPLOTACIÓN COMPLETO]
[variante con curl/python/sqlmap si aplica]
[payload exacto si lo requiere]

FASE 4 — Post-explotación
──────────────────────────────────
[qué tienes tras explotar: shell, datos, credenciales...]
[comandos para extraer información valiosa]
[persistencia si aplica]

MITIGACIÓN:
Versión corregida: [X.X.X]
Workaround: [si aplica]
Comando de actualización: [apt update / pip install --upgrade / etc.]";

            await QueryOllama(prompt, $"[IA generando] {CveId}...", clearOutput: false);
        }

        private async void BtnCvePoc_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateCve()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus($"Buscando PoCs para {CveId}...");

            AppendOut($"[*] PoCs y Exploits para {CveId}\n{new string('═', 55)}\n\n");

            var queries = new[]
            {
                ($"GitHub PoCs", $"{CveId} proof-of-concept exploit site:github.com"),
                ($"ExploitDB", $"{CveId} site:exploit-db.com"),
                ($"PacketStorm", $"{CveId} exploit site:packetstormsecurity.com"),
                ($"Writeups / análisis", $"{CveId} writeup technical analysis exploit"),
            };

            foreach (var (label, query) in queries)
            {
                AppendOut($"\n── {label} ──\n");
                AppendOut(await SearchDuckDuckGoAsync(query));
            }

            SetStatus("Búsqueda completada");
        }

        private async void BtnCveMitigation_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateCve()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus($"Obteniendo mitigaciones para {CveId}...");

            AppendOut($"[*] Mitigaciones — {CveId}\n{new string('═', 55)}\n\n");

            var cveData = await FetchCveDetailsAsync(CveId);
            AppendOut(cveData + "\n");

            var prompt = $@"Basándote en la vulnerabilidad {CveId}, proporciona:

{cveData}

## Mitigaciones y parches
- ¿Cuál es el parche oficial? ¿Versión corregida?
- Workarounds temporales si no hay parche
- Configuraciones de seguridad para reducir la superficie de ataque
- Reglas de IDS/IPS o firewall para detectar/bloquear intentos de explotación
- Indicadores de compromiso (IoCs)

Responde en español con comandos concretos donde aplique.";

            await QueryOllama(prompt, $"Analizando mitigaciones {CveId}...", clearOutput: false);
        }

        // ── CIRCL CVE API ──────────────────────────────────────────────
        private async Task<string> FetchCirclCveAsync(string cveId)
        {
            try
            {
                var url = $"https://cve.circl.lu/api/cve/{Uri.EscapeDataString(cveId)}";
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("User-Agent", "RedTeamPro/5.0");
                var resp = await _httpWeb.SendAsync(req, _cts?.Token ?? CancellationToken.None);
                if (!resp.IsSuccessStatusCode) return $"[CIRCL] Sin datos para {cveId}\n";
                var json = await resp.Content.ReadAsStringAsync();
                var obj  = JObject.Parse(json);
                if (obj == null || !obj.HasValues) return $"[CIRCL] Sin datos para {cveId}\n";

                var sb = new StringBuilder();
                var summary = obj["summary"]?.ToString();
                if (!string.IsNullOrEmpty(summary))
                    sb.AppendLine($"Resumen: {summary}");

                var cvss = obj["cvss"]?.ToString();
                if (!string.IsNullOrEmpty(cvss)) sb.AppendLine($"CVSS: {cvss}");

                var refs = obj["references"] as JArray;
                if (refs != null && refs.Count > 0)
                {
                    sb.AppendLine("\nReferencias CIRCL:");
                    foreach (var r in refs.Take(10))
                        sb.AppendLine($"  • {r}");
                }
                return sb.Length > 0 ? sb.ToString() : $"[CIRCL] Sin datos adicionales\n";
            }
            catch (Exception ex)
            {
                return $"[CIRCL] Error: {ex.Message}\n";
            }
        }

        // ── GitHub API search ──────────────────────────────────────────
        private async Task<string> SearchGitHubAsync(string cveId)
        {
            try
            {
                var query = Uri.EscapeDataString($"{cveId} exploit OR poc OR proof-of-concept");
                var url   = $"https://api.github.com/search/repositories?q={query}&sort=stars&per_page=8";
                var req   = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("User-Agent", "RedTeamPro/5.0");
                req.Headers.Add("Accept", "application/vnd.github.v3+json");
                var resp = await _httpWeb.SendAsync(req, _cts?.Token ?? CancellationToken.None);
                var json = await resp.Content.ReadAsStringAsync();
                var obj  = JObject.Parse(json);
                var items = obj["items"] as JArray;
                if (items == null || items.Count == 0)
                {
                    // Fallback: search code
                    var codeQuery = Uri.EscapeDataString(cveId);
                    var codeUrl   = $"https://api.github.com/search/repositories?q={codeQuery}&sort=updated&per_page=5";
                    var codeReq   = new HttpRequestMessage(HttpMethod.Get, codeUrl);
                    codeReq.Headers.Add("User-Agent", "RedTeamPro/5.0");
                    codeReq.Headers.Add("Accept", "application/vnd.github.v3+json");
                    var codeResp = await _httpWeb.SendAsync(codeReq, _cts?.Token ?? CancellationToken.None);
                    json  = await codeResp.Content.ReadAsStringAsync();
                    obj   = JObject.Parse(json);
                    items = obj["items"] as JArray;
                }
                if (items == null || items.Count == 0) return "[GitHub] Sin repositorios encontrados\n";

                var sb = new StringBuilder();
                sb.AppendLine($"[GitHub] {items.Count} repositorio(s) encontrado(s):");
                foreach (var item in items)
                {
                    var name  = item["full_name"]?.ToString();
                    var stars = item["stargazers_count"]?.ToObject<int>() ?? 0;
                    var desc  = item["description"]?.ToString() ?? "";
                    var htmlUrl = item["html_url"]?.ToString();
                    sb.AppendLine($"  ★{stars} {name}");
                    if (!string.IsNullOrEmpty(desc))
                        sb.AppendLine($"       {desc[..Math.Min(desc.Length, 120)]}");
                    sb.AppendLine($"       {htmlUrl}");
                    sb.AppendLine($"       git clone {htmlUrl}");
                }
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"[GitHub] Error: {ex.Message}\n";
            }
        }

        private async Task<string> FetchCveDetailsAsync(string cveId)
        {
            try
            {
                var encoded = Uri.EscapeDataString(cveId);
                var url = $"https://services.nvd.nist.gov/rest/json/cves/2.0?cveId={encoded}";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "RedTeamPro/5.0");

                var resp = await _httpWeb.SendAsync(request, _cts?.Token ?? CancellationToken.None);
                var json = await resp.Content.ReadAsStringAsync();

                var obj   = JObject.Parse(json);
                var vulns = obj["vulnerabilities"] as JArray;
                if (vulns == null || vulns.Count == 0)
                    return $"[!] CVE {cveId} no encontrado en NIST NVD\n";

                var cve  = vulns[0]["cve"];
                var id   = cve?["id"]?.ToString() ?? cveId;
                var pub  = cve?["published"]?.ToString()?[..10] ?? "";
                var mod  = cve?["lastModified"]?.ToString()?[..10] ?? "";

                var descEn = cve?["descriptions"]?.FirstOrDefault(d => d["lang"]?.ToString() == "en")?["value"]?.ToString() ?? "";
                var descEs = cve?["descriptions"]?.FirstOrDefault(d => d["lang"]?.ToString() == "es")?["value"]?.ToString() ?? "";
                var desc   = !string.IsNullOrEmpty(descEs) ? descEs : descEn;

                var score    = cve?["metrics"]?["cvssMetricV31"]?[0]?["cvssData"]?["baseScore"]?.ToString()
                            ?? cve?["metrics"]?["cvssMetricV30"]?[0]?["cvssData"]?["baseScore"]?.ToString()
                            ?? cve?["metrics"]?["cvssMetricV2"]?[0]?["cvssData"]?["baseScore"]?.ToString() ?? "N/A";
                var severity = cve?["metrics"]?["cvssMetricV31"]?[0]?["cvssData"]?["baseSeverity"]?.ToString()
                            ?? cve?["metrics"]?["cvssMetricV30"]?[0]?["cvssData"]?["baseSeverity"]?.ToString() ?? "";
                var vector   = cve?["metrics"]?["cvssMetricV31"]?[0]?["cvssData"]?["vectorString"]?.ToString() ?? "";

                var cweList = cve?["weaknesses"]?
                    .SelectMany(w => w["description"]?.Children<JToken>() ?? Enumerable.Empty<JToken>())
                    .Select(d => d["value"]?.ToString())
                    .Where(v => v != null && v != "NVD-CWE-Other" && v != "NVD-CWE-noinfo")
                    .Distinct()
                    .ToList() ?? new List<string?>();

                var refs = cve?["references"]?
                    .Take(5)
                    .Select(r => r["url"]?.ToString())
                    .Where(u => u != null)
                    .ToList() ?? new List<string?>();

                var sb = new StringBuilder();
                sb.AppendLine($"CVE: {id}");
                sb.AppendLine($"Publicado: {pub}  |  Última modificación: {mod}");
                sb.AppendLine($"Score CVSS: {score} [{severity}]");
                if (!string.IsNullOrEmpty(vector)) sb.AppendLine($"Vector: {vector}");
                if (cweList.Any()) sb.AppendLine($"CWE: {string.Join(", ", cweList)}");
                sb.AppendLine($"\nDescripción:\n{desc}");
                if (refs.Any())
                {
                    sb.AppendLine("\nReferencias:");
                    foreach (var r in refs) sb.AppendLine($"  • {r}");
                }
                return sb.ToString();
            }
            catch (Exception ex)
            {
                return $"[!] Error obteniendo CVE: {ex.Message}\n";
            }
        }

        // ── EXPLOIT RECON — Web Search ────────────────────────────────

        private string Port => TxtPort.Text.Trim();
        private string Service => TxtService.Text.Trim();

        private bool ValidatePortService()
        {
            if (string.IsNullOrEmpty(Port) && string.IsNullOrEmpty(Service))
            {
                AppendOut("[!] Introduce al menos el puerto o el servicio.\n");
                return false;
            }
            return true;
        }

        private async void BtnSearchExploits_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidatePortService()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("Buscando exploits...");

            var queries = BuildExploitQueries();
            foreach (var (label, query) in queries)
            {
                AppendOut($"\n{'═',-50}\n  {label}\n{'═',-50}\n");
                var results = await SearchDuckDuckGoAsync(query);
                AppendOut(results + "\n");
            }

            SetStatus("Búsqueda completada");
        }

        private async void BtnSearchCve_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidatePortService()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("Consultando NIST NVD...");

            var keyword = string.IsNullOrEmpty(Service) ? $"port {Port}" : Service;
            AppendOut($"[*] Buscando CVEs para: {keyword}\n\n");

            var cves = await SearchNvdCveAsync(keyword);
            AppendOut(cves);

            if (!string.IsNullOrEmpty(Port) && !string.IsNullOrEmpty(Service))
            {
                AppendOut($"\n{'─',-40}\n");
                var cves2 = await SearchNvdCveAsync($"{Service} {Port}");
                AppendOut(cves2);
            }

            SetStatus("CVEs cargados");
        }

        private async void BtnSearchWriteups_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidatePortService()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("Buscando writeups...");

            var svc = string.IsNullOrEmpty(Service) ? $"port {Port}" : Service;

            var queries = new List<(string, string)>
            {
                ($"HackTheBox writeups — {svc}", $"{svc} hackthebox writeup site:0xdf.gitlab.io OR site:medium.com OR site:github.com"),
                ($"VulnHub writeups — {svc}", $"{svc} vulnhub writeup exploit"),
                ($"PoC / GitHub — {svc}", $"{svc} exploit proof-of-concept site:github.com"),
            };

            foreach (var (label, query) in queries)
            {
                AppendOut($"\n{'═',-50}\n  {label}\n{'═',-50}\n");
                var r = await SearchDuckDuckGoAsync(query);
                AppendOut(r + "\n");
            }

            SetStatus("Writeups cargados");
        }

        private async void BtnFullRecon_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidatePortService()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("Recopilando inteligencia...");

            var portLabel = string.IsNullOrEmpty(Port) ? "" : $"Puerto {Port}";
            var svcLabel  = string.IsNullOrEmpty(Service) ? "" : Service;
            var title     = string.Join(" | ", new[] { portLabel, svcLabel }.Where(s => !string.IsNullOrEmpty(s)));

            AppendOut($"[*] Exploit Recon: {title}\n");
            AppendOut(new string('═', 55) + "\n");

            // 1. Exploit search
            AppendOut("\n[1/4] Búsqueda de exploits en la web...\n");
            var exploitContext = new StringBuilder();
            foreach (var (label, query) in BuildExploitQueries())
            {
                AppendOut($"  → {label}\n");
                var r = await SearchDuckDuckGoAsync(query);
                exploitContext.AppendLine($"\n{label}:\n{r}");
            }

            // 2. CVE lookup
            AppendOut("\n[2/4] NIST NVD — CVEs...\n");
            var cveContext = new StringBuilder();
            var keyword = string.IsNullOrEmpty(Service) ? $"port {Port}" : Service;
            var cves = await SearchNvdCveAsync(keyword);
            cveContext.AppendLine(cves);
            AppendOut(cves.Length > 10 ? "  → CVEs encontrados\n" : "  → Sin CVEs directos\n");

            // 3. Writeups
            AppendOut("\n[3/4] Writeups y PoCs...\n");
            var svc = string.IsNullOrEmpty(Service) ? $"port {Port}" : Service;
            var writeupQuery = $"{svc} exploit writeup hackthebox vulnhub site:github.com OR site:medium.com";
            var writeups = await SearchDuckDuckGoAsync(writeupQuery);
            AppendOut("  → Writeups recuperados\n");

            // 4. KB context
            var kb = KnowledgeBase.BuildContext(2000);

            AppendOut("\n[4/4] Enviando a Ollama para análisis...\n");
            AppendOut(new string('═', 55) + "\n\n");

            // Build mega-prompt
            var prompt = $@"Eres un experto en pentesting. Analiza el siguiente servicio/puerto y proporciona un informe detallado de vectores de ataque.

OBJETIVO:
Puerto: {(string.IsNullOrEmpty(Port) ? "desconocido" : Port)}
Servicio: {(string.IsNullOrEmpty(Service) ? "desconocido" : Service)}
Target actual: {(string.IsNullOrEmpty(App.Config.Target) ? "sin definir" : App.Config.Target)}

=== RESULTADOS DE BÚSQUEDA DE EXPLOITS ===
{exploitContext}

=== CVEs ENCONTRADOS (NIST NVD) ===
{cveContext}

=== WRITEUPS Y PoCs ===
{writeups}

=== KNOWLEDGE BASE (máquinas anteriores) ===
{kb}

Basándote en toda esta información, proporciona:

1. **Resumen del servicio**: ¿Qué es este servicio/puerto y qué suele correr ahí?
2. **Vulnerabilidades más relevantes**: Lista los CVEs o tipos de vuln más críticos.
3. **Exploits disponibles**: ¿Hay exploits públicos? ¿Cómo se usan?
4. **Comandos específicos a probar**:
   - Enumeración del servicio
   - Intentos de explotación (con comandos reales)
5. **Similitudes con máquinas anteriores**: Si hay en la KB, compara.
6. **Prioridad de ataque**: ¿Por dónde empezar?

Sé directo y práctico. Incluye comandos reales. Responde en español.";

            await QueryOllama(prompt, $"Analizando {title}...", clearOutput: false);
        }

        private List<(string Label, string Query)> BuildExploitQueries()
        {
            var svc  = Service;
            var port = Port;
            var list = new List<(string, string)>();

            if (!string.IsNullOrEmpty(svc) && !string.IsNullOrEmpty(port))
            {
                list.Add(($"Exploits — {svc} puerto {port}",
                    $"\"{svc}\" port {port} exploit vulnerability CVE site:exploit-db.com OR site:github.com OR site:packetstormsecurity.com"));
                list.Add(($"Pentesting — {svc}",
                    $"{svc} {port} pentesting attack vector vulnerability"));
            }
            else if (!string.IsNullOrEmpty(svc))
            {
                list.Add(($"Exploits — {svc}",
                    $"\"{svc}\" exploit vulnerability CVE site:exploit-db.com OR site:github.com"));
                list.Add(($"Pentesting — {svc}",
                    $"{svc} pentesting attack vulnerability enumeration"));
            }
            else
            {
                list.Add(($"Exploits — puerto {port}",
                    $"port {port} service exploit vulnerability CVE"));
                list.Add(($"Pentesting — puerto {port}",
                    $"port {port} pentesting common services vulnerabilities"));
            }

            return list;
        }

        // ── DuckDuckGo HTML search ─────────────────────────────────────
        private async Task<string> SearchDuckDuckGoAsync(string query)
        {
            // Try lite endpoint (GET) — less likely to be blocked
            foreach (var (method, url, content) in new (HttpMethod, string, HttpContent?)[]
            {
                (HttpMethod.Get,  $"https://lite.duckduckgo.com/lite/?q={Uri.EscapeDataString(query)}", null),
                (HttpMethod.Post, "https://html.duckduckgo.com/html/",
                    new FormUrlEncodedContent(new Dictionary<string,string>{["q"]=query,["kl"]="wt-wt"}))
            })
            {
                try
                {
                    var req = new HttpRequestMessage(method, url) { Content = content };
                    req.Headers.Add("User-Agent",
                        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/124 Safari/537.36");
                    req.Headers.Add("Accept", "text/html");
                    var resp = await _httpWeb.SendAsync(req, _cts?.Token ?? CancellationToken.None);
                    var html = await resp.Content.ReadAsStringAsync();
                    var result = ParseDuckDuckGoHtml(html);
                    if (!result.StartsWith("[Sin")) return result;
                }
                catch { }
            }
            return "[Sin resultados de búsqueda web]\n";
        }

        private static string ParseDuckDuckGoHtml(string html)
        {
            var sb = new StringBuilder();
            int count = 0;

            // Extract result titles
            var titles   = Regex.Matches(html, @"class=""result__a""[^>]*>([^<]+)</a>", RegexOptions.IgnoreCase);
            // Extract snippets (strip inner tags)
            var snippets = Regex.Matches(html, @"class=""result__snippet""[^>]*>([\s\S]*?)</a>", RegexOptions.IgnoreCase);
            // Extract URLs
            var urls     = Regex.Matches(html, @"class=""result__url""[^>]*>([\s\S]*?)</span>", RegexOptions.IgnoreCase);

            for (int i = 0; i < Math.Min(titles.Count, 7); i++)
            {
                var title   = titles[i].Groups[1].Value.Trim();
                var snippet = i < snippets.Count
                    ? Regex.Replace(snippets[i].Groups[1].Value, "<[^>]+>", "").Trim()
                    : "";
                var urlRaw  = i < urls.Count
                    ? Regex.Replace(urls[i].Groups[1].Value, "<[^>]+>", "").Trim()
                    : "";

                if (string.IsNullOrWhiteSpace(title)) continue;

                sb.AppendLine($"• {title}");
                if (!string.IsNullOrEmpty(urlRaw))
                    sb.AppendLine($"  URL: {urlRaw}");
                if (!string.IsNullOrEmpty(snippet))
                    sb.AppendLine($"  {snippet[..Math.Min(snippet.Length, 200)]}");
                sb.AppendLine();
                count++;
            }

            return count == 0
                ? "[Sin resultados — puede que DuckDuckGo haya bloqueado la petición]\n"
                : sb.ToString();
        }

        // ── NIST NVD CVE search ────────────────────────────────────────
        private async Task<string> SearchNvdCveAsync(string keyword)
        {
            try
            {
                var encoded = Uri.EscapeDataString(keyword);
                var url = $"https://services.nvd.nist.gov/rest/json/cves/2.0?keywordSearch={encoded}&resultsPerPage=7";

                var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Add("User-Agent", "RedTeamPro/4.0");

                var resp = await _httpWeb.SendAsync(request, _cts?.Token ?? CancellationToken.None);
                var json = await resp.Content.ReadAsStringAsync();

                return ParseNvdResponse(json);
            }
            catch (Exception ex)
            {
                return $"[!] Error NVD: {ex.Message}\n";
            }
        }

        private static string ParseNvdResponse(string json)
        {
            var sb = new StringBuilder();
            try
            {
                var obj   = JObject.Parse(json);
                var vulns = obj["vulnerabilities"] as JArray;
                var total = obj["totalResults"]?.ToObject<int>() ?? 0;

                if (vulns == null || vulns.Count == 0)
                    return "[Sin CVEs encontrados en NIST NVD]\n";

                sb.AppendLine($"[NVD] {total} CVE(s) encontrados (mostrando {vulns.Count}):\n");

                foreach (var v in vulns)
                {
                    var cve  = v["cve"];
                    var id   = cve?["id"]?.ToString() ?? "N/A";
                    var desc = cve?["descriptions"]?.FirstOrDefault(d => d["lang"]?.ToString() == "en")?["value"]?.ToString()
                            ?? cve?["descriptions"]?[0]?["value"]?.ToString() ?? "";

                    // Try CVSS v3.1 then v3.0 then v2
                    var score = cve?["metrics"]?["cvssMetricV31"]?[0]?["cvssData"]?["baseScore"]?.ToString()
                             ?? cve?["metrics"]?["cvssMetricV30"]?[0]?["cvssData"]?["baseScore"]?.ToString()
                             ?? cve?["metrics"]?["cvssMetricV2"]?[0]?["cvssData"]?["baseScore"]?.ToString()
                             ?? "N/A";

                    var severity = cve?["metrics"]?["cvssMetricV31"]?[0]?["cvssData"]?["baseSeverity"]?.ToString()
                                ?? cve?["metrics"]?["cvssMetricV30"]?[0]?["cvssData"]?["baseSeverity"]?.ToString()
                                ?? "";

                    sb.AppendLine($"  ● {id}  [Score: {score} {severity}]");
                    if (!string.IsNullOrEmpty(desc))
                        sb.AppendLine($"    {desc[..Math.Min(desc.Length, 220)]}...");
                    sb.AppendLine();
                }
            }
            catch (Exception ex)
            {
                sb.AppendLine($"[!] Error parseando NVD: {ex.Message}");
            }
            return sb.ToString();
        }

        // ── SAVE OUTPUT ───────────────────────────────────────────────
        private void BtnSaveOutput_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Guardar output IA",
                Filter = "Archivo de texto (*.txt)|*.txt|Todos los archivos|*.*",
                FileName = $"ia_output_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };
            if (dlg.ShowDialog() == true)
            {
                try
                {
                    File.WriteAllText(dlg.FileName, TxtOutput.Text, Encoding.UTF8);
                    SetStatus($"Guardado: {dlg.FileName}");
                }
                catch (Exception ex) { MessageBox.Show($"Error: {ex.Message}"); }
            }
        }

        // ── EXTRACT & ROUTE COMMANDS ──────────────────────────────────
        private void BtnExtractCommands_Click(object sender, RoutedEventArgs e)
        {
            var raw = TxtOutput.Text;
            if (string.IsNullOrWhiteSpace(raw)) { AppendOut("[!] No hay output para extraer.\n"); return; }
            var commands = ExtractCommandsFromOutput(raw);
            if (commands.Count == 0)
            {
                MessageBox.Show("No se encontraron comandos reconocibles en el output.\n\nEl modelo debe generar comandos en bloques ``` o líneas con herramientas (sqlmap, nmap, curl, nc, etc.)",
                    "Sin comandos", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            ShowCommandExtractorWindow(commands);
        }

        private static readonly string[] _toolPrefixes = {
            "sqlmap", "nmap", "nc ", "netcat", "curl", "wget",
            "python3", "python", "ruby", "perl",
            "gobuster", "ffuf", "feroxbuster", "nikto",
            "msfconsole", "msfvenom", "searchsploit",
            "hashcat", "john", "hydra", "medusa",
            "ssh ", "ftp ", "telnet ", "smbclient",
            "git clone", "git ", "cd /",
            "./", "bash ", "sh ", "sudo ",
            "echo ", "cat /", "chmod ", "tar ",
            "crackmapexec", "impacket", "evil-winrm",
            "enum4linux", "smbmap", "ldapsearch",
        };

        private List<string> ExtractCommandsFromOutput(string text)
        {
            var commands = new List<string>();
            var seen     = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // 1. Code blocks first (highest priority)
            var codeBlocks = Regex.Matches(text, @"```(?:[a-z]*)?\n?([\s\S]*?)```", RegexOptions.Multiline);
            foreach (Match m in codeBlocks)
            {
                foreach (var line in m.Groups[1].Value.Split('\n'))
                {
                    var t = line.Trim();
                    if (IsToolCommand(t) && seen.Add(t)) commands.Add(t);
                }
            }

            // 2. Inline code with backtick (`command`)
            var inlineCode = Regex.Matches(text, @"`([^`\n]{5,120})`");
            foreach (Match m in inlineCode)
            {
                var t = m.Groups[1].Value.Trim();
                if (IsToolCommand(t) && seen.Add(t)) commands.Add(t);
            }

            // 3. Lines that start directly with a tool name (after stripping bullets/numbers)
            foreach (var line in text.Split('\n'))
            {
                var t = Regex.Replace(line.Trim(), @"^[\s\-•\*\d\.\)]+", "").Trim();
                if (t.Length > 8 && IsToolCommand(t) && seen.Add(t)) commands.Add(t);
            }

            return commands;
        }

        private static bool IsToolCommand(string s)
        {
            if (string.IsNullOrWhiteSpace(s) || s.Length < 4) return false;
            return _toolPrefixes.Any(p => s.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }

        private static string DetectTool(string cmd)
        {
            if (cmd.StartsWith("sqlmap", StringComparison.OrdinalIgnoreCase)) return "SQLMap";
            if (cmd.StartsWith("nmap",   StringComparison.OrdinalIgnoreCase)) return "Nmap";
            if (cmd.StartsWith("nc ",    StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("netcat", StringComparison.OrdinalIgnoreCase)) return "Netcat";
            if (cmd.StartsWith("curl",   StringComparison.OrdinalIgnoreCase)) return "Curl";
            if (cmd.StartsWith("gobuster",    StringComparison.OrdinalIgnoreCase)) return "Gobuster";
            if (cmd.StartsWith("ffuf",        StringComparison.OrdinalIgnoreCase)) return "Ffuf";
            if (cmd.StartsWith("feroxbuster", StringComparison.OrdinalIgnoreCase)) return "Feroxbuster";
            if (cmd.StartsWith("nikto",       StringComparison.OrdinalIgnoreCase)) return "Nikto";
            if (cmd.StartsWith("hashcat",     StringComparison.OrdinalIgnoreCase)) return "Hashcat";
            if (cmd.StartsWith("hydra",       StringComparison.OrdinalIgnoreCase) ||
                cmd.StartsWith("medusa",      StringComparison.OrdinalIgnoreCase)) return "Brute";
            return "Terminal";
        }

        private void ShowCommandExtractorWindow(List<string> commands)
        {
            var accent = Color.FromRgb(0xFF, 0xB8, 0x00);
            var bg     = Color.FromRgb(0x08, 0x0E, 0x16);
            var bg2    = Color.FromRgb(0x0A, 0x14, 0x20);
            var fg     = Color.FromRgb(0xC0, 0xD8, 0xF0);
            var fgDim  = Color.FromRgb(0x4A, 0x60, 0x80);

            var win = new Window
            {
                Title         = $"Comandos extraídos ({commands.Count}) — Enviar a herramienta",
                Background    = new SolidColorBrush(bg),
                Width         = 820, Height = 540,
                MinWidth      = 600, MinHeight = 300,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode    = ResizeMode.CanResize,
                Owner         = Window.GetWindow(this)
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header
            var hdr = new TextBlock
            {
                Text       = $"  {commands.Count} comandos encontrados  —  Haz clic en el nombre del tool para enviar y navegar",
                Foreground = new SolidColorBrush(fgDim),
                FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas"),
                FontSize   = 11,
                Padding    = new Thickness(14, 10, 14, 8),
                Background = new SolidColorBrush(Color.FromRgb(0x05, 0x0B, 0x15))
            };
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            var sv  = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10) };
            var sp  = new StackPanel { Margin = new Thickness(0) };
            sv.Content = sp;
            Grid.SetRow(sv, 1);
            root.Children.Add(sv);

            // Footer
            var footer = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x05, 0x0B, 0x15)),
                Padding    = new Thickness(14, 8, 14, 8)
            };
            var ftxt = new TextBlock
            {
                Text       = "Los comandos se envían a la herramienta correspondiente y la aplicación navega a esa vista.",
                Foreground = new SolidColorBrush(fgDim),
                FontSize   = 11
            };
            footer.Child = ftxt;
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            foreach (var cmd in commands)
            {
                var toolName = DetectTool(cmd);

                var rowBorder = new Border
                {
                    Background    = new SolidColorBrush(bg2),
                    BorderBrush   = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A)),
                    BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding       = new Thickness(10, 8, 10, 8),
                    Margin        = new Thickness(0, 0, 0, 2)
                };
                var rowGrid = new Grid();
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                // Tool badge button
                var toolColor = toolName switch
                {
                    "SQLMap"   => Color.FromRgb(0xFF, 0x33, 0x55),
                    "Nmap"     => Color.FromRgb(0x00, 0xFF, 0x88),
                    "Netcat"   => Color.FromRgb(0x00, 0xC8, 0xFF),
                    "Curl"     => Color.FromRgb(0x44, 0x99, 0xFF),
                    "Terminal" => Color.FromRgb(0xFF, 0xB8, 0x00),
                    _          => Color.FromRgb(0x88, 0xAA, 0xFF)
                };
                var btnTool = new Button
                {
                    Content    = $"▶ {toolName}",
                    Background = new SolidColorBrush(Color.FromArgb(30, toolColor.R, toolColor.G, toolColor.B)),
                    Foreground = new SolidColorBrush(toolColor),
                    BorderBrush = new SolidColorBrush(toolColor),
                    BorderThickness = new Thickness(1),
                    Padding    = new Thickness(10, 4, 10, 4),
                    FontFamily = new System.Windows.Media.FontFamily("Cascadia Code, Consolas"),
                    FontSize   = 11,
                    FontWeight = FontWeights.Bold,
                    Width      = 110,
                    Cursor     = System.Windows.Input.Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin     = new Thickness(0, 0, 10, 0)
                };
                var capturedCmd = cmd;
                var capturedTool = toolName;
                btnTool.Click += (_, _) =>
                {
                    RouteCommandToTool(capturedCmd, capturedTool);
                    win.Close();
                };
                Grid.SetColumn(btnTool, 0);
                rowGrid.Children.Add(btnTool);

                // Command text
                var txtCmd = new TextBox
                {
                    Text         = cmd,
                    Background   = Brushes.Transparent,
                    Foreground   = new SolidColorBrush(fg),
                    BorderThickness = new Thickness(0),
                    FontFamily   = new System.Windows.Media.FontFamily("Cascadia Code, Consolas"),
                    FontSize     = 12,
                    IsReadOnly   = true,
                    TextWrapping = TextWrapping.Wrap,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin       = new Thickness(0, 0, 10, 0)
                };
                Grid.SetColumn(txtCmd, 1);
                rowGrid.Children.Add(txtCmd);

                // Copy button
                var btnCopy = new Button
                {
                    Content    = "📋",
                    Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x14, 0x20)),
                    Foreground = new SolidColorBrush(fgDim),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x1A, 0x2A, 0x3A)),
                    BorderThickness = new Thickness(1),
                    Padding    = new Thickness(8, 4, 8, 4),
                    FontSize   = 14,
                    ToolTip    = "Copiar comando",
                    Cursor     = System.Windows.Input.Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin     = new Thickness(0, 0, 6, 0)
                };
                btnCopy.Click += (_, _) =>
                {
                    try { System.Windows.Clipboard.SetText(capturedCmd); } catch { }
                    btnCopy.Content = "✓";
                };
                Grid.SetColumn(btnCopy, 2);
                rowGrid.Children.Add(btnCopy);

                rowBorder.Child = rowGrid;
                sp.Children.Add(rowBorder);
            }

            win.Content = root;
            win.Show();
        }

        private void RouteCommandToTool(string cmd, string toolName)
        {
            var mw = MainWindow.Instance;
            switch (toolName)
            {
                case "Terminal":
                    mw.NavigateTo("Terminal");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is TerminalView tv)
                            tv.SendCommand(cmd);
                    });
                    break;

                case "Sqlmap":
                case "SQLMap":
                    mw.NavigateTo("Sqlmap");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is SqlmapView sv2)
                            sv2.LoadFromCommand(cmd);
                    });
                    break;

                case "Nmap":
                    mw.NavigateTo("Nmap");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is NmapView nv)
                            nv.LoadFromCommand(cmd);
                    });
                    break;

                case "Netcat":
                    mw.NavigateTo("Netcat");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is NetcatView nv2)
                            nv2.LoadFromCommand(cmd);
                    });
                    break;

                case "Curl":
                    mw.NavigateTo("Curl");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is CurlView cv)
                            cv.LoadFromCommand(cmd);
                    });
                    break;

                case "Gobuster":
                    mw.NavigateTo("Gobuster");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is GobusterView gv)
                            gv.LoadFromCommand(cmd);
                    });
                    break;

                case "Ffuf":
                    mw.NavigateTo("Ffuf");
                    break;

                case "Feroxbuster":
                    mw.NavigateTo("Feroxbuster");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is FeroxbusterView fv)
                            fv.LoadFromCommand(cmd);
                    });
                    break;

                case "Hashcat":
                    mw.NavigateTo("Hashcat");
                    break;

                case "Brute":
                    mw.NavigateTo("Brute");
                    break;

                default:
                    mw.NavigateTo("Terminal");
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
                    {
                        if (mw.MainContent.Content is TerminalView tv2)
                            tv2.SendCommand(cmd);
                    });
                    break;
            }
        }

        // ─────────────────────────────────────────────────────────────

        private void SaveConfig()
        {
            App.Config.OllamaUrl = BaseUrl;
            App.Config.OllamaModel = Model;
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendOut(string s) { TxtOutput.Text += s; TxtOutput.ScrollToEnd(); }
    }
}
