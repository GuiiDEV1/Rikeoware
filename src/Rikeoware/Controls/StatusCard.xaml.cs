using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Rikeoware.Controls;

public partial class StatusCard : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(string),
        typeof(StatusCard),
        new PropertyMetadata(string.Empty, (d, e) =>
        {
            if (d is StatusCard card && card.CardTitle != null)
                card.CardTitle.Text = e.NewValue as string ?? string.Empty;
        }));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value),
        typeof(string),
        typeof(StatusCard),
        new PropertyMetadata(string.Empty, (d, e) =>
        {
            if (d is StatusCard card && card.CardValue != null)
                card.CardValue.Text = e.NewValue as string ?? string.Empty;
        }));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description),
        typeof(string),
        typeof(StatusCard),
        new PropertyMetadata(string.Empty, (d, e) =>
        {
            if (d is StatusCard card && card.CardDescription != null)
                card.CardDescription.Text = e.NewValue as string ?? string.Empty;
        }));

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon),
        typeof(string),
        typeof(StatusCard),
        new PropertyMetadata("•", (d, e) =>
        {
            if (d is StatusCard card && card.CardIcon != null)
                card.CardIcon.Text = e.NewValue as string ?? "•";
        }));

    public static readonly DependencyProperty StatusBrushProperty = DependencyProperty.Register(
        nameof(StatusBrush),
        typeof(Brush),
        typeof(StatusCard),
        new PropertyMetadata(Brushes.Gray, (d, e) =>
        {
            if (d is StatusCard card && e.NewValue is Brush brush)
            {
                if (card.CardIconBorder != null) card.CardIconBorder.BorderBrush = brush;
                if (card.CardIcon != null) card.CardIcon.Foreground = brush;
            }
        }));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Description { get => (string)GetValue(DescriptionProperty); set => SetValue(DescriptionProperty, value); }
    public string Icon { get => (string)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public Brush StatusBrush { get => (Brush)GetValue(StatusBrushProperty); set => SetValue(StatusBrushProperty, value); }

    public StatusCard() => InitializeComponent();
}
