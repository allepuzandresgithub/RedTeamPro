using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace RedTeamPro.Views
{
    public partial class NotesView : UserControl
    {
        public NotesView()
        {
            InitializeComponent();
            Loaded += (_, _) => TxtNotes.Text = App.Config.NotesContent;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            App.Config.NotesContent = TxtNotes.Text;
            App.Config.Save();
            MainWindow.Instance.SetStatus("Notes saved.");
        }

        private void BtnExportTxt_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Text files (*.txt)|*.txt|Markdown (*.md)|*.md",
                FileName = $"pentest_notes_{DateTime.Now:yyyyMMdd}"
            };
            if (dlg.ShowDialog() == true)
                File.WriteAllText(dlg.FileName, TxtNotes.Text);
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show("Clear all notes?", "Confirm", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
                TxtNotes.Text = "";
        }

        private void BtnTplReport_Click(object sender, RoutedEventArgs e) =>
            InsertTemplate($"""
# PENETRATION TEST REPORT
## Target: {App.Config.Target}
## Date: {DateTime.Now:yyyy-MM-dd}
## Tester:

---
## EXECUTIVE SUMMARY


---
## SCOPE
- Target: {App.Config.Target}
- In scope:
- Out of scope:

---
## FINDINGS

### [CRITICAL] Finding Title
- **Description:**
- **Impact:**
- **Evidence:**
- **Remediation:**

---
## RECOMMENDATIONS


---
## APPENDIX

""");

        private void BtnTplChecklist_Click(object sender, RoutedEventArgs e) =>
            InsertTemplate($"""
# TARGET CHECKLIST — {App.Config.Target}
## Date: {DateTime.Now:yyyy-MM-dd}

### RECONNAISSANCE
- [ ] Nmap Quick Scan
- [ ] Nmap Full Port Scan
- [ ] Nmap Service Detection
- [ ] Whois lookup
- [ ] DNS enumeration
- [ ] Subdomain enumeration

### WEB
- [ ] Gobuster directory scan
- [ ] Nikto scan
- [ ] WhatWeb fingerprint
- [ ] WAF detection
- [ ] Manual review

### SERVICES
- [ ] SMB enumeration
- [ ] SNMP enumeration
- [ ] LDAP enumeration
- [ ] FTP banner/anonymous
- [ ] SSH banner

### EXPLOITATION
- [ ] Searchsploit CVE search
- [ ] Exploit research
- [ ] Initial access

### POST-EXPLOITATION
- [ ] Privilege escalation
- [ ] Lateral movement
- [ ] Data exfiltration

""");

        private void BtnTplFindings_Click(object sender, RoutedEventArgs e) =>
            InsertTemplate($"""
# SERVICE FINDINGS — {App.Config.Target}
## Date: {DateTime.Now:yyyy-MM-dd}

---
### OPEN PORTS


---
### HTTP/HTTPS
- URL:
- Technologies:
- Directories found:
- Vulnerabilities:

---
### SMB
- Shares:
- Users:
- Access:

---
### SSH
- Version:
- Auth methods:

---
### FTP
- Version:
- Anonymous:

---
### OTHER SERVICES


""");

        private void BtnTplCreds_Click(object sender, RoutedEventArgs e) =>
            InsertTemplate($"""
# CREDENTIALS FOUND — {App.Config.Target}
## Date: {DateTime.Now:yyyy-MM-dd HH:mm}

| Service | Username | Password | Hash | Source |
|---------|----------|----------|------|--------|
|         |          |          |      |        |

## NOTES


""");

        private void BtnInsertTarget_Click(object sender, RoutedEventArgs e) =>
            InsertAtCaret($"Target: {App.Config.Target}");

        private void BtnInsertTime_Click(object sender, RoutedEventArgs e) =>
            InsertAtCaret($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]");

        private void InsertTemplate(string text)
        {
            TxtNotes.Text = text;
            TxtNotes.CaretIndex = TxtNotes.Text.Length;
            TxtNotes.Focus();
        }

        private void InsertAtCaret(string text)
        {
            var idx = TxtNotes.CaretIndex;
            TxtNotes.Text = TxtNotes.Text.Insert(idx, text);
            TxtNotes.CaretIndex = idx + text.Length;
            TxtNotes.Focus();
        }
    }
}
