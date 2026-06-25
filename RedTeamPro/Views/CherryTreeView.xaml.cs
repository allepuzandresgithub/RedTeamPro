using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RedTeamPro.Models;

namespace RedTeamPro.Views
{
    public partial class CherryTreeView : UserControl
    {
        private string _ctbWslPath = "";
        private string _ctbWinPath = "";
        private readonly List<CtbNodeInfo> _nodes = new();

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
                Filter = "CherryTree SQLite (*.ctb)|*.ctb|All files (*.*)|*.*"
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

            try
            {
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

                SetStatus($"{_nodes.Count} nodos cargados");
            }
            catch (Exception ex)
            {
                SetStatus($"Error: {ex.Message}");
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
                TxtOutput.Text = $"[{node.Name}]\n{new string('═', 50)}\n{content.Trim()}\n";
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

        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendOut(string s) { TxtOutput.Text += s; TxtOutput.ScrollToEnd(); }
    }
}
