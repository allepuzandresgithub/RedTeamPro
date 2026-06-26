# RedTeamPro

<img width="1393" height="897" alt="image" src="https://github.com/user-attachments/assets/6ca0b5c8-60dd-458a-8cd0-11860020739e" />

# RedTeamPro

**RedTeamPro** es una plataforma integral de ciberseguridad ofensiva diseñada para profesionales de red team, pentesters y entusiastas de la seguridad. Unifica en una sola interfaz las herramientas más potentes del ecosistema de pentesting, aprovechando la integración nativa con WSL (Windows Subsystem for Linux) para garantizar compatibilidad y rendimiento en entornos Windows.

**Instalador:** [Descargar](https://drive.google.com/file/d/1-seykrZcmWm1BIFf3Y4MWet7nL_LTm2C/view?usp=drive_link)---

## Características Principales

RedTeamPro incluye módulos cuidadosamente organizados para cubrir todas las fases de una prueba de penetración:

### Reconocimiento y Escaneo
- **Nmap Scanner** – Escaneo de puertos, detección de servicios y SO.
- **Net Recon** – Enumeración de redes y hosts activos.
- **Web Fingerprint** – Identificación de tecnologías web (CMS, frameworks, servidores).
- **Wireshark** – Análisis de tráfico en tiempo real (integración con dumpcap).

### Explotación y Fuzzing
- **Gobuster** – Fuzzing de directorios y subdominios.
- **FFUF** – Fuzzing rápido y flexible.
- **Nikto** – Escaneo de vulnerabilidades en servidores web.
- **Searchsploit** – Búsqueda local de exploits en Exploit-DB.
- **CVE Search** – Búsqueda y consulta de vulnerabilidades conocidas.

### Pruebas de Credenciales y Wi-Fi
- **Brute Force** – Ataques de fuerza bruta a servicios (SSH, FTP, HTTP, etc.).
- **Hashcat** – Craqueo de hashes con soporte para GPU.
- **Wifite2** – Auditoría automatizada de redes Wi-Fi.
- **Reaver** – Ataque WPS para redes WPA/WPA2.
- **Pixiewps** – Explotación de vulnerabilidad Pixie Dust en WPS.

### Post-Explotación y Escalada
- **Privilege Escalation** – Scripts y sugerencias para escalar privilegios en Linux/Windows.
- **Script Runner** – Ejecución de scripts personalizados (Python, Bash, PowerShell).

### Túneles y Proxy
- **Tunnels** – Gestión de túneles SSH, SOCKS y port forwarding.
- **Burp Suite** – Proxy para interceptar y modificar tráfico HTTP/HTTPS.

### Utilidades y Colaboración
- **Curl** – Cliente HTTP desde la interfaz.
- **Notes** – Bloc de notas integrado para registrar hallazgos.
- **Cherrytree** – Organización jerárquica de notas y datos.
- **Netcat** – Cliente/servidor TCP/UDP para depuración y shells.

### Inteligencia Artificial Asistente
- **Ollama** – Integración con modelos locales de IA (ej. Llama 2, Mistral).
- **Claude** – Asistente basado en IA para recomendaciones y automatización de tareas.

---

## Requisitos del Sistema

- **Windows 10/11** con **WSL2** habilitado.
- Distribución Linux en WSL (recomendada: **Kali Linux** o **Ubuntu**).
- **Python 3.8+** (para el backend y script runner).
- **Node.js 16+** (para el frontend, si aplica).

---

## Instalación

### 1. Clonar el repositorio
```bash
git clone https://github.com/tu-usuario/RedTeamPro.git
cd RedTeamPro
