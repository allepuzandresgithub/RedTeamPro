using System;
using System.Threading;
using System.Threading.Tasks;

namespace RedTeamPro.Services
{
    public class ToolsService
    {
        private readonly WslService _wsl;

        public ToolsService(WslService wsl) => _wsl = wsl;

        // ── Interactive runner (stdin piped — for reverse shells) ─────
        public (System.Diagnostics.Process process, Task completed) StartInteractive(
            string command, Action<string> onOutput, CancellationToken ct) =>
            _wsl.StartInteractiveAsync(command, onOutput, ct);

        // ── Generic streaming runner ──────────────────────────────────
        public Task RunAsync(string command, Action<string> onData, CancellationToken ct = default) =>
            _wsl.RunStreamingAsync(command, onData, onData, ct);

        public Task RunAsync(string command, Action<string> onOut, Action<string> onErr, CancellationToken ct = default) =>
            _wsl.RunStreamingAsync(command, onOut, onErr, ct);

        // ══════════════════════════════════════════════════════════════
        //  NMAP
        // ══════════════════════════════════════════════════════════════
        public Task NmapQuick(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap -T4 -F --open {target} 2>&1", cb, ct);

        public Task NmapFull(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap -T4 -p- --open {target} 2>&1", cb, ct);

        public Task NmapServiceVersion(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap -T4 -sV -sC --open {target} 2>&1", cb, ct);

        public Task NmapAggressive(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap -T4 -A --open {target} 2>&1", cb, ct);

        public Task NmapUdpTop(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"sudo nmap -T4 -sU --top-ports 200 {target} 2>&1", cb, ct);

        public Task NmapVuln(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap -T4 --script vuln {target} 2>&1", cb, ct);

        public Task NmapOs(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"sudo nmap -T4 -O {target} 2>&1", cb, ct);

        public Task NmapSmbScripts(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap -T4 --script smb-enum-shares,smb-enum-users,smb-os-discovery -p 445 {target} 2>&1", cb, ct);

        public Task NmapCustom(string target, string flags, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nmap {flags} {target} 2>&1", cb, ct);

        // ══════════════════════════════════════════════════════════════
        //  WEB RECON
        // ══════════════════════════════════════════════════════════════
        public Task GobusterDir(string url, string wordlist, string ext, int threads, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"gobuster dir -u {url} -w {wordlist} -x {ext} -t {threads} --no-error --no-progress 2>&1", cb, ct);

        public Task GobusterDns(string domain, string wordlist, int threads, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"gobuster dns --domain {domain} -w {wordlist} -t {threads} --no-error --no-progress 2>&1", cb, ct);

        public Task GobusterVhost(string url, string wordlist, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"gobuster vhost -u {url} -w {wordlist} --append-domain --no-error --no-progress 2>&1", cb, ct);

        public Task Nikto(string url, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nikto -h {url} 2>&1", cb, ct);

        public Task WhatWeb(string url, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"whatweb -v {url} 2>&1", cb, ct);

        public Task Curl(string url, string method, string headers, string data, bool follow, Action<string> cb, CancellationToken ct = default)
        {
            var cmd = $"curl -v -X {method}";
            if (!string.IsNullOrEmpty(headers))
                foreach (var h in headers.Split('\n'))
                    if (!string.IsNullOrWhiteSpace(h)) cmd += $" -H '{h.Trim()}'";
            if (!string.IsNullOrEmpty(data)) cmd += $" -d '{data}'";
            if (follow) cmd += " -L";
            cmd += $" '{url}' 2>&1";
            return RunAsync(cmd, cb, ct);
        }

        public Task Ffuf(string url, string wordlist, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"ffuf -u {url}/FUZZ -w {wordlist} -mc 200,301,302,403 2>&1", cb, ct);

        public Task WafWoof(string url, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"wafw00f {url} 2>&1", cb, ct);

        // ══════════════════════════════════════════════════════════════
        //  NETWORK RECON
        // ══════════════════════════════════════════════════════════════
        public Task Whois(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"whois {target} 2>&1", cb, ct);

        public Task Dig(string target, string type, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"dig {type} {target} +noall +answer +additional 2>&1", cb, ct);

        public Task DigAll(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"dig ANY {target} 2>&1", cb, ct);

        public Task DigZoneTransfer(string target, string ns, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"dig axfr {target} @{ns} 2>&1", cb, ct);

        public Task Ping(string target, int count, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"ping -c {count} {target} 2>&1", cb, ct);

        public Task Traceroute(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"traceroute {target} 2>&1", cb, ct);

        public Task Nslookup(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nslookup {target} 2>&1", cb, ct);

        public Task TheHarvester(string domain, string sources, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"theHarvester -d {domain} -b {sources} 2>&1", cb, ct);

        public Task Sublist3r(string domain, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"sublist3r -d {domain} 2>&1", cb, ct);

        public Task Arping(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"sudo arp-scan --localnet 2>&1 || arp -a 2>&1", cb, ct);

        // ══════════════════════════════════════════════════════════════
        //  ENUMERATION
        // ══════════════════════════════════════════════════════════════
        public Task Enum4Linux(string target, bool full, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"enum4linux {(full ? "-a" : "")} {target} 2>&1", cb, ct);

        public Task SmbClient(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"smbclient -L //{target}/ -N 2>&1", cb, ct);

        public Task SmbMap(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"smbmap -H {target} 2>&1", cb, ct);

        public Task RpcClient(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"rpcclient -U '' -N {target} -c 'enumdomusers' 2>&1", cb, ct);

        public Task SnmpWalk(string target, string community, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"snmpwalk -v2c -c {community} {target} 2>&1", cb, ct);

        public Task SnmpEnum(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"snmp-check {target} 2>&1", cb, ct);

        public Task LdapSearch(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"ldapsearch -x -H ldap://{target} -b 'dc=,dc=' 2>&1 || ldapsearch -x -H ldap://{target} 2>&1", cb, ct);

        public Task NetcatBanner(string target, string port, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"nc -zv -w 3 {target} {port} 2>&1", cb, ct);

        public Task SshBanner(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"ssh -o ConnectTimeout=5 -o StrictHostKeyChecking=no {target} 2>&1 || true", cb, ct);

        public Task FtpBanner(string target, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"echo 'quit' | nc -w 5 {target} 21 2>&1", cb, ct);

        // ══════════════════════════════════════════════════════════════
        //  EXPLOIT SEARCH
        // ══════════════════════════════════════════════════════════════
        public Task Searchsploit(string query, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"searchsploit {query} 2>&1", cb, ct);

        public Task SearchsploitExact(string query, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"searchsploit --exact {query} 2>&1", cb, ct);

        public Task SearchsploitUpdate(Action<string> cb, CancellationToken ct = default) =>
            RunAsync("searchsploit -u 2>&1", cb, ct);

        // ══════════════════════════════════════════════════════════════
        //  BRUTE FORCE
        // ══════════════════════════════════════════════════════════════
        public Task HydraSSH(string target, string user, string wordlist, int threads, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"hydra -l {user} -P {wordlist} -t {threads} -V ssh://{target} 2>&1", cb, ct);

        public Task HydraFTP(string target, string user, string wordlist, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"hydra -l {user} -P {wordlist} -t 4 -V ftp://{target} 2>&1", cb, ct);

        public Task HydraHTTPForm(string target, string user, string wordlist, string formPath, string failStr, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"hydra -l {user} -P {wordlist} -t 16 -V {target} http-post-form '{formPath}:F={failStr}' 2>&1", cb, ct);

        public Task HydraSmb(string target, string user, string wordlist, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"hydra -l {user} -P {wordlist} -t 4 -V smb://{target} 2>&1", cb, ct);

        public Task HydraRdp(string target, string user, string wordlist, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"hydra -l {user} -P {wordlist} -t 4 -V rdp://{target} 2>&1", cb, ct);

        public Task Medusa(string target, string user, string wordlist, string module, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"medusa -h {target} -u {user} -P {wordlist} -M {module} -t 4 2>&1", cb, ct);

        public Task Crunch(string min, string max, string charset, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"crunch {min} {max} {charset} 2>&1 | head -100", cb, ct);

        // ══════════════════════════════════════════════════════════════
        //  MISC
        // ══════════════════════════════════════════════════════════════
        public Task CheckToolInstalled(string tool, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"which {tool} && echo 'INSTALLED' || echo 'NOT FOUND'", cb, ct);

        public Task InstallTool(string tool, Action<string> cb, CancellationToken ct = default) =>
            RunAsync($"sudo apt-get install -y {tool} 2>&1", cb, ct);

        public Task WslInfo(Action<string> cb, CancellationToken ct = default) =>
            RunAsync("uname -a && whoami && id 2>&1", cb, ct);
    }
}
