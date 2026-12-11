using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace Rikeoware.Models;

public sealed class FastFlag : INotifyPropertyChanged
{
    private string _value = string.Empty;
    private string _type = "String";
    private bool _enabled = true;
    private string? _bind;
    private string? _unapplyBind;
    private bool _pulseEnabled;
    private int _pulseIntervalMs = 50;
    private int _pulseReturnIntervalMs = 1;

    public required string Name { get; init; }
    public string Value { get => _value; set { _value = value; OnPropertyChanged(); } }
    public string Type { get => _type; set { _type = value; OnPropertyChanged(); } }
    public bool Enabled { get => _enabled; set { _enabled = value; OnPropertyChanged(); } }
    public string Source { get; init; } = "Usuário";
    public string? Bind { get => _bind; set { _bind = value; OnPropertyChanged(); } }
    public string? UnapplyBind { get => _unapplyBind; set { _unapplyBind = value; OnPropertyChanged(); } }
    public List<string> CycleStates { get; init; } = [];
    /// <summary>Runs the configured cycle automatically once when the primary bind is pressed.</summary>
    public bool PulseEnabled { get => _pulseEnabled; set { _pulseEnabled = value; OnPropertyChanged(); } }
    /// <summary>Delay between pulse states. Values below 1 ms are clamped to the supported minimum.</summary>
    public int PulseIntervalMs
    {
        get => _pulseIntervalMs;
        set { _pulseIntervalMs = Math.Clamp(value, 1, 5000); OnPropertyChanged(); }
    }
    /// <summary>Delay before the final pulse state (false → true for the default Bool pulse).</summary>
    public int PulseReturnIntervalMs
    {
        get => _pulseReturnIntervalMs;
        set { _pulseReturnIntervalMs = Math.Clamp(value, 1, 5000); OnPropertyChanged(); }
    }
    [JsonIgnore] public int CycleIndex { get; set; } = -1;
    [JsonIgnore] public bool IsDynamic => Name.StartsWith("DF", StringComparison.OrdinalIgnoreCase) || Name.StartsWith("SF", StringComparison.OrdinalIgnoreCase);
    [JsonIgnore] public string PipelineDescription => IsDynamic ? "RAM + Heap (DF-Lock)" : "Boot (ClientAppSettings.json)";

    private string _catalogLabel = string.Empty;
    private bool _catalogMissing;
    /// <summary>Per-build catalog verdict shown in the grid ("OK", "Removida", …).</summary>
    [JsonIgnore] public string CatalogLabel { get => _catalogLabel; set { if (_catalogLabel == value) return; _catalogLabel = value; OnPropertyChanged(); } }
    [JsonIgnore] public bool IsCatalogMissing { get => _catalogMissing; set { if (_catalogMissing == value) return; _catalogMissing = value; OnPropertyChanged(); } }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
