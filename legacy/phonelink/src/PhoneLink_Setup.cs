// =============================================================================
// RECONSTRUCTED SOURCE FILE
// =============================================================================
// Recovered by reverse engineering PhoneLink_Setup.exe (Assembly
// PhoneLink_Setup, Version=1.0.0.0) via CIL disassembly and reflection
// metadata inspection.
//
// Original C# source was not present on disk. Behavior, types, signatures, UI
// layout/colors, P/Invokes, and string literals match the compiled binary.
//
// Requires embedded resources at compile time:
//   - PhoneLink.payload.zip
//   - PhoneLink.icon.png
// =============================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Phone Link Setup")]
[assembly: AssemblyDescription("Installer for Phone Link (Wired USB + Wireless)")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace PhoneLinkSetup
{
    internal static class Program
    {
        internal const string AppName = "Phone Link";
        internal const string AppVersion = "1.0";
        internal const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PhoneLink";
        internal const string ResourcePayload = "PhoneLink.payload.zip";
        internal const string ResourcePng = "PhoneLink.icon.png";

        internal static string InstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\Phone Link");
            }
        }

        internal static bool IsInstalled()
        {
            return File.Exists(Path.Combine(InstallDir, "PhoneLink.exe"));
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
                string err;
                if (!RunSilentInstall(out err))
                {
                    MessageBox.Show(err, "Phone Link Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                return 0;
            }

            if (quietUninstall)
            {
                if (MessageBox.Show(
                    "Remove Phone Link and its Desktop & Start Menu shortcuts?",
                    "Uninstall Phone Link",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    RunUninstall();
                    MessageBox.Show("Phone Link has been uninstalled.", "Phone Link Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }

            Application.Run(new Design1Form());
            return 0;
        }

        internal static bool RunSilentInstall(out string error)
        {
            try
            {
                ExtractPayload(InstallDir, null);
                EnsurePythonRuntime(null);
                CreateShortcuts(InstallDir);
                RegisterUninstaller(InstallDir);
                error = null;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        internal static void ExtractPayload(string targetDir, Action<string, int> progress)
        {
            if (progress != null)
            {
                progress("Stopping running Phone Link...", 18);
            }
            StopRunningProcesses(targetDir);

            if (progress != null)
            {
                progress("Extracting files...", 45);
            }
            Directory.CreateDirectory(targetDir);

            using (Stream payloadStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePayload))
            {
                if (payloadStream == null)
                {
                    throw new InvalidOperationException("Embedded payload missing.");
                }

                string tempZip = Path.Combine(
                    Path.GetTempPath(),
                    "PhoneLinkPayload_" + Guid.NewGuid().ToString("N") + ".zip");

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
                            string destPath = Path.GetFullPath(Path.Combine(targetDir, entry.FullName.Replace('/', '\\')));
                            string fullRoot = Path.GetFullPath(targetDir).TrimEnd(new char[] { '\\' }) + "\\";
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
            string installedSetup = Path.Combine(targetDir, "PhoneLink_Setup.exe");
            if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(installedSetup), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, installedSetup, true);
            }
        }

        internal static void EnsurePythonRuntime(Action<string, int> progress)
        {
            if (progress != null)
            {
                progress("Checking runtime...", 72);
            }

            if (!string.IsNullOrEmpty(FindPythonExe()))
            {
                return;
            }

            if (progress != null)
            {
                progress("Installing Python 3.12...", 78);
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "winget";
            psi.Arguments = "install -e --id Python.Python.3.12 --accept-package-agreements --accept-source-agreements --silent";
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;

            using (Process proc = Process.Start(psi))
            {
                if (proc != null)
                {
                    proc.WaitForExit(180000);
                }
            }

            if (string.IsNullOrEmpty(FindPythonExe()))
            {
                throw new InvalidOperationException("Python 3 is required and could not be installed automatically.");
            }
        }

        internal static void CreateShortcuts(string targetDir)
        {
            string exePath = Path.Combine(targetDir, "PhoneLink.exe");
            string icoPath = Path.Combine(targetDir, "PhoneLink.ico");
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Phone Link.lnk");
            string programsLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Phone Link.lnk");

            CreateLnk(desktopLnk, exePath, targetDir, icoPath, "Open Phone Link wirelessly or over USB");
            CreateLnk(programsLnk, exePath, targetDir, icoPath, "Open Phone Link wirelessly or over USB");
        }

        private static void CreateLnk(string lnkPath, string targetExe, string workDir, string icoPath, string desc)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lnkPath));
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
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

        internal static void RegisterUninstaller(string targetDir)
        {
            string setupExe = Path.Combine(targetDir, "PhoneLink_Setup.exe");
            string icoPath = Path.Combine(targetDir, "PhoneLink.ico");
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "Phone Link");
                key.SetValue("DisplayVersion", "1.0.0");
                key.SetValue("Publisher", "Gitesh");
                key.SetValue("InstallLocation", targetDir);
                key.SetValue("DisplayIcon", icoPath);
                key.SetValue("UninstallString", "\"" + setupExe + "\" /uninstall");
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        internal static void RunUninstall()
        {
            StopRunningProcesses(InstallDir);

            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Phone Link.lnk");
            string programsLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Phone Link.lnk");
            try { if (File.Exists(desktopLnk)) File.Delete(desktopLnk); } catch { }
            try { if (File.Exists(programsLnk)) File.Delete(programsLnk); } catch { }
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false); } catch { }

            if (Directory.Exists(InstallDir))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c timeout /t 2 /nobreak >nul & rmdir /s /q \"" + InstallDir + "\"";
                    psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.CreateNoWindow = true;
                    Process.Start(psi);
                }
                catch
                {
                }
            }
        }

        private static void StopRunningProcesses(string installDir)
        {
            string[] names = new string[] { "PhoneLink", "PhoneMirror", "scrcpy" };
            for (int n = 0; n < names.Length; n++)
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(names[n]);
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

            if (!string.IsNullOrEmpty(installDir))
            {
                try
                {
                    string prefix = Path.GetFullPath(installDir).TrimEnd(new char[] { '\\' }) + "\\";
                    Process[] adbs = Process.GetProcessesByName("adb");
                    for (int i = 0; i < adbs.Length; i++)
                    {
                        try
                        {
                            string fn = adbs[i].MainModule.FileName;
                            if (!string.IsNullOrEmpty(fn) && fn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            {
                                adbs[i].Kill();
                                adbs[i].WaitForExit(1500);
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

            Color c1 = Color.FromArgb(56, 212, 255);
            Color c2 = Color.FromArgb(10, 116, 234);
            if (!Enabled)
            {
                c1 = Color.FromArgb(30, 58, 82);
                c2 = Color.FromArgb(30, 58, 82);
            }
            else if (pressed)
            {
                c1 = Color.FromArgb(14, 165, 233);
                c2 = Color.FromArgb(7, 89, 196);
            }
            else if (hovered)
            {
                c1 = Color.FromArgb(103, 226, 255);
                c2 = Color.FromArgb(37, 142, 250);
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
                    Color.FromArgb(56, 212, 255),
                    Color.FromArgb(10, 116, 234),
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

            bool installed = Program.IsInstalled();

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
            closeLbl.Click += delegate { if (!busy) Close(); };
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
            titleLbl.Text = "Phone Link";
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
            statusLbl.Text = installed ? "Installed (v1.0) \u2022 Ready" : "Wired USB + Wireless Phone Link";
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
                    brush.CenterColor = Color.FromArgb(44, 14, 116, 200);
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

        private void OnPrimaryClick(object sender, EventArgs e)
        {
            if (busy)
            {
                return;
            }

            if (installedNow)
            {
                ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Program.InstallDir, "PhoneLink.exe"));
                psi.WorkingDirectory = Program.InstallDir;
                Process.Start(psi);
                Close();
                return;
            }

            busy = true;
            primaryBtn.Enabled = false;
            uninstallLbl.Enabled = false;
            progress.Value = 8;

            Thread t = new Thread(delegate()
            {
                try
                {
                    Action<string, int> report = delegate(string msg, int pct)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            statusLbl.ForeColor = Color.FromArgb(56, 189, 248);
                            statusLbl.Text = msg;
                            progress.Value = pct;
                        });
                    };

                    Program.ExtractPayload(Program.InstallDir, report);
                    Program.EnsurePythonRuntime(report);
                    report("Creating shortcuts...", 90);
                    Program.CreateShortcuts(Program.InstallDir);
                    Program.RegisterUninstaller(Program.InstallDir);
                    report("Installed (v1.0) \u2022 Ready to Launch", 100);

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
                "Remove Phone Link and its shortcuts?",
                "Uninstall Phone Link",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            Program.RunUninstall();
            installedNow = false;
            progress.Value = 0;
            statusLbl.ForeColor = Color.FromArgb(148, 163, 184);
            statusLbl.Text = "Uninstalled";
            primaryBtn.Text = "Install";
            uninstallLbl.Visible = false;
        }
    }
}
