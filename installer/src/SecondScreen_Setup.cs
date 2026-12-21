// =============================================================================
// RECONSTRUCTED SOURCE FILE
// =============================================================================
// Recovered by reverse engineering the compiled .NET Framework 4.0 binary
// (SecondScreen_Setup.exe, Assembly SecondScreen_Setup, Version=2.0.0.0) via
// CIL disassembly and reflection metadata inspection.
//
// Original C# source files for SecondScreen_Setup.exe were not present on disk.
// Classes, methods, fields, constants, UI geometry/colors, P/Invokes, and
// string literals match the compiled executable; original comments, formatting,
// and compiler-internal lambda/local variable names cannot be recovered.
//
// Requires embedded resources at compile time:
//   - SecondScreen.payload.zip
//   - SecondScreen.icon.png
// =============================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Second Screen Setup")]
[assembly: AssemblyDescription("Installer for Second Screen (Wired USB + Wireless Display)")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace SecondScreenSetup
{
    internal static class Program
    {
        internal const string AppName = "Second Screen";
        internal const string AppVersion = "2.0";
        internal const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SecondScreen";
        internal const string ResourcePayload = "SecondScreen.payload.zip";
        internal const string ResourcePng = "SecondScreen.icon.png";

        internal static string DefaultInstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\Second Screen");
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool quietInstall = false;
            bool quietUninstall = false;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].Trim().ToLowerInvariant();
                if (a == "/install" || a == "--install")
                {
                    quietInstall = true;
                }
                else if (a == "/uninstall" || a == "--uninstall")
                {
                    quietUninstall = true;
                }
            }

            if (quietInstall)
            {
                try
                {
                    InstallerCore.Install(null, DefaultInstallDir);
                    return 0;
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "Second Screen Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }

            if (quietUninstall)
            {
                if (MessageBox.Show(
                    "Remove Second Screen and its Desktop & Start Menu shortcuts?",
                    "Uninstall Second Screen",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    InstallerCore.Uninstall(null);
                    MessageBox.Show("Second Screen has been uninstalled.", "Second Screen Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }

            Application.Run(new Design1Form());
            return 0;
        }
    }

    internal static class InstallerCore
    {
        public static string GetInstalledDir()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Program.UninstallRegKey))
                {
                    if (key != null)
                    {
                        string loc = key.GetValue("InstallLocation") as string;
                        if (!string.IsNullOrEmpty(loc))
                        {
                            return loc;
                        }
                    }
                }
            }
            catch
            {
            }
            return Program.DefaultInstallDir;
        }

        public static bool IsInstalled()
        {
            return File.Exists(Path.Combine(GetInstalledDir(), "SecondScreen.exe"));
        }

        public static bool IsDriverAndModesReady()
        {
            try
            {
                using (RegistryKey wudfKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\WUDF\Services\ParsecVDA"))
                {
                    if (wudfKey == null)
                    {
                        return false;
                    }
                }

                using (RegistryKey modeKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Parsec\vdd\0"))
                {
                    if (modeKey == null)
                    {
                        return false;
                    }
                    if (modeKey.GetValue("width") == null || modeKey.GetValue("height") == null)
                    {
                        return false;
                    }
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void StopRunningSecondScreen()
        {
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect("127.0.0.1", 28401, null, null);
                    if (ar.AsyncWaitHandle.WaitOne(350))
                    {
                        client.EndConnect(ar);
                        byte[] data = Encoding.ASCII.GetBytes("STOP\n");
                        client.GetStream().Write(data, 0, data.Length);
                    }
                }
                Thread.Sleep(400);
            }
            catch
            {
            }

            try
            {
                Process[] procs = Process.GetProcessesByName("SecondScreen");
                for (int i = 0; i < procs.Length; i++)
                {
                    try
                    {
                        if (procs[i].Id != Process.GetCurrentProcess().Id)
                        {
                            procs[i].Kill();
                            procs[i].WaitForExit(1500);
                        }
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        public static string Install(Action<int, string> progress, string installDir)
        {
            if (string.IsNullOrEmpty(installDir))
            {
                installDir = Program.DefaultInstallDir;
            }

            Action<int, string> report = delegate(int pct, string msg)
            {
                if (progress != null)
                {
                    progress(pct, msg);
                }
            };

            report(12, "Stopping running Second Screen...");
            StopRunningSecondScreen();

            report(32, "Extracting files...");
            Directory.CreateDirectory(installDir);

            using (Stream payloadStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.ResourcePayload))
            {
                if (payloadStream == null)
                {
                    throw new InvalidOperationException("Embedded payload missing.");
                }

                string tempZip = Path.Combine(
                    Path.GetTempPath(),
                    "SecondScreenSetup_" + Guid.NewGuid().ToString("N") + ".zip");

                try
                {
                    using (FileStream fs = File.Create(tempZip))
                    {
                        payloadStream.CopyTo(fs);
                    }

                    using (ZipArchive archive = ZipFile.OpenRead(tempZip))
                    {
                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            if (string.IsNullOrEmpty(entry.Name))
                            {
                                continue;
                            }

                            string destPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName.Replace('/', '\\')));
                            string fullRoot = Path.GetFullPath(installDir).TrimEnd(new char[] { '\\' }) + "\\";
                            if (destPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
                            {
                                Directory.CreateDirectory(Path.GetDirectoryName(destPath));
                                entry.ExtractToFile(destPath, true);
                            }
                        }
                    }
                }
                finally
                {
                    try
                    {
                        if (File.Exists(tempZip))
                        {
                            File.Delete(tempZip);
                        }
                    }
                    catch
                    {
                    }
                }
            }

            string selfExe = Assembly.GetExecutingAssembly().Location;
            string installedSetup = Path.Combine(installDir, "SecondScreen_Setup.exe");
            if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(installedSetup), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, installedSetup, true);
            }

            report(54, "Checking display driver...");
            if (!IsDriverAndModesReady())
            {
                string driverExe = Path.Combine(installDir, @"driver\parsec-vdd-0.45.0.0.exe");
                if (!File.Exists(driverExe))
                {
                    throw new FileNotFoundException("Bundled virtual display driver not found.", driverExe);
                }
                report(62, "Installing display driver...");
                InstallDriverElevated(driverExe, installDir);
            }

            report(74, "Checking runtime...");
            EnsurePythonAndPyAv(delegate(string msg)
            {
                report(80, msg);
            });

            report(90, "Creating shortcuts...");
            string targetExe = Path.Combine(installDir, "SecondScreen.exe");
            string iconPath = Path.Combine(installDir, "SecondScreen.ico");
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Second Screen.lnk");
            string programsLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Second Screen.lnk");

            CreateShortcut(desktopLnk, targetExe, installDir, iconPath, "Wired USB & Wireless Extended Second Screen");
            CreateShortcut(programsLnk, targetExe, installDir, iconPath, "Wired USB & Wireless Extended Second Screen");
            RegisterUninstallEntry(installDir, installedSetup, iconPath);

            report(100, "Installed (v2.0) \u2022 Ready to Launch");
            return installDir;
        }

        private static void InstallDriverElevated(string driverExe, string workDir)
        {
            string ps1Path = Path.Combine(
                Path.GetTempPath(),
                "elevate_vdd_" + Guid.NewGuid().ToString("N") + ".ps1");

            try
            {
                string script =
                    "$ErrorActionPreference = 'Stop'\r\n" +
                    "$proc = Start-Process -FilePath '" + driverExe.Replace("'", "''") + "' -ArgumentList '/S' -Wait -PassThru\r\n" +
                    "if ($proc.ExitCode -ne 0) { throw \"Driver installer exited with code $($proc.ExitCode)\" }\r\n" +
                    "$base = 'HKLM:\\SOFTWARE\\Parsec\\vdd'\r\n" +
                    "New-Item -Path $base -Force | Out-Null\r\n" +
                    "$modes = @(\r\n" +
                    "    @{ slot = '0'; w = 2400; h = 1080; hz = 60 },\r\n" +
                    "    @{ slot = '1'; w = 1920; h = 1080; hz = 60 },\r\n" +
                    "    @{ slot = '2'; w = 1280; h = 720;  hz = 60 }\r\n" +
                    ")\r\n" +
                    "foreach ($m in $modes) {\r\n" +
                    "    $p = \"$base\\$($m.slot)\"\r\n" +
                    "    New-Item -Path $p -Force | Out-Null\r\n" +
                    "    New-ItemProperty -Path $p -Name 'width'  -PropertyType DWord -Value $m.w  -Force | Out-Null\r\n" +
                    "    New-ItemProperty -Path $p -Name 'height' -PropertyType DWord -Value $m.h  -Force | Out-Null\r\n" +
                    "    New-ItemProperty -Path $p -Name 'hz'     -PropertyType DWord -Value $m.hz -Force | Out-Null\r\n" +
                    "}\r\n" +
                    "$acl = Get-Acl $base\r\n" +
                    "$rule = New-Object System.Security.AccessControl.RegistryAccessRule(\r\n" +
                    "    'Users',\r\n" +
                    "    [System.Security.AccessControl.RegistryRights]::FullControl,\r\n" +
                    "    [System.Security.AccessControl.InheritanceFlags]::ContainerInherit,\r\n" +
                    "    [System.Security.AccessControl.PropagationFlags]::None,\r\n" +
                    "    [System.Security.AccessControl.AccessControlType]::Allow\r\n" +
                    ")\r\n" +
                    "$acl.SetAccessRule($rule)\r\n" +
                    "Set-Acl -Path $base -AclObject $acl\r\n";

                File.WriteAllText(ps1Path, script, Encoding.UTF8);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "powershell.exe";
                psi.Arguments = string.Format("-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{0}\"", ps1Path);
                psi.WorkingDirectory = workDir;
                psi.Verb = "RunAs";
                psi.UseShellExecute = true;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        throw new InvalidOperationException("Failed to elevate driver setup.");
                    }
                    proc.WaitForExit();
                    if (proc.ExitCode != 0)
                    {
                        throw new InvalidOperationException("Driver setup failed (exit " + proc.ExitCode + ").");
                    }
                }
            }
            finally
            {
                try
                {
                    if (File.Exists(ps1Path))
                    {
                        File.Delete(ps1Path);
                    }
                }
                catch
                {
                }
            }
        }

        private static string FindPythonExe()
        {
            string localPy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Programs\Python\Python312\python.exe");
            if (File.Exists(localPy))
            {
                return localPy;
            }

            RegistryKey[] roots = new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine };
            string[] subKeys = new string[] { @"Software\Python\PythonCore", @"Software\WOW6432Node\Python\PythonCore" };

            for (int r = 0; r < roots.Length; r++)
            {
                for (int s = 0; s < subKeys.Length; s++)
                {
                    try
                    {
                        using (RegistryKey key = roots[r].OpenSubKey(subKeys[s]))
                        {
                            if (key == null)
                            {
                                continue;
                            }
                            string[] vers = key.GetSubKeyNames();
                            Array.Sort<string>(vers);
                            for (int i = vers.Length - 1; i >= 0; i--)
                            {
                                using (RegistryKey ipKey = key.OpenSubKey(vers[i] + @"\InstallPath"))
                                {
                                    if (ipKey == null)
                                    {
                                        continue;
                                    }
                                    string dir = ipKey.GetValue("") as string;
                                    if (!string.IsNullOrEmpty(dir))
                                    {
                                        string cand = Path.Combine(dir, "python.exe");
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
                    string cand = Path.Combine(trimmed, "python.exe");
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

        private static void EnsurePythonAndPyAv(Action<string> status)
        {
            string py = FindPythonExe();
            if (string.IsNullOrEmpty(py))
            {
                if (status != null)
                {
                    status("Installing Python...");
                }
                RunHidden("winget.exe", "install -e --id Python.Python.3.12 --silent --accept-package-agreements --accept-source-agreements");
                py = FindPythonExe();
                if (string.IsNullOrEmpty(py))
                {
                    throw new InvalidOperationException("Python 3.12 setup did not complete.");
                }
            }

            if (RunHidden(py, "-c \"import av\"") != 0)
            {
                if (status != null)
                {
                    status("Installing video runtime...");
                }
                if (RunHidden(py, "-m pip install --quiet av") != 0 || RunHidden(py, "-c \"import av\"") != 0)
                {
                    throw new InvalidOperationException("Failed to install 'av' package.");
                }
            }
        }

        private static int RunHidden(string file, string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = file;
                psi.Arguments = arguments;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        return -1;
                    }
                    proc.WaitForExit();
                    return proc.ExitCode;
                }
            }
            catch
            {
                return -1;
            }
        }

        public static void Uninstall(Action<int, string> progress)
        {
            if (progress != null)
            {
                progress(25, "Stopping...");
            }
            StopRunningSecondScreen();

            if (progress != null)
            {
                progress(60, "Removing shortcuts...");
            }
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Second Screen.lnk");
            string programsLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Second Screen.lnk");

            try
            {
                if (File.Exists(desktopLnk))
                {
                    File.Delete(desktopLnk);
                }
            }
            catch
            {
            }

            try
            {
                if (File.Exists(programsLnk))
                {
                    File.Delete(programsLnk);
                }
            }
            catch
            {
            }

            string installDir = GetInstalledDir();
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(Program.UninstallRegKey, false);
            }
            catch
            {
            }

            if (progress != null)
            {
                progress(90, "Cleaning files...");
            }

            if (Directory.Exists(installDir))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = string.Format("/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{0}\"", installDir);
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.CreateNoWindow = true;
                    Process.Start(psi);
                }
                catch
                {
                }
            }

            if (progress != null)
            {
                progress(100, "Uninstalled");
            }
        }

        private static void RegisterUninstallEntry(string installDir, string setupExePath, string icoPath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(Program.UninstallRegKey))
            {
                key.SetValue("DisplayName", "Second Screen");
                key.SetValue("DisplayVersion", "2.0.0");
                key.SetValue("Publisher", "Gitesh");
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", icoPath);
                key.SetValue("UninstallString", string.Format("\"{0}\" /uninstall", setupExePath));
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetExe, string workDir, string icoPath, string desc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { lnkPath });
            Type scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetExe });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workDir });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { desc });
            if (File.Exists(icoPath))
            {
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { icoPath + ",0" });
            }
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }
    }

    internal static class DrawUtil
    {
        public static GraphicsPath RoundRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
            if (d <= 0f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class GlowPillButton : Control
    {
        private bool hovered;
        private bool pressed;

        public GlowPillButton()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
            ForeColor = Color.FromArgb(4, 18, 36);
            Font = new Font("Segoe UI Semibold", 10.5f);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hovered = false;
            pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                Invalidate();
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            pressed = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(1f, 1f, Width - 2f, Height - 2f);
            float radius = rect.Height * 0.5f;

            Color c1 = Color.FromArgb(45, 212, 191);
            Color c2 = Color.FromArgb(14, 165, 233);
            if (!Enabled)
            {
                c1 = Color.FromArgb(30, 58, 82);
                c2 = Color.FromArgb(30, 58, 82);
            }
            else if (pressed)
            {
                c1 = Color.FromArgb(20, 184, 166);
                c2 = Color.FromArgb(2, 132, 199);
            }
            else if (hovered)
            {
                c1 = Color.FromArgb(94, 234, 212);
                c2 = Color.FromArgb(56, 189, 248);
            }

            using (GraphicsPath path = DrawUtil.RoundRect(rect, radius))
            using (LinearGradientBrush brush = new LinearGradientBrush(rect, c1, c2, 0f))
            {
                e.Graphics.FillPath(brush, path);
            }

            Color textColor = Enabled ? Color.FromArgb(4, 18, 36) : Color.FromArgb(148, 163, 184);
            TextRenderer.DrawText(
                e.Graphics,
                Text,
                Font,
                ClientRectangle,
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    internal sealed class BigProgress : Control
    {
        private int val;

        public BigProgress()
        {
            SetStyle(
                ControlStyles.UserPaint |
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor,
                true);
            BackColor = Color.Transparent;
        }

        public int Value
        {
            get { return val; }
            set
            {
                int clamped = Math.Max(0, Math.Min(100, value));
                if (clamped != val)
                {
                    val = clamped;
                    Invalidate();
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF track = new RectangleF(0.5f, 0.5f, Width - 2f, Height - 2f);
            float r = track.Height * 0.5f;

            using (GraphicsPath trackPath = DrawUtil.RoundRect(track, r))
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(20, 32, 51)))
            using (Pen border = new Pen(Color.FromArgb(34, 54, 84), 1f))
            {
                e.Graphics.FillPath(bg, trackPath);
                e.Graphics.DrawPath(border, trackPath);
            }

            if (val > 0)
            {
                float w = Math.Max(track.Height, track.Width * (val / 100f));
                RectangleF fillRect = new RectangleF(0.5f, 0.5f, w, track.Height);
                using (GraphicsPath fillPath = DrawUtil.RoundRect(fillRect, r))
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    fillRect,
                    Color.FromArgb(45, 212, 191),
                    Color.FromArgb(14, 165, 233),
                    0f))
                {
                    e.Graphics.FillPath(fill, fillPath);
                }
            }
        }
    }

    internal sealed class Design1Form : Form
    {
        private Label closeLbl;
        private PictureBox iconBox;
        private Label titleLbl;
        private Label statusLbl;
        private BigProgress progress;
        private GlowPillButton primaryBtn;
        private Label uninstallLbl;
        private bool busy;
        private bool installedNow;
        private const int WM_NCLBUTTONDOWN = 161;
        private const int HTCAPTION = 2;

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public Design1Form()
        {
            FormBorderStyle = FormBorderStyle.None;
            Size = new Size(460, 340);
            ClientSize = new Size(460, 340);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(9, 13, 24);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            DoubleBuffered = true;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            bool installed = InstallerCore.IsInstalled();

            closeLbl = new Label();
            closeLbl.Text = "\u2715";
            closeLbl.Font = new Font("Segoe UI", 10.5f);
            closeLbl.ForeColor = Color.FromArgb(100, 116, 139);
            closeLbl.BackColor = Color.Transparent;
            closeLbl.Size = new Size(30, 30);
            closeLbl.Location = new Point(418, 12);
            closeLbl.TextAlign = ContentAlignment.MiddleCenter;
            closeLbl.Cursor = Cursors.Hand;
            closeLbl.MouseEnter += delegate { closeLbl.ForeColor = Color.FromArgb(226, 232, 240); };
            closeLbl.MouseLeave += delegate { closeLbl.ForeColor = Color.FromArgb(100, 116, 139); };
            closeLbl.Click += delegate
            {
                if (!busy)
                {
                    Close();
                }
            };
            Controls.Add(closeLbl);

            iconBox = new PictureBox();
            iconBox.Size = new Size(68, 68);
            iconBox.Location = new Point(196, 36);
            iconBox.SizeMode = PictureBoxSizeMode.Zoom;
            iconBox.BackColor = Color.Transparent;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.ResourcePng))
            {
                if (s != null)
                {
                    iconBox.Image = Image.FromStream(s);
                }
            }
            iconBox.MouseDown += OnDragDown;
            Controls.Add(iconBox);

            titleLbl = new Label();
            titleLbl.UseMnemonic = false;
            titleLbl.Text = "Second Screen";
            titleLbl.Font = new Font("Segoe UI Semibold", 17.5f);
            titleLbl.ForeColor = Color.White;
            titleLbl.BackColor = Color.Transparent;
            titleLbl.Size = new Size(404, 34);
            titleLbl.Location = new Point(28, 114);
            titleLbl.TextAlign = ContentAlignment.MiddleCenter;
            titleLbl.MouseDown += OnDragDown;
            Controls.Add(titleLbl);

            statusLbl = new Label();
            statusLbl.UseMnemonic = false;
            statusLbl.Text = installed ? "Installed (v2.0) \u2022 Ready" : "Wired & Wireless Display";
            statusLbl.Font = new Font("Segoe UI", 9.6f);
            statusLbl.ForeColor = Color.FromArgb(148, 163, 184);
            statusLbl.BackColor = Color.Transparent;
            statusLbl.Size = new Size(404, 24);
            statusLbl.Location = new Point(28, 152);
            statusLbl.TextAlign = ContentAlignment.MiddleCenter;
            statusLbl.MouseDown += OnDragDown;
            Controls.Add(statusLbl);

            progress = new BigProgress();
            progress.Location = new Point(40, 190);
            progress.Size = new Size(380, 14);
            progress.Value = 0;
            Controls.Add(progress);

            primaryBtn = new GlowPillButton();
            primaryBtn.Location = new Point(135, 226);
            primaryBtn.Size = new Size(190, 44);
            primaryBtn.Text = installed ? "Reinstall" : "Install";
            primaryBtn.Click += OnPrimaryClick;
            Controls.Add(primaryBtn);

            uninstallLbl = new Label();
            uninstallLbl.Text = "Uninstall";
            uninstallLbl.Font = new Font("Segoe UI", 9f);
            uninstallLbl.ForeColor = Color.FromArgb(100, 116, 139);
            uninstallLbl.BackColor = Color.Transparent;
            uninstallLbl.Size = new Size(100, 24);
            uninstallLbl.Location = new Point(180, 286);
            uninstallLbl.TextAlign = ContentAlignment.MiddleCenter;
            uninstallLbl.Cursor = Cursors.Hand;
            uninstallLbl.Visible = installed;
            uninstallLbl.MouseEnter += delegate { uninstallLbl.ForeColor = Color.FromArgb(248, 113, 113); };
            uninstallLbl.MouseLeave += delegate { uninstallLbl.ForeColor = Color.FromArgb(100, 116, 139); };
            uninstallLbl.Click += OnUninstallClick;
            Controls.Add(uninstallLbl);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int val = 2;
                DwmSetWindowAttribute(Handle, 33, ref val, 4);
            }
            catch
            {
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(-40, -95, 540, 250);
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(rect);
                using (PathGradientBrush brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = Color.FromArgb(42, 14, 116, 144);
                    brush.SurroundColors = new Color[] { Color.FromArgb(0, 9, 13, 24) };
                    e.Graphics.FillPath(brush, path);
                }
            }
            using (Pen pen = new Pen(Color.FromArgb(30, 58, 95), 1f))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            OnDragDown(this, e);
        }

        private void OnDragDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                ReleaseCapture();
                SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
            }
        }

        private void UpdateProgress(int pct, string msg)
        {
            if (IsHandleCreated)
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    statusLbl.ForeColor = Color.FromArgb(45, 212, 191);
                    statusLbl.Text = msg;
                    progress.Value = pct;
                });
            }
        }

        private void OnPrimaryClick(object sender, EventArgs e)
        {
            if (busy)
            {
                return;
            }

            if (installedNow)
            {
                string dir = InstallerCore.GetInstalledDir();
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(dir, "SecondScreen.exe"));
                psi.WorkingDirectory = dir;
                Process.Start(psi);
                Close();
                return;
            }

            busy = true;
            primaryBtn.Enabled = false;
            uninstallLbl.Enabled = false;
            progress.Value = 6;

            Thread t = new Thread(delegate()
            {
                try
                {
                    InstallerCore.Install(UpdateProgress, Program.DefaultInstallDir);
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        installedNow = true;
                        primaryBtn.Text = "Launch";
                        primaryBtn.Enabled = true;
                        uninstallLbl.Visible = true;
                        uninstallLbl.Enabled = true;
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        progress.Value = 0;
                        statusLbl.ForeColor = Color.FromArgb(248, 113, 113);
                        statusLbl.Text = ex.Message;
                        primaryBtn.Enabled = true;
                        uninstallLbl.Enabled = true;
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            if (busy)
            {
                return;
            }

            if (MessageBox.Show(
                "Remove Second Screen and its shortcuts?",
                "Uninstall Second Screen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            busy = true;
            primaryBtn.Enabled = false;
            uninstallLbl.Enabled = false;

            Thread t = new Thread(delegate()
            {
                InstallerCore.Uninstall(UpdateProgress);
                BeginInvoke((MethodInvoker)delegate
                {
                    busy = false;
                    installedNow = false;
                    progress.Value = 0;
                    statusLbl.ForeColor = Color.FromArgb(148, 163, 184);
                    statusLbl.Text = "Uninstalled";
                    primaryBtn.Text = "Install";
                    primaryBtn.Enabled = true;
                    uninstallLbl.Visible = false;
                });
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
