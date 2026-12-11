using System.Text.Json;
using Rikeoware.Models;

namespace Rikeoware.Services;

/// <summary>Stores per-game FastFlag profiles without changing the global preset store.</summary>
public sealed class GameProfileService(JsonFileService json, LogService log, string? storagePath = null)
{
    private readonly string _storagePath = storagePath ?? AppPaths.GameProfilesFile;
    private readonly object _gate = new();
    private readonly LogService _log = log;
    private List<GameProfile> _profiles = [];
    private string? _appliedSessionKey;
    private Dictionary<string, string>? _globalFlagsBackup;

    public GameProfile? ActiveProfile { get; private set; }
    public event Action<GameProfile?>? ProfileChanged;

    public IReadOnlyList<GameProfile> LoadAll()
    {
        lock (_gate)
        {
            if (_profiles.Count > 0) return _profiles.ToArray();
            try
            {
                _profiles = json.Load(_storagePath, new List<GameProfile>())
                    .Where(x => !string.IsNullOrWhiteSpace(x.Name) && (!string.IsNullOrWhiteSpace(x.PlaceId) || !string.IsNullOrWhiteSpace(x.UniverseId)))
                    .ToList();
            }
            catch (Exception ex) { _log.Warning($"Perfis de jogo: não foi possível carregar ({ex.Message})."); _profiles = []; }
            return _profiles.ToArray();
        }
    }

    public void Reload()
    {
        lock (_gate)
        {
            _profiles.Clear();
            LoadAll();
        }
    }

    public GameProfile? GetById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return LoadAll().FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    public GameProfile? GetByPlaceId(string? placeId)
    {
        if (string.IsNullOrWhiteSpace(placeId)) return null;
        return LoadAll().FirstOrDefault(p => string.Equals(p.PlaceId, placeId, StringComparison.OrdinalIgnoreCase));
    }

    public GameProfile? FindMatch(RobloxLogState state)
    {
        if (string.IsNullOrWhiteSpace(state.PlaceId) && string.IsNullOrWhiteSpace(state.UniverseId)) return null;
        return LoadAll().FirstOrDefault(profile =>
            (!string.IsNullOrWhiteSpace(state.UniverseId) && string.Equals(profile.UniverseId, state.UniverseId, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrWhiteSpace(state.PlaceId) && string.Equals(profile.PlaceId, state.PlaceId, StringComparison.OrdinalIgnoreCase)));
    }

    public bool WasAppliedFor(RobloxLogState state)
    {
        var key = SessionKey(state);
        return key is not null && string.Equals(_appliedSessionKey, key, StringComparison.OrdinalIgnoreCase);
    }

    public void MarkApplied(RobloxLogState state) => _appliedSessionKey = SessionKey(state);

    public void CheckAndApplyAutoSwitch(RobloxLogState state, RobloxService roblox, FastFlagService flags, SettingsService settings)
    {
        if (state.IsActive && !string.IsNullOrWhiteSpace(state.PlaceId))
        {
            var profile = FindMatch(state);
            if (profile is not null)
            {
                if (!WasAppliedFor(state))
                {
                    lock (_gate)
                    {
                        _globalFlagsBackup ??= flags.Flags
                            .Where(f => f.Enabled)
                            .ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
                    }

                    flags.Replace(profile.Flags);

                    var activeValues = flags.ActiveValues(settings.Current.BlockTelemetry);
                    var activeModels = flags.Flags.ToArray();
                    roblox.ApplyFastFlags(activeValues, activeModels, settings.Current.DfLock, settings.Current.AutoBackup, settings.Current.SafeMode);

                    MarkApplied(state);
                    ActiveProfile = profile;
                    ProfileChanged?.Invoke(profile);
                    _log.Info($"[Perfis por Jogo] Perfil '{profile.Name}' aplicado automaticamente para Place {state.PlaceId} ({profile.Flags.Count} flags).");
                }
            }
            else
            {
                // In game, but no game profile defined for this place. If a game profile was active, restore global defaults
                if (_appliedSessionKey is not null && _globalFlagsBackup is not null)
                {
                    RestoreGlobalProfile(roblox, flags, settings);
                }
            }
        }
        else if (!state.IsActive)
        {
            // Game exited: restore global defaults if a profile was applied
            if (_globalFlagsBackup is not null)
            {
                RestoreGlobalProfile(roblox, flags, settings);
            }
        }
    }

    private void RestoreGlobalProfile(RobloxService roblox, FastFlagService flags, SettingsService settings)
    {
        lock (_gate)
        {
            if (_globalFlagsBackup is null) return;
            flags.Replace(_globalFlagsBackup);
            _globalFlagsBackup = null;
            _appliedSessionKey = null;
            ActiveProfile = null;
        }

        try
        {
            var activeValues = flags.ActiveValues(settings.Current.BlockTelemetry);
            var activeModels = flags.Flags.ToArray();
            roblox.ApplyFastFlags(activeValues, activeModels, settings.Current.DfLock, settings.Current.AutoBackup, settings.Current.SafeMode);
        }
        catch { }

        ProfileChanged?.Invoke(null);
        _log.Info("[Perfis por Jogo] Restaurado perfil Global padrão de FastFlags.");
    }

    public GameProfile Save(GameProfile profile)
    {
        lock (_gate)
        {
            profile.Id = string.IsNullOrWhiteSpace(profile.Id) ? Guid.NewGuid().ToString("N") : profile.Id;
            profile.Name = profile.Name.Trim();
            profile.UpdatedAt = DateTime.UtcNow;
            var existing = _profiles.FindIndex(x => string.Equals(x.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0) _profiles[existing] = profile;
            else _profiles.Add(profile);
            json.Save(_storagePath, _profiles);
            return profile;
        }
    }

    public bool Delete(GameProfile profile)
    {
        lock (_gate)
        {
            var removed = _profiles.RemoveAll(x => string.Equals(x.Id, profile.Id, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed) json.Save(_storagePath, _profiles);
            if (ActiveProfile?.Id == profile.Id)
            {
                ActiveProfile = null;
                ProfileChanged?.Invoke(null);
            }
            return removed;
        }
    }

    private static string? SessionKey(RobloxLogState state) =>
        !string.IsNullOrWhiteSpace(state.JobId) ? $"job:{state.JobId}" :
        !string.IsNullOrWhiteSpace(state.PlaceId) ? $"place:{state.PlaceId}" : null;
}
