using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace Rikeoware.Services;

public static class InstallService
{
    private const string UninstallRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Rikeoware";

    public static bool IsUninstallRequested(string[]? args)
    {
        if (args is null || args.Length == 0) return false;
        return args.Any(a => string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsPortableOrNoInstallRequested(string[]? args)
    {
        if (args is null || args.Length == 0) return false;
        return args.Any(a => string.Equals(a, "--portable", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "--no-install", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/portable", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsForceInstallRequested(string[]? args)
    {
        if (args is null || args.Length == 0) return false;
        return args.Any(a => string.Equals(a, "--force-install", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/force-install", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsSilentRequested(string[]? args)
    {
        if (args is null || args.Length == 0) return false;
        return args.Any(a => string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "-s", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsRunningFromInstalledLocation()
    {
        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe)) return false;

        try
        {
            var fullCurrent = Path.GetFullPath(currentExe);
            var fullTarget = Path.GetFullPath(AppPaths.InstallExePath);
            return string.Equals(fullCurrent, fullTarget, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    public static bool IsDevOrTestEnvironment()
    {
        if (Debugger.IsAttached) return true;
        if (string.Equals(Environment.GetEnvironmentVariable("RIKEOWARE_DEV"), "1", StringComparison.OrdinalIgnoreCase)) return true;

        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe)) return true;

        var exeName = Path.GetFileName(currentExe);
        if (string.Equals(exeName, "testhost.exe", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(exeName, "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Detect if running from build output folder
        if (currentExe.Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase) ||
            currentExe.Contains(@"/bin/Debug/", StringComparison.OrdinalIgnoreCase) ||
            currentExe.Contains(@"\bin\Release\", StringComparison.OrdinalIgnoreCase) ||
            currentExe.Contains(@"/bin/Release/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Detect if running from within the development repository workspace
        return IsInsideRepositoryWorkspace(Path.GetDirectoryName(currentExe)) ||
               IsInsideRepositoryWorkspace(AppDomain.CurrentDomain.BaseDirectory);
    }

    public static bool IsInsideRepositoryWorkspace(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return false;

        try
        {
            var dir = new DirectoryInfo(directory);
            for (int depth = 0; depth < 10 && dir != null; depth++, dir = dir.Parent)
            {
                var slnPath = Path.Combine(dir.FullName, "Rikeoware.sln");
                var csprojPath = Path.Combine(dir.FullName, "src", "Rikeoware", "Rikeoware.csproj");
                if (File.Exists(slnPath) && File.Exists(csprojPath))
                {
                    return true;
                }
            }
        }
        catch { }

        return false;
    }

    public static bool ShouldInstall(string[]? args)
    {
        if (IsPortableOrNoInstallRequested(args)) return false;

        if (IsRunningFromInstalledLocation())
        {
            if (IsForceInstallRequested(args))
            {
                EnsureShortcuts();
            }
            return false;
        }

        if (IsForceInstallRequested(args)) return true;
        if (IsDevOrTestEnvironment()) return false;

        return true;
    }

    public static bool PerformInstallAndRelaunch(string[]? args)
    {
        var currentExe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExe) || !File.Exists(currentExe)) return false;

        try
        {
            Directory.CreateDirectory(AppPaths.InstallDirectory);
            var targetExe = AppPaths.InstallExePath;

            if (string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
            {
                EnsureShortcuts();
                RegisterUninstallEntry();
                return false;
            }

            // Downgrade protection: if targetExe already exists, do not overwrite if it is newer
            if (File.Exists(targetExe) && !IsForceInstallRequested(args))
            {
                var currentVer = GetExecutableVersion(currentExe);
                var targetVer = GetExecutableVersion(targetExe);

                bool targetIsNewer = targetVer > currentVer;
                bool targetIsFresher = targetVer == currentVer && File.GetLastWriteTimeUtc(targetExe) > File.GetLastWriteTimeUtc(currentExe);

                if (targetIsNewer || targetIsFresher)
                {
                    EnsureShortcuts();
                    RegisterUninstallEntry();

                    var launchPsi = new ProcessStartInfo
                    {
                        FileName = targetExe,
                        WorkingDirectory = AppPaths.InstallDirectory,
                        UseShellExecute = true
                    };
                    ForwardArguments(launchPsi, args);
                    Process.Start(launchPsi);
                    return true;
                }
            }

            // Polite check: terminate any other running Rikeoware instances
            TerminateOtherInstances();

            // Deploy binary to user-level Programs folder with retry
            bool copied = false;
            Exception? copyEx = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    File.Copy(currentExe, targetExe, overwrite: true);
                    copied = true;
                    break;
                }
                catch (IOException ex)
                {
                    copyEx = ex;
                    Thread.Sleep(200);
                }
            }
            if (!copied && copyEx != null)
            {
                throw copyEx;
            }

            // Create desktop and start menu shortcuts
            EnsureShortcuts();

            // Register in Windows Programs and Features (Add/Remove Programs)
            RegisterUninstallEntry();

            // Spawn the installed executable
            var psi = new ProcessStartInfo
            {
                FileName = targetExe,
                WorkingDirectory = AppPaths.InstallDirectory,
                UseShellExecute = true
            };

            ForwardArguments(psi, args);

            Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            if (!IsSilentRequested(args))
            {
                MessageBox.Show(
                    $"Nao foi possivel concluir a instalacao automatica:\n\n{ex.Message}\n\nO aplicativo continuara a ser executado no local atual.",
                    "Rikeoware",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            return false;
        }
    }

    public static void EnsureShortcuts()
    {
        var targetExe = AppPaths.InstallExePath;
        var workingDir = AppPaths.InstallDirectory;
        const string description = "Rikeoware Roblox Suite";

        if (!File.Exists(targetExe)) return;

        try
        {
            CreateShortcut(AppPaths.StartMenuShortcutPath, targetExe, description, workingDir, targetExe);
        }
        catch { }

        try
        {
            CreateShortcut(AppPaths.DesktopShortcutPath, targetExe, description, workingDir, targetExe);
        }
        catch { }

        try
        {
            RegisterUninstallEntry();
        }
        catch { }
    }

    public static bool CreateShortcut(string shortcutPath, string targetPath, string description, string? workingDir = null, string? iconPath = null, string? arguments = null)
    {
        IShellLinkW? link = null;
        try
        {
            var dir = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            link = (IShellLinkW)new ShellLinkClass();
            link.SetPath(targetPath);
            link.SetDescription(description);
            link.SetWorkingDirectory(workingDir ?? Path.GetDirectoryName(targetPath) ?? string.Empty);
            link.SetArguments(arguments ?? string.Empty);
            if (!string.IsNullOrEmpty(iconPath))
            {
                link.SetIconLocation(iconPath, 0);
            }
            ((IPersistFile)link).Save(shortcutPath, true);
            return true;
        }
        catch
        {
            // Fallback via WScript.Shell COM
            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType != null)
                {
                    dynamic shell = Activator.CreateInstance(shellType)!;
                    dynamic shortcut = shell.CreateShortcut(shortcutPath);
                    shortcut.TargetPath = targetPath;
                    shortcut.WorkingDirectory = workingDir ?? Path.GetDirectoryName(targetPath) ?? string.Empty;
                    shortcut.Description = description;
                    shortcut.Arguments = arguments ?? string.Empty;
                    if (!string.IsNullOrEmpty(iconPath))
                    {
                        shortcut.IconLocation = iconPath + ",0";
                    }
                    shortcut.Save();
                    return true;
                }
            }
            catch { }
            return false;
        }
        finally
        {
            if (link != null)
            {
                try { Marshal.FinalReleaseComObject(link); } catch { }
            }
        }
    }

    public static void RegisterUninstallEntry()
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(UninstallRegistryKey);
            if (key == null) return;

            var targetExe = AppPaths.InstallExePath;
            var installDir = AppPaths.InstallDirectory;

            key.SetValue("DisplayName", "Rikeoware Roblox Suite");
            key.SetValue("DisplayVersion", "1.0.2");
            key.SetValue("Publisher", "Rikeoware");
            key.SetValue("InstallLocation", installDir);
            key.SetValue("DisplayIcon", targetExe);
            key.SetValue("UninstallString", $"\"{targetExe}\" --uninstall");
            key.SetValue("QuietUninstallString", $"\"{targetExe}\" --uninstall --silent");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);

            try
            {
                if (File.Exists(targetExe))
                {
                    var fileInfo = new FileInfo(targetExe);
                    key.SetValue("EstimatedSize", (int)(fileInfo.Length / 1024), RegistryValueKind.DWord);
                }
            }
            catch { }
        }
        catch { }
    }

    public static void RemoveUninstallEntry()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(UninstallRegistryKey, false);
        }
        catch { }
    }

    public static void Uninstall(string[]? args = null)
    {
        try
        {
            // 1. Remove shortcuts
            if (File.Exists(AppPaths.StartMenuShortcutPath))
            {
                try { File.Delete(AppPaths.StartMenuShortcutPath); } catch { }
            }
            if (File.Exists(AppPaths.DesktopShortcutPath))
            {
                try { File.Delete(AppPaths.DesktopShortcutPath); } catch { }
            }

            // 2. Remove startup entry
            StartupService.RemoveStartupEntry();

            // 3. Remove URL protocol registrations
            if (RobloxProtocolInterceptor.IsRikeowareOwned())
                RobloxProtocolInterceptor.Restore();
            ProtocolService.Unregister();

            // 4. Remove Add/Remove Programs entry
            RemoveUninstallEntry();

            // 5. If running from inside the install directory, clean up via self-deleting cmd
            var currentExe = Environment.ProcessPath;
            if (IsRunningFromInstalledLocation() ||
                (!string.IsNullOrEmpty(currentExe) && currentExe.StartsWith(AppPaths.InstallDirectory, StringComparison.OrdinalIgnoreCase)))
            {
                var cmd = $"/C ping 127.0.0.1 -n 3 > nul & rmdir /s /q \"{AppPaths.InstallDirectory}\"";
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = cmd,
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    WindowStyle = ProcessWindowStyle.Hidden
                });
            }
            else if (Directory.Exists(AppPaths.InstallDirectory))
            {
                try { Directory.Delete(AppPaths.InstallDirectory, true); } catch { }
            }

            if (!IsSilentRequested(args))
            {
                MessageBox.Show(
                    "Rikeoware foi desinstalado com sucesso deste computador.",
                    "Rikeoware",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }
        catch (Exception ex)
        {
            if (!IsSilentRequested(args))
            {
                MessageBox.Show(
                    $"Erro durante a desinstalacao: {ex.Message}",
                    "Rikeoware",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }

    private static void TerminateOtherInstances()
    {
        try
        {
            var currentPid = Environment.ProcessId;
            foreach (var p in Process.GetProcessesByName("Rikeoware"))
            {
                try
                {
                    if (p.Id != currentPid)
                    {
                        p.Kill();
                        p.WaitForExit(2000);
                    }
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
    }

    public static Version GetExecutableVersion(string exePath)
    {
        try
        {
            if (File.Exists(exePath))
            {
                var fvi = FileVersionInfo.GetVersionInfo(exePath);
                if (Version.TryParse(fvi.FileVersion, out var v)) return v;
                if (Version.TryParse(fvi.ProductVersion?.Split('+')[0], out var pv)) return pv;
            }
        }
        catch { }
        return new Version(0, 0, 0, 0);
    }

    private static void ForwardArguments(ProcessStartInfo psi, string[]? args)
    {
        if (args is null || args.Length == 0) return;
        var forwarded = args.Where(a =>
            !string.Equals(a, "--force-install", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(a, "/force-install", StringComparison.OrdinalIgnoreCase));
        var argString = string.Join(" ", forwarded.Select(a => $"\"{a}\""));
        if (!string.IsNullOrWhiteSpace(argString))
        {
            psi.Arguments = argString;
        }
    }

    #region Shell COM Interfaces
    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLinkClass { }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, out IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out short pwHotkey);
        void SetHotkey(short wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("0000010b-0000-0000-C000-000000000046")]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        void IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder ppszFileName);
    }
    #endregion
}
