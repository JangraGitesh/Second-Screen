// =============================================================================
// RECONSTRUCTED SOURCE FILE
// =============================================================================
// Recovered by reverse engineering the compiled .NET Framework 4.0 binary
// (SecondScreen.exe, Assembly SecondScreen, Version=0.0.0.0) via CIL
// disassembly and reflection metadata inspection.
//
// Original C# source files for SecondScreen.exe were not present on disk.
// Classes, methods, fields, constants, control flow, and string literals match
// the compiled executable; original comments, formatting, and compiler-internal
// lambda/local variable names cannot be recovered.
// =============================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SecondScreenApp
{
    internal static class Program
    {
        private static readonly string AppDir = AppDomain.CurrentDomain.BaseDirectory;
        private const int CtrlPort = 28401;

        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string mode = "auto";
            bool forceStart = false;

            for (int i = 0; i < args.Length; i++)
            {
                string raw = args[i];
                string arg = raw.Trim().ToLowerInvariant();
                if (arg == "--wifi")
                {
                    mode = "wifi";
                }
                else if (arg == "--wired")
                {
                    mode = "wired";
                }
                else if (arg == "--auto")
                {
                    mode = "auto";
                }
                else if (arg == "--start")
                {
                    forceStart = true;
                }
                else if (arg == "--stop")
                {
                    if (StopDaemon())
                    {
                        ShowQuickBalloon("Second Screen", "Second Screen disconnected.");
                    }
                    return;
                }
            }

            if (!forceStart && QueryDaemon() != null)
            {
                StopDaemon();
                ShowQuickBalloon("Second Screen", "Second Screen turned OFF.");
                return;
            }

            string pythonw = FindPythonw();
            if (string.IsNullOrEmpty(pythonw))
            {
                MessageBox.Show(
                    "Python 3 (pythonw.exe) was not found.\nRun SecondScreen_Setup.exe to repair dependencies.",
                    "Second Screen",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            string script = Path.Combine(AppDir, "second_display.py");
            if (!File.Exists(script))
            {
                MessageBox.Show(
                    "Missing second_display.py in " + AppDir,
                    "Second Screen",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return;
            }

            Application.Run(new TrayHostContext(pythonw, script, mode));
        }

        internal static string FindPythonw()
        {
            string localPy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs\\Python\\Python312\\pythonw.exe");
            if (File.Exists(localPy))
            {
                return localPy;
            }

            string[] subKeys = new string[]
            {
                "Software\\Python\\PythonCore",
                "Software\\WOW6432Node\\Python\\PythonCore"
            };
            RegistryKey[] roots = new RegistryKey[]
            {
                Registry.CurrentUser,
                Registry.LocalMachine
            };

            for (int r = 0; r < roots.Length; r++)
            {
                RegistryKey root = roots[r];
                for (int s = 0; s < subKeys.Length; s++)
                {
                    string sub = subKeys[s];
                    try
                    {
                        using (RegistryKey key = root.OpenSubKey(sub))
                        {
                            if (key == null)
                            {
                                continue;
                            }
                            string[] vers = key.GetSubKeyNames();
                            for (int v = 0; v < vers.Length; v++)
                            {
                                string ver = vers[v];
                                using (RegistryKey ipKey = key.OpenSubKey(ver + "\\InstallPath"))
                                {
                                    if (ipKey == null)
                                    {
                                        continue;
                                    }
                                    string dir = ipKey.GetValue("") as string;
                                    if (!string.IsNullOrEmpty(dir))
                                    {
                                        string cand = Path.Combine(dir, "pythonw.exe");
                                        if (File.Exists(cand))
                                        {
                                            return cand;
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? "";
            string[] dirs = pathEnv.Split(new char[] { ';' });
            for (int i = 0; i < dirs.Length; i++)
            {
                string trimmed = dirs[i].Trim();
                if (string.IsNullOrEmpty(trimmed))
                {
                    continue;
                }
                try
                {
                    string cand = Path.Combine(trimmed, "pythonw.exe");
                    if (File.Exists(cand))
                    {
                        return cand;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        internal static string QueryDaemon()
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", CtrlPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(350))
                    {
                        return null;
                    }
                    client.EndConnect(ar);
                    client.ReceiveTimeout = 400;
                    NetworkStream ns = client.GetStream();
                    byte[] req = Encoding.ASCII.GetBytes("PING\n");
                    ns.Write(req, 0, req.Length);
                    byte[] buf = new byte[256];
                    int n = ns.Read(buf, 0, buf.Length);
                    if (n > 0)
                    {
                        string resp = Encoding.UTF8.GetString(buf, 0, n).Trim();
                        if (resp.StartsWith("PONG"))
                        {
                            return resp;
                        }
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        internal static bool StopDaemon()
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", CtrlPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(500))
                    {
                        return false;
                    }
                    client.EndConnect(ar);
                    client.ReceiveTimeout = 4000;
                    NetworkStream ns = client.GetStream();
                    byte[] req = Encoding.ASCII.GetBytes("STOP\n");
                    ns.Write(req, 0, req.Length);
                    byte[] buf = new byte[64];
                    ns.Read(buf, 0, buf.Length);
                }
            }
            catch
            {
                return false;
            }

            DateTime deadline = DateTime.UtcNow.AddSeconds(5.0);
            while (DateTime.UtcNow < deadline)
            {
                if (QueryDaemon() == null)
                {
                    return true;
                }
                Thread.Sleep(150);
            }
            return true;
        }

        internal static Icon LoadAppIcon()
        {
            try
            {
                string icoPath = Path.Combine(AppDir, "SecondScreen.ico");
                if (File.Exists(icoPath))
                {
                    return new Icon(icoPath);
                }
                return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                return SystemIcons.Application;
            }
        }

        private static void ShowQuickBalloon(string title, string text)
        {
            using (NotifyIcon n = new NotifyIcon())
            {
                n.Icon = LoadAppIcon();
                n.Visible = true;
                n.ShowBalloonTip(1800, title, text, ToolTipIcon.Info);
                Thread.Sleep(1900);
                n.Visible = false;
            }
        }
    }

    internal sealed class TrayHostContext : ApplicationContext
    {
        private readonly string _pythonw;
        private readonly string _script;
        private string _mode;
        private readonly string _readyFile;
        private readonly NotifyIcon _tray;
        private readonly ToolStripMenuItem _statusItem;
        private readonly ToolStripMenuItem _modeAuto;
        private readonly ToolStripMenuItem _modeWifi;
        private readonly ToolStripMenuItem _modeWired;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private Process _workerProc;
        private bool _connectedShown;
        private bool _shuttingDown;
        private int _tickCount;

        public TrayHostContext(string pythonw, string script, string mode)
        {
            _pythonw = pythonw;
            _script = script;
            _mode = mode;
            _readyFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "worker_status.txt");

            _statusItem = new ToolStripMenuItem("Starting Second Screen...");
            _statusItem.Enabled = false;

            _modeAuto = new ToolStripMenuItem("Auto (Wired USB first, then Wi-Fi)", null, delegate { SwitchMode("auto"); });
            _modeWifi = new ToolStripMenuItem("Wireless Mode (Wi-Fi / Hotspot)", null, delegate { SwitchMode("wifi"); });
            _modeWired = new ToolStripMenuItem("Wired Mode (USB Cable)", null, delegate { SwitchMode("wired"); });

            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add(_statusItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(_modeAuto);
            menu.Items.Add(_modeWifi);
            menu.Items.Add(_modeWired);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Disconnect && Exit", null, delegate { ShutdownAndExit(); }));

            _tray = new NotifyIcon();
            _tray.Icon = Program.LoadAppIcon();
            _tray.Text = "Second Screen - Connecting...";
            _tray.ContextMenuStrip = menu;
            _tray.Visible = true;
            _tray.MouseDoubleClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ShutdownAndExit();
                }
            };

            UpdateModeChecks();
            StartWorker();

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 200;
            _pollTimer.Tick += OnPollTick;
            _pollTimer.Start();
        }

        private void UpdateModeChecks()
        {
            _modeAuto.Checked = (_mode == "auto");
            _modeWifi.Checked = (_mode == "wifi");
            _modeWired.Checked = (_mode == "wired");
        }

        private void StartWorker()
        {
            _connectedShown = false;
            _tickCount = 0;
            try
            {
                if (File.Exists(_readyFile))
                {
                    File.Delete(_readyFile);
                }
            }
            catch
            {
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = _pythonw;
            psi.Arguments = string.Format("\"{0}\" --worker --mode {1} --ready-file \"{2}\"", _script, _mode, _readyFile);
            psi.WorkingDirectory = Path.GetDirectoryName(_script);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            _workerProc = Process.Start(psi);
        }

        private void SwitchMode(string newMode)
        {
            if (_shuttingDown)
            {
                return;
            }
            _mode = newMode;
            UpdateModeChecks();
            _statusItem.Text = "Switching to " + newMode + "...";
            _tray.Text = "Second Screen - Switching...";
            Program.StopDaemon();
            try
            {
                if (_workerProc != null && !_workerProc.HasExited)
                {
                    _workerProc.WaitForExit(1500);
                }
            }
            catch
            {
            }
            StartWorker();
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (_shuttingDown)
            {
                return;
            }

            _tickCount++;

            if (!_connectedShown)
            {
                if (File.Exists(_readyFile))
                {
                    try
                    {
                        string line = File.ReadAllText(_readyFile, Encoding.UTF8).Trim();
                        if (line.StartsWith("OK|"))
                        {
                            _connectedShown = true;
                            string[] parts = line.Split(new char[] { '|' }, 4);
                            string modeRes = parts.Length > 2 ? parts[2] : "2400x1080@60";
                            string link = parts.Length > 3 ? parts[3] : "wifi";
                            string linkNice = (link == "wired-usb")
                                ? "Wired USB"
                                : (link.StartsWith("wifi") ? "Wireless Wi-Fi" : link);
                            string statusText = string.Format("Active ({0} - {1})", linkNice, modeRes);
                            _statusItem.Text = statusText;
                            string fullText = "Second Screen: " + statusText;
                            _tray.Text = fullText.Length <= 63 ? fullText : ("Second Screen: " + linkNice);
                            _tray.ShowBalloonTip(
                                2500,
                                "Second Screen Active",
                                statusText + "\nDouble-click tray icon to turn off.",
                                ToolTipIcon.Info);
                            return;
                        }
                        if (line.StartsWith("ERR|"))
                        {
                            FailAndExit(line.Substring(4));
                            return;
                        }
                    }
                    catch
                    {
                    }
                }

                if (_workerProc != null && _workerProc.HasExited)
                {
                    FailAndExit("Second Screen exited while connecting.");
                    return;
                }

                if (_tickCount > 125)
                {
                    FailAndExit("Timed out connecting to phone. Check USB cable or Wi-Fi.");
                    return;
                }
            }
            else if (_tickCount % 5 == 0)
            {
                if ((_workerProc != null && _workerProc.HasExited) || Program.QueryDaemon() == null)
                {
                    CleanupAndExit();
                }
            }
        }

        private void FailAndExit(string msg)
        {
            _shuttingDown = true;
            _pollTimer.Stop();
            _tray.Visible = false;
            Program.StopDaemon();
            MessageBox.Show(msg, "Second Screen", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            ExitThread();
        }

        private void ShutdownAndExit()
        {
            _shuttingDown = true;
            _pollTimer.Stop();
            _tray.Visible = false;
            Program.StopDaemon();
            ExitThread();
        }

        private void CleanupAndExit()
        {
            _shuttingDown = true;
            _pollTimer.Stop();
            _tray.Visible = false;
            ExitThread();
        }
    }
}
