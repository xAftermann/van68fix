using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NeptuneVan68
{
    sealed class Repair
    {
        public string Hosts;
        public string Root;
        public Action<string> Log;
        public Action<string> Netsh;
        public string LastBackup;

        static string Hash(string path)
        {
            using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        }

        public string Backup()
        {
            string folder = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            LastBackup = folder;
            Netsh("advfirewall export \"" + Path.Combine(folder, "firewall.wfw") + "\"");
            if (!File.Exists(Path.Combine(folder, "firewall.wfw")) || new FileInfo(Path.Combine(folder, "firewall.wfw")).Length == 0)
                throw new IOException("GÃ¼venlik duvarÄ± yedeÄŸi oluÅŸturulamadÄ±. HiÃ§bir deÄŸiÅŸiklik yapÄ±lmadÄ±.");
            bool exists = File.Exists(Hosts);
            if (exists) File.Copy(Hosts, Path.Combine(folder, "hosts.backup"), false);
            File.WriteAllLines(Path.Combine(folder, "backup.info"), new [] {
                "NeptuneVAN68-1", exists ? "hosts-present" : "hosts-absent",
                Hash(Path.Combine(folder, "firewall.wfw")), exists ? Hash(Path.Combine(folder, "hosts.backup")) : "-"
            });
            Log("Yedek hazÄ±r: " + folder);
            return folder;
        }

        public void Apply()
        {
            string folder = Backup();
            File.WriteAllText(Path.Combine(folder, "operation.txt"), "Ä°ÅŸlem baÅŸlatÄ±ldÄ±: " + DateTime.Now);
            Log("TÃ¼m gÃ¼venlik duvarÄ± kurallarÄ± siliniyor...");
            Netsh("advfirewall firewall delete rule name=all");
            Log("GÃ¼venlik duvarÄ± komutu tamamlandÄ±.");
            if (File.Exists(Hosts)) { File.Delete(Hosts); Log("hosts dosyasÄ± silindi."); }
            else Log("hosts dosyasÄ± zaten yok; bu adÄ±m atlandÄ±.");
            File.AppendAllText(Path.Combine(folder, "operation.txt"), Environment.NewLine + "Ä°ÅŸlem tamamlandÄ±: " + DateTime.Now);
        }

        public void Validate(string folder)
        {
            var info = File.ReadAllLines(Path.Combine(folder, "backup.info"));
            if (info.Length != 4 || info[0] != "NeptuneVAN68-1" ||
                (info[1] != "hosts-present" && info[1] != "hosts-absent") ||
                info[2] != Hash(Path.Combine(folder, "firewall.wfw")) ||
                (info[1] == "hosts-present" && info[3] != Hash(Path.Combine(folder, "hosts.backup"))))
                throw new IOException("Yedek eksik veya deÄŸiÅŸtirilmiÅŸ. Geri yÃ¼kleme durduruldu.");
        }

        public void Restore(string folder)
        {
            Validate(folder);
            Backup(); // Geri yÃ¼kleme Ã¶ncesindeki mevcut durumu da koru.
            Netsh("advfirewall import \"" + Path.Combine(folder, "firewall.wfw") + "\"");
            Log("GÃ¼venlik duvarÄ± yedeÄŸi geri yÃ¼klendi.");
            if (File.ReadAllLines(Path.Combine(folder, "backup.info"))[1] == "hosts-present")
                File.Copy(Path.Combine(folder, "hosts.backup"), Hosts, true);
            else if (File.Exists(Hosts)) File.Delete(Hosts);
            Log("hosts dosyasÄ±nÄ±n yedekteki durumu geri yÃ¼klendi.");
        }
    }

    sealed class MainForm : Form
    {
        readonly TextBox output = new TextBox();
        readonly Label status = new Label();
        readonly FlowLayoutPanel menu = new FlowLayoutPanel();
        readonly Panel titleBar = new Panel();
        readonly Repair repair;
        bool busy;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int message, IntPtr wParam, IntPtr lParam);

        public MainForm()
        {
            Text = "Neptune â€¢ VAN 68 BaÄŸlantÄ± AraÃ§larÄ±";
            FormBorderStyle = FormBorderStyle.None;
            ClientSize = new Size(830, 620);
            MinimumSize = new Size(790, 600);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 10);
            BackColor = Color.FromArgb(19, 24, 36);
            ForeColor = Color.WhiteSmoke;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 0, 24, 24), RowCount = 6, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            titleBar.Dock = DockStyle.Fill;
            titleBar.BackColor = Color.FromArgb(13, 18, 29);
            titleBar.MouseDown += DragTitleBar;
            var appTitle = new Label { Text = "NEPTUNE  /  VAN 68", AutoSize = true, ForeColor = Color.WhiteSmoke, Font = new Font("Segoe UI", 10, FontStyle.Bold), Location = new Point(4, 14) };
            appTitle.MouseDown += DragTitleBar;
            titleBar.Controls.Add(appTitle);
            var windowButtons = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 183, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = Color.Transparent, Padding = new Padding(0, 5, 0, 0) };
            var discord = new Button { Text = "â˜  Discord", Width = 86, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(88, 101, 242), ForeColor = Color.White, Font = new Font("Segoe UI", 9, FontStyle.Bold), Margin = new Padding(0) };
            discord.FlatAppearance.BorderSize = 0;
            discord.Click += delegate { try { Process.Start(new ProcessStartInfo("https://discord.gg/U5MewbqvsR") { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(this, "Discord baÄŸlantÄ±sÄ± aÃ§Ä±lamadÄ±: " + ex.Message); } };
            var minimize = TitleButton("â€”"); minimize.Click += delegate { WindowState = FormWindowState.Minimized; };
            var maximize = TitleButton("â–¡"); maximize.Click += delegate { WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; };
            var close = TitleButton("Ã—"); close.Click += delegate { Close(); };
            windowButtons.Controls.Add(discord); windowButtons.Controls.Add(minimize); windowButtons.Controls.Add(maximize); windowButtons.Controls.Add(close);
            titleBar.Controls.Add(windowButtons);
            layout.Controls.Add(titleBar, 0, 0);
            layout.Controls.Add(new Label { Text = "NEPTUNE  /  VAN 68\nRiot baÄŸlantÄ± iÅŸlemleri", AutoSize = true, Font = new Font("Segoe UI", 17, FontStyle.Bold) }, 0, 1);
            layout.Controls.Add(new Label { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(255, 203, 120), Text = "DÄ°KKAT: Uygula, Windows GÃ¼venlik DuvarÄ±'ndaki TÃœM kurallarÄ± ve hosts dosyasÄ±nÄ± siler. DiÄŸer uygulamalarÄ±n baÄŸlantÄ±larÄ± ve gÃ¼venlik ayarlarÄ± etkilenebilir.\n\nÃ–nce otomatik yedek alÄ±nÄ±r. VAN 68'in Ã§Ã¶zÃ¼leceÄŸi garanti edilmez. Bu araÃ§ Riot Games'in resmi uygulamasÄ± deÄŸildir." }, 0, 2);
            menu.Dock = DockStyle.Fill;
            layout.Controls.Add(menu, 0, 3);
            AddButton("1  â€¢  YalnÄ±zca yedekle", async delegate { await Run(delegate { repair.Backup(); }, "Yedekleme tamamlandÄ±."); });
            AddButton("2  â€¢  Ä°ÅŸlemleri uygula", async delegate {
                if (Confirm("TÃœM gÃ¼venlik duvarÄ± kurallarÄ± ve hosts dosyasÄ± silinecek. Ã–nce yedek alÄ±nacak.\n\nBu deÄŸiÅŸiklikleri uygulamak istiyor musun?"))
                    await Run(repair.Apply, "Ä°ÅŸlemler tamamlandÄ±. HazÄ±r olduÄŸunda bilgisayarÄ± yeniden baÅŸlatabilirsin.");
            });
            AddButton("3  â€¢  YedeÄŸi geri yÃ¼kle", async delegate {
                using (var picker = new FolderBrowserDialog { Description = "backup.info iÃ§eren yedek klasÃ¶rÃ¼nÃ¼ seÃ§", SelectedPath = repair.Root }) {
                    if (picker.ShowDialog(this) != DialogResult.OK) return;
                    string selected = picker.SelectedPath;
                    if (Confirm("SeÃ§ilen yedek:\n" + selected + "\n\nGÃ¼venlik duvarÄ± ve hosts durumu bu yedekle deÄŸiÅŸtirilecek. Mevcut durum Ã¶nce ayrÄ±ca yedeklenecek. Devam edilsin mi?"))
                        await Run(delegate { repair.Restore(selected); }, "Geri yÃ¼kleme tamamlandÄ±.");
                }
            });
            AddButton("Yedek klasÃ¶rÃ¼nÃ¼ aÃ§", delegate { try { Directory.CreateDirectory(repair.Root); Process.Start("explorer.exe", "\"" + repair.Root + "\""); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } });
            AddButton("BilgisayarÄ± yeniden baÅŸlat", delegate {
                if (Confirm("AÃ§Ä±k Ã§alÄ±ÅŸmalarÄ±nÄ± kaydet. Bilgisayar 60 saniye sonra yeniden baÅŸlatÄ±lacak. Devam edilsin mi?"))
                    try { Command("shutdown.exe", "/r /t 60 /soft", WriteLog); WriteLog("Yeniden baÅŸlatma 60 saniye sonrasÄ±na planlandÄ±."); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            });
            AddButton("Yeniden baÅŸlatmayÄ± iptal et", delegate { try { Command("shutdown.exe", "/a", WriteLog); WriteLog("Planlanan yeniden baÅŸlatma iptal edildi."); } catch (Exception ex) { MessageBox.Show(this, ex.Message); } });
            status.Text = "HazÄ±r â€¢ HenÃ¼z sistem deÄŸiÅŸikliÄŸi yapÄ±lmadÄ±";
            status.Dock = DockStyle.Fill;
            layout.Controls.Add(status, 0, 4);
            output.Multiline = true; output.ReadOnly = true; output.ScrollBars = ScrollBars.Vertical; output.Dock = DockStyle.Fill;
            output.BackColor = Color.FromArgb(10, 15, 25); output.ForeColor = Color.FromArgb(179, 224, 210); output.Font = new Font("Consolas", 10);
            layout.Controls.Add(output, 0, 5);
            string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
            repair = new Repair {
                Hosts = Path.Combine(system, "drivers", "etc", "hosts"),
                Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NeptuneVAN68FIX", "Backups"),
                Log = WriteLog, Netsh = delegate(string args) { Command("netsh.exe", args, WriteLog); }
            };
            WriteLog("Yedek konumu: " + repair.Root);
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (busy) { e.Cancel = true; MessageBox.Show(this, "Devam eden iÅŸlemin tamamlanmasÄ±nÄ± bekle."); } };
        }

        static Button TitleButton(string text)
        {
            var button = new Button { Text = text, Width = 32, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(13, 18, 29), ForeColor = Color.WhiteSmoke, Font = new Font("Segoe UI", 11), Margin = new Padding(0) };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(45, 55, 70);
            return button;
        }

        void DragTitleBar(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && WindowState != FormWindowState.Maximized)
            {
                ReleaseCapture();
                SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);
            }
        }

        void AddButton(string text, EventHandler click)
        {
            var button = new Button { Text = text, Width = 244, Height = 46, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 53, 72), ForeColor = Color.White, Margin = new Padding(0, 0, 9, 9) };
            button.Click += click; menu.Controls.Add(button);
        }
        bool Confirm(string text) { return MessageBox.Show(this, text, "Ä°ÅŸlem onayÄ±", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes; }
        void WriteLog(string text)
        {
            if (InvokeRequired) { Invoke(new Action<string>(WriteLog), text); return; }
            output.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text + Environment.NewLine);
        }
        async Task Run(Action action, string success)
        {
            if (busy) return;
            busy = true; menu.Enabled = false; status.Text = "Ä°ÅŸlem sÃ¼rÃ¼yor...";
            try { await Task.Run(action); status.Text = "TamamlandÄ±"; WriteLog(success); }
            catch (Exception ex) {
                status.Text = "Ä°ÅŸlem tamamlanamadÄ±";
                string message = ex.Message + "\nBazÄ± adÄ±mlar uygulanmÄ±ÅŸ olabilir. Ä°ÅŸlem gÃ¼nlÃ¼ÄŸÃ¼nÃ¼ kontrol et; gerekirse yedeÄŸi geri yÃ¼kle.\nSon yedek klasÃ¶rÃ¼: " + (repair.LastBackup ?? "Yok");
                WriteLog(message); MessageBox.Show(this, message, "Ä°ÅŸlem hatasÄ±", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { busy = false; menu.Enabled = true; }
        }
        static void Command(string name, string args, Action<string> log)
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
            var start = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage), StandardErrorEncoding = Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage) };
            using (var process = Process.Start(start)) {
                var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                string result = stdout.Result.Trim() + "\n" + stderr.Result.Trim();
                if (!string.IsNullOrWhiteSpace(result)) log(result.Trim());
                if (process.ExitCode != 0) throw new InvalidOperationException(name + " baÅŸarÄ±sÄ±z (kod " + process.ExitCode + "). " + result.Trim());
            }
        }
    }
    static class Program
    {
        [STAThread] static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--self-test") { SelfTest.Run(args[1]); return; }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
    static class SelfTest
    {
        public static void Run(string report)
        {
            string temp = Path.Combine(Path.GetTempPath(), "Neptune-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            var results = new StringBuilder();
            try {
                string hosts = Path.Combine(temp, "hosts"); File.WriteAllText(hosts, "original-hosts");
                bool deleted = false;
                var repair = new Repair { Hosts = hosts, Root = Path.Combine(temp, "backups"), Log = delegate {} };
                repair.Netsh = delegate(string args) {
                    if (args.StartsWith("advfirewall export ")) File.WriteAllText(args.Split('"')[1], "fake-firewall");
                    else if (args == "advfirewall firewall delete rule name=all") {
                        if (!File.Exists(Path.Combine(repair.LastBackup, "backup.info"))) throw new Exception("Missing backup before delete");
                        deleted = true;
                    }
                };
                repair.Apply(); string first = repair.LastBackup;
                if (!deleted || File.Exists(hosts)) throw new Exception("Apply failed");
                results.AppendLine("PASS: backup precedes delete; hosts removed in isolated fixture");
                repair.Restore(first);
                if (File.ReadAllText(hosts) != "original-hosts") throw new Exception("Restore failed");
                results.AppendLine("PASS: restore preserves original hosts and snapshots current state");
                File.WriteAllText(Path.Combine(first, "hosts.backup"), "tampered");
                bool rejected = false; try { repair.Validate(first); } catch (IOException) { rejected = true; }
                if (!rejected) throw new Exception("Tampering accepted");
                results.AppendLine("PASS: changed backup rejected");
                deleted = false;
                repair.Netsh = delegate(string a) { if (a.StartsWith("advfirewall export")) throw new IOException("Simulated export failure"); deleted = true; };
                try { repair.Apply(); } catch (IOException) {}
                if (deleted || !File.Exists(hosts)) throw new Exception("Mutation after failed export");
                results.AppendLine("PASS: failed backup prevents changes");
                results.AppendLine("All tests passed. No system settings or real hosts were modified.");
                File.WriteAllText(report, results.ToString());
            } catch (Exception ex) { File.WriteAllText(report, results + "FAIL: " + ex); Environment.ExitCode = 1; }
        }
    }
}
