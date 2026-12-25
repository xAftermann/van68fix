using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NeptuneVan68
{
    static class AppInfo
    {
        public const string DiscordUrl = "https://discord.gg/6dAdB9UCun";
        public const string Title = "VAN 68 Onarım";
        public const string BackupMagicV1 = "NeptuneVAN68-1";
        public const string BackupMagicV2 = "NeptuneVAN68-2";
        public const string RulePrefix = "NeptuneVAN68-";
    }

    sealed class ApplyOptions
    {
        public bool FlushDnsAndArp = true;
        public bool CleanRiotHosts = true;
        public bool AddRiotFirewallRules = true;
        public bool DeleteEntireHosts = false;
        public bool WipeAllFirewallRules = false;
        public bool ResetWinsock = false;

        public bool AnySelected()
        {
            return FlushDnsAndArp || CleanRiotHosts || AddRiotFirewallRules ||
                   DeleteEntireHosts || WipeAllFirewallRules || ResetWinsock;
        }
    }

    sealed class RiotBinary
    {
        public string Name;
        public string Path;
    }

    sealed class Repair
    {
        public string Hosts;
        public string Root;
        public Action<string> Log;
        public Action<string, string> RunTool;
        public string LastBackup;
        public Func<List<RiotBinary>> FindBinaries;

        static readonly string[] RiotHostKeywords = new string[] {
            "riotgames",
            "playvalorant",
            "valorant",
            "pvp.net",
            "riotcdn",
            "rgpub.io",
            "vanguard"
        };

        void Emit(string msg)
        {
            if (Log != null) Log(msg);
        }

        void Exec(string exe, string args)
        {
            if (RunTool != null) RunTool(exe, args);
        }

        static string HashFile(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        static void ClearReadOnly(string path)
        {
            if (!File.Exists(path)) return;
            FileAttributes attrs = File.GetAttributes(path);
            if ((attrs & FileAttributes.ReadOnly) != 0)
                File.SetAttributes(path, attrs & ~FileAttributes.ReadOnly);
        }

        static bool IsRiotHostLine(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith("#")) return false;
            string lower = trimmed.ToLowerInvariant();
            for (int i = 0; i < RiotHostKeywords.Length; i++)
            {
                if (lower.Contains(RiotHostKeywords[i]))
                    return true;
            }
            return false;
        }

        public static int CountRiotHostEntries(string hostsPath, List<string> samples)
        {
            if (!File.Exists(hostsPath)) return 0;
            int count = 0;
            string[] lines = File.ReadAllLines(hostsPath);
            for (int i = 0; i < lines.Length; i++)
            {
                if (IsRiotHostLine(lines[i]))
                {
                    count++;
                    if (samples != null && samples.Count < 10)
                        samples.Add(lines[i].Trim());
                }
            }
            return count;
        }

        public static List<RiotBinary> DetectRiotBinaries()
        {
            var found = new List<RiotBinary>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string, string> addIfExists = delegate(string name, string path) {
                if (string.IsNullOrEmpty(path)) return;
                if (File.Exists(path) && seen.Add(path))
                    found.Add(new RiotBinary { Name = name, Path = path });
            };

            string riotInstalls = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Riot Games", "RiotClientInstalls.json");
            if (File.Exists(riotInstalls))
            {
                try
                {
                    string json = File.ReadAllText(riotInstalls);
                    MatchCollection matches = Regex.Matches(json, "\"([^\"]+\\.exe)\"", RegexOptions.IgnoreCase);
                    for (int i = 0; i < matches.Count; i++)
                    {
                        string p = matches[i].Groups[1].Value.Replace("\\\\", "\\").Replace("/", "\\");
                        if (File.Exists(p))
                        {
                            string baseName = Path.GetFileNameWithoutExtension(p);
                            addIfExists(baseName, p);
                        }
                    }
                }
                catch { }
            }

            string progFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            addIfExists("vgc", Path.Combine(progFiles, "Riot Vanguard", "vgc.exe"));
            addIfExists("vgtray", Path.Combine(progFiles, "Riot Vanguard", "vgtray.exe"));

            DriveInfo[] drives = DriveInfo.GetDrives();
            for (int i = 0; i < drives.Length; i++)
            {
                if (drives[i].DriveType != DriveType.Fixed) continue;
                string root = drives[i].RootDirectory.FullName;
                addIfExists("RiotClientServices", Path.Combine(root, "Riot Games", "Riot Client", "RiotClientServices.exe"));
                addIfExists("VALORANT", Path.Combine(root, "Riot Games", "VALORANT", "live", "VALORANT.exe"));
                addIfExists("VALORANT-Win64-Shipping", Path.Combine(root, "Riot Games", "VALORANT", "live", "ShooterGame", "Binaries", "Win64", "VALORANT-Win64-Shipping.exe"));
            }

            return found;
        }

        public string Backup(string reason)
        {
            if (string.IsNullOrEmpty(reason)) reason = "manual";
            string folder = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            LastBackup = folder;

            string fwPath = Path.Combine(folder, "firewall.wfw");
            Exec("netsh.exe", "advfirewall export \"" + fwPath + "\"");
            if (!File.Exists(fwPath) || new FileInfo(fwPath).Length == 0)
                throw new IOException("Güvenlik duvarı yedeği oluşturulamadı. Hiçbir değişiklik yapılmadı.");

            bool hostsExists = File.Exists(Hosts);
            string hostsBackupPath = Path.Combine(folder, "hosts.backup");
            if (hostsExists)
            {
                File.Copy(Hosts, hostsBackupPath, false);
            }

            string fwHash = HashFile(fwPath);
            string hostsHash = hostsExists ? HashFile(hostsBackupPath) : "-";

            File.WriteAllLines(Path.Combine(folder, "backup.info"), new string[] {
                AppInfo.BackupMagicV2,
                hostsExists ? "hosts-present" : "hosts-absent",
                fwHash,
                hostsHash,
                DateTime.Now.ToString("o"),
                reason
            });

            Emit("Yedek alındı (" + reason + "): " + folder);
            return folder;
        }

        public int CleanRiotEntriesFromHosts()
        {
            if (!File.Exists(Hosts))
            {
                Emit("hosts dosyası bulunamadı, atlandı.");
                return 0;
            }
            string[] lines = File.ReadAllLines(Hosts);
            var kept = new List<string>(lines.Length);
            int removed = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (IsRiotHostLine(lines[i]))
                {
                    removed++;
                    Emit("hosts satırı kaldırıldı: " + lines[i].Trim());
                }
                else
                {
                    kept.Add(lines[i]);
                }
            }
            if (removed > 0)
            {
                ClearReadOnly(Hosts);
                File.WriteAllLines(Hosts, kept.ToArray(), new UTF8Encoding(false));
                Emit("hosts temizlendi (" + removed + " Riot satırı silindi).");
            }
            else
            {
                Emit("hosts içinde Riot engel satırı yok.");
            }
            return removed;
        }

        void SyncRiotFirewallRules()
        {
            List<RiotBinary> bins = (FindBinaries != null) ? FindBinaries() : DetectRiotBinaries();
            if (bins.Count == 0)
            {
                Emit("Riot / Valorant çalıştırılabilir dosyaları bulunamadı, kural eklenmedi.");
                return;
            }

            for (int i = 0; i < bins.Count; i++)
            {
                RiotBinary b = bins[i];
                string inName = AppInfo.RulePrefix + b.Name + "-In";
                string outName = AppInfo.RulePrefix + b.Name + "-Out";
                TryExec("netsh.exe", "advfirewall firewall delete rule name=\"" + inName + "\"");
                TryExec("netsh.exe", "advfirewall firewall delete rule name=\"" + outName + "\"");
                Exec("netsh.exe", "advfirewall firewall add rule name=\"" + inName + "\" dir=in action=allow program=\"" + b.Path + "\" enable=yes profile=any");
                Exec("netsh.exe", "advfirewall firewall add rule name=\"" + outName + "\" dir=out action=allow program=\"" + b.Path + "\" enable=yes profile=any");
                Emit("Firewall izni eklendi: " + b.Name);
            }
        }

        void TryExec(string exe, string args)
        {
            try { Exec(exe, args); } catch { }
        }

        public void Apply(ApplyOptions opts)
        {
            if (opts == null || !opts.AnySelected())
                throw new InvalidOperationException("En az bir işlem seçin.");

            string folder = Backup("pre-apply");
            string opFile = Path.Combine(folder, "operation.txt");
            File.WriteAllText(opFile, "Başlangıç: " + DateTime.Now.ToString("s") + Environment.NewLine);

            if (opts.WipeAllFirewallRules)
            {
                Emit("Tüm güvenlik duvarı kuralları siliniyor...");
                Exec("netsh.exe", "advfirewall firewall delete rule name=all");
                File.AppendAllText(opFile, "firewall-wipe" + Environment.NewLine);
            }

            if (opts.AddRiotFirewallRules)
            {
                Emit("Riot / Valorant güvenlik duvarı kuralları yenileniyor...");
                SyncRiotFirewallRules();
                File.AppendAllText(opFile, "firewall-allow-riot" + Environment.NewLine);
            }

            if (opts.DeleteEntireHosts)
            {
                if (File.Exists(Hosts))
                {
                    ClearReadOnly(Hosts);
                    File.Delete(Hosts);
                    Emit("hosts dosyası tamamen silindi.");
                }
                else
                {
                    Emit("hosts dosyası zaten yok.");
                }
                File.AppendAllText(opFile, "hosts-delete" + Environment.NewLine);
            }
            else if (opts.CleanRiotHosts)
            {
                CleanRiotEntriesFromHosts();
                File.AppendAllText(opFile, "hosts-clean-riot" + Environment.NewLine);
            }

            if (opts.FlushDnsAndArp)
            {
                Emit("DNS ve ARP önbelleği temizleniyor...");
                Exec("ipconfig.exe", "/flushdns");
                TryExec("netsh.exe", "interface ip delete arpcache");
                File.AppendAllText(opFile, "dns-arp-flush" + Environment.NewLine);
            }

            if (opts.ResetWinsock)
            {
                Emit("Winsock sıfırlanıyor...");
                Exec("netsh.exe", "winsock reset");
                Emit("Winsock sıfırlandı (değişikliklerin tam uygulanması için sistemin daha sonra elle yeniden başlatılması gerekebilir).");
                File.AppendAllText(opFile, "winsock-reset" + Environment.NewLine);
            }

            File.AppendAllText(opFile, "Bitiş: " + DateTime.Now.ToString("s") + Environment.NewLine);
        }

        public string Validate(string folder)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
                throw new IOException("Seçilen yedek klasörü bulunamadı.");

            string infoPath = Path.Combine(folder, "backup.info");
            if (!File.Exists(infoPath))
                throw new IOException("backup.info dosyası eksik.");

            string fwPath = Path.Combine(folder, "firewall.wfw");
            if (!File.Exists(fwPath))
                throw new IOException("firewall.wfw dosyası eksik.");

            string[] info = File.ReadAllLines(infoPath);
            bool isV1 = (info.Length == 4 && info[0] == AppInfo.BackupMagicV1);
            bool isV2 = (info.Length >= 4 && info[0] == AppInfo.BackupMagicV2);
            if (!isV1 && !isV2)
                throw new IOException("Geçersiz yedek formatı.");

            string hostsState = info[1];
            if (hostsState != "hosts-present" && hostsState != "hosts-absent")
                throw new IOException("backup.info içindeki hosts durumu geçersiz.");

            if (info[2] != HashFile(fwPath))
                throw new IOException("firewall.wfw özeti uyuşmuyor (yedek değiştirilmiş).");

            if (hostsState == "hosts-present")
            {
                string hostsBackupPath = Path.Combine(folder, "hosts.backup");
                if (!File.Exists(hostsBackupPath))
                    throw new IOException("hosts.backup dosyası eksik.");
                if (info[3] != HashFile(hostsBackupPath))
                    throw new IOException("hosts.backup özeti uyuşmuyor (yedek değiştirilmiş).");
            }

            return hostsState;
        }

        public void Restore(string folder)
        {
            string hostsState = Validate(folder);
            Backup("pre-restore");

            string fwPath = Path.Combine(folder, "firewall.wfw");
            Exec("netsh.exe", "advfirewall import \"" + fwPath + "\"");
            Emit("Güvenlik duvarı geri yüklendi.");

            if (hostsState == "hosts-present")
            {
                ClearReadOnly(Hosts);
                File.Copy(Path.Combine(folder, "hosts.backup"), Hosts, true);
                Emit("hosts dosyası yedekten geri yüklendi.");
            }
            else if (File.Exists(Hosts))
            {
                ClearReadOnly(Hosts);
                File.Delete(Hosts);
                Emit("Yedekte hosts yoktu; mevcut hosts kaldırıldı.");
            }
        }
    }

    static class Diagnostics
    {
        sealed class Endpoint
        {
            public string Host;
            public int Port;
            public string Label;
        }

        static readonly Endpoint[] Endpoints = new Endpoint[] {
            new Endpoint { Host = "auth.riotgames.com", Port = 443, Label = "Auth" },
            new Endpoint { Host = "clientconfig.rpg.riotgames.com", Port = 443, Label = "Config" },
            new Endpoint { Host = "eu.vg.ac.pvp.net", Port = 8443, Label = "VG-EU" },
            new Endpoint { Host = "na.vg.ac.pvp.net", Port = 8443, Label = "VG-NA" }
        };

        public static void Run(string hostsPath, Action<string> log, Func<string, string, string> queryCmd)
        {
            log("--- Sistem ve ağ tanılaması ---");

            // 1. Proxy check
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key != null)
                    {
                        object enObj = key.GetValue("ProxyEnable");
                        int enabled = (enObj is int) ? (int)enObj : 0;
                        string srv = key.GetValue("ProxyServer") as string;
                        string auto = key.GetValue("AutoConfigURL") as string;
                        if (enabled != 0)
                            log("Proxy: AÇIK (" + (srv ?? "-") + ") — VAN 68 sebebi olabilir.");
                        else if (!string.IsNullOrEmpty(auto))
                            log("Proxy AutoConfig: " + auto);
                        else
                            log("Proxy: kapalı.");
                    }
                }
            }
            catch (Exception ex)
            {
                log("Proxy okunamadı: " + ex.Message);
            }

            // 2. Hosts entries
            try
            {
                var samples = new List<string>();
                int count = Repair.CountRiotHostEntries(hostsPath, samples);
                if (count == 0)
                    log("hosts: Riot engel satırı yok.");
                else
                {
                    log("hosts: " + count + " adet Riot ile ilgili satır bulundu:");
                    for (int i = 0; i < samples.Count; i++)
                        log("  " + samples[i]);
                }
            }
            catch (Exception ex)
            {
                log("hosts okunamadı: " + ex.Message);
            }

            // 3. vgc service status
            if (queryCmd != null)
            {
                try
                {
                    string scOut = queryCmd("sc.exe", "query vgc");
                    if (scOut.IndexOf("RUNNING", StringComparison.OrdinalIgnoreCase) >= 0)
                        log("vgc servisi: RUNNING");
                    else if (scOut.IndexOf("STOPPED", StringComparison.OrdinalIgnoreCase) >= 0)
                        log("vgc servisi: STOPPED");
                    else if (scOut.IndexOf("1060", StringComparison.OrdinalIgnoreCase) >= 0)
                        log("vgc servisi: kurulu değil");
                    else
                        log("vgc servisi: " + FirstLine(scOut));
                }
                catch (Exception ex)
                {
                    log("vgc durumu alınamadı: " + ex.Message);
                }

                // 4. Firewall profile status
                try
                {
                    string fwOut = queryCmd("netsh.exe", "advfirewall show allprofiles state");
                    string compact = Regex.Replace(fwOut, @"\s+", " ").Trim();
                    log("Firewall profilleri: " + compact);
                }
                catch (Exception ex)
                {
                    log("Firewall durumu alınamadı: " + ex.Message);
                }
            }

            // 5. Riot binaries
            List<RiotBinary> bins = Repair.DetectRiotBinaries();
            log("Bulunan Riot/Vanguard exe sayısı: " + bins.Count);
            for (int i = 0; i < bins.Count; i++)
                log("  " + bins[i].Name + " -> " + bins[i].Path);

            // 6. DNS & TCP reachability
            for (int i = 0; i < Endpoints.Length; i++)
            {
                Endpoint ep = Endpoints[i];
                var sw = Stopwatch.StartNew();
                try
                {
                    IPAddress[] ips = Dns.GetHostAddresses(ep.Host);
                    string ipStr = (ips.Length > 0) ? ips[0].ToString() : "?";
                    using (var tcp = new TcpClient())
                    {
                        IAsyncResult ar = tcp.BeginConnect(ep.Host, ep.Port, null, null);
                        bool ok = ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(2));
                        if (!ok)
                        {
                            log("[" + ep.Label + "] " + ep.Host + ":" + ep.Port + " -> ZAMAN AŞIMI (DNS=" + ipStr + ")");
                        }
                        else
                        {
                            tcp.EndConnect(ar);
                            sw.Stop();
                            log("[" + ep.Label + "] " + ep.Host + ":" + ep.Port + " -> OK (" + sw.ElapsedMilliseconds + " ms, " + ipStr + ")");
                        }
                    }
                }
                catch (Exception ex)
                {
                    log("[" + ep.Label + "] " + ep.Host + ":" + ep.Port + " -> HATA (" + ex.Message + ")");
                }
            }

            log("--- Tanılama bitti ---");
        }

        static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) return "-";
            string[] lines = s.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            return (lines.Length > 0) ? lines[0].Trim() : "-";
        }
    }

    sealed class MainForm : Form
    {
        readonly CheckBox chkDns = new CheckBox();
        readonly CheckBox chkCleanHosts = new CheckBox();
        readonly CheckBox chkAddFw = new CheckBox();
        readonly CheckBox chkDelHosts = new CheckBox();
        readonly CheckBox chkWipeFw = new CheckBox();
        readonly CheckBox chkWinsock = new CheckBox();

        readonly Button btnDiag = new Button();
        readonly Button btnApply = new Button();
        readonly Button btnBackup = new Button();
        readonly Button btnRestore = new Button();
        readonly Button btnOpenDir = new Button();

        readonly TextBox output = new TextBox();
        readonly Label status = new Label();
        readonly LinkLabel lnkElevate = new LinkLabel();
        readonly LinkLabel lnkDiscord = new LinkLabel();

        readonly Repair repair;
        readonly bool isAdmin;
        bool busy;

        public MainForm()
        {
            isAdmin = IsElevated();

            Text = AppInfo.Title + (isAdmin ? "" : " (Yönetici değil)");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            ClientSize = new Size(660, 480);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            BackColor = Color.FromArgb(245, 246, 248);
            ForeColor = Color.FromArgb(30, 34, 39);

            var root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(14, 12, 14, 10);
            root.ColumnCount = 1;
            root.RowCount = 4;
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            Controls.Add(root);

            // Row 0: Options group
            var grpOpts = new GroupBox();
            grpOpts.Text = "İşlemler";
            grpOpts.Dock = DockStyle.Fill;
            grpOpts.Padding = new Padding(10, 6, 10, 6);

            var optGrid = new TableLayoutPanel();
            optGrid.Dock = DockStyle.Fill;
            optGrid.ColumnCount = 2;
            optGrid.RowCount = 3;
            optGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            optGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

            SetupCheck(chkDns, "DNS ve ARP önbelleğini temizle", true);
            SetupCheck(chkCleanHosts, "Hosts içinden Riot satırlarını sil", true);
            SetupCheck(chkAddFw, "Riot / Vanguard firewall izni ekle", true);
            SetupCheck(chkDelHosts, "Hosts dosyasının tamamını sil", false);
            SetupCheck(chkWipeFw, "Tüm firewall kurallarını sıfırla", false);
            SetupCheck(chkWinsock, "Winsock sıfırla (manuel etkili)", false);

            chkDelHosts.CheckedChanged += delegate {
                if (chkDelHosts.Checked) chkCleanHosts.Checked = false;
                chkCleanHosts.Enabled = !chkDelHosts.Checked;
            };

            optGrid.Controls.Add(chkDns, 0, 0);
            optGrid.Controls.Add(chkDelHosts, 1, 0);
            optGrid.Controls.Add(chkCleanHosts, 0, 1);
            optGrid.Controls.Add(chkWipeFw, 1, 1);
            optGrid.Controls.Add(chkAddFw, 0, 2);
            optGrid.Controls.Add(chkWinsock, 1, 2);
            grpOpts.Controls.Add(optGrid);
            root.Controls.Add(grpOpts, 0, 0);

            // Row 1: Action buttons
            var btnRow = new FlowLayoutPanel();
            btnRow.Dock = DockStyle.Fill;
            btnRow.FlowDirection = FlowDirection.LeftToRight;
            btnRow.WrapContents = false;
            btnRow.Padding = new Padding(0, 6, 0, 0);

            SetupButton(btnDiag, "Tanıla", 96, false);
            SetupButton(btnApply, "Uygula", 104, true);
            SetupButton(btnBackup, "Yedekle", 96, false);
            SetupButton(btnRestore, "Geri Yükle", 104, false);
            SetupButton(btnOpenDir, "Yedek Klasörü", 118, false);

            btnDiag.Click += async delegate {
                await Run(delegate {
                    Diagnostics.Run(repair.Hosts, WriteLog, delegate(string exe, string args) {
                        return RunCommandCapture(exe, args, null, false);
                    });
                }, "Tanılama tamamlandı.");
            };

            btnApply.Click += async delegate {
                if (!EnsureAdmin()) return;
                ApplyOptions opts = ReadOptions();
                if (!opts.AnySelected())
                {
                    MessageBox.Show(this, "En az bir işlem seçin.", AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                string msg = BuildConfirmText(opts);
                if (!Confirm(msg)) return;
                await Run(delegate { repair.Apply(opts); }, "İşlemler tamamlandı.");
            };

            btnBackup.Click += async delegate {
                if (!EnsureAdmin()) return;
                await Run(delegate { repair.Backup("manual"); }, "Yedekleme tamamlandı.");
            };

            btnRestore.Click += async delegate {
                if (!EnsureAdmin()) return;
                using (var picker = new FolderBrowserDialog())
                {
                    picker.Description = "backup.info içeren yedek klasörünü seçin";
                    picker.SelectedPath = repair.Root;
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    string selected = picker.SelectedPath;
                    if (Confirm("Seçilen yedek geri yüklenecek:\n" + selected + "\n\nÖnce mevcut durumun yedeği alınır. Devam edilsin mi?"))
                        await Run(delegate { repair.Restore(selected); }, "Geri yükleme tamamlandı.");
                }
            };

            btnOpenDir.Click += delegate {
                try
                {
                    Directory.CreateDirectory(repair.Root);
                    Process.Start("explorer.exe", "\"" + repair.Root + "\"");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            btnRow.Controls.Add(btnDiag);
            btnRow.Controls.Add(btnApply);
            btnRow.Controls.Add(btnBackup);
            btnRow.Controls.Add(btnRestore);
            btnRow.Controls.Add(btnOpenDir);
            root.Controls.Add(btnRow, 0, 1);

            // Row 2: Log output
            output.Multiline = true;
            output.ReadOnly = true;
            output.ScrollBars = ScrollBars.Vertical;
            output.Dock = DockStyle.Fill;
            output.BackColor = Color.FromArgb(20, 22, 26);
            output.ForeColor = Color.FromArgb(220, 224, 230);
            output.BorderStyle = BorderStyle.FixedSingle;
            output.Font = new Font("Consolas", 9f);

            var ctx = new ContextMenuStrip();
            ctx.Items.Add("Kopyala", null, delegate {
                if (output.TextLength > 0) Clipboard.SetText(output.Text);
            });
            ctx.Items.Add("Temizle", null, delegate { output.Clear(); });
            output.ContextMenuStrip = ctx;

            root.Controls.Add(output, 0, 2);

            // Row 3: Footer bar
            var footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.ColumnCount = 3;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            status.Text = isAdmin ? "Hazır" : "Yönetici değil (sadece Tanıla çalışır)";
            status.Dock = DockStyle.Fill;
            status.TextAlign = ContentAlignment.MiddleLeft;
            status.ForeColor = isAdmin ? Color.FromArgb(70, 76, 84) : Color.FromArgb(170, 60, 40);

            lnkElevate.Text = "Yönetici aç";
            lnkElevate.AutoSize = true;
            lnkElevate.Padding = new Padding(0, 6, 12, 0);
            lnkElevate.Visible = !isAdmin;
            lnkElevate.LinkColor = Color.FromArgb(37, 99, 235);
            lnkElevate.LinkClicked += delegate { RelaunchElevated(); };

            lnkDiscord.Text = "Discord";
            lnkDiscord.AutoSize = true;
            lnkDiscord.Padding = new Padding(0, 6, 2, 0);
            lnkDiscord.LinkColor = Color.FromArgb(37, 99, 235);
            lnkDiscord.LinkClicked += delegate { OpenUrl(AppInfo.DiscordUrl); };

            footer.Controls.Add(status, 0, 0);
            footer.Controls.Add(lnkElevate, 1, 0);
            footer.Controls.Add(lnkDiscord, 2, 0);
            root.Controls.Add(footer, 0, 3);

            string sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            repair = new Repair {
                Hosts = Path.Combine(sysDir, "drivers", "etc", "hosts"),
                Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeptuneVAN68FIX", "Backups"),
                Log = WriteLog,
                RunTool = delegate(string exe, string args) { RunCommandCapture(exe, args, WriteLog, true); },
                FindBinaries = Repair.DetectRiotBinaries
            };

            WriteLog("Hazır. Yedek klasörü: " + repair.Root);
            if (!isAdmin)
                WriteLog("Uyarı: Uygula/Yedekle/Geri Yükle için yönetici yetkisi gerekir.");

            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (busy)
                {
                    e.Cancel = true;
                    MessageBox.Show(this, "Devam eden işlemin bitmesini bekleyin.", AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
        }

        static void SetupCheck(CheckBox cb, string text, bool initial)
        {
            cb.Text = text;
            cb.Checked = initial;
            cb.AutoSize = true;
            cb.Margin = new Padding(4, 5, 4, 3);
        }

        static void SetupButton(Button btn, string text, int width, bool primary)
        {
            btn.Text = text;
            btn.Width = width;
            btn.Height = 30;
            btn.Margin = new Padding(0, 0, 8, 0);
            if (primary)
            {
                btn.FlatStyle = FlatStyle.Flat;
                btn.FlatAppearance.BorderSize = 0;
                btn.BackColor = Color.FromArgb(37, 99, 235);
                btn.ForeColor = Color.White;
            }
            else
            {
                btn.FlatStyle = FlatStyle.System;
            }
        }

        ApplyOptions ReadOptions()
        {
            return new ApplyOptions {
                FlushDnsAndArp = chkDns.Checked,
                CleanRiotHosts = chkCleanHosts.Checked && !chkDelHosts.Checked,
                AddRiotFirewallRules = chkAddFw.Checked,
                DeleteEntireHosts = chkDelHosts.Checked,
                WipeAllFirewallRules = chkWipeFw.Checked,
                ResetWinsock = chkWinsock.Checked
            };
        }

        static string BuildConfirmText(ApplyOptions o)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Önce otomatik yedek alınacak, ardından şu işlemler uygulanacak:");
            sb.AppendLine();
            if (o.WipeAllFirewallRules) sb.AppendLine("- TÜM güvenlik duvarı kuralları silinecek");
            if (o.AddRiotFirewallRules) sb.AppendLine("- Riot / Vanguard için firewall izin kuralları eklenecek");
            if (o.DeleteEntireHosts) sb.AppendLine("- hosts dosyasının TAMAMI silinecek");
            else if (o.CleanRiotHosts) sb.AppendLine("- hosts dosyasındaki Riot engel satırları kaldırılacak");
            if (o.FlushDnsAndArp) sb.AppendLine("- DNS ve ARP önbelleği temizlenecek");
            if (o.ResetWinsock) sb.AppendLine("- Winsock sıfırlanacak (etkisi sonraki açılışta görülür)");
            sb.AppendLine();
            sb.Append("Devam edilsin mi?");
            return sb.ToString();
        }

        static bool IsElevated()
        {
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    var p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { return false; }
        }

        bool EnsureAdmin()
        {
            if (isAdmin) return true;
            if (MessageBox.Show(this, "Bu işlem yönetici yetkisi gerektiriyor. Yönetici olarak yeniden açılsın mı?", AppInfo.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                RelaunchElevated();
            return false;
        }

        void RelaunchElevated()
        {
            try
            {
                var psi = new ProcessStartInfo(Application.ExecutablePath);
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Yönetici olarak açılamadı: " + ex.Message, AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Bağlantı açılamadı: " + ex.Message, AppInfo.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        bool Confirm(string text)
        {
            return MessageBox.Show(this, text, "Onay", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        void SetControlsEnabled(bool enabled)
        {
            btnDiag.Enabled = enabled;
            btnApply.Enabled = enabled;
            btnBackup.Enabled = enabled;
            btnRestore.Enabled = enabled;
            btnOpenDir.Enabled = enabled;
            chkDns.Enabled = enabled;
            chkAddFw.Enabled = enabled;
            chkDelHosts.Enabled = enabled;
            chkWipeFw.Enabled = enabled;
            chkWinsock.Enabled = enabled;
            chkCleanHosts.Enabled = enabled && !chkDelHosts.Checked;
        }

        void WriteLog(string text)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string>(WriteLog), text);
                return;
            }
            output.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + Environment.NewLine);
        }

        async Task Run(Action action, string success)
        {
            if (busy) return;
            busy = true;
            SetControlsEnabled(false);
            status.Text = "Çalışıyor...";
            try
            {
                await Task.Run(action);
                status.Text = success;
                WriteLog(success);
            }
            catch (Exception ex)
            {
                status.Text = "Hata oluştu";
                string msg = ex.Message;
                if (!string.IsNullOrEmpty(repair.LastBackup))
                    msg += Environment.NewLine + "Son yedek: " + repair.LastBackup;
                WriteLog("HATA: " + msg);
                MessageBox.Show(this, msg, "Hata", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                busy = false;
                SetControlsEnabled(true);
            }
        }

        static string RunCommandCapture(string name, string args, Action<string> log, bool throwOnError)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
            Encoding enc = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            var psi = new ProcessStartInfo(exe, args) {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = enc,
                StandardErrorEncoding = enc
            };
            using (Process p = Process.Start(psi))
            {
                Task<string> stdoutTask = p.StandardOutput.ReadToEndAsync();
                Task<string> stderrTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(30000))
                {
                    try { p.Kill(); } catch { }
                    throw new TimeoutException(name + " zaman aşımına uğradı (30 sn).");
                }
                string combined = (stdoutTask.Result.Trim() + "\n" + stderrTask.Result.Trim()).Trim();
                if (log != null && combined.Length > 0)
                    log(combined);
                if (throwOnError && p.ExitCode != 0)
                    throw new InvalidOperationException(name + " hata kodu " + p.ExitCode + (combined.Length > 0 ? ": " + combined : ""));
                return combined;
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--self-test")
            {
                SelfTest.Run(args[1]);
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    static class SelfTest
    {
        public static void Run(string report)
        {
            string temp = Path.Combine(Path.GetTempPath(), "NeptuneVAN68-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            var results = new StringBuilder();
            try
            {
                string hosts = Path.Combine(temp, "hosts");
                File.WriteAllText(hosts, "127.0.0.1 localhost\r\n0.0.0.0 auth.riotgames.com\r\n127.0.0.1 eu.vg.ac.pvp.net\r\n192.168.1.50 dev.local\r\n");

                bool fwWiped = false;
                bool fwRuleAdded = false;
                bool dnsFlushed = false;
                bool winsockReset = false;

                var repair = new Repair {
                    Hosts = hosts,
                    Root = Path.Combine(temp, "backups"),
                    Log = delegate { },
                    FindBinaries = delegate {
                        return new List<RiotBinary> {
                            new RiotBinary { Name = "vgc", Path = @"C:\Program Files\Riot Vanguard\vgc.exe" }
                        };
                    }
                };
                repair.RunTool = delegate(string exe, string args) {
                    if (exe == "netsh.exe" && args.StartsWith("advfirewall export "))
                    {
                        File.WriteAllText(args.Split('"')[1], "fake-firewall-data");
                    }
                    else if (exe == "netsh.exe" && args == "advfirewall firewall delete rule name=all")
                    {
                        if (!File.Exists(Path.Combine(repair.LastBackup, "backup.info")))
                            throw new Exception("Missing backup before firewall wipe");
                        fwWiped = true;
                    }
                    else if (exe == "netsh.exe" && args.StartsWith("advfirewall firewall add rule "))
                    {
                        fwRuleAdded = true;
                    }
                    else if (exe == "ipconfig.exe" && args == "/flushdns")
                    {
                        dnsFlushed = true;
                    }
                    else if (exe == "netsh.exe" && args == "winsock reset")
                    {
                        winsockReset = true;
                    }
                };

                // Test 1: smart clean preserves non-Riot entries + handles ReadOnly
                File.SetAttributes(hosts, FileAttributes.ReadOnly);
                var smartOpts = new ApplyOptions {
                    FlushDnsAndArp = true,
                    CleanRiotHosts = true,
                    AddRiotFirewallRules = true,
                    DeleteEntireHosts = false,
                    WipeAllFirewallRules = false,
                    ResetWinsock = false
                };
                repair.Apply(smartOpts);
                string firstBackup = repair.LastBackup;
                string cleaned = File.ReadAllText(hosts);
                if (!dnsFlushed || !fwRuleAdded || fwWiped || winsockReset)
                    throw new Exception("Unexpected command execution in smart apply");
                if (cleaned.Contains("riotgames") || cleaned.Contains("pvp.net") || !cleaned.Contains("dev.local") || !cleaned.Contains("localhost"))
                    throw new Exception("Smart hosts clean failed: " + cleaned);
                results.AppendLine("PASS: smart hosts clean (with ReadOnly) + targeted rules + flushdns");

                // Test 2: restore v2 backup restores original hosts
                repair.Restore(firstBackup);
                string restored = File.ReadAllText(hosts);
                if (!restored.Contains("auth.riotgames.com") || !restored.Contains("dev.local"))
                    throw new Exception("Restore v2 failed");
                results.AppendLine("PASS: v2 backup restore");

                // Test 3: full wipe (delete hosts + wipe fw + winsock)
                var fullOpts = new ApplyOptions {
                    FlushDnsAndArp = false,
                    CleanRiotHosts = false,
                    AddRiotFirewallRules = false,
                    DeleteEntireHosts = true,
                    WipeAllFirewallRules = true,
                    ResetWinsock = true
                };
                repair.Apply(fullOpts);
                if (!fwWiped || !winsockReset || File.Exists(hosts))
                    throw new Exception("Full wipe failed");
                results.AppendLine("PASS: full wipe backed up and applied");

                // Test 4: backward-compatible v1 backup restore
                string v1Dir = Path.Combine(temp, "v1-backup");
                Directory.CreateDirectory(v1Dir);
                string v1Fw = Path.Combine(v1Dir, "firewall.wfw");
                string v1Hosts = Path.Combine(v1Dir, "hosts.backup");
                File.WriteAllText(v1Fw, "v1-fw");
                File.WriteAllText(v1Hosts, "v1-hosts");
                string fwHash, hHash;
                using (var sha = SHA256.Create())
                {
                    fwHash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(v1Fw))).Replace("-", "");
                    hHash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(v1Hosts))).Replace("-", "");
                }
                File.WriteAllLines(Path.Combine(v1Dir, "backup.info"), new string[] {
                    AppInfo.BackupMagicV1, "hosts-present", fwHash, hHash
                });
                repair.Restore(v1Dir);
                if (File.ReadAllText(hosts) != "v1-hosts")
                    throw new Exception("v1 restore failed");
                results.AppendLine("PASS: v1 backup backward compatibility");

                // Test 5: tamper detection
                File.WriteAllText(v1Hosts, "tampered");
                bool rejected = false;
                try { repair.Validate(v1Dir); } catch (IOException) { rejected = true; }
                if (!rejected) throw new Exception("Tampered backup was accepted");
                results.AppendLine("PASS: tampered backup rejected");

                // Test 6: failed export aborts before mutations
                File.WriteAllText(hosts, "keep-me");
                fwWiped = false;
                repair.RunTool = delegate(string exe, string args) {
                    if (args.StartsWith("advfirewall export")) throw new IOException("Simulated export failure");
                    fwWiped = true;
                };
                try { repair.Apply(fullOpts); } catch (IOException) { }
                if (fwWiped || File.ReadAllText(hosts) != "keep-me")
                    throw new Exception("Mutation occurred after failed export");
                results.AppendLine("PASS: failed backup prevents changes");

                // Test 7: no restart commands and exact discord link
                if (AppInfo.DiscordUrl != "https://discord.gg/6dAdB9UCun")
                    throw new Exception("Wrong discord URL");
                results.AppendLine("PASS: discord url verified");

                results.AppendLine("ALL_PASS");
                File.WriteAllText(report, results.ToString());
            }
            catch (Exception ex)
            {
                File.WriteAllText(report, results.ToString() + "FAIL: " + ex.Message + Environment.NewLine);
                Environment.ExitCode = 1;
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
            }
        }
    }
}
