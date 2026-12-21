// =============================================================================
// RECONSTRUCTED SOURCE FILE
// =============================================================================
// Recovered by reverse engineering PhoneLink.exe (extracted from
// PhoneLink_Setup.exe, Assembly PhoneLink, Version=1.0.0.0) via CIL
// disassembly and reflection metadata inspection.
//
// Original C# source was not present on disk. Behavior, types, signatures, and
// string literals match the compiled .NET Framework 4.0 executable.
// =============================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Phone Link")]
[assembly: AssemblyDescription("Zero-window wireless & wired Phone Link launcher")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace PhoneLinkApp
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string appDir = AppDomain.CurrentDomain.BaseDirectory;
            string scriptPath = Path.Combine(appDir, "mirror_phone.py");
            if (!File.Exists(scriptPath))
            {
                MessageBox.Show(
                    "Missing mirror_phone.py in:\n" + appDir,
                    "Phone Link",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }

            string pythonExe = FindPythonExe();
            if (string.IsNullOrEmpty(pythonExe))
            {
                MessageBox.Show(
                    "Python 3 was not found on this PC.\nPlease run PhoneLink_Setup.exe to configure dependencies.",
                    "Phone Link",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }

            string extraArgs = BuildArgs(args);
            string icoPath = Path.Combine(appDir, "PhoneLink.ico");
            NotifyIcon tray = null;

            try
            {
                tray = new NotifyIcon();
                tray.Text = "Phone Link - Connecting...";
                tray.Icon = File.Exists(icoPath)
                    ? new Icon(icoPath)
                    : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                tray.Visible = true;
            }
            catch
            {
                if (tray != null)
                {
                    tray.Dispose();
                    tray = null;
                }
            }

            string statusFile = Path.Combine(
                Path.GetTempPath(),
                "PhoneLinkStatus_" + Guid.NewGuid().ToString("N") + ".txt");

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = pythonExe;
                psi.Arguments = string.IsNullOrEmpty(extraArgs)
                    ? string.Format("\"{0}\" --status-file \"{1}\"", scriptPath, statusFile)
                    : string.Format("\"{0}\" {1} --status-file \"{2}\"", scriptPath, extraArgs, statusFile);
                psi.WorkingDirectory = appDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;

                using (Process proc = Process.Start(psi))
                {
                    while (!proc.WaitForExit(35))
                    {
                        Application.DoEvents();
                    }

                    if (tray != null)
                    {
                        tray.Visible = false;
                        tray.Dispose();
                        tray = null;
                    }

                    if (proc.ExitCode != 0)
                    {
                        string errMsg = "";
                        try
                        {
                            if (File.Exists(statusFile))
                            {
                                errMsg = File.ReadAllText(statusFile, Encoding.UTF8).Trim();
                                if (errMsg.StartsWith("ERR|"))
                                {
                                    errMsg = errMsg.Substring(4);
                                }
                            }
                        }
                        catch
                        {
                        }

                        if (string.IsNullOrEmpty(errMsg))
                        {
                            errMsg = "Could not start Phone Link (exit code " + proc.ExitCode + ").";
                        }

                        MessageBox.Show(errMsg, "Phone Link", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return proc.ExitCode;
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                    tray = null;
                }
                MessageBox.Show(
                    "Failed to launch Phone Link:\n" + ex.Message,
                    "Phone Link",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
            finally
            {
                try
                {
                    if (File.Exists(statusFile))
                    {
                        File.Delete(statusFile);
                    }
                }
                catch
                {
                }

                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                }
            }
        }

        private static string BuildArgs(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return "";
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(" ");
                }
                string a = args[i];
                if (a.IndexOf(' ') >= 0)
                {
                    sb.Append("\"").Append(a).Append("\"");
                }
                else
                {
                    sb.Append(a);
                }
            }
            return sb.ToString();
        }

        private static string FindPythonExe()
        {
            string[] exeNames = new string[] { "pythonw.exe", "python.exe" };
            RegistryKey[] roots = new RegistryKey[] { Registry.CurrentUser, Registry.LocalMachine };
            string[] subKeys = new string[] { @"Software\Python\PythonCore", @"Software\WOW6432Node\Python\PythonCore" };

            for (int e = 0; e < exeNames.Length; e++)
            {
                string exeName = exeNames[e];
                string localPy = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"Programs\Python\Python312\" + exeName);
                if (File.Exists(localPy))
                {
                    return localPy;
                }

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
                                            string cand = Path.Combine(dir, exeName);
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
                        string cand = Path.Combine(trimmed, exeName);
                        if (File.Exists(cand))
                        {
                            return cand;
                        }
                    }
                    catch
                    {
                    }
                }
            }

            return null;
        }
    }
}
