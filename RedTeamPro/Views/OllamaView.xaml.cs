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
    public partial class OllamaView : UserControl
    {
        private CancellationTokenSource? _cts;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(10) };

        public OllamaView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                TxtUrl.Text = App.Config.OllamaUrl;
                TxtModel.Text = App.Config.OllamaModel;
                TxtKbCount.Text = $"KB: {KnowledgeBase.Count()} machines";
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

        private async void BtnListModels_Click(object sender, RoutedEventArgs e)
        {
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

            var kb = KnowledgeBase.BuildContext();
            var prompt = $@"Eres un asistente de pentesting experto. Tienes acceso a reportes de máquinas anteriores.

Target actual: {App.Config.Target}

Knowledge Base:
{kb}

Consulta del usuario:
{userPrompt}

Responde en español, sé conciso y práctico.";

            await QueryOllama(prompt, "Procesando consulta...");
        }

        private async Task QueryOllama(string prompt, string statusMsg)
        {
            _cts?.Cancel();
            _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus(statusMsg);

            SaveConfig();

            try
            {
                var body = new JObject
                {
                    ["model"] = Model,
                    ["prompt"] = prompt,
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
                        var obj = JObject.Parse(line);
                        var token = obj["response"]?.ToString() ?? "";
                        if (!string.IsNullOrEmpty(token))
                            Dispatcher.BeginInvoke(() => AppendOut(token));
                        if (obj["done"]?.ToObject<bool>() == true) break;
                    }
                    catch { }
                }

                Dispatcher.BeginInvoke(() => SetStatus("Done"));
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
