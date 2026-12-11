using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class VersionsView : UserControl
{
    private static readonly Brush AmberBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xC1, 0x6B));
    private readonly AppServices _services;
    private readonly Action<string> _status;
    private CancellationTokenSource? _repairCts;
    private bool _busy;

    public VersionsView(AppServices services, Action<string> status)
    {
        _services = services;
        _status = status;
        InitializeComponent();
        Loaded += async (_, _) => await RefreshAsync();
        Unloaded += (_, _) => _repairCts?.Cancel();
    }

    private async void Verify_Click(object sender, RoutedEventArgs e) => await RefreshAsync(true);

    private async void Repair_Click(object sender, RoutedEventArgs e) => await RunRepairAsync();

    private async Task RunRepairAsync()
    {
        if (_busy) return;
        if (_services.Roblox.IsRunning)
        {
            StatusText.Text = "Feche o Roblox antes de reparar a instalação.";
            _status("Reparo bloqueado enquanto o Roblox está aberto.");
            return;
        }

        _busy = true;
        VerifyButton.IsEnabled = false;
        RepairButton.IsEnabled = false;
        InstallVersionButton.IsEnabled = false;
        Progress.Value = 0;
        Progress.Visibility = Visibility.Visible;
        CancelRepairButton.Visibility = Visibility.Visible;
        _repairCts?.Dispose();
        _repairCts = new CancellationTokenSource();
        var progress = CreateProgress();

        try
        {
            var result = await _services.Deployment.RepairAsync(progress, _repairCts.Token);
            StatusText.Text = result.Message;
            _status(result.Message);
            if (result.Success && !string.IsNullOrWhiteSpace(result.VersionGuid))
            {
                var deployed = result.VersionGuid;
                _ = Task.Run(async () =>
                {
                    if (!_services.Memory.TryLoadFromCacheForVersion(deployed))
                        await _services.Memory.LoadOffsetsAsync(deployed);
                });
            }
            await RefreshAsync(true);
        }
        catch (OperationCanceledException) { StatusText.Text = "Reparo cancelado."; _status("Reparo cancelado."); }
        catch (Exception ex)
        {
            _services.Log.Warning($"Versions: reparo falhou ({ex.Message}).");
            StatusText.Text = $"Reparo falhou: {ex.Message}";
        }
        finally
        {
            Progress.Visibility = Visibility.Collapsed;
            CancelRepairButton.Visibility = Visibility.Collapsed;
            VerifyButton.IsEnabled = true;
            RepairButton.IsEnabled = true;
            InstallVersionButton.IsEnabled = true;
            _busy = false;
        }
    }

    private async void GoOfficial_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (string.IsNullOrWhiteSpace(_services.Roblox.PreferredVersionGuid)) return;
        if (_services.Roblox.IsRunning)
        {
            StatusText.Text = "Feche o Roblox antes de voltar para a versão oficial.";
            _status("Volta para a versão oficial bloqueada enquanto o Roblox está aberto.");
            return;
        }

        _services.Roblox.SetPreferredVersion(null);
        _status("Fixação removida: baixando a versão oficial mais recente e os offsets dela…");
        await RunRepairAsync();
    }

    private async Task<bool> ConfirmOlderBuildAsync(string targetGuid)
    {
        string? latest = null;
        try { latest = await _services.Deployment.GetLatestOfficialVersionAsync(); }
        catch (Exception ex) { _services.Log.Warning($"Versions: não foi possível consultar a versão oficial ({ex.Message})."); }

        if (string.IsNullOrWhiteSpace(latest) || MemoryService.VersionKeyMatches(targetGuid, latest)) return true;

        var answer = MessageBox.Show(
            $"A versão {targetGuid} não é a oficial mais recente ({latest}).\n\n" +
            "Builds antigas não recebem correções do Roblox, e o dump de offsets online cobre apenas a build mais recente. " +
            "Nesta build a injeção em RAM depende de uma varredura local feita com o jogo aberto; sem ela, as flags vão apenas no ClientAppSettings.json.\n\n" +
            "Fixar essa versão mesmo assim?",
            "Fixar uma build antiga",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        return answer == MessageBoxResult.Yes;
    }

    private IProgress<DeploymentProgress> CreateProgress() => new Progress<DeploymentProgress>(value =>
    {
        var fraction = value.TotalBytes is > 0
            ? (value.Completed + (double)value.BytesTransferred / value.TotalBytes.Value) / Math.Max(1, value.Total)
            : value.Fraction;
        Progress.Value = Math.Clamp(fraction, 0, 1);
        StatusText.Text = value.Stage switch
        {
            "manifest" => "Baixando manifesto oficial…",
            "download" => $"Baixando {value.PackageName ?? "pacotes"}…",
            "extract" => $"Extraindo {value.PackageName ?? "pacotes"}…",
            "complete" => "Download concluído.",
            _ => "Baixando instalação oficial…"
        };
    });

    private async void InstallVersion_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var guid = VersionGuidInput.Text.Trim();
        if (!DeploymentService.IsSafeVersionGuid(guid))
        {
            StatusText.Text = "Informe um GUID de versão válido (ex.: version-8c5a1c9e3d5f4a6b).";
            return;
        }
        if (_services.Roblox.IsRunning)
        {
            StatusText.Text = "Feche o Roblox antes de instalar outra versão.";
            return;
        }
        if (!await ConfirmOlderBuildAsync(guid)) return;

        _busy = true;
        VerifyButton.IsEnabled = false;
        RepairButton.IsEnabled = false;
        InstallVersionButton.IsEnabled = false;
        Progress.Value = 0;
        Progress.Visibility = Visibility.Visible;
        CancelRepairButton.Visibility = Visibility.Visible;
        _repairCts?.Dispose();
        _repairCts = new CancellationTokenSource();

        try
        {
            var result = await _services.Deployment.DeploySpecificAsync(guid, CreateProgress(), _repairCts.Token);
            StatusText.Text = result.Message;
            _status(result.Message);
            if (result.Success)
            {
                PinVersion(result.VersionGuid);
                VersionGuidInput.Text = string.Empty;
            }
            await RefreshAsync(true);
        }
        catch (OperationCanceledException) { StatusText.Text = "Instalação cancelada."; _status("Instalação cancelada."); }
        catch (Exception ex)
        {
            _services.Log.Warning($"Versions: instalação de versão falhou ({ex.Message}).");
            StatusText.Text = $"Instalação falhou: {ex.Message}";
        }
        finally
        {
            Progress.Visibility = Visibility.Collapsed;
            CancelRepairButton.Visibility = Visibility.Collapsed;
            VerifyButton.IsEnabled = true;
            RepairButton.IsEnabled = true;
            InstallVersionButton.IsEnabled = true;
            _busy = false;
        }
    }

    private void Unpin_Click(object sender, RoutedEventArgs e)
    {
        _services.Roblox.SetPreferredVersion(null);
        var fallback = _services.Roblox.GetVersionDirectories()
            .Select(path => Path.Combine(path, "RobloxPlayerBeta.exe"))
            .FirstOrDefault(File.Exists);
        if (fallback is not null)
        {
            RobloxAuthService.RepairPlayerProtocolRegistration(fallback, _services.Log);
            RobloxAuthService.RepairPlayerStartMenuShortcut(fallback, _services.Log);
        }
        _status("Versão desafixada: o Rikeoware volta a acompanhar a versão oficial mais recente.");
        _ = RefreshAsync(true);
    }

    private void OpenStudio_Click(object sender, RoutedEventArgs e)
    {
        var executable = _services.Roblox.FindStudioExecutable();
        if (executable is null)
        {
            _status("Roblox Studio não está instalado neste computador.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = executable, UseShellExecute = true });
            _status("Abrindo Roblox Studio…");
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Versions: falha ao abrir o Studio ({ex.Message}).");
            _status("Não foi possível abrir o Roblox Studio.");
        }
    }

    private void CancelRepair_Click(object sender, RoutedEventArgs e)
    {
        if (!_busy) return;
        _repairCts?.Cancel();
        StatusText.Text = "Cancelando reparo…";
        _status("Cancelando reparo da versão oficial…");
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: InstalledVersionRow row } || string.IsNullOrWhiteSpace(row.DirectoryPath) || !Directory.Exists(row.DirectoryPath)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = row.DirectoryPath,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Versions: falha ao abrir pasta ({ex.Message}).");
        }
    }

    private async void Use_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: InstalledVersionRow row }) return;
        if (!await ConfirmOlderBuildAsync(row.Guid)) return;
        PinVersion(row.Guid);
        _ = RefreshAsync(true);
    }

    private void PinVersion(string versionGuid)
    {
        if (string.IsNullOrWhiteSpace(versionGuid)) return;
        _services.Roblox.SetPreferredVersion(versionGuid);
        var executable = _services.Roblox.GetVersionDirectories()
            .Select(path => new[]
            {
                Path.Combine(path, "RobloxPlayerBeta.exe"),
                Path.Combine(path, "RobloxPlayer.exe")
            }.FirstOrDefault(File.Exists))
            .FirstOrDefault(path => path is not null &&
                string.Equals(Path.GetFileName(Path.GetDirectoryName(path)!), versionGuid, StringComparison.OrdinalIgnoreCase));

        if (executable is not null)
        {
            RobloxAuthService.RepairPlayerProtocolRegistration(executable, _services.Log);
            RobloxAuthService.RepairPlayerStartMenuShortcut(executable, _services.Log);
        }

        try
        {
            var activeFlags = _services.FastFlags.ActiveValues(_services.Settings.Current.BlockTelemetry);
            _services.Roblox.PersistFastFlags(activeFlags);
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Versions: falha ao gravar FastFlags ao fixar versão ({ex.Message}).");
        }

        Task.Run(async () =>
        {
            if (!_services.Memory.TryLoadFromCacheForVersion(versionGuid))
            {
                await _services.Memory.LoadOffsetsAsync(versionGuid);
            }
        });

        _status($"Versão {versionGuid} fixada: atualizações do Roblox serão ignoradas. FastFlags sincronizados.");
    }

    private async Task RefreshAsync(bool force = false)
    {
        if (_busy && !force) return;
        VerifyButton.IsEnabled = false;
        try
        {
            var lang = _services.Settings.Current.Language;
            var directories = _services.Roblox.GetVersionDirectories();
            var rows = directories.Select(path => new InstalledVersionRow(
                path,
                _services.Roblox.PreferredVersionGuid,
                _services.Memory.HasOffsetsForVersion(Path.GetFileName(path)),
                lang
            )).ToArray();
            VersionList.ItemsSource = rows;
            EmptyState.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            var pinned = _services.Roblox.PreferredVersionGuid;
            UnpinButton.Visibility = string.IsNullOrWhiteSpace(pinned) ? Visibility.Collapsed : Visibility.Visible;
            RepairButton.Content = string.IsNullOrWhiteSpace(pinned) ? "Reparar oficial" : "Baixar versão fixada";

            var status = await _services.Deployment.GetStatusAsync();
            var latestOfficial = await _services.Deployment.GetLatestOfficialVersionAsync();
            var shownVersion = string.IsNullOrWhiteSpace(pinned) ? status.SupportedVersion : latestOfficial ?? status.SupportedVersion;
            SupportedText.Text = shownVersion is null
                ? LocalizationService.Text("Versão compatível indisponível", lang)
                : $"{LocalizationService.Text("Compatível:", lang)} {shownVersion}";
            StatusText.Text = LocalizationService.Text(status.Message, lang);
            UpdatePinBanner(pinned, latestOfficial);

            var studio = _services.Roblox.FindStudioExecutable();
            StudioStatusText.Text = studio is null
                ? "Studio não instalado. As FastFlags serão gravadas apenas no Player."
                : $"Studio detectado: {Path.GetFileName(Path.GetDirectoryName(studio))} · FastFlags gravadas em ClientSettings.";
            OpenStudioButton.IsEnabled = studio is not null;

            RepairButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Versions: consulta falhou ({ex.Message}).");
            StatusText.Text = LocalizationService.Text("Não foi possível consultar as versões agora.", _services.Settings.Current.Language);
        }
        finally { VerifyButton.IsEnabled = true; }
    }

    private void UpdatePinBanner(string? pinned, string? latestOfficial)
    {
        if (PinBanner is null) return;
        if (string.IsNullOrWhiteSpace(pinned))
        {
            PinBanner.Visibility = Visibility.Collapsed;
            return;
        }

        if (!string.IsNullOrWhiteSpace(latestOfficial) && MemoryService.VersionKeyMatches(pinned, latestOfficial))
        {
            PinBannerText.Text = $"Build fixada {pinned}: é a oficial mais recente, então não há impacto nas flags.";
            PinBannerText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
            GoOfficialButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            PinBannerText.Text = latestOfficial is null
                ? $"Build fixada {pinned}. Não foi possível consultar a versão oficial agora — builds antigas não recebem atualizações e o dump de offsets online só cobre a mais recente. Nesta build a RAM depende da varredura local feita com o jogo aberto."
                : $"Você está fixado em {pinned}, mas a oficial mais recente é {latestOfficial}. Builds antigas não recebem atualizações e o dump de offsets online só cobre a mais recente: nesta build a injeção em RAM depende da varredura local (com o jogo aberto) e o restante das flags vai só no arquivo JSON.";
            PinBannerText.Foreground = AmberBrush;
            GoOfficialButton.Visibility = Visibility.Visible;
        }
        PinBanner.Visibility = Visibility.Visible;
    }

    private sealed class InstalledVersionRow
    {
        public string Guid { get; }
        public string DirectoryPath { get; }
        public string? ExecutablePath { get; }
        public string ExecutableLabel { get; }
        public string Details { get; }
        public Visibility PreferredVisibility { get; }

        public InstalledVersionRow(string directory, string? preferred, bool hasOffsets, string? language = null)
        {
            DirectoryPath = directory;
            Guid = Path.GetFileName(directory);
            var executable = new[] { Path.Combine(directory, "RobloxPlayerBeta.exe"), Path.Combine(directory, "RobloxPlayer.exe") }.FirstOrDefault(File.Exists);
            ExecutablePath = executable;
            ExecutableLabel = executable ?? LocalizationService.Text("Executável não encontrado", language);
            var version = executable is null ? null : FileVersionInfo.GetVersionInfo(executable).FileVersion;
            var offsetStatus = hasOffsets ? LocalizationService.Text("RAM: dump da versão", language) : LocalizationService.Text("RAM: precisa escanear", language);
            var verText = version is null ? LocalizationService.Text("versão desconhecida", language) : $"{LocalizationService.Text("arquivo", language)} {version}";
            var updatedText = LocalizationService.Text("atualizado em", language);
            Details = $"{verText} · {offsetStatus} · {updatedText} {Directory.GetLastWriteTime(directory):dd/MM/yyyy HH:mm}";
            PreferredVisibility = string.Equals(Guid, preferred, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
