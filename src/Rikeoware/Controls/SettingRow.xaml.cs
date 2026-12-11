using System.Windows;
using System.Windows.Controls;

namespace Rikeoware.Controls;

public partial class SettingRow : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(SettingRow), new PropertyMetadata(string.Empty));
    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(nameof(Description), typeof(string), typeof(SettingRow), new PropertyMetadata(string.Empty));
    public static readonly DependencyProperty ControlContentProperty = DependencyProperty.Register(nameof(ControlContent), typeof(object), typeof(SettingRow), new PropertyMetadata(null));
    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public object? ControlContent { get => GetValue(ControlContentProperty); set => SetValue(ControlContentProperty, value); }
    public SettingRow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ApplyResponsiveLayout();
        Loaded += (_, _) => ApplyResponsiveLayout();
    }

    private void ApplyResponsiveLayout()
    {
        var stacked = ActualWidth > 0 && ActualWidth < 780;
        Grid.SetRow(DescriptionPanel, 0);
        Grid.SetColumn(DescriptionPanel, 0);
        Grid.SetColumnSpan(DescriptionPanel, stacked ? 2 : 1);
        Grid.SetRow(ControlPresenter, stacked ? 1 : 0);
        Grid.SetColumn(ControlPresenter, stacked ? 0 : 1);
        Grid.SetColumnSpan(ControlPresenter, stacked ? 2 : 1);
        ControlPresenter.Margin = stacked ? new Thickness(0, 8, 0, 0) : new Thickness(16, 0, 0, 0);
        ControlPresenter.HorizontalAlignment = stacked ? HorizontalAlignment.Left : HorizontalAlignment.Right;
    }
}
