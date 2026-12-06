using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using PyroInput.Core;

namespace PyroInput.Views;

/// <summary>Localized text: <c>Text="{v:Tr Key}"</c>. A binding, so it follows language changes live.</summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class Tr(string key) : MarkupExtension
{
    public string Key { get; set; } = key;

    public override object ProvideValue(IServiceProvider sp) =>
        new Binding($"[{Key}]") { Source = Loc.Instance, Mode = BindingMode.OneWay }.ProvideValue(sp);
}

/// <summary>Label + slider + formatted value, styled in Theme.xaml.</summary>
public sealed class LabeledSlider : Control
{
    static LabeledSlider() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(LabeledSlider), new FrameworkPropertyMetadata(typeof(LabeledSlider)));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(LabeledSlider));
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(LabeledSlider));
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(LabeledSlider),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((LabeledSlider)d).UpdateText()));
    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(nameof(Minimum), typeof(double), typeof(LabeledSlider), new PropertyMetadata(0.0));
    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(nameof(Maximum), typeof(double), typeof(LabeledSlider), new PropertyMetadata(1.0));
    public static readonly DependencyProperty AsPercentProperty = DependencyProperty.Register(nameof(AsPercent), typeof(bool), typeof(LabeledSlider),
        new PropertyMetadata(true, (d, _) => ((LabeledSlider)d).UpdateText()));
    public static readonly DependencyProperty ValueTextProperty = DependencyProperty.Register(nameof(ValueText), typeof(string), typeof(LabeledSlider));

    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string? Hint { get => (string?)GetValue(HintProperty); set => SetValue(HintProperty, value); }
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public double Minimum { get => (double)GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    /// <summary>True: show as "35%"; false: show as "×1.25".</summary>
    public bool AsPercent { get => (bool)GetValue(AsPercentProperty); set => SetValue(AsPercentProperty, value); }
    public string? ValueText { get => (string?)GetValue(ValueTextProperty); private set => SetValue(ValueTextProperty, value); }

    private void UpdateText() =>
        ValueText = AsPercent ? $"{Value * 100:0}%" : $"×{Value:0.00}";
}

public sealed class InverseBoolToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class BoolToOpacity : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) => value is true ? 1.0 : 0.35;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class EqualsToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        string.Equals(value?.ToString(), p?.ToString(), StringComparison.Ordinal) ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class StringToVisibility : IValueConverter
{
    public object Convert(object value, Type t, object p, CultureInfo c) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object value, Type t, object p, CultureInfo c) => throw new NotSupportedException();
}
