// =============================================================================
// RECONSTRUCTED SOURCE FILE
// =============================================================================
// Recovered by reverse engineering the compiled .NET Framework 4.0 binary
// (SecondScreen_Windows_Setup.exe, Assembly SecondScreen_Windows_Setup,
// Version=2.0.0.0) via CIL disassembly and reflection metadata inspection.
//
// Original C# source files for SecondScreen_Windows_Setup.exe were not present
// on disk. Classes, methods, fields, constants, UI layout/colors, and string
// literals match the compiled executable; original comments, formatting, and
// compiler-internal lambda/local variable names cannot be recovered.
//
// Requires embedded resources at compile time:
//   - SecondScreen.payload.zip
//   - SecondScreen.icon.png
// =============================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Second Screen Setup")]
[assembly: AssemblyDescription("Classic Windows setup wizard for Second Screen")]
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.0")]

namespace SecondScreenClassicSetup
{
    internal static class Program
    {
        internal const string AppName = "Second Screen";
        internal const string AppVersion = "2.0.0";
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
                    ClassicInstaller.Install(null, DefaultInstallDir);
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
                    ClassicInstaller.Uninstall(null);
                    MessageBox.Show("Second Screen has been uninstalled.", "Second Screen Setup", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return 0;
            }

            Application.Run(new ClassicWizardForm());
            return 0;
        }
    }

    internal static class ClassicInstaller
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

            report(10, "Stopping active session...");
            StopRunningSecondScreen();

            report(30, "Copying program files...");
            Directory.CreateDirectory(installDir);

            using (Stream payloadStream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.ResourcePayload))
            {
                if (payloadStream == null)
                {
                    throw new InvalidOperationException("Embedded payload missing.");
                }

                string tempZip = Path.Combine(
                    Path.GetTempPath(),
                    "SecondScreenWiz_" + Guid.NewGuid().ToString("N") + ".zip");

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
            string installedSetup = Path.Combine(installDir, "SecondScreen_Windows_Setup.exe");
            if (!string.Equals(Path.GetFullPath(selfExe), Path.GetFullPath(installedSetup), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(selfExe, installedSetup, true);
            }

            report(52, "Checking virtual display driver...");
            if (!IsDriverAndModesReady())
            {
                string driverExe = Path.Combine(installDir, @"driver\parsec-vdd-0.45.0.0.exe");
                if (!File.Exists(driverExe))
                {
                    throw new FileNotFoundException("Bundled virtual display driver missing.", driverExe);
                }
                report(60, "Installing virtual display driver...");
                InstallDriverElevated(driverExe, installDir);
            }
            report(72, "Virtual display driver verified.");

            report(78, "Verifying Python and PyAV runtime...");
            EnsurePythonAndPyAv(delegate(string msg)
            {
                report(82, msg);
            });

            report(90, "Creating Desktop & Start Menu shortcuts...");
            string targetExe = Path.Combine(installDir, "SecondScreen.exe");
            string iconPath = Path.Combine(installDir, "SecondScreen.ico");
            string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Second Screen.lnk");
            string programsLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Second Screen.lnk");

            CreateShortcut(desktopLnk, targetExe, installDir, iconPath, "Wired USB & Wireless Extended Second Screen");
            CreateShortcut(programsLnk, targetExe, installDir, iconPath, "Wired USB & Wireless Extended Second Screen");
            RegisterUninstallEntry(installDir, installedSetup, iconPath);

            report(100, "Installation complete.");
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

    internal sealed class ClassicWizardForm : Form
    {
        private TextBox folderBox;
        private Button browseBtn;
        private Label statusLbl;
        private ProgressBar progressBar;
        private CheckBox launchChk;
        private Button uninstallBtn;
        private Button installBtn;
        private Button cancelBtn;
        private bool busy;
        private bool completed;

        public ClassicWizardForm()
        {
            Text = "Second Screen Setup";
            ClientSize = new Size(500, 355);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            bool installed = ClassicInstaller.IsInstalled();

            Panel headerPanel = new Panel();
            headerPanel.Location = new Point(0, 0);
            headerPanel.Size = new Size(500, 66);
            headerPanel.BackColor = Color.White;
            Controls.Add(headerPanel);

            Label titleLbl = new Label();
            titleLbl.Text = "Second Screen 2.0 Setup Wizard";
            titleLbl.Font = new Font("Segoe UI Semibold", 11.5f);
            titleLbl.Location = new Point(20, 12);
            titleLbl.Size = new Size(340, 26);
            headerPanel.Controls.Add(titleLbl);

            Label subtitleLbl = new Label();
            subtitleLbl.Text = "Setup will install Second Screen on your computer.";
            subtitleLbl.ForeColor = Color.FromArgb(90, 90, 90);
            subtitleLbl.Location = new Point(20, 37);
            subtitleLbl.Size = new Size(360, 21);
            headerPanel.Controls.Add(subtitleLbl);

            PictureBox iconBox = new PictureBox();
            iconBox.Location = new Point(436, 11);
            iconBox.Size = new Size(44, 44);
            iconBox.SizeMode = PictureBoxSizeMode.Zoom;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Program.ResourcePng))
            {
                if (s != null)
                {
                    iconBox.Image = Image.FromStream(s);
                }
            }
            headerPanel.Controls.Add(iconBox);

            Panel bodyPanel = new Panel();
            bodyPanel.Location = new Point(0, 66);
            bodyPanel.Size = new Size(500, 236);
            Controls.Add(bodyPanel);

            Label destLbl = new Label();
            destLbl.Text = "Destination Folder:";
            destLbl.Location = new Point(22, 28);
            destLbl.Size = new Size(140, 21);
            bodyPanel.Controls.Add(destLbl);

            folderBox = new TextBox();
            folderBox.Text = Program.DefaultInstallDir;
            folderBox.Location = new Point(22, 52);
            folderBox.Size = new Size(360, 23);
            bodyPanel.Controls.Add(folderBox);

            browseBtn = new Button();
            browseBtn.Text = "Browse...";
            browseBtn.Location = new Point(390, 50);
            browseBtn.Size = new Size(86, 26);
            browseBtn.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.SelectedPath = folderBox.Text;
                    if (fbd.ShowDialog() == DialogResult.OK)
                    {
                        folderBox.Text = fbd.SelectedPath;
                    }
                }
            };
            bodyPanel.Controls.Add(browseBtn);

            statusLbl = new Label();
            statusLbl.UseMnemonic = false;
            statusLbl.Text = "Click Install to continue.";
            statusLbl.Location = new Point(22, 112);
            statusLbl.Size = new Size(454, 22);
            bodyPanel.Controls.Add(statusLbl);

            progressBar = new ProgressBar();
            progressBar.Location = new Point(22, 140);
            progressBar.Size = new Size(454, 22);
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            bodyPanel.Controls.Add(progressBar);

            launchChk = new CheckBox();
            launchChk.Text = "Launch Second Screen";
            launchChk.Checked = true;
            launchChk.Location = new Point(22, 178);
            launchChk.Size = new Size(180, 22);
            bodyPanel.Controls.Add(launchChk);

            Panel footerPanel = new Panel();
            footerPanel.Location = new Point(0, 303);
            footerPanel.Size = new Size(500, 52);
            footerPanel.BackColor = Color.FromArgb(245, 245, 245);
            Controls.Add(footerPanel);

            uninstallBtn = new Button();
            uninstallBtn.Text = "Uninstall";
            uninstallBtn.Location = new Point(16, 13);
            uninstallBtn.Size = new Size(88, 28);
            uninstallBtn.Visible = installed;
            uninstallBtn.Click += OnUninstallClick;
            footerPanel.Controls.Add(uninstallBtn);

            installBtn = new Button();
            installBtn.Text = installed ? "Reinstall" : "Install";
            installBtn.Location = new Point(300, 13);
            installBtn.Size = new Size(90, 28);
            installBtn.Click += OnInstallClick;
            footerPanel.Controls.Add(installBtn);

            cancelBtn = new Button();
            cancelBtn.Text = "Cancel";
            cancelBtn.Location = new Point(398, 13);
            cancelBtn.Size = new Size(86, 28);
            cancelBtn.Click += delegate
            {
                if (!busy)
                {
                    Close();
                }
            };
            footerPanel.Controls.Add(cancelBtn);
        }

        private void SetProgress(int pct, string msg)
        {
            if (IsHandleCreated)
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    statusLbl.Text = msg;
                    progressBar.Value = Math.Max(0, Math.Min(100, pct));
                });
            }
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            if (busy)
            {
                return;
            }

            if (completed)
            {
                if (launchChk.Checked)
                {
                    string dir = folderBox.Text.Trim();
                    ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(dir, "SecondScreen.exe"));
                    psi.WorkingDirectory = dir;
                    Process.Start(psi);
                }
                Close();
                return;
            }

            string targetDir = folderBox.Text.Trim();
            busy = true;
            folderBox.Enabled = false;
            browseBtn.Enabled = false;
            installBtn.Enabled = false;
            uninstallBtn.Enabled = false;
            cancelBtn.Enabled = false;

            Thread t = new Thread(delegate()
            {
                try
                {
                    ClassicInstaller.Install(SetProgress, targetDir);
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        completed = true;
                        installBtn.Text = "Finish";
                        installBtn.Enabled = true;
                        uninstallBtn.Visible = true;
                        uninstallBtn.Enabled = true;
                        cancelBtn.Enabled = true;
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        busy = false;
                        statusLbl.Text = "Error: " + ex.Message;
                        folderBox.Enabled = true;
                        browseBtn.Enabled = true;
                        installBtn.Enabled = true;
                        uninstallBtn.Enabled = true;
                        cancelBtn.Enabled = true;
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
                "Remove Second Screen and its Desktop & Start Menu shortcuts?",
                "Uninstall Second Screen",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            busy = true;
            installBtn.Enabled = false;
            uninstallBtn.Enabled = false;
            cancelBtn.Enabled = false;

            Thread t = new Thread(delegate()
            {
                ClassicInstaller.Uninstall(SetProgress);
                BeginInvoke((MethodInvoker)delegate
                {
                    busy = false;
                    completed = false;
                    progressBar.Value = 0;
                    statusLbl.Text = "Uninstalled.";
                    installBtn.Text = "Install";
                    installBtn.Enabled = true;
                    uninstallBtn.Visible = false;
                    cancelBtn.Enabled = true;
                });
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
