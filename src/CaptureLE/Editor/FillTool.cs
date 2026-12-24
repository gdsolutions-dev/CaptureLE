using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using CaptureLE.Core;
using Forms = System.Windows.Forms;

namespace CaptureLE.Editor;

/// <summary>Pot de peinture : remplit la zone contiguë de couleur proche, transparent possible.</summary>
sealed class FillTool : ITool
{
    internal static readonly (string Name, uint Bgra)[] Swatches =
    [
        ("Transparent", 0x00000000), ("Blanc", 0xFFFFFFFF), ("Noir", 0xFF000000), ("Rouge", 0xFFE53935),
        ("Jaune", 0xFFFDD835), ("Vert", 0xFF43A047), ("Bleu", 0xFF1E88E5),
    ];

    readonly EditorContext _ctx;
    readonly StackPanel _options = new();
    readonly List<ToggleButton> _swatchButtons = [];
    readonly ToggleButton _custom = new() { Style = Ui.Style("Swatch"), IsChecked = true, IsHitTestVisible = false, ToolTip = "Couleur personnalisée", Visibility = Visibility.Collapsed };

    public FillTool(EditorContext ctx)
    {
        _ctx = ctx;
        var tolerance = new Slider { Minimum = 0, Maximum = 100, IsSnapToTickEnabled = true, TickFrequency = 1, Value = ctx.Settings.FillTolerance, Margin = new Thickness(0, 2, 0, 0) };
        var value = new TextBlock { Text = $"{ctx.Settings.FillTolerance} %" };
        tolerance.ValueChanged += (_, _) =>
        {
            ctx.Settings.FillTolerance = (int)tolerance.Value;
            value.Text = $"{ctx.Settings.FillTolerance} %";
        };
        tolerance.LostMouseCapture += (_, _) => ctx.SaveSettings();
        _options.Children.Add(Ui.Header("Tolérance", value));
        _options.Children.Add(tolerance);
        _options.Children.Add(Ui.Header("Couleur"));
        var swatches = new WrapPanel();
        _options.Children.Add(swatches);

        foreach (var (name, bgra) in Swatches)
        {
            var b = new ToggleButton { Style = Ui.Style("Swatch"), ToolTip = name, Background = BrushFor(bgra), Tag = bgra };
            b.Click += (_, _) => SetColor(bgra);
            _swatchButtons.Add(b);
            swatches.Children.Add(b);
        }
        swatches.Children.Add(_custom);
        var other = new Button { Content = "Autre couleur…", Style = Ui.Style("SecondaryButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0) };
        other.Click += (_, _) => PickColor();
        _options.Children.Add(other);
        SetColor(ctx.Settings.FillColor);
    }

    public string Name => "Remplissage";
    public string IconKey => "IconFill";
    public FrameworkElement Options => _options;
    public Cursor Cursor => Cursors.Pen;

    public void OnMouseDown(PointI px)
    {
        if (_ctx.Document is not { } doc || !doc.Base.Bounds.Contains(px)) return;
        var fill = doc.CreateFill(px.X, px.Y, _ctx.Settings.FillTolerance, _ctx.Settings.FillColor);
        doc.Add(fill);
        _ctx.Select(null);
    }

    public void OnMouseMove(PointI px) { }
    public void OnMouseUp(PointI px) { }
    public void OnKey(Key key) { }
    public void Deactivate() { }

    void SetColor(uint bgra)
    {
        _ctx.Settings.FillColor = bgra;
        _ctx.SaveSettings();
        bool known = false;
        foreach (var b in _swatchButtons)
        {
            bool on = (uint)b.Tag == bgra;
            b.IsChecked = on;
            known |= on;
        }
        _custom.Background = BrushFor(bgra);
        _custom.Visibility = known ? Visibility.Collapsed : Visibility.Visible;
    }

    void PickColor()
    {
        uint c = _ctx.Settings.FillColor;
        using var dlg = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb((int)(c | 0xFF000000)) };
        if (dlg.ShowDialog() == Forms.DialogResult.OK) SetColor(0xFF000000 | (uint)(dlg.Color.ToArgb() & 0xFFFFFF));
    }

    internal static Brush BrushFor(uint bgra) => bgra >> 24 == 0
        ? EditorWindow.Checkerboard(4)
        : new SolidColorBrush(Color.FromArgb((byte)(bgra >> 24), (byte)(bgra >> 16), (byte)(bgra >> 8), (byte)bgra));
}
