using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Rikeoware.Services;

namespace Rikeoware.Views;

public partial class FlagBrowserWindow : Window
{
    private static readonly string[] TypePrefixes =
    [
        "DFFlag", "DFInt", "DFLog", "DFString", "DFFloat",
        "SFFlag", "SFInt", "SFString", "SFLog",
        "FFlag", "FInt", "FLog", "FString", "FFloat"
    ];

    private static readonly Dictionary<string, string> TypeLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bool"] = "Bool",
        ["int"] = "Int",
        ["float"] = "Float",
        ["string"] = "String"
    };

    private readonly AppServices _services;
    private readonly List<FlagBrowserItem> _all = [];

    public string? SelectedFlagName { get; private set; }
    public string? SelectedFlagType { get; private set; }

    public FlagBrowserWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        LoadItems();
        ApplyFilter();
    }

    private void LoadItems()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in _services.Catalog.Current?.Names ?? (IReadOnlySet<string>)new HashSet<string>())
        {
            if (HasTypePrefix(name)) names.Add(name);
        }
        foreach (var name in _services.Memory.RvaOffsets.Keys)
        {
            if (HasTypePrefix(name)) names.Add(name);
        }

        foreach (var name in names)
        {
            var hasRva = _services.Memory.HasRva(name);
            var type = TypeLabels.TryGetValue(MemoryService.ResolveFlagType(name, null), out var label) ? label : "String";
            _all.Add(new FlagBrowserItem
            {
                Name = name,
                Type = type,
                HasRva = hasRva,
                RamText = hasRva ? "RAM" : "—",
                Tip = hasRva
                    ? $"{name} — endereço resolvido nesta build; injeta direto na memória."
                    : $"{name} — sem endereço nesta build; pode entrar apenas pelo ClientAppSettings.json."
            });
        }

        _all.Sort((a, b) =>
        {
            var byRam = b.HasRva.CompareTo(a.HasRva);
            return byRam != 0 ? byRam : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        var catalogState = _services.Catalog.IsReady ? "catálogo" : "lista parcial";
        var ramCount = _all.Count(item => item.HasRva);
        SubtitleText.Text = $"{_all.Count} flags disponíveis ({catalogState}) · {ramCount} com endereço na RAM · duplo clique para escolher.";
    }

    private static bool HasTypePrefix(string name)
    {
        foreach (var prefix in TypePrefixes)
        {
            if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private void ApplyFilter()
    {
        var term = SearchBox.Text?.Trim() ?? string.Empty;
        var filtered = string.IsNullOrEmpty(term)
            ? _all
            : _all.Where(item => item.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

        FlagsList.ItemsSource = filtered;
        FilterCountText.Text = string.IsNullOrEmpty(term)
            ? $"{_all.Count} flags"
            : $"{filtered.Count} de {_all.Count}";
        UpdateUseButton();
    }

    private void UpdateUseButton()
    {
        UseButton.IsEnabled = FlagsList.SelectedItem is FlagBrowserItem;
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void FlagsList_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateUseButton();

    private void FlagsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (FlagsList.SelectedItem is FlagBrowserItem) ConfirmSelection();
    }

    private void Use_Click(object sender, RoutedEventArgs e) => ConfirmSelection();

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ConfirmSelection()
    {
        if (FlagsList.SelectedItem is not FlagBrowserItem item) return;
        SelectedFlagName = item.Name;
        SelectedFlagType = item.Type;
        DialogResult = true;
    }
}

public sealed class FlagBrowserItem
{
    public string Name { get; init; } = string.Empty;
    public string Type { get; init; } = "String";
    public string RamText { get; init; } = "—";
    public bool HasRva { get; init; }
    public string Tip { get; init; } = string.Empty;
}
