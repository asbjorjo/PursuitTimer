using Microsoft.Maui.Controls.Shapes;
using PursuitTimer.Helpers;

namespace PursuitTimer.Controls;

/// <summary>
/// Picks one color: a row of preset swatches, plus a Custom swatch that opens hue,
/// saturation and brightness sliders and a hex field for any other color.
/// </summary>
public class ColorChoiceView : ContentView
{
    private const double SwatchSize = 40;

    public static IReadOnlyList<Color> Presets { get; } =
    [
        Colors.Red,
        Colors.Orange,
        Colors.Yellow,
        Colors.Lime,
        Colors.Green,
        Colors.Cyan,
        Colors.Blue,
        Colors.Purple,
        Colors.Magenta,
        Colors.White,
    ];

    public static readonly BindableProperty SelectedColorProperty = BindableProperty.Create(
        nameof(SelectedColor),
        typeof(Color),
        typeof(ColorChoiceView),
        Colors.Red,
        BindingMode.TwoWay,
        propertyChanged: (bindable, _, _) => ((ColorChoiceView)bindable).OnSelectedColorChanged());

    public static readonly BindableProperty TitleProperty = BindableProperty.Create(
        nameof(Title),
        typeof(string),
        typeof(ColorChoiceView),
        string.Empty,
        propertyChanged: (bindable, _, newValue) => ((ColorChoiceView)bindable)._title.Text = (string)newValue);

    public Color SelectedColor
    {
        get => (Color)GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    /// <summary>Whether the hue, saturation and brightness sliders are showing.</summary>
    public bool CustomPanelVisible
    {
        get => _customPanel.IsVisible;
        set => _customPanel.IsVisible = value;
    }

    private readonly Label _title;
    private readonly List<(Border Swatch, Color Color)> _presetSwatches = [];
    private readonly Border _customSwatch;
    private readonly Label _customLabel;
    private readonly VerticalStackLayout _customPanel;
    private readonly BoxView _preview;
    private readonly Slider _hue;
    private readonly Slider _saturation;
    private readonly Slider _brightness;
    private readonly Entry _hex;
    private bool _updating;

    public ColorChoiceView()
    {
        _title = new Label { FontSize = 20, FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 0, 0, 6) };

        var swatches = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start,
        };

        for (int i = 0; i < Presets.Count; i++)
        {
            Color color = Presets[i];
            Border swatch = CreateSwatch(color);
            swatch.AutomationId = $"ColorSwatch{i}";
            AddTap(swatch, () => SelectedColor = color);
            _presetSwatches.Add((swatch, color));
            swatches.Children.Add(swatch);
        }

        _customLabel = new Label
        {
            Text = AppResources.ColorCustom,
            FontSize = 12,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center,
        };
        _customSwatch = CreateSwatch(Colors.Transparent);
        _customSwatch.AutomationId = "ColorSwatchCustom";
        _customSwatch.Content = _customLabel;
        AddTap(_customSwatch, () => _customPanel.IsVisible = !_customPanel.IsVisible);
        swatches.Children.Add(_customSwatch);

        _preview = new BoxView { HeightRequest = 40, CornerRadius = 4 };
        _hue = CreateSlider();
        _saturation = CreateSlider();
        _brightness = CreateSlider();
        _hex = new Entry
        {
            FontSize = 20,
            Placeholder = "#RRGGBB",
            Keyboard = Keyboard.Plain,
            MaxLength = 7,
            AutomationId = "ColorHexEntry",
        };
        _hex.Completed += (_, _) => ApplyHex();
        _hex.Unfocused += (_, _) => ApplyHex();

        _customPanel = new VerticalStackLayout
        {
            IsVisible = false,
            Spacing = 4,
            Padding = new Thickness(0, 4),
            Children =
            {
                _preview,
                SliderRow(AppResources.ColorHue, _hue),
                SliderRow(AppResources.ColorSaturation, _saturation),
                SliderRow(AppResources.ColorBrightness, _brightness),
                _hex,
            },
        };

        Content = new VerticalStackLayout
        {
            Spacing = 4,
            Padding = new Thickness(0, 6),
            Children = { _title, swatches, _customPanel },
        };

        OnSelectedColorChanged();
    }

    protected override void OnPropertyChanged(string propertyName = null)
    {
        base.OnPropertyChanged(propertyName);

        if (propertyName == IsEnabledProperty.PropertyName)
        {
            Opacity = IsEnabled ? 1 : 0.4;
            if (!IsEnabled && _customPanel is not null) _customPanel.IsVisible = false;
        }
    }

    private Border CreateSwatch(Color color)
    {
        return new Border
        {
            WidthRequest = SwatchSize,
            HeightRequest = SwatchSize,
            Margin = new Thickness(0, 0, 6, 6),
            BackgroundColor = color,
            StrokeShape = new RoundRectangle { CornerRadius = SwatchSize / 2 },
            StrokeThickness = 1,
            Stroke = Colors.Gray,
        };
    }

    private void AddTap(View view, Action action)
    {
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            if (IsEnabled) action();
        };
        view.GestureRecognizers.Add(tap);
    }

    private Slider CreateSlider()
    {
        var slider = new Slider { Minimum = 0, Maximum = 1 };
        slider.ValueChanged += (_, _) => ApplySliders();
        return slider;
    }

    private static Grid SliderRow(string label, Slider slider)
    {
        var row = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(new GridLength(110)), new ColumnDefinition(GridLength.Star) },
        };
        row.Add(new Label { Text = label, FontSize = 16, VerticalTextAlignment = TextAlignment.Center }, 0, 0);
        row.Add(slider, 1, 0);
        return row;
    }

    private void ApplySliders()
    {
        if (_updating) return;

        SelectedColor = Color.FromHsv((float)_hue.Value, (float)_saturation.Value, (float)_brightness.Value);
    }

    private void ApplyHex()
    {
        if (_updating) return;

        if (ColorHelper.TryParseHex(_hex.Text, out Color color))
        {
            SelectedColor = color;
        }
        else
        {
            // Ignore anything that isn't a valid #RRGGBB value and show the current color again.
            _hex.Text = ColorHelper.ToHex(SelectedColor ?? Colors.Transparent);
        }
    }

    private void OnSelectedColorChanged()
    {
        Color selected = SelectedColor ?? Colors.Transparent;
        Color selectedBorder = Application.Current?.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black;

        bool isPreset = false;
        foreach ((Border swatch, Color color) in _presetSwatches)
        {
            bool isSelected = ColorHelper.SameColor(color, selected);
            isPreset |= isSelected;
            swatch.StrokeThickness = isSelected ? 4 : 1;
            swatch.Stroke = isSelected ? selectedBorder : Colors.Gray;
        }

        _customSwatch.BackgroundColor = isPreset ? Colors.Transparent : selected;
        _customSwatch.StrokeThickness = isPreset ? 1 : 4;
        _customSwatch.Stroke = isPreset ? Colors.Gray : selectedBorder;
        _customLabel.TextColor = isPreset ? selectedBorder : ColorHelper.ReadableTextColor(selected);

        _updating = true;
        try
        {
            _preview.Color = selected;

            if (!_hue.IsFocused && !_saturation.IsFocused && !_brightness.IsFocused)
            {
                (float hue, float saturation, float value) = ColorHelper.ToHsv(selected);
                // Grays have no hue, so keep the hue slider where it was.
                if (saturation > 0 && value > 0) _hue.Value = hue;
                if (value > 0) _saturation.Value = saturation;
                _brightness.Value = value;
            }

            if (!_hex.IsFocused) _hex.Text = ColorHelper.ToHex(selected);
        }
        finally
        {
            _updating = false;
        }
    }
}
