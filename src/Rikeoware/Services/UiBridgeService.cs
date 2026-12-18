using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using Rikeoware.Ai.Contracts;
using Rikeoware.Models;
using Rikeoware.Views;

namespace Rikeoware.Services;

/// <summary>
/// Ponte assíncrona JSON completa entre a interface WebView2 (Rikeoware) e todos os serviços C#.
/// </summary>
public sealed class UiBridgeService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly AppServices _services;
    private readonly Func<string, Task> _postJson;
    private readonly Action<string> _windowCommand;
    private readonly System.Windows.Threading.Dispatcher? _uiDispatcher;
    private CancellationTokenSource? _deployCts;
    private int _disposed;

    public UiBridgeService(AppServices services, Func<string, Task> postJson, Action<string> windowCommand)
    {
        _services = services;
        _postJson = postJson;
        _windowCommand = windowCommand;
        _uiDispatcher = Application.Current?.Dispatcher;

        _services.Monitor.SnapshotChanged += OnMonitorSnapshotChanged;
        _services.Log.EntryAdded += OnLogEntryAdded;
        _services.FarmMode.StateChanged += OnFarmStateChanged;
    }

    private void OnMonitorSnapshotChanged(RuntimeStatusSnapshot snapshot) =>
        EmitEvent("statusChanged", snapshot);

    private void OnLogEntryAdded(object? sender, LogEntry entry) =>
        EmitEvent("logAdded", new { time = entry.Timestamp.ToString("HH:mm:ss"), level = entry.Level, message = entry.Message, display = entry.Display });

    private void OnFarmStateChanged(object? sender, EventArgs e) =>
        EmitEvent("farmChanged", GetFarmSnapshot());

    public void EmitEvent(string name, object? data)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        var json = JsonSerializer.Serialize(new { type = "event", @event = name, data }, JsonOptions);
        _ = PostOnUiThreadAsync(json);
    }

    private Task PostOnUiThreadAsync(string json)
    {
        if (_uiDispatcher is not null && !_uiDispatcher.CheckAccess())
        {
            return _uiDispatcher.InvokeAsync(() => _postJson(json)).Task.Unwrap();
        }
        return _postJson(json);
    }

    public async Task HandleMessageAsync(string rawJson)
    {
        string? id = null;
        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            id = root.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
            var action = root.TryGetProperty("action", out var actProp) ? actProp.GetString() : null;
            var payload = root.TryGetProperty("payload", out var payProp) ? payProp : default;

            if (string.IsNullOrWhiteSpace(action))
            {
                await SendResponseAsync(id, false, null, "Ação inválida.");
                return;
            }

            var result = await DispatchAsync(action, payload).ConfigureAwait(false);
            await SendResponseAsync(id, true, result, null);
        }
        catch (Exception ex)
        {
            await SendResponseAsync(id, false, null, ex.Message);
        }
    }

    private Task SendResponseAsync(string? id, bool ok, object? data, string? error)
    {
        if (string.IsNullOrEmpty(id)) return Task.CompletedTask;
        var json = JsonSerializer.Serialize(new { type = "response", id, ok, data, error }, JsonOptions);
        return PostOnUiThreadAsync(json);
    }

    private async Task<object?> DispatchAsync(string action, JsonElement payload)
    {
        switch (action)
        {
            case "window.action":
                _windowCommand(GetString(payload, "command") ?? "");
                return new { ok = true };

            case "window.switchToLegacy":
                RunOnUi(() =>
                {
                    _services.Settings.Current.UseLegacyWpfUi = true;
                    _services.Settings.Save();
                    if (Application.Current?.MainWindow is WebShellWindow shell)
                    {
                        var legacy = new MainWindow(_services);
                        Application.Current.MainWindow = legacy;
                        legacy.Show();
                        shell.CloseForLegacySwitch();
                    }
                });
                return new { ok = true };

            case "app.bootstrap":
                return await BuildBootstrapAsync().ConfigureAwait(false);

            case "monitor.refresh":
                return await _services.Monitor.RefreshNowAsync().ConfigureAwait(false);

            case "roblox.launch":
                return await LaunchRobloxWithAutoUpdateAsync().ConfigureAwait(false);

            case "roblox.kill":
                return await Task.Run(KillRobloxProcesses).ConfigureAwait(false);

            // --- GAME HUB ---
            case "gamehub.list":
                return GetGameHubList();

            case "gamehub.add":
            {
                var input = GetString(payload, "placeIdOrUrl")?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(input)) throw new InvalidOperationException("Informe um Place ID ou link do Roblox.");
                await _services.GameHub.AddOrUpdateGameAsync(input).ConfigureAwait(false);
                return GetGameHubList();
            }

            case "gamehub.remove":
            {
                var placeId = GetString(payload, "placeId") ?? "";
                _services.GameHub.RemoveGame(placeId);
                return GetGameHubList();
            }

            case "gamehub.setAccount":
            {
                var placeId = GetString(payload, "placeId") ?? "";
                var accountId = GetString(payload, "accountId");
                _services.GameHub.SetPreferredAccount(placeId, string.IsNullOrWhiteSpace(accountId) ? null : accountId);
                return GetGameHubList();
            }

            case "gamehub.launch":
            {
                var placeId = GetString(payload, "placeId") ?? "";
                var accountId = GetString(payload, "accountId");
                var acc = string.IsNullOrWhiteSpace(accountId)
                    ? null
                    : _services.Accounts.GetAll().FirstOrDefault(a => string.Equals(a.Id, accountId, StringComparison.OrdinalIgnoreCase));
                await _services.GameHub.LaunchGameAsync(placeId, acc).ConfigureAwait(false);
                return new { success = true, message = "Iniciando jogo pelo Rikeoware…" };
            }

            case "gamehub.hopSp":
            {
                var placeId = GetString(payload, "placeId") ?? "";
                var hop = await _services.Servers.HopToBestServerAsync(placeId, ServerHopMode.SaoPauloLowestPing).ConfigureAwait(false);
                return new { success = hop.Success, message = hop.Message };
            }

            // --- FASTFLAGS ---
            case "flags.list":
                return GetFlagsPayload();

            case "flags.add":
            {
                var name = GetString(payload, "name")?.Trim() ?? "";
                var value = GetString(payload, "value") ?? "";
                var type = GetString(payload, "type") ?? "String";
                if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Informe o nome da FastFlag.");
                if (!FastFlagService.ValidateValue(value, type, out var err)) throw new InvalidOperationException(err ?? "Valor inválido.");
                RunOnUi(() =>
                {
                    _services.FastFlags.Add(name, value, type);
                    _services.FastFlags.Save();
                });
                return GetFlagsPayload();
            }

            case "flags.toggle":
            {
                var name = GetString(payload, "name") ?? "";
                var enabled = GetBool(payload, "enabled", true);
                RunOnUi(() =>
                {
                    var item = _services.FastFlags.Flags.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (item is not null)
                    {
                        item.Enabled = enabled;
                        _services.FastFlags.Save();
                    }
                });
                return GetFlagsPayload();
            }

            case "flags.selectAll":
            {
                var enabled = GetBool(payload, "enabled", true);
                RunOnUi(() =>
                {
                    foreach (var item in _services.FastFlags.Flags) item.Enabled = enabled;
                    _services.FastFlags.Save();
                });
                return GetFlagsPayload();
            }

            case "flags.updateValue":
            {
                var name = GetString(payload, "name") ?? "";
                var value = GetString(payload, "value") ?? "";
                var type = GetString(payload, "type") ?? "String";
                if (!FastFlagService.ValidateValue(value, type, out var err)) throw new InvalidOperationException(err ?? "Valor inválido.");
                RunOnUi(() =>
                {
                    var item = _services.FastFlags.Flags.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (item is not null)
                    {
                        item.Type = type;
                        item.Value = FastFlagService.NormalizeValue(value, type);
                        _services.FastFlags.Save();
                    }
                });
                return GetFlagsPayload();
            }

            case "flags.updateBind":
            {
                var name = GetString(payload, "name") ?? "";
                var bind = GetString(payload, "bind")?.Trim();
                var unapplyBind = GetString(payload, "unapplyBind")?.Trim();
                var pulse = GetBool(payload, "pulseEnabled", false);
                var pulseMs = GetInt(payload, "pulseIntervalMs", 50);
                RunOnUi(() =>
                {
                    var item = _services.FastFlags.Flags.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (item is not null)
                    {
                        item.Bind = string.IsNullOrWhiteSpace(bind) ? null : bind;
                        item.UnapplyBind = string.IsNullOrWhiteSpace(unapplyBind) ? null : unapplyBind;
                        item.PulseEnabled = pulse;
                        item.PulseIntervalMs = pulseMs;
                        _services.FastFlags.Save();
                    }
                });
                return GetFlagsPayload();
            }

            case "flags.remove":
            {
                var name = GetString(payload, "name") ?? "";
                RunOnUi(() =>
                {
                    var item = _services.FastFlags.Flags.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
                    if (item is not null)
                    {
                        _services.FastFlags.Flags.Remove(item);
                        _services.FastFlags.Save();
                    }
                });
                return GetFlagsPayload();
            }

            case "flags.clearAll":
                RunOnUi(() =>
                {
                    _services.FastFlags.Clear();
                    _services.FastFlags.Save();
                });
                return GetFlagsPayload();

            case "flags.importJson":
            {
                var json = GetString(payload, "json") ?? "";
                if (string.IsNullOrWhiteSpace(json)) throw new InvalidOperationException("Cole um JSON válido.");
                RunOnUi(() =>
                {
                    _services.FastFlags.ImportJson(json);
                    _services.FastFlags.Save();
                });
                return GetFlagsPayload();
            }

            case "flags.importFile":
            {
                var path = PickOpenFile("Importar FastFlags", "Arquivos JSON (*.json)|*.json|Todos (*.*)|*.*");
                if (path is null) return new { cancelled = true };
                RunOnUi(() =>
                {
                    _services.FastFlags.Import(path);
                    _services.FastFlags.Save();
                });
                return GetFlagsPayload();
            }

            case "flags.exportFile":
            {
                var path = PickSaveFile("Exportar FastFlags", "Arquivos JSON (*.json)|*.json", "rikeoware-flags.json");
                if (path is null) return new { cancelled = true };
                _services.FastFlags.Export(path);
                return new { success = true, message = $"FastFlags exportadas para {Path.GetFileName(path)}." };
            }

            case "flags.exportJson":
            {
                var values = _services.FastFlags.ActiveValues(false, false);
                return new { json = JsonSerializer.Serialize(values, new JsonSerializerOptions { WriteIndented = true }) };
            }

            case "flags.apply":
                return await Task.Run(() =>
                {
                    var s = _services.Settings.Current;
                    var values = _services.FastFlags.ActiveValues(s.BlockTelemetry, s.MultiInstanceEnabled);
                    var models = _services.FastFlags.Flags.ToList();
                    var outcome = _services.Roblox.ApplyFastFlags(values, models, s.DfLock, s.AutoBackup, s.SafeMode);
                    return new { success = outcome.Success, message = outcome.Message };
                }).ConfigureAwait(false);

            case "flags.clear":
                return await Task.Run(() =>
                {
                    var outcome = _services.Roblox.ClearFastFlags(_services.FastFlags.Flags.ToList());
                    return new { success = outcome.Success, message = outcome.Message };
                }).ConfigureAwait(false);

            case "flags.clearPlayer":
                return await Task.Run(() =>
                {
                    var outcome = _services.Roblox.ClearPlayerFastFlags(_services.FastFlags.Flags.ToList());
                    return new { success = outcome.Success, message = outcome.Message };
                }).ConfigureAwait(false);

            case "flags.clearStudio":
                return await Task.Run(() =>
                {
                    var outcome = _services.Roblox.ClearStudioFastFlags();
                    return new { success = outcome.Success, message = outcome.Message };
                }).ConfigureAwait(false);

            case "flags.restoreBackup":
                return await Task.Run(() =>
                {
                    var outcome = _services.Roblox.RestoreLatestFastFlags();
                    return new { success = outcome.Success, message = outcome.Message };
                }).ConfigureAwait(false);

            case "flags.autoFix":
                return await Task.Run(() =>
                {
                    var res = ConflictResolutionService.AnalyzeAndAutoFix(_services.FastFlags.Flags, _services, killDanglingRoblox: true);
                    var msg = res.ConflictsFound > 0
                        ? $"{res.ConflictsFound} conflito(s) corrigido(s)."
                        : "Nenhum conflito encontrado; flags verificadas.";
                    return new { success = true, message = msg, flags = GetFlagsPayload() };
                }).ConfigureAwait(false);

            case "flags.syncOffsets":
            {
                var ok = await _services.Memory.LoadOffsetsAsync(_services.Roblox.Memory.RunningRobloxVersion).ConfigureAwait(false);
                return new
                {
                    success = ok,
                    version = _services.Memory.OffsetsVersion,
                    count = _services.Memory.RvaOffsets.Count,
                    message = ok
                        ? $"Offsets sincronizados ({_services.Memory.RvaOffsets.Count} RVAs, {_services.Memory.OffsetsVersion ?? "n/a"})."
                        : "Não foi possível baixar novos offsets agora."
                };
            }

            case "flags.forceAob":
            {
                var scan = await _services.Memory.ForceAobScanAsync().ConfigureAwait(false);
                return new { success = scan.Success, offsetsFound = scan.OffsetsFound, message = scan.Message };
            }

            case "flags.refreshLiveMap":
            {
                var refresh = await Task.Run(() => _services.Memory.RefreshLiveFlagMap()).ConfigureAwait(false);
                return new { success = refresh.Success, message = refresh.Success ? $"{refresh.NewRvas} novo(s) RVA(s) resolvido(s)." : "Mapa vivo não localizado. Execute AOB Scan." };
            }

            case "flags.quickPreset":
            {
                var key = GetString(payload, "key") ?? "";
                var ok = await Task.Run(() => GameProfilesRepository.ApplyPreset(key, _services.FastFlags, _services.Roblox, _services.Audio)).ConfigureAwait(false);
                return new { success = ok, message = ok ? $"Preset rápido '{key}' aplicado." : "Preset não encontrado.", flags = GetFlagsPayload() };
            }

            case "flags.catalogSearch":
            {
                var query = (GetString(payload, "query") ?? "").Trim();
                if (!_services.Catalog.IsReady)
                {
                    await _services.Catalog.RefreshAsync(_services.Memory.RunningRobloxVersion).ConfigureAwait(false);
                }
                var names = _services.Catalog.Current?.Names ?? (IReadOnlySet<string>)new HashSet<string>();
                var matches = (string.IsNullOrWhiteSpace(query)
                        ? names.Take(100)
                        : names.Where(n => n.Contains(query, StringComparison.OrdinalIgnoreCase)).Take(100))
                    .Select(n => new { name = n, type = GuessFlagType(n) })
                    .ToList();
                return new { total = names.Count, version = _services.Catalog.Current?.Version, items = matches };
            }

            case "flags.catalogRefresh":
            {
                var ok = await _services.Catalog.RefreshAsync(_services.Memory.RunningRobloxVersion, force: true).ConfigureAwait(false);
                return new { success = ok, total = _services.Catalog.Current?.Names.Count ?? 0, message = ok ? "Catálogo atualizado." : (_services.Catalog.LastError ?? "Falha ao atualizar catálogo.") };
            }

            case "flags.removeMissing":
            {
                var removed = 0;
                RunOnUi(() =>
                {
                    var toRemove = _services.FastFlags.Flags.Where(f => _services.Catalog.Classify(f.Name) == FlagCatalogState.Missing).ToList();
                    foreach (var f in toRemove) { _services.FastFlags.Flags.Remove(f); removed++; }
                    if (removed > 0) _services.FastFlags.Save();
                });
                return new { removed, message = $"{removed} flag(s) inexistente(s) removida(s).", flags = GetFlagsPayload() };
            }

            // --- GAME PROFILES ---
            case "profiles.list":
                return new
                {
                    activeId = _services.GameProfiles.ActiveProfile?.Id,
                    items = _services.GameProfiles.LoadAll().Select(p => new
                    {
                        id = p.Id,
                        name = p.Name,
                        placeId = p.PlaceId,
                        universeId = p.UniverseId,
                        description = p.Description,
                        flagCount = p.Flags.Count,
                        flags = p.Flags
                    }).ToList()
                };

            case "profiles.select":
            {
                var id = GetString(payload, "id");
                if (string.IsNullOrWhiteSpace(id)) return new { ok = true };
                var profile = _services.GameProfiles.GetById(id);
                if (profile is null) throw new InvalidOperationException("Perfil não encontrado.");
                RunOnUi(() =>
                {
                    _services.FastFlags.Replace(profile.Flags);
                    _services.FastFlags.Save();
                });
                return new { success = true, message = $"Perfil '{profile.Name}' carregado.", flags = GetFlagsPayload() };
            }

            case "profiles.detectActive":
            {
                var state = await _services.RobloxLogs.ReadLatestAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(state.PlaceId))
                    throw new InvalidOperationException("Nenhum jogo aberto detectado nos logs do Roblox.");
                var existing = _services.GameProfiles.GetByPlaceId(state.PlaceId);
                if (existing is not null)
                    return new { profile = existing, created = false, message = $"Perfil '{existing.Name}' encontrado." };
                var gameName = !string.IsNullOrWhiteSpace(state.UniverseId)
                    ? await _services.RobloxLogs.ResolveGameNameAsync(state.UniverseId).ConfigureAwait(false)
                    : $"Place {state.PlaceId}";
                var saved = _services.GameProfiles.Save(new GameProfile
                {
                    Name = string.IsNullOrWhiteSpace(gameName) ? $"Place {state.PlaceId}" : gameName,
                    PlaceId = state.PlaceId,
                    UniverseId = state.UniverseId,
                    Flags = _services.FastFlags.Flags.Where(f => f.Enabled).ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase)
                });
                return new { profile = saved, created = true, message = $"Perfil '{saved.Name}' criado." };
            }

            case "profiles.save":
            {
                var name = GetString(payload, "name")?.Trim() ?? "";
                var placeInput = GetString(payload, "placeId")?.Trim() ?? "";
                var placeId = GameHubService.NormalizePlaceId(placeInput);
                if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Informe o nome do perfil.");
                var saved = _services.GameProfiles.Save(new GameProfile
                {
                    Name = name,
                    PlaceId = string.IsNullOrWhiteSpace(placeId) ? placeInput : placeId,
                    Flags = _services.FastFlags.Flags.Where(f => f.Enabled).ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase)
                });
                return new { success = true, profile = saved, message = $"Perfil '{saved.Name}' salvo." };
            }

            case "profiles.delete":
            {
                var id = GetString(payload, "id") ?? "";
                var profile = _services.GameProfiles.GetById(id);
                if (profile is not null) _services.GameProfiles.Delete(profile);
                return new { success = true };
            }

            // --- PRESETS ---
            case "presets.list":
                return await Task.Run(() =>
                {
                    var favs = _services.Settings.Current.FavoritePresets;
                    return _services.Presets.LoadAll().Select(p => new
                    {
                        id = p.Id,
                        name = p.Name,
                        description = p.Description,
                        flagCount = p.Flags.Count,
                        flags = p.Flags,
                        isCustom = p.IsCustom,
                        isPublic = p.IsPublic,
                        isFavorite = !string.IsNullOrEmpty(p.Id) && favs.Contains(p.Id)
                    }).ToList();
                }).ConfigureAwait(false);

            case "presets.apply":
            {
                var id = GetString(payload, "id") ?? "";
                var preset = _services.Presets.LoadAll().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
                if (preset is null) throw new InvalidOperationException("Preset não encontrado.");
                RunOnUi(() =>
                {
                    _services.FastFlags.Replace(preset.Flags);
                    _services.FastFlags.Save();
                });
                var apply = await Task.Run(() =>
                {
                    var s = _services.Settings.Current;
                    var values = _services.FastFlags.ActiveValues(s.BlockTelemetry, s.MultiInstanceEnabled);
                    return _services.Roblox.ApplyFastFlags(values, _services.FastFlags.Flags.ToList(), s.DfLock, s.AutoBackup, s.SafeMode);
                }).ConfigureAwait(false);
                return new { success = apply.Success, message = $"Preset \"{preset.Name}\" aplicado. {apply.Message}", flags = GetFlagsPayload() };
            }

            case "presets.toggleFavorite":
            {
                var id = GetString(payload, "id") ?? "";
                var preset = _services.Presets.LoadAll().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
                if (preset is not null) _services.Presets.ToggleFavorite(preset);
                return new { ok = true };
            }

            case "presets.saveCustom":
            {
                var name = GetString(payload, "name")?.Trim() ?? "";
                var desc = GetString(payload, "description")?.Trim() ?? "";
                var isPublic = GetBool(payload, "isPublic", false);
                if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Informe um nome para o preset.");
                var active = _services.FastFlags.Flags.Where(f => f.Enabled)
                    .ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
                if (active.Count == 0) throw new InvalidOperationException("Ative ao menos uma FastFlag antes de salvar o preset.");
                var preset = new Preset
                {
                    Id = $"custom-{Guid.NewGuid():N}",
                    Name = name,
                    Description = desc,
                    Flags = active,
                    IsCustom = true,
                    IsPublic = isPublic
                };
                _services.Presets.SaveCustom(preset);
                return new { success = true, message = $"Preset '{name}' salvo ({active.Count} flags)." };
            }

            case "presets.deleteCustom":
            {
                var id = GetString(payload, "id") ?? "";
                var preset = _services.Presets.LoadAll().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
                var deleted = preset is not null && _services.Presets.DeleteCustom(preset);
                return new { success = deleted, message = deleted ? "Preset excluído." : "Não foi possível excluir." };
            }

            case "presets.share":
            {
                var id = GetString(payload, "id") ?? "";
                var preset = _services.Presets.LoadAll().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
                if (preset is null) throw new InvalidOperationException("Preset não encontrado.");
                var res = await _services.PresetShare.UploadAsync(preset).ConfigureAwait(false);
                return new { success = res.Success, link = res.Link, message = res.Message };
            }

            // --- TWEAKS ---
            case "tweaks.applyEngine":
            {
                var preset = GetString(payload, "preset") ?? "Equilibrado";
                var renderer = GetString(payload, "renderer") ?? "Automático";
                var tex = GetInt(payload, "textureQuality", 3);
                var mesh = GetInt(payload, "meshQuality", 1500);
                var msaa = GetInt(payload, "msaa", 2);
                var dpi = GetBool(payload, "preserveDpi", false);
                var post = GetBool(payload, "reducePostFx", false);
                var gray = GetBool(payload, "graySky", false);
                var res = await Task.Run(() => _services.EngineSettings.Apply(
                    preset, tex, mesh, msaa, renderer, dpi, gray, post, _services.Settings.Current.TargetFps)).ConfigureAwait(false);
                return new { success = res.Success, message = res.Message };
            }

            case "tweaks.potatoTextures":
                return await Task.Run(() =>
                {
                    var r = _services.Assets.ApplyPotatoTextures();
                    return new { success = r.Success, message = r.Message };
                }).ConfigureAwait(false);

            case "tweaks.restoreTextures":
                return await Task.Run(() =>
                {
                    var r = _services.Assets.RestoreTextures();
                    return new { success = r.Success, message = r.Message };
                }).ConfigureAwait(false);

            case "tweaks.applyCursor":
            {
                var presetName = GetString(payload, "preset") ?? "Roblox2013";
                var targetName = GetString(payload, "target") ?? "Both";
                Enum.TryParse<CursorPreset>(presetName, true, out var preset);
                Enum.TryParse<CursorTarget>(targetName, true, out var target);
                string? customPath = null;
                if (preset == CursorPreset.Custom)
                {
                    customPath = PickOpenFile("Escolher PNG do cursor", "Imagens PNG (*.png)|*.png");
                    if (customPath is null) return new { success = false, message = "Seleção cancelada." };
                }
                var r = await Task.Run(() => _services.Assets.ApplyCursorPreset(preset, target, customPath)).ConfigureAwait(false);
                return new { success = r.Success, message = r.Message };
            }

            case "tweaks.restoreCursor":
                return await Task.Run(() =>
                {
                    var r = _services.Assets.RestoreCursors();
                    return new { success = r.Success, message = r.Message };
                }).ConfigureAwait(false);

            case "tweaks.previewDeathSound":
            {
                var presetName = GetString(payload, "preset") ?? "ClassicOof";
                Enum.TryParse<DeathSoundPreset>(presetName, true, out var preset);
                _services.Assets.PlayDeathSoundPreview(preset);
                return new { success = true, message = "Reproduzindo prévia…" };
            }

            case "tweaks.applyDeathSound":
            {
                var presetName = GetString(payload, "preset") ?? "ClassicOof";
                Enum.TryParse<DeathSoundPreset>(presetName, true, out var preset);
                string? customPath = null;
                if (preset == DeathSoundPreset.Custom)
                {
                    customPath = PickOpenFile("Escolher áudio de morte", "Áudio (*.ogg;*.wav;*.mp3)|*.ogg;*.wav;*.mp3");
                    if (customPath is null) return new { success = false, message = "Seleção cancelada." };
                }
                var r = await Task.Run(() => _services.Assets.ApplyDeathSound(preset, customPath)).ConfigureAwait(false);
                return new { success = r.Success, message = r.Message };
            }

            case "tweaks.restoreDeathSound":
                return await Task.Run(() =>
                {
                    var r = _services.Assets.RestoreDeathSound();
                    return new { success = r.Success, message = r.Message };
                }).ConfigureAwait(false);

            case "tweaks.applyFont":
            {
                var path = PickOpenFile("Escolher fonte", "Fontes (*.ttf;*.otf)|*.ttf;*.otf");
                if (path is null) return new { success = false, message = "Seleção cancelada." };
                var r = await Task.Run(() => _services.Assets.ApplyFont(path)).ConfigureAwait(false);
                return new { success = r.Success, message = r.Message };
            }

            case "tweaks.restoreFont":
                return await Task.Run(() =>
                {
                    var r = _services.Assets.RestoreFonts();
                    return new { success = r.Success, message = r.Message };
                }).ConfigureAwait(false);

            case "fps.apply":
            {
                var target = GetInt(payload, "targetFps", _services.Settings.Current.TargetFps);
                var enabled = GetBool(payload, "enabled", true);
                _services.Settings.Current.TargetFps = Math.Clamp(target, 30, 9999);
                _services.Settings.Current.FpsUnlockerEnabled = enabled;
                _services.Settings.Save();
                var res = await Task.Run(() => _services.Fps.SetCap(_services.Settings.Current.TargetFps, true)).ConfigureAwait(false);
                return new { success = res.Success, message = res.Message };
            }

            case "fps.restore":
            {
                var res = await Task.Run(_services.Fps.RestoreWritable).ConfigureAwait(false);
                return new { success = res.Success, message = res.Message };
            }

            // --- VERSIONS / DEPLOYMENT ---
            case "deployment.status":
            {
                var status = await _services.Deployment.GetStatusAsync().ConfigureAwait(false);
                var latest = await _services.Deployment.GetLatestOfficialVersionAsync().ConfigureAwait(false);
                var dirs = _services.Roblox.GetVersionDirectories().Select(dir => new
                {
                    guid = Path.GetFileName(dir),
                    path = dir,
                    isPinned = _services.Deployment.IsPinned(Path.GetFileName(dir)),
                    modified = Directory.GetLastWriteTime(dir).ToString("dd/MM/yyyy HH:mm")
                }).ToList();
                var studioExe = _services.Roblox.FindStudioExecutable();
                return new
                {
                    supportedVersion = status.SupportedVersion,
                    installedVersion = status.InstalledVersion,
                    latestOfficialVersion = latest,
                    isInstalled = status.IsInstalled,
                    pinnedVersion = _services.Deployment.PinnedVersion,
                    offsetsVersion = _services.Memory.OffsetsVersion,
                    offsetsCount = _services.Memory.RvaOffsets.Count,
                    studioInstalled = !string.IsNullOrWhiteSpace(studioExe),
                    studioPath = studioExe,
                    installedList = dirs,
                    message = status.Message
                };
            }

            case "deployment.syncAndClean":
                return await RunDeploymentSyncAsync().ConfigureAwait(false);

            case "deployment.repair":
            {
                _deployCts?.Cancel();
                _deployCts = new CancellationTokenSource();
                var progress = new Progress<DeploymentProgress>(p => EmitEvent("deploymentProgress", p));
                var res = await _services.Deployment.RepairAsync(progress, _deployCts.Token).ConfigureAwait(false);
                return new { success = res.Success, message = res.Message, versionGuid = res.VersionGuid };
            }

            case "deployment.deploySpecific":
            {
                var guid = GetString(payload, "versionGuid")?.Trim() ?? "";
                _deployCts?.Cancel();
                _deployCts = new CancellationTokenSource();
                var progress = new Progress<DeploymentProgress>(p => EmitEvent("deploymentProgress", p));
                var res = await _services.Deployment.DeploySpecificAsync(guid, progress, _deployCts.Token).ConfigureAwait(false);
                if (res.Success)
                {
                    _services.Roblox.SetPreferredVersion(res.VersionGuid);
                    await _services.Memory.LoadOffsetsAsync(res.VersionGuid).ConfigureAwait(false);
                }
                return new { success = res.Success, message = res.Message, versionGuid = res.VersionGuid };
            }

            case "deployment.cleanup":
            {
                var cleanup = await _services.Deployment.CleanupOldVersionsAsync(null).ConfigureAwait(false);
                return new { success = cleanup.Success, message = cleanup.Message, removedCount = cleanup.RemovedCount };
            }

            case "deployment.pin":
            {
                var guid = GetString(payload, "versionGuid");
                _services.Roblox.SetPreferredVersion(guid);
                return new { pinnedVersion = _services.Deployment.PinnedVersion };
            }

            case "deployment.openFolder":
            {
                var dir = GetString(payload, "path");
                if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                {
                    Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
                }
                return new { ok = true };
            }

            case "deployment.deleteVersion":
            {
                if (_services.Roblox.GetRunningProcessId() is not null)
                    throw new InvalidOperationException("Feche o Roblox antes de remover uma versão.");
                var guid = (GetString(payload, "versionGuid") ?? "").Trim();
                if (!guid.StartsWith("version-", StringComparison.OrdinalIgnoreCase) || guid.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    throw new InvalidOperationException("Identificador de versão inválido.");
                var versionsRoot = Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Roblox", "Versions"));
                var targetDir = Path.GetFullPath(Path.Combine(versionsRoot, guid));
                if (!targetDir.StartsWith(versionsRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(targetDir))
                    throw new DirectoryNotFoundException($"Pasta da versão {guid} não encontrada.");
                Directory.Delete(targetDir, true);
                if (string.Equals(_services.Deployment.PinnedVersion, guid, StringComparison.OrdinalIgnoreCase))
                    _services.Roblox.SetPreferredVersion(null);
                _services.Log.Info($"Deployment: versão {guid} removida manualmente.");
                return new { success = true, message = $"Versão {guid} removida." };
            }

            case "deployment.openStudio":
            {
                var studioExe = _services.Roblox.FindStudioExecutable();
                if (string.IsNullOrWhiteSpace(studioExe) || !File.Exists(studioExe))
                    throw new InvalidOperationException("Roblox Studio não encontrado neste PC.");
                Process.Start(new ProcessStartInfo { FileName = studioExe, UseShellExecute = true });
                return new { success = true, message = "Abrindo Roblox Studio…" };
            }

            // --- ACCOUNTS ---
            case "accounts.list":
                return GetAccountsList();

            case "accounts.loginWindow":
                RunOnUi(() =>
                {
                    var win = new AccountLoginWindow(_services.RobloxAuth, _services.Accounts, _services.Log);
                    if (Application.Current?.MainWindow is Window owner && owner.IsVisible) win.Owner = owner;
                    win.ShowDialog();
                });
                return GetAccountsList();

            case "accounts.importCookie":
            {
                var cookie = GetString(payload, "cookie")?.Trim() ?? "";
                var alias = GetString(payload, "alias")?.Trim();
                if (string.IsNullOrWhiteSpace(cookie)) throw new InvalidOperationException("Cole o cookie .ROBLOSECURITY.");
                var validation = await _services.RobloxAuth.ValidateSessionAsync(cookie).ConfigureAwait(false);
                if (!validation.Success) throw new InvalidOperationException(validation.Error ?? "Cookie inválido ou expirado.");
                var avatar = await _services.RobloxAuth.GetAvatarHeadshotAsync(validation.UserId).ConfigureAwait(false);
                _services.Accounts.CreateOrUpdate(cookie, validation.UserId, validation.Username, validation.DisplayName, avatar, alias);
                return new { success = true, message = $"Conta {validation.DisplayName} (@{validation.Username}) conectada.", accounts = GetAccountsList() };
            }

            case "accounts.validate":
            {
                var id = GetString(payload, "id") ?? "";
                var acc = _services.Accounts.GetAll().FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
                if (acc is null) throw new InvalidOperationException("Conta não encontrada.");
                var identity = await _services.AccountLaunch.ConfirmLoginAsync(acc).ConfigureAwait(false);
                return new { success = identity.Success, message = identity.Message, accounts = GetAccountsList() };
            }

            case "accounts.launch":
            {
                var id = GetString(payload, "id") ?? "";
                var placeId = GetString(payload, "placeId");
                var acc = _services.Accounts.GetAll().FirstOrDefault(a => string.Equals(a.Id, id, StringComparison.OrdinalIgnoreCase));
                if (acc is null) throw new InvalidOperationException("Conta não encontrada.");
                var res = await _services.AccountLaunch.LaunchAsync(acc, placeId).ConfigureAwait(false);
                return new { success = res.Success, message = res.Message };
            }

            case "accounts.remove":
            {
                var id = GetString(payload, "id") ?? "";
                _services.Accounts.Remove(id);
                return GetAccountsList();
            }

            // --- SERVERS ---
            case "servers.list":
            {
                var placeId = GetString(payload, "placeId")?.Trim();
                if (string.IsNullOrWhiteSpace(placeId))
                {
                    var latest = await _services.RobloxLogs.ReadLatestAsync().ConfigureAwait(false);
                    placeId = string.IsNullOrWhiteSpace(latest.PlaceId) ? "2753915549" : latest.PlaceId;
                }
                var sortOrder = GetString(payload, "sortOrder") ?? "Asc";
                var servers = await _services.Servers.GetPublicServersAsync(placeId, maxServers: 60, sortOrder: sortOrder).ConfigureAwait(false);
                return new
                {
                    placeId,
                    items = servers.Select(s => new
                    {
                        id = s.Id,
                        playing = s.Playing,
                        maxPlayers = s.MaxPlayers,
                        ping = s.RealPingMs ?? s.PingMs ?? 0,
                        qualityLabel = s.QualityLabel,
                        stabilityLabel = s.StabilityLabel,
                        fps = s.Fps ?? 60,
                        region = s.Region ?? "Não confirmada",
                        regionLabel = s.RegionLabel
                    }).ToList()
                };
            }

            case "servers.join":
            {
                var placeId = GetString(payload, "placeId")?.Trim() ?? "";
                var jobId = GetString(payload, "jobId")?.Trim() ?? "";
                if (string.IsNullOrWhiteSpace(placeId) || string.IsNullOrWhiteSpace(jobId))
                    throw new InvalidOperationException("Place ID e Job ID obrigatórios.");
                Process.Start(new ProcessStartInfo
                {
                    FileName = $"roblox://experiences/start?placeId={Uri.EscapeDataString(placeId)}&gameInstanceId={Uri.EscapeDataString(jobId)}",
                    UseShellExecute = true
                });
                return new { success = true, message = "Conectando ao servidor…" };
            }

            // --- INTEGRATIONS ---
            case "integrations.status":
                return new
                {
                    farm = GetFarmSnapshot(),
                    discordConnected = _services.Discord.IsConnected,
                    region = _services.Region.Current.Display,
                    interceptOwned = RobloxProtocolInterceptor.IsRikeowareOwned()
                };

            case "integrations.farmToggle":
            {
                var enabled = GetBool(payload, "enabled", false);
                _services.FarmMode.SetEnabled(enabled);
                return GetFarmSnapshot();
            }

            case "integrations.farmRejoin":
                await _services.FarmMode.TriggerManualRejoinAsync().ConfigureAwait(false);
                return GetFarmSnapshot();

            case "integrations.farmReset":
                _services.FarmMode.ResetCounters();
                return GetFarmSnapshot();

            case "integrations.discordTest":
            {
                var ok = await _services.Discord.TestPreviewAsync().ConfigureAwait(false);
                return new { success = ok, message = ok ? "Prévia publicada no seu Discord!" : "Não foi possível conectar ao Discord aberto neste PC." };
            }

            case "integrations.interceptToggle":
            {
                var enabled = GetBool(payload, "enabled", false);
                _services.Settings.Current.InterceptRobloxLaunches = enabled;
                _services.Settings.Save();
                RobloxAuthService.InterceptLaunches = enabled;
                var ok = enabled ? RobloxProtocolInterceptor.Apply(_services.Log) : RobloxProtocolInterceptor.Restore(_services.Log);
                return new { success = ok, interceptOwned = RobloxProtocolInterceptor.IsRikeowareOwned(), message = enabled ? "Interceptador ativado." : "Protocolo restaurado ao padrão do Roblox." };
            }

            // --- SUPPORT & MAINTENANCE ---
            case "support.diagnostics":
                return await new DiagnosticsService(_services).RunAsync().ConfigureAwait(false);

            case "support.history":
                return _services.History.GetRecent(100).Select(h => new
                {
                    time = h.DisplayTime,
                    action = h.Action,
                    detail = h.Summary
                }).ToList();

            case "support.historyClear":
                _services.History.Clear();
                return new { ok = true };

            case "support.sessions":
                return _services.Sessions.GetRecent(60).Select(s => new
                {
                    date = s.DateLabel,
                    game = s.GameName,
                    server = s.ServerDisplay,
                    duration = s.DurationLabel,
                    placeId = s.PlaceId,
                    isActive = s.IsActive
                }).ToList();

            case "support.cleanupScan":
                return await _services.Cleanup.ScanAsync().ConfigureAwait(false);

            case "support.cleanupRun":
            {
                var opts = new CleanupOptions
                {
                    RobloxLogs = GetBool(payload, "robloxLogs", true),
                    RobloxCache = GetBool(payload, "robloxCache", true),
                    NoozyLogs = GetBool(payload, "noozyLogs", true),
                    Backups = GetBool(payload, "backups", false)
                };
                return await _services.Cleanup.CleanAsync(opts).ConfigureAwait(false);
            }

            case "support.exportBackup":
            {
                var path = PickSaveFile("Exportar backup completo", "Backup Rikeoware (*.noozybackup)|*.noozybackup", $"rikeoware-backup-{DateTime.Now:yyyyMMdd}.noozybackup");
                if (path is null) return new { cancelled = true };
                var res = _services.Backup.ExportPackage(path);
                return new { success = res.Success, message = res.Message };
            }

            case "support.importBackup":
            {
                var path = PickOpenFile("Restaurar backup completo", "Backup Rikeoware (*.noozybackup)|*.noozybackup");
                if (path is null) return new { cancelled = true };
                var res = _services.Backup.ImportPackage(path);
                if (res.Success)
                {
                    _services.Settings.Load();
                    _services.FastFlags.Load();
                }
                return new { success = res.Success, message = res.Message };
            }

            // --- LOGS ---
            case "logs.list":
                return _services.Log.Entries.TakeLast(300).Select(e => new
                {
                    time = e.Timestamp.ToString("HH:mm:ss"),
                    level = e.Level,
                    message = e.Message,
                    display = e.Display
                }).ToList();

            case "logs.clear":
                RunOnUi(() => _services.Log.Entries.Clear());
                return new { ok = true };

            case "logs.openFolder":
            {
                var logsDir = Path.Combine(AppPaths.DataDirectory, "logs");
                Directory.CreateDirectory(logsDir);
                Process.Start(new ProcessStartInfo { FileName = logsDir, UseShellExecute = true });
                return new { ok = true };
            }

            case "app.checkUpdate":
            {
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Rikeoware/0.5.0");
                var json = await client.GetStringAsync("https://api.github.com/repos/GuiiDEV1/Rikeoware/releases/latest").ConfigureAwait(false);
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var tag = (doc.RootElement.TryGetProperty("tag_name", out var tProp) ? tProp.GetString() : null) ?? "v0.5.0";
                var url = (doc.RootElement.TryGetProperty("html_url", out var uProp) ? uProp.GetString() : null) ?? "https://github.com/GuiiDEV1/Rikeoware/releases";
                var cleanLatest = tag.TrimStart('v', 'V');
                var hasUpdate = Version.TryParse(cleanLatest, out var latestVer) && Version.TryParse("0.5.0", out var curVer) && latestVer > curVer;
                if (hasUpdate && GetBool(payload, "openBrowser", false))
                {
                    Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                }
                return new
                {
                    hasUpdate,
                    currentVersion = "0.5.0",
                    latestVersion = cleanLatest,
                    url,
                    message = hasUpdate
                        ? $"Nova versão disponível: v{cleanLatest} (atual: v0.5.0)."
                        : $"Você já está na versão mais recente (v0.5.0)."
                };
            }

            // --- SETTINGS ---
            case "settings.get":
                return SerializeSettings(_services.Settings.Current);

            case "settings.update":
                return UpdateSettings(payload);

            case "settings.migrateRikeoware":
            {
                var (success, _, message) = AppPaths.MigrateFromLegacyRikeoware();
                if (success)
                {
                    _services.Settings.Load();
                    _services.FastFlags.Load();
                    _services.Settings.Current.HasSeenOnboarding = true;
                    _services.Settings.Save();
                }
                return new
                {
                    success,
                    message,
                    settings = SerializeSettings(_services.Settings.Current),
                    flags = GetFlagsPayload(),
                    games = GetGameHubList(),
                    accounts = GetAccountsList()
                };
            }

            case "settings.resetAccessibility":
            {
                var s = _services.Settings.Current;
                s.UiScalePercent = 100;
                s.TextScalePercent = 100;
                s.WindowScalePreset = "Default";
                s.AutoAdjustWindowSizeOnZoom = true;
                s.HighContrastMode = false;
                s.ColorFilterMode = "None";
                s.EnhancedFocusIndicator = true;
                s.ReduceMotion = false;
                s.UiAnimationStyle = "Smooth";
                s.AccessibleTooltips = true;
                s.ScreenReaderAnnouncements = true;
                _services.Settings.Save();
                return SerializeSettings(s);
            }

            case "settings.pickBackground":
            {
                var path = PickOpenFile("Escolher plano de fundo", "Mídia (*.png;*.jpg;*.jpeg;*.webp;*.gif;*.mp4)|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.mp4");
                if (path is null) return new { cancelled = true };
                _services.Settings.Current.BackgroundPath = path;
                _services.Settings.Save();
                return SerializeSettings(_services.Settings.Current);
            }

            case "settings.pickTaskbarIcon":
            {
                var path = PickOpenFile("Escolher ícone", "Ícones/Imagens (*.ico;*.png)|*.ico;*.png");
                if (path is null) return new { cancelled = true };
                _services.Settings.Current.TaskbarCustomIconPath = path;
                _services.Settings.Save();
                return SerializeSettings(_services.Settings.Current);
            }

            default:
                throw new InvalidOperationException($"Ação desconhecida: {action}");
        }
    }

    private Task<object> BuildBootstrapAsync()
    {
        var snapshot = _services.Monitor.Current;
        _ = Task.Run(() => _services.Monitor.RefreshNowAsync());
        object result = new
        {
            appName = "Rikeoware",
            version = "0.5.0",
            status = snapshot,
            settings = SerializeSettings(_services.Settings.Current),
            games = GetGameHubList(),
            accounts = GetAccountsList(),
            farm = GetFarmSnapshot(),
            flags = GetFlagsPayload(),
            logs = _services.Log.Entries.TakeLast(120).Select(e => new { time = e.Timestamp.ToString("HH:mm:ss"), level = e.Level, message = e.Message, display = e.Display }).ToList()
        };
        return Task.FromResult(result);
    }

    private object GetGameHubList()
    {
        var accounts = _services.Accounts.GetAll();
        return _services.GameHub.GetGames().Select(g =>
        {
            var acc = !string.IsNullOrWhiteSpace(g.PreferredAccountId)
                ? accounts.FirstOrDefault(a => string.Equals(a.Id, g.PreferredAccountId, StringComparison.OrdinalIgnoreCase))
                : accounts.FirstOrDefault();
            return new
            {
                placeId = g.PlaceId,
                name = g.Name,
                thumbnailUrl = g.ThumbnailUrl,
                preferredAccountId = g.PreferredAccountId,
                accountLabel = acc is null ? "Conta padrão do sistema" : $"@{acc.Username}"
            };
        }).ToList();
    }

    private object GetAccountsList() =>
        _services.Accounts.GetAll().Select(a => new
        {
            id = a.Id,
            label = a.Label,
            username = a.Username,
            displayName = a.DisplayName,
            userId = a.UserId,
            avatarUrl = a.AvatarUrl,
            lastUsedAt = a.LastUsedAt
        }).ToList();

    private object GetFarmSnapshot() => new
    {
        enabled = _services.FarmMode.IsEnabled,
        status = _services.FarmMode.StatusMessage,
        placeId = _services.FarmMode.CurrentPlaceId,
        jobId = _services.FarmMode.CurrentJobId,
        gameName = _services.FarmMode.CurrentGameName,
        reconnects = _services.FarmMode.ReconnectCount,
        duration = _services.FarmMode.FarmDuration.ToString(@"hh\:mm\:ss")
    };

    private object GetFlagsPayload() =>
        _services.FastFlags.Flags.Select(f =>
        {
            var state = _services.Catalog.IsReady ? _services.Catalog.Classify(f.Name) : FlagCatalogState.Unverified;
            var hasRva = _services.Memory.HasRva(f.Name);
            var missingOnBuild = state == FlagCatalogState.Missing || (!hasRva && _services.Memory.OffsetCount > 1000);
            var statusLabel = state == FlagCatalogState.Missing
                ? "Inexistente"
                : (hasRva ? "RAM" : (missingOnBuild ? "Sem RVA" : (f.IsDynamic ? "Heap" : "JSON")));
            return new
            {
                name = f.Name,
                value = f.Value,
                type = f.Type,
                enabled = f.Enabled,
                bind = f.Bind,
                unapplyBind = f.UnapplyBind,
                pulseEnabled = f.PulseEnabled,
                pulseIntervalMs = f.PulseIntervalMs,
                source = f.Source,
                statusLabel,
                isMissing = missingOnBuild
            };
        }).ToList();

    private Task<object>? _activeDeploySyncTask;

    private Task<object> RunDeploymentSyncAsync()
    {
        if (_activeDeploySyncTask is { IsCompleted: false } inFlight)
            return inFlight;

        _deployCts = new CancellationTokenSource();
        var token = _deployCts.Token;
        _activeDeploySyncTask = RunDeploymentSyncCoreAsync(token);
        return _activeDeploySyncTask;
    }

    private async Task<object> RunDeploymentSyncCoreAsync(CancellationToken token)
    {
        _services.Log.Info("Deployment: iniciando sincronização com a versão oficial do Roblox...");
        try
        {
            var progress = new Progress<DeploymentProgress>(p => EmitEvent("deploymentProgress", p));
            var (updated, result, cleanup) = await _services.Deployment
                .EnsureLatestVersionAndCleanupAsync(progress, _services.Settings.Current.AutoCleanupOldRobloxVersions, token)
                .ConfigureAwait(false);

            if (result.Success && !string.IsNullOrWhiteSpace(result.VersionGuid))
            {
                await _services.Memory.LoadOffsetsAsync(result.VersionGuid).ConfigureAwait(false);
            }

            var msg = cleanup is { RemovedCount: > 0 } ? $"{result.Message} {cleanup.Message}" : result.Message;
            _services.Log.Info($"Deployment: {msg}");
            return new
            {
                updated,
                success = result.Success,
                versionGuid = result.VersionGuid,
                message = msg
            };
        }
        catch (Exception ex)
        {
            _services.Log.Warning($"Deployment: erro ao sincronizar ({ex.Message}).");
            return new { updated = false, success = false, versionGuid = "", message = ex.Message };
        }
    }

    private async Task<object> LaunchRobloxWithAutoUpdateAsync()
    {
        var s = _services.Settings.Current;
        EmitEvent("launchStage", new { stage = "Verificando versão do Roblox…", active = true });
        if (s.AutoUpdateRobloxOnStartup && _services.Roblox.GetRunningProcessId() is null)
        {
            var progress = new Progress<DeploymentProgress>(p => EmitEvent("deploymentProgress", p));
            var (updated, dep, cleanup) = await _services.Deployment
                .EnsureLatestVersionAndCleanupAsync(progress, s.AutoCleanupOldRobloxVersions)
                .ConfigureAwait(false);
            if (updated && dep.Success)
            {
                EmitEvent("launchStage", new { stage = "Sincronizando offsets (getvexor.fyi)…", active = true });
                await _services.Memory.LoadOffsetsAsync(dep.VersionGuid).ConfigureAwait(false);
            }
            if (cleanup is { RemovedCount: > 0 })
            {
                _services.Log.Info($"Rikeoware: {cleanup.Message}");
            }
        }

        EmitEvent("launchStage", new { stage = "Aplicando FastFlags e DF-Lock…", active = true });
        var values = _services.FastFlags.ActiveValues(s.BlockTelemetry, s.MultiInstanceEnabled);
        _services.Roblox.ApplyFastFlags(values, _services.FastFlags.Flags.ToList(), s.DfLock, s.AutoBackup, s.SafeMode);
        if (s.FpsUnlockerEnabled)
        {
            _services.Fps.SetCap(s.TargetFps, true);
        }

        var exe = _services.Roblox.GetActivePlayerExecutable();
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            EmitEvent("launchStage", new { stage = "", active = false });
            return new { success = false, message = "Executável do Roblox não encontrado. Use Versões > Atualizar & Limpar." };
        }

        EmitEvent("launchStage", new { stage = "Abrindo Roblox Player…", active = true });
        Process.Start(new ProcessStartInfo
        {
            FileName = exe,
            WorkingDirectory = Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory,
            UseShellExecute = false
        });
        _services.Log.Info("Rikeoware: Roblox iniciado com FastFlags aplicadas.");
        EmitEvent("launchStage", new { stage = "", active = false });
        return new { success = true, message = "Roblox iniciado com as FastFlags ativas." };
    }

    private object KillRobloxProcesses()
    {
        var killed = 0;
        foreach (var name in new[] { "RobloxPlayerBeta", "RobloxPlayer" })
        {
            foreach (var proc in Process.GetProcessesByName(name))
            {
                try { proc.Kill(entireProcessTree: true); killed++; }
                catch { }
                finally { proc.Dispose(); }
            }
        }
        return new { killed, message = killed > 0 ? $"{killed} processo(s) do Roblox encerrado(s)." : "Nenhum processo do Roblox em execução." };
    }

    private string? PickOpenFile(string title, string filter)
    {
        string? result = null;
        RunOnUi(() =>
        {
            var dlg = new OpenFileDialog { Title = title, Filter = filter };
            if (dlg.ShowDialog() == true) result = dlg.FileName;
        });
        return result;
    }

    private string? PickSaveFile(string title, string filter, string defaultName)
    {
        string? result = null;
        RunOnUi(() =>
        {
            var dlg = new SaveFileDialog { Title = title, Filter = filter, FileName = defaultName };
            if (dlg.ShowDialog() == true) result = dlg.FileName;
        });
        return result;
    }

    private static string GuessFlagType(string name)
    {
        if (name.StartsWith("FFlag", StringComparison.OrdinalIgnoreCase) || name.StartsWith("DFFlag", StringComparison.OrdinalIgnoreCase) || name.StartsWith("SFFlag", StringComparison.OrdinalIgnoreCase))
            return "Bool";
        if (name.StartsWith("FInt", StringComparison.OrdinalIgnoreCase) || name.StartsWith("DFInt", StringComparison.OrdinalIgnoreCase) || name.StartsWith("SFInt", StringComparison.OrdinalIgnoreCase))
            return "Int";
        return "String";
    }

    private static object SerializeSettings(AppSettings s) => new
    {
        language = s.Language,
        theme = s.Theme,
        accent = s.Accent,
        customAccentColor = s.CustomAccentColor,
        customTextPrimaryColor = s.CustomTextPrimaryColor,
        customTextSecondaryColor = s.CustomTextSecondaryColor,
        density = s.Density,
        navigationMode = s.NavigationMode == NavigationMode.Top ? "Top" : "Sidebar",
        sidebarSurfaceMode = s.SidebarSurfaceMode == SidebarSurfaceMode.Solid ? "Solid" : "Glass",
        sidebarCollapsed = s.SidebarCollapsed,
        rememberWindowLayout = s.RememberWindowLayout,
        startPage = s.StartPage,
        backgroundMode = s.BackgroundMode,
        backgroundPath = s.BackgroundPath,
        backgroundOpacity = s.BackgroundOpacity,
        taskbarIconMode = s.TaskbarIconMode,
        taskbarCustomIconPath = s.TaskbarCustomIconPath,

        autoApply = s.AutoApply,
        autoApplyGameProfiles = s.AutoApplyGameProfiles,
        closeToTray = s.CloseToTray,
        startWithWindows = s.StartWithWindows,
        toastsEnabled = s.ToastsEnabled,
        focusModeEnabled = s.FocusModeEnabled,
        streamingModeEnabled = s.StreamingModeEnabled,
        autoUpdateRobloxOnStartup = s.AutoUpdateRobloxOnStartup,
        autoCleanupOldRobloxVersions = s.AutoCleanupOldRobloxVersions,
        lowEndModeEnabled = s.LowEndModeEnabled,
        suspendWebUiOnPlay = s.SuspendWebUiOnPlay,
        useLegacyWpfUi = s.UseLegacyWpfUi,
        christmasThemeEnabled = s.ChristmasThemeEnabled,
        christmasOfferShown = s.ChristmasOfferShown,
        hasSeenOnboarding = s.HasSeenOnboarding,

        persistenceMode = (int)s.PersistenceMode,
        watchdogInterval = s.WatchdogInterval,
        highPrecisionTimer = s.HighPrecisionTimer,
        highProcessPriority = s.HighProcessPriority,
        cpuAffinityOptimization = s.CpuAffinityOptimization,
        backgroundThrottlingEnabled = s.BackgroundThrottlingEnabled,
        backgroundTargetFps = s.BackgroundTargetFps,
        backgroundRamCleanup = s.BackgroundRamCleanup,
        blockTelemetry = s.BlockTelemetry,
        autoBackup = s.AutoBackup,
        safeMode = s.SafeMode,
        liveMemoryEnabled = s.LiveMemoryEnabled,
        dfLock = s.DfLock,
        fpsUnlockerEnabled = s.FpsUnlockerEnabled,
        targetFps = s.TargetFps,
        applyFlagsToStudio = s.ApplyFlagsToStudio,
        crashGuardEnabled = s.CrashGuardEnabled,
        multiInstanceEnabled = s.MultiInstanceEnabled,
        regionTrackingEnabled = s.RegionTrackingEnabled,
        interceptRobloxLaunches = s.InterceptRobloxLaunches,

        farmModeEnabled = s.FarmModeEnabled,
        farmAutoRejoin = s.FarmAutoRejoin,
        farmRejoinExactServer = s.FarmRejoinExactServer,
        farmAntiAfk = s.FarmAntiAfk,
        farmSmartThrottling = s.FarmSmartThrottling,
        farmPreferLowPingServers = s.FarmPreferLowPingServers,
        farmMaxAcceptablePingMs = s.FarmMaxAcceptablePingMs,

        discordPresenceEnabled = s.DiscordPresenceEnabled,
        discordRpcActivityType = s.DiscordRpcActivityType,
        discordRpcUpdateIntervalSeconds = s.DiscordRpcUpdateIntervalSeconds,
        discordRpcShowAccount = s.DiscordRpcShowAccount,
        discordRpcShowServer = s.DiscordRpcShowServer,
        discordRpcShowTimestamps = s.DiscordRpcShowTimestamps,
        discordRpcShowWhenRobloxClosed = s.DiscordRpcShowWhenRobloxClosed,
        discordRpcLargeImageMode = s.DiscordRpcLargeImageMode,
        discordRpcLargeImageValue = s.DiscordRpcLargeImageValue,
        discordRpcLargeText = s.DiscordRpcLargeText,
        discordRpcSmallImageMode = s.DiscordRpcSmallImageMode,
        discordRpcSmallImageValue = s.DiscordRpcSmallImageValue,
        discordRpcSmallText = s.DiscordRpcSmallText,
        discordRpcDetails = s.DiscordRpcDetails,
        discordRpcState = s.DiscordRpcState,
        discordRpcButton1Label = s.DiscordRpcButton1Label,
        discordRpcButton1Url = s.DiscordRpcButton1Url,
        discordRpcButton2Label = s.DiscordRpcButton2Label,
        discordRpcButton2Url = s.DiscordRpcButton2Url,

        uiScalePercent = s.UiScalePercent,
        textScalePercent = s.TextScalePercent,
        windowScalePreset = s.WindowScalePreset,
        autoAdjustWindowSizeOnZoom = s.AutoAdjustWindowSizeOnZoom,
        highContrastMode = s.HighContrastMode,
        colorFilterMode = s.ColorFilterMode,
        enhancedFocusIndicator = s.EnhancedFocusIndicator,
        reduceMotion = s.ReduceMotion,
        uiAnimationStyle = s.UiAnimationStyle,
        accessibleTooltips = s.AccessibleTooltips,
        screenReaderAnnouncements = s.ScreenReaderAnnouncements
    };

    private object UpdateSettings(JsonElement payload)
    {
        var s = _services.Settings.Current;
        if (Has(payload, "language")) s.Language = GetString(payload, "language") ?? s.Language;
        if (Has(payload, "theme")) s.Theme = GetString(payload, "theme") ?? s.Theme;
        if (Has(payload, "accent")) s.Accent = GetString(payload, "accent") ?? s.Accent;
        if (Has(payload, "customAccentColor")) s.CustomAccentColor = GetString(payload, "customAccentColor") ?? "";
        if (Has(payload, "customTextPrimaryColor")) s.CustomTextPrimaryColor = GetString(payload, "customTextPrimaryColor") ?? "";
        if (Has(payload, "customTextSecondaryColor")) s.CustomTextSecondaryColor = GetString(payload, "customTextSecondaryColor") ?? "";
        if (Has(payload, "density")) s.Density = GetString(payload, "density") ?? s.Density;
        if (Has(payload, "navigationMode"))
            s.NavigationMode = string.Equals(GetString(payload, "navigationMode"), "Top", StringComparison.OrdinalIgnoreCase)
                ? NavigationMode.Top : NavigationMode.Sidebar;
        if (Has(payload, "sidebarSurfaceMode"))
            s.SidebarSurfaceMode = string.Equals(GetString(payload, "sidebarSurfaceMode"), "Solid", StringComparison.OrdinalIgnoreCase)
                ? SidebarSurfaceMode.Solid : SidebarSurfaceMode.Glass;
        if (Has(payload, "sidebarCollapsed")) s.SidebarCollapsed = GetBool(payload, "sidebarCollapsed", s.SidebarCollapsed);
        if (Has(payload, "rememberWindowLayout")) s.RememberWindowLayout = GetBool(payload, "rememberWindowLayout", s.RememberWindowLayout);
        if (Has(payload, "startPage")) s.StartPage = GetString(payload, "startPage") ?? s.StartPage;
        if (Has(payload, "backgroundMode")) s.BackgroundMode = GetString(payload, "backgroundMode") ?? s.BackgroundMode;
        if (Has(payload, "backgroundPath")) s.BackgroundPath = GetString(payload, "backgroundPath") ?? s.BackgroundPath;
        if (Has(payload, "backgroundOpacity") && payload.GetProperty("backgroundOpacity").TryGetDouble(out var op)) s.BackgroundOpacity = Math.Clamp(op, 0.03, 0.65);
        if (Has(payload, "taskbarIconMode")) s.TaskbarIconMode = GetString(payload, "taskbarIconMode") ?? s.TaskbarIconMode;
        if (Has(payload, "taskbarCustomIconPath")) s.TaskbarCustomIconPath = GetString(payload, "taskbarCustomIconPath") ?? s.TaskbarCustomIconPath;

        if (Has(payload, "autoApply")) s.AutoApply = GetBool(payload, "autoApply", s.AutoApply);
        if (Has(payload, "autoApplyGameProfiles")) s.AutoApplyGameProfiles = GetBool(payload, "autoApplyGameProfiles", s.AutoApplyGameProfiles);
        if (Has(payload, "closeToTray")) s.CloseToTray = GetBool(payload, "closeToTray", s.CloseToTray);
        if (Has(payload, "startWithWindows"))
        {
            s.StartWithWindows = GetBool(payload, "startWithWindows", s.StartWithWindows);
            _services.Startup.SetEnabled(s.StartWithWindows);
        }
        if (Has(payload, "toastsEnabled")) s.ToastsEnabled = GetBool(payload, "toastsEnabled", s.ToastsEnabled);
        if (Has(payload, "focusModeEnabled")) s.FocusModeEnabled = GetBool(payload, "focusModeEnabled", s.FocusModeEnabled);
        if (Has(payload, "streamingModeEnabled")) s.StreamingModeEnabled = GetBool(payload, "streamingModeEnabled", s.StreamingModeEnabled);
        if (Has(payload, "autoUpdateRobloxOnStartup")) s.AutoUpdateRobloxOnStartup = GetBool(payload, "autoUpdateRobloxOnStartup", s.AutoUpdateRobloxOnStartup);
        if (Has(payload, "autoCleanupOldRobloxVersions")) s.AutoCleanupOldRobloxVersions = GetBool(payload, "autoCleanupOldRobloxVersions", s.AutoCleanupOldRobloxVersions);
        if (Has(payload, "lowEndModeEnabled"))
        {
            s.LowEndModeEnabled = GetBool(payload, "lowEndModeEnabled", s.LowEndModeEnabled);
            if (s.LowEndModeEnabled) s.ReduceMotion = true;
            RunOnUi(() =>
            {
                if (Application.Current?.MainWindow is WebShellWindow shell) shell.ApplyBackdropPreference();
            });
        }
        if (Has(payload, "suspendWebUiOnPlay")) s.SuspendWebUiOnPlay = GetBool(payload, "suspendWebUiOnPlay", s.SuspendWebUiOnPlay);
        if (Has(payload, "useLegacyWpfUi")) s.UseLegacyWpfUi = GetBool(payload, "useLegacyWpfUi", s.UseLegacyWpfUi);
        if (Has(payload, "christmasThemeEnabled")) s.ChristmasThemeEnabled = GetBool(payload, "christmasThemeEnabled", s.ChristmasThemeEnabled);
        if (Has(payload, "christmasOfferShown")) s.ChristmasOfferShown = GetBool(payload, "christmasOfferShown", s.ChristmasOfferShown);
        if (Has(payload, "hasSeenOnboarding")) s.HasSeenOnboarding = GetBool(payload, "hasSeenOnboarding", s.HasSeenOnboarding);

        if (Has(payload, "persistenceMode") && Enum.IsDefined(typeof(FlagPersistenceMode), GetInt(payload, "persistenceMode", (int)s.PersistenceMode)))
            s.PersistenceMode = (FlagPersistenceMode)GetInt(payload, "persistenceMode", (int)s.PersistenceMode);
        if (Has(payload, "watchdogInterval")) s.WatchdogInterval = Math.Clamp(GetInt(payload, "watchdogInterval", s.WatchdogInterval), 1, 60);
        if (Has(payload, "highPrecisionTimer")) s.HighPrecisionTimer = GetBool(payload, "highPrecisionTimer", s.HighPrecisionTimer);
        if (Has(payload, "highProcessPriority")) s.HighProcessPriority = GetBool(payload, "highProcessPriority", s.HighProcessPriority);
        if (Has(payload, "cpuAffinityOptimization")) s.CpuAffinityOptimization = GetBool(payload, "cpuAffinityOptimization", s.CpuAffinityOptimization);
        if (Has(payload, "backgroundThrottlingEnabled")) s.BackgroundThrottlingEnabled = GetBool(payload, "backgroundThrottlingEnabled", s.BackgroundThrottlingEnabled);
        if (Has(payload, "backgroundTargetFps")) s.BackgroundTargetFps = Math.Clamp(GetInt(payload, "backgroundTargetFps", s.BackgroundTargetFps), 10, 120);
        if (Has(payload, "backgroundRamCleanup")) s.BackgroundRamCleanup = GetBool(payload, "backgroundRamCleanup", s.BackgroundRamCleanup);
        if (Has(payload, "blockTelemetry")) s.BlockTelemetry = GetBool(payload, "blockTelemetry", s.BlockTelemetry);
        if (Has(payload, "autoBackup")) s.AutoBackup = GetBool(payload, "autoBackup", s.AutoBackup);
        if (Has(payload, "safeMode")) s.SafeMode = GetBool(payload, "safeMode", s.SafeMode);
        if (Has(payload, "liveMemoryEnabled")) s.LiveMemoryEnabled = GetBool(payload, "liveMemoryEnabled", s.LiveMemoryEnabled);
        if (Has(payload, "dfLock")) s.DfLock = GetBool(payload, "dfLock", s.DfLock);
        if (Has(payload, "fpsUnlockerEnabled")) s.FpsUnlockerEnabled = GetBool(payload, "fpsUnlockerEnabled", s.FpsUnlockerEnabled);
        if (Has(payload, "targetFps")) s.TargetFps = Math.Clamp(GetInt(payload, "targetFps", s.TargetFps), 30, 9999);
        if (Has(payload, "applyFlagsToStudio")) s.ApplyFlagsToStudio = GetBool(payload, "applyFlagsToStudio", s.ApplyFlagsToStudio);
        if (Has(payload, "crashGuardEnabled")) s.CrashGuardEnabled = GetBool(payload, "crashGuardEnabled", s.CrashGuardEnabled);
        if (Has(payload, "multiInstanceEnabled")) s.MultiInstanceEnabled = GetBool(payload, "multiInstanceEnabled", s.MultiInstanceEnabled);
        if (Has(payload, "regionTrackingEnabled")) s.RegionTrackingEnabled = GetBool(payload, "regionTrackingEnabled", s.RegionTrackingEnabled);

        if (Has(payload, "farmAutoRejoin")) s.FarmAutoRejoin = GetBool(payload, "farmAutoRejoin", s.FarmAutoRejoin);
        if (Has(payload, "farmRejoinExactServer")) s.FarmRejoinExactServer = GetBool(payload, "farmRejoinExactServer", s.FarmRejoinExactServer);
        if (Has(payload, "farmAntiAfk")) s.FarmAntiAfk = GetBool(payload, "farmAntiAfk", s.FarmAntiAfk);
        if (Has(payload, "farmSmartThrottling")) s.FarmSmartThrottling = GetBool(payload, "farmSmartThrottling", s.FarmSmartThrottling);
        if (Has(payload, "farmPreferLowPingServers")) s.FarmPreferLowPingServers = GetBool(payload, "farmPreferLowPingServers", s.FarmPreferLowPingServers);
        if (Has(payload, "farmMaxAcceptablePingMs")) s.FarmMaxAcceptablePingMs = Math.Clamp(GetInt(payload, "farmMaxAcceptablePingMs", s.FarmMaxAcceptablePingMs), 20, 500);

        if (Has(payload, "discordPresenceEnabled")) s.DiscordPresenceEnabled = GetBool(payload, "discordPresenceEnabled", s.DiscordPresenceEnabled);
        if (Has(payload, "discordRpcActivityType")) s.DiscordRpcActivityType = GetString(payload, "discordRpcActivityType") ?? s.DiscordRpcActivityType;
        if (Has(payload, "discordRpcUpdateIntervalSeconds")) s.DiscordRpcUpdateIntervalSeconds = Math.Clamp(GetInt(payload, "discordRpcUpdateIntervalSeconds", s.DiscordRpcUpdateIntervalSeconds), 2, 60);
        if (Has(payload, "discordRpcShowAccount")) s.DiscordRpcShowAccount = GetBool(payload, "discordRpcShowAccount", s.DiscordRpcShowAccount);
        if (Has(payload, "discordRpcShowServer")) s.DiscordRpcShowServer = GetBool(payload, "discordRpcShowServer", s.DiscordRpcShowServer);
        if (Has(payload, "discordRpcShowTimestamps")) s.DiscordRpcShowTimestamps = GetBool(payload, "discordRpcShowTimestamps", s.DiscordRpcShowTimestamps);
        if (Has(payload, "discordRpcShowWhenRobloxClosed")) s.DiscordRpcShowWhenRobloxClosed = GetBool(payload, "discordRpcShowWhenRobloxClosed", s.DiscordRpcShowWhenRobloxClosed);
        if (Has(payload, "discordRpcLargeImageMode")) s.DiscordRpcLargeImageMode = GetString(payload, "discordRpcLargeImageMode") ?? s.DiscordRpcLargeImageMode;
        if (Has(payload, "discordRpcLargeImageValue")) s.DiscordRpcLargeImageValue = GetString(payload, "discordRpcLargeImageValue") ?? "";
        if (Has(payload, "discordRpcLargeText")) s.DiscordRpcLargeText = GetString(payload, "discordRpcLargeText") ?? "";
        if (Has(payload, "discordRpcSmallImageMode")) s.DiscordRpcSmallImageMode = GetString(payload, "discordRpcSmallImageMode") ?? s.DiscordRpcSmallImageMode;
        if (Has(payload, "discordRpcSmallImageValue")) s.DiscordRpcSmallImageValue = GetString(payload, "discordRpcSmallImageValue") ?? "";
        if (Has(payload, "discordRpcSmallText")) s.DiscordRpcSmallText = GetString(payload, "discordRpcSmallText") ?? "";
        if (Has(payload, "discordRpcDetails")) s.DiscordRpcDetails = GetString(payload, "discordRpcDetails") ?? "";
        if (Has(payload, "discordRpcState")) s.DiscordRpcState = GetString(payload, "discordRpcState") ?? "";
        if (Has(payload, "discordRpcButton1Label")) s.DiscordRpcButton1Label = GetString(payload, "discordRpcButton1Label") ?? "";
        if (Has(payload, "discordRpcButton1Url")) s.DiscordRpcButton1Url = GetString(payload, "discordRpcButton1Url") ?? "";
        if (Has(payload, "discordRpcButton2Label")) s.DiscordRpcButton2Label = GetString(payload, "discordRpcButton2Label") ?? "";
        if (Has(payload, "discordRpcButton2Url")) s.DiscordRpcButton2Url = GetString(payload, "discordRpcButton2Url") ?? "";

        if (Has(payload, "uiScalePercent")) s.UiScalePercent = Math.Clamp(GetInt(payload, "uiScalePercent", s.UiScalePercent), 80, 200);
        if (Has(payload, "textScalePercent")) s.TextScalePercent = Math.Clamp(GetInt(payload, "textScalePercent", s.TextScalePercent), 100, 150);
        if (Has(payload, "windowScalePreset"))
        {
            s.WindowScalePreset = GetString(payload, "windowScalePreset") ?? s.WindowScalePreset;
            ApplyWindowPresetOnUi(s.WindowScalePreset);
        }
        if (Has(payload, "autoAdjustWindowSizeOnZoom")) s.AutoAdjustWindowSizeOnZoom = GetBool(payload, "autoAdjustWindowSizeOnZoom", s.AutoAdjustWindowSizeOnZoom);
        if (Has(payload, "highContrastMode")) s.HighContrastMode = GetBool(payload, "highContrastMode", s.HighContrastMode);
        if (Has(payload, "colorFilterMode")) s.ColorFilterMode = GetString(payload, "colorFilterMode") ?? s.ColorFilterMode;
        if (Has(payload, "enhancedFocusIndicator")) s.EnhancedFocusIndicator = GetBool(payload, "enhancedFocusIndicator", s.EnhancedFocusIndicator);
        if (Has(payload, "reduceMotion")) s.ReduceMotion = GetBool(payload, "reduceMotion", s.ReduceMotion);
        if (Has(payload, "uiAnimationStyle")) s.UiAnimationStyle = GetString(payload, "uiAnimationStyle") ?? s.UiAnimationStyle;
        if (Has(payload, "accessibleTooltips")) s.AccessibleTooltips = GetBool(payload, "accessibleTooltips", s.AccessibleTooltips);
        if (Has(payload, "screenReaderAnnouncements")) s.ScreenReaderAnnouncements = GetBool(payload, "screenReaderAnnouncements", s.ScreenReaderAnnouncements);

        _services.Settings.Save();
        return SerializeSettings(s);
    }

    private void ApplyWindowPresetOnUi(string preset)
    {
        RunOnUi(() =>
        {
            var win = Application.Current?.MainWindow;
            if (win is null) return;
            var (w, h) = preset switch
            {
                "Medium" => (1360d, 840d),
                "Large" => (1500d, 920d),
                "Wide" => (1680d, 1000d),
                "Full" => (1920d, 1080d),
                _ => (1200d, 760d)
            };
            win.Width = Math.Min(w, SystemParameters.WorkArea.Width);
            win.Height = Math.Min(h, SystemParameters.WorkArea.Height);
        });
    }

    private void RunOnUi(Action action)
    {
        if (_uiDispatcher is not null && !_uiDispatcher.CheckAccess())
        {
            _uiDispatcher.Invoke(action);
        }
        else
        {
            action();
        }
    }

    private static bool Has(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out _);

    private static string? GetString(JsonElement el, string prop) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static bool GetBool(JsonElement el, string prop, bool fallback) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) &&
        (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)
            ? v.GetBoolean()
            : fallback;

    private static int GetInt(JsonElement el, string prop, int fallback) =>
        el.ValueKind == JsonValueKind.Object && el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var num)
            ? num
            : fallback;

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _services.Monitor.SnapshotChanged -= OnMonitorSnapshotChanged;
        _services.Log.EntryAdded -= OnLogEntryAdded;
        _services.FarmMode.StateChanged -= OnFarmStateChanged;
        _deployCts?.Cancel();
        _deployCts?.Dispose();
    }
}
