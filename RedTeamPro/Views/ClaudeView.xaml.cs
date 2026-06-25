using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Newtonsoft.Json.Linq;
using RedTeamPro.Models;

namespace RedTeamPro.Views
{
    public partial class ClaudeView : UserControl
    {
        private CancellationTokenSource? _cts;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };
        private const string ApiUrl = "https://api.anthropic.com/v1/messages";

        public ClaudeView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                if (!string.IsNullOrEmpty(App.Config.ClaudeApiKey))
                    TxtApiKey.Password = App.Config.ClaudeApiKey;
                for (int i = 0; i < CmbModel.Items.Count; i++)
                {
                    if (CmbModel.Items[i] is ComboBoxItem item &&
                        item.Tag?.ToString() == App.Config.ClaudeModel)
                    { CmbModel.SelectedIndex = i; break; }
                }
                TxtKbCount.Text = $"KB: {KnowledgeBase.Count()} machines";
            };
        }

        private string ApiKey => TxtApiKey.Password;
        private string SelectedModel => (CmbModel.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "claude-sonnet-4-6";
        private bool IncludeKb => ChkIncludeKb.IsChecked == true;

        private bool ValidateApiKey()
        {
            if (string.IsNullOrEmpty(ApiKey))
            {
                AppendOut("[!] Introduce tu API Key de Anthropic.\n");
                return false;
            }
            App.Config.ClaudeApiKey = ApiKey;
            App.Config.ClaudeModel = SelectedModel;
            return true;
        }

        private async void BtnAnalyzeScan_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateApiKey()) return;
            var prompt = "Analiza el siguiente output de escaneo/enumeración. Identifica servicios, versiones vulnerables, posibles vectores de ataque y prioriza los hallazgos. Si hay información de máquinas anteriores en el contexto, compara patrones.\n\nPega aquí el output a analizar (o escríbelo en el chat):";
            await SendToClaudeWithContext(prompt, "Analizando scan...");
        }

        private async void BtnNextSteps_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateApiKey()) return;
            var target = App.Config.Target;
            var prompt = $"Basándote en la información disponible del target {(string.IsNullOrEmpty(target) ? "(sin definir)" : target)} y el conocimiento de máquinas anteriores, sugiere los próximos pasos a seguir en el pentesting. Incluye comandos específicos, herramientas y técnicas ordenadas por prioridad.";
            await SendToClaudeWithContext(prompt, "Sugiriendo próximos pasos...");
        }

        private async void BtnKbSimilarities_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateApiKey()) return;
            var target = App.Config.Target;
            var prompt = $"Analiza los reportes de máquinas anteriores en la Knowledge Base e identifica similitudes con el target actual ({(string.IsNullOrEmpty(target) ? "sin definir" : target)}). Busca patrones en servicios, vulnerabilidades, técnicas de explotación y escalación de privilegios que se repitan.";
            await SendToClaudeWithContext(prompt, "Buscando similitudes...");
        }

        private async void BtnGenReport_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateApiKey()) return;
            var target = App.Config.Target;
            var prompt = $"Genera un borrador de reporte de pentesting para el target {(string.IsNullOrEmpty(target) ? "(sin definir)" : target)} basándote en la información disponible. Incluye: resumen ejecutivo, hallazgos, severidad, evidencias necesarias y recomendaciones.";
            await SendToClaudeWithContext(prompt, "Generando reporte...");
        }

        private async void BtnSend_Click(object sender, RoutedEventArgs e)
        {
            var msg = TxtMessage.Text.Trim();
            if (string.IsNullOrEmpty(msg)) { AppendOut("[!] Escribe un mensaje.\n"); return; }
            if (!ValidateApiKey()) return;
            await SendToClaudeWithContext(msg, "Procesando...");
            TxtMessage.Text = "";
        }

        private async Task SendToClaudeWithContext(string userMessage, string statusMsg)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();

            var systemPrompt = "Eres un asistente experto en pentesting y red teaming. Respondes en español. Eres directo, práctico y proporcionas comandos y técnicas específicas.";

            if (IncludeKb)
            {
                var kb = KnowledgeBase.BuildContext();
                systemPrompt += $"\n\nTienes acceso a reportes de máquinas anteriores como referencia:\n{kb}";
            }

            var target = App.Config.Target;
            if (!string.IsNullOrEmpty(target))
                systemPrompt += $"\n\nTarget actual: {target}";

            AppendOut($"\n[USER] {userMessage}\n\n[CLAUDE] ");
            SetStatus(statusMsg);

            try
            {
                var body = new JObject
                {
                    ["model"] = SelectedModel,
                    ["max_tokens"] = 4096,
                    ["system"] = systemPrompt,
                    ["stream"] = true,
                    ["messages"] = new JArray
                    {
                        new JObject
                        {
                            ["role"] = "user",
                            ["content"] = userMessage
                        }
                    }
                };

                var request = new HttpRequestMessage(HttpMethod.Post, ApiUrl)
                {
                    Content = new StringContent(body.ToString(), Encoding.UTF8, "application/json")
                };
                request.Headers.Add("x-api-key", ApiKey);
                request.Headers.Add("anthropic-version", "2023-06-01");

                using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _cts.Token);

                if (!response.IsSuccessStatusCode)
                {
                    var errorBody = await response.Content.ReadAsStringAsync(_cts.Token);
                    AppendOut($"\n[!] Error {response.StatusCode}: {errorBody}\n");
                    SetStatus("Error");
                    return;
                }

                using var stream = await response.Content.ReadAsStreamAsync(_cts.Token);
                using var reader = new StreamReader(stream);

                while (!reader.EndOfStream && !_cts.Token.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync();
                    if (string.IsNullOrEmpty(line) || !line.StartsWith("data: ")) continue;

                    var json = line[6..];
                    if (json == "[DONE]") break;

                    try
                    {
                        var obj = JObject.Parse(json);
                        var type = obj["type"]?.ToString();

                        if (type == "content_block_delta")
                        {
                            var text = obj["delta"]?["text"]?.ToString() ?? "";
                            if (!string.IsNullOrEmpty(text))
                                Dispatcher.BeginInvoke(() => AppendOut(text));
                        }
                        else if (type == "error")
                        {
                            var errMsg = obj["error"]?["message"]?.ToString() ?? "Unknown error";
                            Dispatcher.BeginInvoke(() => AppendOut($"\n[!] Error: {errMsg}\n"));
                            break;
                        }
                    }
                    catch { }
                }

                Dispatcher.BeginInvoke(() =>
                {
                    AppendOut("\n");
                    SetStatus("Done");
                });
            }
            catch (OperationCanceledException)
            {
                SetStatus("Cancelado");
            }
            catch (Exception ex)
            {
                SetStatus("Error");
                AppendOut($"\n[!] Error: {ex.Message}\n");
            }
        }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; SetStatus("Ready"); }
        private void SetStatus(string s) => TxtStatus.Text = s;
        private void AppendOut(string s) { TxtOutput.Text += s; TxtOutput.ScrollToEnd(); }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"claude_chat_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }
    }
}
