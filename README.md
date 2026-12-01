# RedTeamPro

<img width="1395" height="897" alt="RedTeamPro" src="https://github.com/user-attachments/assets/1e493387-18b9-41c9-a21d-4b4f6e7f4651" />

**RedTeamPro** es una plataforma integral de ciberseguridad ofensiva para red teamers, pentesters y entusiastas de la seguridad. Unifica en una sola interfaz —una aplicación de escritorio de Windows hecha en **WPF / .NET 8**— las herramientas más potentes del ecosistema de pentesting, ejecutándolas de forma nativa a través de **WSL** (Windows Subsystem for Linux).

**📥 Instalador:** [Descargar](https://drive.google.com/file/d/1-seykrZcmWm1BIFf3Y4MWet7nL_LTm2C/view?usp=drive_link)

---

## ✨ Novedades v5.5

- **🎨 Tema "Havoc"** — reskin visual completo con la paleta Dracula del cliente de Havoc C2, seleccionable en caliente (junto al tema *Default* y a los temas de iconos por color). Incluye zoom-out global de la interfaz.
- **🪟 Windows Attacks** — nueva suite estilo [WADComs](https://wadcoms.github.io/) para ataques a Active Directory / Windows: enumeración sin credenciales, AS-REP Roasting, Kerberoasting, movimiento lateral, volcado de credenciales, Pass-the-Hash, Kerberos, poisoning/relay y RDP con `xfreerdp`.
- **🧠 IA Local con memoria** — Ollama ahora recuerda las conversaciones entre reinicios, importa documentos CherryTree **de forma recursiva** (una carpeta → todos los `.ctb`) y ofrece un **mapa de conocimiento** con **búsqueda por puerto / servicio / CVE**.
- **🤖 Claude AI** — usa tu sesión de **Claude Code (CLI)** vía WSL, sin API key: detecta la sesión, te deja iniciarla o instalarla, y chatea con continuidad de conversación.

---

## Características Principales

### General
- **Dashboard** – Estado de WSL, target activo y acciones rápidas.
- **WSL Terminal** – Terminal integrada de tu distro Kali/Linux.

### Reconocimiento y Escaneo
- **Nmap Scanner** – Escaneo de puertos, detección de servicios y SO.
- **Gobuster / FFUF / Feroxbuster** – Fuzzing de directorios, subdominios y rutas (Feroxbuster con `--force-recursion` por defecto).
- **Nikto** – Escaneo de vulnerabilidades en servidores web.
- **Web Fingerprint** – Identificación de tecnologías web (CMS, frameworks, servidores).
- **Net Recon** – Enumeración de redes y hosts activos.
- **DNS Lookup** – Consultas y enumeración DNS.

### Enumeración
- **Enumeration** – enum4linux, smbclient/smbmap, rpcclient, ldapsearch, SNMP…
- **Searchsploit** – Búsqueda local de exploits en Exploit-DB.

### 🪟 Windows Attacks (Active Directory / Windows)
Suite estilo WADComs organizada por *credenciales disponibles → acción*, ejecutada vía Kali WSL:
nmap AD, enum4linux-ng, **NetExec (nxc)**, **impacket** (GetNPUsers, GetUserSPNs, secretsdump/DCSync, psexec/wmiexec/smbexec/dcomexec/atexec, getTGT…), **evil-winrm**, **kerbrute**, **bloodhound-python**, **certipy**, **responder**, **mitm6** y **RDP con xfreerdp** (incluido Pass-the-Hash).

### Ataques
- **SQLMap** – Inyección SQL automatizada.
- **Brute Force** – Fuerza bruta a servicios (SSH, FTP, HTTP, SMB, RDP…).
- **Hashcat** – Craqueo de hashes con soporte para GPU.
- **Wifite2 / Reaver / Pixiewps** – Auditoría Wi-Fi (WPA/WPA2, WPS, Pixie Dust).

### Post-Explotación y Escalada
- **Privilege Escalation** – Scripts y sugerencias para escalar privilegios en Linux/Windows.
- **CVE Search** – Búsqueda y consulta de vulnerabilidades conocidas.
- **Script Runner** – Ejecución de scripts personalizados (Python, Bash, PowerShell).

### Red, Netcat y Túneles
- **Netcat** – Cliente/servidor TCP/UDP para depuración y shells (listener en la barra de estado).
- **Tunnels** – Túneles SSH, SOCKS y port forwarding.
- **Burp Suite** – Lanzador del proxy para interceptar tráfico HTTP/HTTPS.
- **Curl** – Cliente HTTP desde la interfaz.
- **Wireshark** – Análisis de tráfico (integración con dumpcap).

### Inteligencia y Workspace
- **IA Local (Ollama)** – Modelos locales (Llama, Mistral, etc.) con **memoria persistente**, **Knowledge Base** importada de CherryTree (recursivo), **mapa de conocimiento** y **búsqueda por puerto/servicio/CVE**.
- **Claude AI** – Asistente vía **Claude Code (CLI)** usando tu sesión (sin API key).
- **CherryTree** – Lectura e importación de árboles de notas `.ctb`.
- **Notes** – Bloc de notas integrado para registrar hallazgos.
- **Settings** – Configuración de WSL, wordlists, `/etc/hosts`, tema de iconos y estilo visual.

---

## Requisitos del Sistema

- **Windows 10 / 11** con **WSL2** habilitado.
- Una distribución Linux en WSL (recomendada: **Kali Linux**; también Ubuntu/Debian/Parrot).
- Las herramientas de pentesting instaladas en tu WSL (nmap, impacket, netexec, hashcat, hydra, sqlmap, `sqlite3`, `freerdp2-x11`, etc.). Muchas se pueden instalar desde la propia app (**Settings** y **Windows Attacks → ⚙ Setup**).
- Para **ejecutar la app**: nada más — el instalador es autocontenido e incluye el runtime de **.NET 8**.
- Para **compilar desde el código**: **.NET 8 SDK** + **Visual Studio 2022** (carga de trabajo *"Desarrollo de escritorio de .NET"*).
- Opcional: **Node.js 18+** solo si instalas Claude Code vía `npm`.

---

## Instalación

### Opción A — Instalador (recomendado)
Descarga y ejecuta el instalador: **[Descargar](https://drive.google.com/file/d/1-seykrZcmWm1BIFf3Y4MWet7nL_LTm2C/view?usp=drive_link)**

### Opción B — Compilar desde el código
```bash
git clone https://github.com/allepuzandresgithub/RedTeamPro.git
cd RedTeamPro
```

1. Abre `RedTeamPro.sln` en **Visual Studio 2022** y pulsa **F5**, o bien compila por consola:
   ```bash
   dotnet build RedTeamPro/RedTeamPro.csproj -c Release
   ```
2. Para generar un ejecutable autocontenido (single-file):
   ```bash
   dotnet publish RedTeamPro/RedTeamPro.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
   ```

> El instalador de Windows se genera con **Inno Setup** a partir de `RedTeamPro_Setup.iss`.

---

## ⚠️ Aviso legal

RedTeamPro es una herramienta para **pruebas de seguridad autorizadas, competiciones CTF y aprendizaje**. Úsala únicamente sobre sistemas de tu propiedad o para los que tengas **permiso explícito por escrito**. El uso indebido es responsabilidad exclusiva del usuario.
