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
using System.Windows.Media;
using Newtonsoft.Json.Linq;
using RedTeamPro.Models;

namespace RedTeamPro.Views
{
    public partial class CherryTreeView : UserControl
    {
        private string _ctbWslPath = "";
        private string _ctbWinPath = "";
        private readonly List<CtbNodeInfo> _nodes = new();
        private string _selectedNodeContent = "";
        private CancellationTokenSource? _exploitCts;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };

        private class CtbNodeInfo
        {
            public long Id;
            public string Name = "";
            public long ParentId;
            public int Sequence;
            public bool IsRichText;
        }

        public CherryTreeView()
        {
            InitializeComponent();
            Loaded += (_, _) => RefreshKbList();
        }

        private async void BtnOpen_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open CherryTree file",
                Filter = "CherryTree SQLite (*.ctb;*.ctb~)|*.ctb;*.ctb~|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog() != true) return;

            _ctbWinPath = dlg.FileName;
            _ctbWslPath = ToWslPath(_ctbWinPath);
            TxtCurrentFile.Text = Path.GetFileName(_ctbWinPath);
            TxtMachineName.Text = Path.GetFileNameWithoutExtension(_ctbWinPath);
            SetStatus("Loading...");
            await LoadNodes();
        }

        private async Task LoadNodes()
        {
            _nodes.Clear();
            TreeNodes.Items.Clear();
            TxtOutput.Text = "";

            AppendOut($"[*] Fichero Windows: {_ctbWinPath}\n");
            AppendOut($"[*] Ruta WSL:        {_ctbWslPath}\n\n");

            try
            {
                // Check file is reachable from WSL
                var check = await App.Wsl.RunAsync($"test -f '{_ctbWslPath}' && echo OK || echo NOT_FOUND");
                if (!check.Contains("OK"))
                {
                    AppendOut($"[!] El fichero NO es accesible desde WSL.\n");
                    AppendOut($"    Si está en una unidad de red o externa, cópialo a C:\\ primero.\n");
                    AppendOut($"    Salida WSL: {check.Trim()}\n");
                    SetStatus("Error: fichero no accesible desde WSL");
                    return;
                }

                // List tables to confirm it's a valid CTB SQLite file
                var tables = await App.Wsl.RunAsync($"sqlite3 '{_ctbWslPath}' \".tables\" 2>&1");
                AppendOut($"[*] Tablas encontradas: {tables.Trim().Replace("\n", " ")}\n\n");

                if (!tables.Contains("node"))
                {
                    AppendOut("[!] No se encontró la tabla 'node'. El fichero no es un .ctb válido o está corrupto.\n");
                    SetStatus("Error: no es un fichero CTB válido");
                    return;
                }

                var raw = await App.Wsl.RunAsync(
                    $"sqlite3 -separator '|||' '{_ctbWslPath}' \"SELECT node_id, name, is_richtxt FROM node ORDER BY node_id\" 2>&1");

                foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.Trim().Split("|||");
                    if (parts.Length < 3 || !long.TryParse(parts[0].Trim(), out var id)) continue;
                    _nodes.Add(new CtbNodeInfo
                    {
                        Id = id,
                        Name = parts[1].Trim(),
                        IsRichText = parts[2].Trim() == "1"
                    });
                }

                var childrenRaw = await App.Wsl.RunAsync(
                    $"sqlite3 -separator '|||' '{_ctbWslPath}' \"SELECT node_id, father_id, sequence FROM children ORDER BY sequence\" 2>&1");

                foreach (var line in childrenRaw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.Trim().Split("|||");
                    if (parts.Length < 3 || !long.TryParse(parts[0].Trim(), out var nid)) continue;
                    long.TryParse(parts[1].Trim(), out var pid);
                    int.TryParse(parts[2].Trim(), out var seq);
                    var node = _nodes.FirstOrDefault(n => n.Id == nid);
                    if (node != null) { node.ParentId = pid; node.Sequence = seq; }
                }

                var roots = _nodes.Where(n => n.ParentId == 0).OrderBy(n => n.Sequence);
                foreach (var root in roots)
                    TreeNodes.Items.Add(BuildTreeItem(root));

                if (_nodes.Count > 0)
                {
                    TxtOutput.Text = "";
                    SetStatus($"{_nodes.Count} nodos cargados");
                }
                else
                {
                    AppendOut("[!] El fichero es válido pero no tiene nodos.\n");
                    SetStatus("0 nodos");
                }
            }
            catch (Exception ex)
            {
                SetStatus("Error cargando fichero");
                AppendOut($"[!] Excepción: {ex.Message}\n");
            }
        }

        private TreeViewItem BuildTreeItem(CtbNodeInfo node)
        {
            var item = new TreeViewItem
            {
                Header = node.Name,
                Tag = node,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0xCF, 0xFF)),
                IsExpanded = true
            };
            foreach (var child in _nodes.Where(n => n.ParentId == node.Id).OrderBy(n => n.Sequence))
                item.Items.Add(BuildTreeItem(child));
            return item;
        }

        private async void TreeNodes_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (TreeNodes.SelectedItem is not TreeViewItem { Tag: CtbNodeInfo node }) return;
            SetStatus($"Loading: {node.Name}...");
            try
            {
                var raw = await App.Wsl.RunAsync(
                    $"sqlite3 '{_ctbWslPath}' \"SELECT txt FROM node WHERE node_id={node.Id}\" 2>&1");
                var content = node.IsRichText ? StripXml(raw) : raw;
                _selectedNodeContent = content.Trim();
                TxtOutput.Text = $"[{node.Name}]\n{new string('═', 50)}\n{_selectedNodeContent}\n";
                SetStatus($"Node: {node.Name}");
            }
            catch (Exception ex) { SetStatus($"Error: {ex.Message}"); }
        }

        private async void BtnImport_Click(object sender, RoutedEventArgs e)
        {
            var name = TxtMachineName.Text.Trim();
            if (string.IsNullOrEmpty(name)) { AppendOut("[!] Introduce el nombre de la máquina.\n"); return; }
            if (_nodes.Count == 0) { AppendOut("[!] Primero abre un fichero .ctb.\n"); return; }

            SetStatus("Importando...");
            var entry = new KbEntry
            {
                MachineName = name,
                ImportDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                SourceFile = _ctbWinPath
            };

            var parts = new List<string>();
            foreach (var node in _nodes)
            {
                try
                {
                    var raw = await App.Wsl.RunAsync(
                        $"sqlite3 '{_ctbWslPath}' \"SELECT txt FROM node WHERE node_id={node.Id}\" 2>&1");
                    var content = (node.IsRichText ? StripXml(raw) : raw).Trim();
                    if (string.IsNullOrEmpty(content)) continue;
                    entry.Nodes.Add(new KbNode { Name = node.Name, Content = content });
                    parts.Add($"[{node.Name}]\n{content}");
                }
                catch { }
            }

            entry.Summary = string.Join("\n\n", parts);
            KnowledgeBase.Save(entry);
            RefreshKbList();
            SetStatus($"'{name}' importada a la KB");
            AppendOut($"[+] Máquina '{name}' importada ({entry.Nodes.Count} nodos).\n");
        }

        private void RefreshKbList()
        {
            LstKb.Items.Clear();
            foreach (var entry in KnowledgeBase.LoadAll())
            {
                LstKb.Items.Add(new ListBoxItem
                {
                    Content = $"{entry.MachineName} ({entry.ImportDate})",
                    Tag = entry.FileName,
                    Foreground = new SolidColorBrush(Color.FromRgb(0x8B, 0xCF, 0xFF))
                });
            }
        }

        private void LstKb_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstKb.SelectedItem is not ListBoxItem { Tag: string fileName }) return;
            var entry = KnowledgeBase.LoadAll().FirstOrDefault(x => x.FileName == fileName);
            if (entry == null) return;

            var sb = new StringBuilder();
            sb.AppendLine($"[Machine: {entry.MachineName}]");
            sb.AppendLine($"[Imported: {entry.ImportDate}]");
            sb.AppendLine($"[Source: {entry.SourceFile}]");
            sb.AppendLine($"[Nodes: {entry.Nodes.Count}]");
            sb.AppendLine(new string('═', 50));
            foreach (var n in entry.Nodes)
            {
                sb.AppendLine($"\n  {n.Name}");
                sb.AppendLine(new string('─', 40));
                sb.AppendLine(n.Content);
            }
            TxtOutput.Text = sb.ToString();
        }

        private void BtnDeleteKb_Click(object sender, RoutedEventArgs e)
        {
            if (LstKb.SelectedItem is ListBoxItem { Tag: string fileName })
            {
                KnowledgeBase.Delete(fileName);
                RefreshKbList();
                TxtOutput.Text = "";
                SetStatus("Entrada eliminada");
            }
        }

        private static string StripXml(string xml)
        {
            if (string.IsNullOrEmpty(xml)) return "";
            var text = Regex.Replace(xml, "<[^>]+>", "");
            return System.Net.WebUtility.HtmlDecode(text);
        }

        private static string ToWslPath(string winPath)
        {
            var p = winPath.Replace("\\", "/");
            if (p.Length >= 2 && p[1] == ':')
                p = $"/mnt/{char.ToLower(p[0])}{p[2..]}";
            return p;
        }

        private async void BtnExploit_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_selectedNodeContent))
            {
                TxtOutput.Text = "[!] Selecciona primero un nodo del árbol.\n";
                return;
            }

            _exploitCts?.Cancel();
            _exploitCts = new CancellationTokenSource();

            var baseUrl = App.Config.OllamaUrl.TrimEnd('/');
            var model   = App.Config.OllamaModel;

            var prompt = $@"Eres un pentester experto. Analiza este hallazgo de seguridad y explica en detalle cómo explotarlo:

{_selectedNodeContent}

Responde en español con estas secciones:
1. Descripción de la vulnerabilidad
2. Requisitos previos
3. Pasos de explotación (con comandos reales y ejecutables)
4. Herramientas recomendadas
5. Post-explotación posible
6. Mitigación";

            TxtOutput.Text = $"[IA] Analizando vulnerabilidad con {model}...\n\n";
            SetStatus("Consultando Ollama...");

            try
            {
                var body = new JObject { ["model"] = model, ["prompt"] = prompt, ["stream"] = true };
                var req  = new HttpRequestMessage(HttpMethod.Post, $"{baseUrl}/api/generate")
                {
                    Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
                };
                using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, _exploitCts.Token);
                resp.EnsureSuccessStatusCode();

                using var stream = await resp.Content.ReadAsStreamAsync(_exploitCts.Token);
                using var reader = new System.IO.StreamReader(stream);
                while (!reader.EndOfStream && !_exploitCts.Token.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(line)) continue;
                    try
                    {
                        var obj   = JObject.Parse(line);
                        var token = obj["response"]?.ToString() ?? "";
                        if (!string.IsNullOrEmpty(token))
                            Dispatcher.BeginInvoke(() => { TxtOutput.Text += token; TxtOutput.ScrollToEnd(); });
                        if (obj["done"]?.ToObject<bool>() == true) break;
                    }
                    catch { }
                }
                SetStatus("Análisis completado");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                AppendOut($"\n[!] Modelo '{model}' no encontrado. Actualiza el modelo en Settings > Ollama.\n");
                SetStatus("Error: modelo no encontrado");
            }
            catch (Exception ex)
            {
                AppendOut($"\n[!] Error: {ex.Message}\n");
                SetStatus("Error");
            }
        }

        private void BtnExploitStop_Click(object sender, RoutedEventArgs e)
        {
            _exploitCts?.Cancel();
            SetStatus("Cancelado");
        }

        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendOut(string s) { TxtOutput.Text += s; TxtOutput.ScrollToEnd(); }
    }
}
