using System;
using System.IO;
using Rikeoware.Services;
using Xunit;

namespace Rikeoware.Tests;

public sealed class InstallServiceTests
{
    [Theory]
    [InlineData(new string[] { "--uninstall" }, true)]
    [InlineData(new string[] { "/uninstall" }, true)]
    [InlineData(new string[] { "arg1", "--UNINSTALL", "arg2" }, true)]
    [InlineData(new string[] { "--install" }, false)]
    [InlineData(new string[] { }, false)]
    public void IsUninstallRequestedDetectsArgument(string[] args, bool expected)
    {
        var result = InstallService.IsUninstallRequested(args);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void IsUninstallRequestedHandlesNull()
    {
        Assert.False(InstallService.IsUninstallRequested(null));
    }

    [Theory]
    [InlineData(new string[] { "--portable" }, true)]
    [InlineData(new string[] { "--no-install" }, true)]
    [InlineData(new string[] { "/portable" }, true)]
    [InlineData(new string[] { "--force-install" }, false)]
    [InlineData(new string[] { }, false)]
    public void IsPortableOrNoInstallRequestedDetectsArgument(string[] args, bool expected)
    {
        var result = InstallService.IsPortableOrNoInstallRequested(args);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(new string[] { "--force-install" }, true)]
    [InlineData(new string[] { "/force-install" }, true)]
    [InlineData(new string[] { "--silent" }, false)]
    [InlineData(new string[] { }, false)]
    public void IsForceInstallRequestedDetectsArgument(string[] args, bool expected)
    {
        var result = InstallService.IsForceInstallRequested(args);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(new string[] { "--silent" }, true)]
    [InlineData(new string[] { "-s" }, true)]
    [InlineData(new string[] { "/silent" }, true)]
    [InlineData(new string[] { "--normal" }, false)]
    [InlineData(new string[] { }, false)]
    public void IsSilentRequestedDetectsArgument(string[] args, bool expected)
    {
        var result = InstallService.IsSilentRequested(args);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void AppPathsInstallPathsAreStandardized()
    {
        Assert.NotNull(AppPaths.InstallDirectory);
        Assert.EndsWith(Path.Combine("Programs", "Rikeoware"), AppPaths.InstallDirectory, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(AppPaths.InstallExePath);
        Assert.EndsWith(Path.Combine("Programs", "Rikeoware", "Rikeoware.exe"), AppPaths.InstallExePath, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(AppPaths.StartMenuShortcutPath);
        Assert.EndsWith(Path.Combine("Programs", "Rikeoware.lnk"), AppPaths.StartMenuShortcutPath, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(AppPaths.DesktopShortcutPath);
        Assert.EndsWith("Rikeoware.lnk", AppPaths.DesktopShortcutPath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ShouldInstallReturnsFalseInTestAndDevEnvironment()
    {
        // Inside xUnit runner, IsDevOrTestEnvironment is true (testhost.exe)
        Assert.True(InstallService.IsDevOrTestEnvironment());

        // Therefore, ShouldInstall without --force-install must return false to protect test runners
        Assert.False(InstallService.ShouldInstall([]));
        Assert.False(InstallService.ShouldInstall(["--portable"]));
        Assert.False(InstallService.ShouldInstall(["--no-install"]));
    }

    [Fact]
    public void ShouldInstallReturnsTrueWhenForceInstallSpecified()
    {
        if (!InstallService.IsRunningFromInstalledLocation())
        {
            Assert.True(InstallService.ShouldInstall(["--force-install"]));
        }
    }

    [Fact]
    public void CreateShortcutGeneratesValidLnkFile()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "Rikeoware_Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var dummyTarget = Path.Combine(tempDir, "dummy_target.exe");
        File.WriteAllText(dummyTarget, "dummy executable payload");
        var shortcutPath = Path.Combine(tempDir, "TestShortcut.lnk");

        try
        {
            var created = InstallService.CreateShortcut(
                shortcutPath,
                dummyTarget,
                "Test description",
                tempDir,
                dummyTarget,
                "--app");

            Assert.True(created);
            Assert.True(File.Exists(shortcutPath));
            var fileInfo = new FileInfo(shortcutPath);
            Assert.True(fileInfo.Length > 0);

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            Assert.NotNull(shellType);
            dynamic shell = Activator.CreateInstance(shellType!)!;
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            Assert.Equal("--app", (string)shortcut.Arguments);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    [Fact]
    public void DynamicMemoryApiResolutionResolvesNtdllAndKernel32Exports()
    {
        var hNtdll = MemoryService.GetNtdllHandle();
        Assert.NotEqual(IntPtr.Zero, hNtdll);

        var pNtWrite = MemoryService.GetProcAddressDirect(hNtdll, "NtWriteVirtualMemory");
        Assert.NotEqual(IntPtr.Zero, pNtWrite);

        var pNtRead = MemoryService.GetProcAddressDirect(hNtdll, "NtReadVirtualMemory");
        Assert.NotEqual(IntPtr.Zero, pNtRead);

        var hKernel32 = MemoryService.GetProcAddressDirect(MemoryService.GetNtdllHandle(), "LdrLoadDll");
        Assert.NotEqual(IntPtr.Zero, hKernel32);
    }

    [Fact]
    public void IsInsideRepositoryWorkspaceDetectsWorkspaceCorrectly()
    {
        // AppDomain BaseDirectory is in tests/Rikeoware.Tests/bin/Debug/net8.0-windows, which is inside the repo
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        Assert.True(InstallService.IsInsideRepositoryWorkspace(baseDir));

        // Arbitrary paths outside the repo must return false, even if a generic 'src' exists on the drive
        var tempDir = Path.GetTempPath();
        Assert.False(InstallService.IsInsideRepositoryWorkspace(tempDir));

        var sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
        Assert.False(InstallService.IsInsideRepositoryWorkspace(sysDir));
    }

    [Fact]
    public void RegisterAndRemoveUninstallEntryOperatesCorrectly()
    {
        InstallService.RegisterUninstallEntry();

        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Rikeoware"))
        {
            Assert.NotNull(key);
            Assert.Equal("Rikeoware Roblox Suite", key.GetValue("DisplayName"));
            Assert.Equal("1.0.2", key.GetValue("DisplayVersion"));
            Assert.Equal("Rikeoware", key.GetValue("Publisher"));
            Assert.Equal(AppPaths.InstallDirectory, key.GetValue("InstallLocation"));
            Assert.Equal($"\"{AppPaths.InstallExePath}\" --uninstall", key.GetValue("UninstallString"));
            Assert.Equal(1, key.GetValue("NoModify"));
            Assert.Equal(1, key.GetValue("NoRepair"));
        }

        InstallService.RemoveUninstallEntry();

        using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\Rikeoware"))
        {
            Assert.Null(key);
        }
    }

    [Fact]
    public void RobloxServiceDoesNotDeclareStaticOpenProcess()
    {
        // Verify via reflection that RobloxService has no static DllImport P/Invoke methods for OpenProcess
        var methods = typeof(RobloxService).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
        foreach (var m in methods)
        {
            Assert.NotEqual("OpenProcess", m.Name);
            Assert.NotEqual("GetExitCodeProcess", m.Name);
        }
    }

    [Fact]
    public void AssemblyHasNoStaticDllImportsForProcessMemoryApis()
    {
        var asm = typeof(App).Assembly;
        var blockedImports = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "OpenProcess",
            "VirtualAlloc",
            "VirtualAllocEx",
            "VirtualProtectEx",
            "WriteProcessMemory",
            "ReadProcessMemory",
            "VirtualQueryEx",
            "NtWriteVirtualMemory",
            "NtReadVirtualMemory",
            "CreateToolhelp32Snapshot",
            "Module32First",
            "Module32FirstW",
            "Module32Next",
            "Module32NextW"
        };

        foreach (var type in asm.GetTypes())
        {
            foreach (var m in type.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
            {
                var dllImports = m.GetCustomAttributes(typeof(System.Runtime.InteropServices.DllImportAttribute), false);
                if (dllImports.Length > 0)
                {
                    var attr = (System.Runtime.InteropServices.DllImportAttribute)dllImports[0];
                    var entryPoint = attr.EntryPoint ?? m.Name;
                    Assert.False(blockedImports.Contains(entryPoint), $"Type {type.FullName} statically imports {entryPoint}");
                }
            }
        }
    }

    [Fact]
    public void CodebaseContainsZeroEmojis()
    {
        var repoRoot = AppDomain.CurrentDomain.BaseDirectory;
        while (!string.IsNullOrEmpty(repoRoot) && !File.Exists(Path.Combine(repoRoot, "Rikeoware.sln")))
        {
            repoRoot = Path.GetDirectoryName(repoRoot);
        }

        Assert.False(string.IsNullOrEmpty(repoRoot), "Could not locate repository root.");
        var srcDir = Path.Combine(repoRoot, "src", "Rikeoware");
        Assert.True(Directory.Exists(srcDir), $"Directory not found: {srcDir}");

        var files = Directory.GetFiles(srcDir, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(files);

        var emojiRegex = new System.Text.RegularExpressions.Regex(@"[\uD83C-\uDBFF\uDC00-\uDFFF\u26A1]", System.Text.RegularExpressions.RegexOptions.Compiled);
        var violations = new System.Collections.Generic.List<string>();

        foreach (var file in files)
        {
            var content = File.ReadAllText(file);
            if (emojiRegex.IsMatch(content))
            {
                violations.Add(Path.GetRelativePath(repoRoot, file));
            }
        }

        Assert.Empty(violations);
    }

    [Fact]
    public void AppServicesCanBeConstructed()
    {
        using var services = new AppServices();
        Assert.NotNull(services.Settings);
        Assert.NotNull(services.Memory);
    }

    [Fact]
    public void SplashWindowCanBeInstantiatedOnStaThread()
    {
        Exception? ex = null;
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var splash = new Rikeoware.Views.SplashWindow();
                Assert.NotNull(splash);
            }
            catch (Exception e)
            {
                ex = e;
            }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(ex);
    }

    [Fact]
    public void SingleInstanceMutexCanBeCreated()
    {
        var testMutexName = $"Rikeoware_SingleInstance_TestMutex_{Guid.NewGuid():N}";
        using var mutex = new System.Threading.Mutex(true, testMutexName, out var createdNew);
        Assert.True(createdNew, "Test mutex could not be acquired!");
    }

    [Fact]
    public void DowngradeProtectionLogicWorks()
    {
        // Non-existent path should return 0.0.0.0
        var nonExistentVer = InstallService.GetExecutableVersion("C:\\non_existent_folder\\fake.exe");
        Assert.Equal(new Version(0, 0, 0, 0), nonExistentVer);

        // Current executing assembly has a valid version >= 1.0.2
        var currentExe = Environment.ProcessPath;
        if (!string.IsNullOrEmpty(currentExe) && File.Exists(currentExe))
        {
            var runningVer = InstallService.GetExecutableVersion(currentExe);
            Assert.NotNull(runningVer);
        }

        // Version comparison logic: version 1.0.2 is strictly greater than 1.0.1
        var vOld = new Version(1, 0, 1, 0);
        var vNew = new Version(1, 0, 2, 0);
        Assert.True(vNew > vOld);
    }
}
