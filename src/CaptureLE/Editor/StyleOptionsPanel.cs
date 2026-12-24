using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using CaptureLE.Core;
using Forms = System.Windows.Forms;

namespace CaptureLE.Editor;

/// <summary>Panneau de réglages d'un style d'objet (forme, flèche…). Un changement règle les prochains objets
/// et modifie d'un coup (un seul Annuler) les objets de ce type sélectionnés.</summary>
abstract class StyleOptionsPanel<TStyle> : StackPanel where TStyle : class
{
    protected readonly EditorContext Ctx;
    bool _syncing, _dragging;
    readonly List<Action> _refreshers = [];

    protected StyleOptionsPanel(EditorContext ctx)
    {
        Ctx = ctx;
        ctx.SelectionChanged += Sync;
    }

    /// <summary>Style par défaut (réglages de l'app).</summary>
    protected abstract TStyle Default { get; set; }
    /// <summary>Style de l'objet s'il est géré par ce panneau, sinon null.</summary>
    protected abstract TStyle? StyleOf(IEditorObject o);
    protected abstract IEditorObject WithStyle(IEditorObject o, TStyle style);

    /// <summary>Style affiché : celui du premier objet sélectionné géré par ce panneau, sinon le défaut.</summary>
    protected TStyle Shown => Ctx.Selection.Select(StyleOf).FirstOrDefault(s => s != null) ?? Default;

    /// <summary>Levé après chaque changement de réglage (ex. pour restyler un texte en cours de saisie).</summary>
    public event Action? Applied;

    protected void Apply(Func<TStyle, TStyle> change)
    {
        if (_syncing) return;
        try { ApplyCore(change); }
        finally { Applied?.Invoke(); }
    }

    void ApplyCore(Func<TStyle, TStyle> change)
    {
        Default = change(Default);
        Ctx.SaveSettings();
        if (Ctx.Document is { } doc)
        {
            var changes = Ctx.Selection.Where(o => StyleOf(o) != null)
                .Select(o => (Old: o, New: WithStyle(o, change(StyleOf(o)!)))).Where(c => !c.Old.Equals(c.New)).ToList();
            if (changes.Count > 0)
            {
                doc.ReplaceMany(changes);
                Ctx.SelectMany(changes.Select(c => c.New).Concat(Ctx.Selection.Except(changes.Select(c => c.Old))));
                return;
            }
        }
        Sync();
    }

    protected void Sync()
    {
        _syncing = true;
        foreach (var r in _refreshers) r();
        _syncing = false;
    }

    // ---- Constructeurs de contrôles ----

    protected void ColorRow(string title, (string Name, uint Bgra)[] colors, Func<TStyle, uint> get, Func<TStyle, uint, TStyle> set)
    {
        Children.Add(Ui.Header(title));
        var wrap = new WrapPanel();
        var buttons = new List<ToggleButton>();
        foreach (var (name, bgra) in colors)
        {
            var b = new ToggleButton { Style = Ui.Style("Swatch"), ToolTip = name, Background = Swatch(bgra), Tag = bgra };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{title} : {name}");
            b.Click += (_, _) => Apply(s => set(s, bgra));
            buttons.Add(b);
            wrap.Children.Add(b);
        }
        var custom = new ToggleButton { Style = Ui.Style("Swatch"), IsChecked = true, IsHitTestVisible = false, ToolTip = "Couleur personnalisée", Visibility = Visibility.Collapsed };
        wrap.Children.Add(custom);
        var other = new Button { Content = "Autre…", Style = Ui.Style("SecondaryButton"), Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 6) };
        other.Click += (_, _) => { if (PickColor(get(Shown)) is { } c) Apply(s => set(s, c)); };
        wrap.Children.Add(other);
        Children.Add(wrap);
        _refreshers.Add(() =>
        {
            uint c = get(Shown);
            bool known = false;
            foreach (var b in buttons) known |= (bool)(b.IsChecked = (uint)b.Tag == c);
            custom.Background = Swatch(c);
            custom.Visibility = known ? Visibility.Collapsed : Visibility.Visible;
        });
    }

    protected void SliderRow(string title, int min, int max, string unit, Func<TStyle, int> get, Func<TStyle, int, TStyle> set)
    {
        var value = new TextBlock();
        var slider = new Slider { Minimum = min, Maximum = max, IsSnapToTickEnabled = true, TickFrequency = 1, Margin = new Thickness(0, 2, 0, 0) };
        Children.Add(Ui.Header(title, value));
        Children.Add(slider);
        void Commit() => Apply(s => set(s, (int)slider.Value));
        slider.ValueChanged += (_, _) => { value.Text = $"{(int)slider.Value}{unit}"; if (!_dragging) Commit(); };
        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => { _dragging = false; Commit(); }));
        _refreshers.Add(() =>
        {
            int v = get(Shown);
            slider.Maximum = Math.Max(max, v); // un objet agrandi à la souris peut dépasser la plage habituelle
            slider.Value = v;
            value.Text = $"{v}{unit}";
        });
        System.Windows.Automation.AutomationProperties.SetName(slider, title);
    }

    protected void SegmentRow<TValue>(string title, (string Label, TValue Value)[] items, int columns, Func<TStyle, TValue> get, Func<TStyle, TValue, TStyle> set)
    {
        Children.Add(Ui.Header(title));
        var grid = new UniformGrid { Columns = columns };
        var radios = new List<RadioButton>();
        foreach (var (label, v) in items)
        {
            var rb = new RadioButton { Content = label, Style = Ui.Style("Segment") };
            rb.Checked += (_, _) => Apply(s => set(s, v));
            radios.Add(rb);
            grid.Children.Add(rb);
        }
        Children.Add(Ui.Dyn(new Border { CornerRadius = new CornerRadius(7), Padding = new Thickness(3), Child = grid }, Border.BackgroundProperty, "SubtleBrush"));
        _refreshers.Add(() =>
        {
            var current = get(Shown);
            for (int i = 0; i < items.Length; i++) radios[i].IsChecked = EqualityComparer<TValue>.Default.Equals(items[i].Value, current);
        });
    }

    protected void ComboRow(string title, string[] values, Func<TStyle, string> get, Func<TStyle, string, TStyle> set)
    {
        Children.Add(Ui.Header(title));
        var combo = new ComboBox { ItemsSource = values, Padding = new Thickness(6, 4, 6, 4) };
        combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string v) Apply(s => set(s, v)); };
        Children.Add(combo);
        _refreshers.Add(() => combo.SelectedItem = values.Contains(get(Shown)) ? get(Shown) : null);
    }

    /// <summary>Styles rapides : préréglages illustrés, appliqués en un clic (prochains objets et objets sélectionnés).</summary>
    protected void QuickStylesRow(TStyle[] presets, Func<TStyle, IEditorObject> sample)
    {
        Children.Add(Ui.Header("Styles rapides"));
        var grid = new UniformGrid { Columns = 4 };
        foreach (var preset in presets)
        {
            var b = new Button { Style = Ui.Style("SecondaryButton"), Background = Brushes.Transparent, Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 4), Height = 46,
                Content = new Image { Source = VectorRenderer.Preview(sample(preset)), Stretch = Stretch.Uniform, MaxWidth = 40, MaxHeight = 40 } };
            System.Windows.Automation.AutomationProperties.SetName(b, $"Style rapide {grid.Children.Count + 1}");
            b.ToolTip = $"Style rapide {grid.Children.Count + 1}";
            b.Click += (_, _) => Apply(_ => preset);
            grid.Children.Add(b);
        }
        Children.Add(grid);
    }

    /// <summary>Grille de choix illustrés (ex. tampons).</summary>
    protected void ChoiceGridRow<TValue>(string title, (TValue Value, ImageSource Image, string Tip)[] items, int columns, Func<TStyle, TValue> get, Func<TStyle, TValue, TStyle> set)
    {
        Children.Add(Ui.Header(title));
        var grid = new UniformGrid { Columns = columns };
        var buttons = new List<ToggleButton>();
        foreach (var (v, img, tip) in items)
        {
            var b = new ToggleButton { Style = Ui.Style("ToolButton"), Width = double.NaN, Margin = new Thickness(0, 0, 4, 4), ToolTip = tip,
                Content = new Image { Source = img, Width = 32, Height = 32 } };
            System.Windows.Automation.AutomationProperties.SetName(b, tip);
            b.Click += (_, _) => Apply(s => set(s, v));
            buttons.Add(b);
            grid.Children.Add(b);
        }
        Children.Add(grid);
        _refreshers.Add(() =>
        {
            var current = get(Shown);
            for (int i = 0; i < items.Length; i++) buttons[i].IsChecked = EqualityComparer<TValue>.Default.Equals(items[i].Value, current);
        });
    }

    /// <summary>Champ texte appliqué en quittant le champ ou avec Entrée.</summary>
    protected void TextRow(string title, Func<TStyle, string> get, Func<TStyle, string, TStyle> set)
    {
        Children.Add(Ui.Header(title));
        var box = new TextBox { Padding = new Thickness(6, 4, 6, 4) };
        System.Windows.Automation.AutomationProperties.SetName(box, title);
        void Commit() { if (box.Text != get(Shown)) Apply(s => set(s, box.Text)); }
        box.LostKeyboardFocus += (_, _) => Commit();
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Commit(); };
        Children.Add(box);
        _refreshers.Add(() => box.Text = get(Shown));
    }

    protected void SwitchRow(string title, Func<TStyle, bool> get, Func<TStyle, bool, TStyle> set)
    {
        var box = new CheckBox { Content = title, Style = Ui.Style("ToggleSwitch"), Margin = new Thickness(0, 14, 0, 0) };
        box.Click += (_, _) => Apply(s => set(s, box.IsChecked == true));
        Children.Add(box);
        _refreshers.Add(() => box.IsChecked = get(Shown));
    }

    static Brush Swatch(uint bgra) => bgra >> 24 == 0 ? EditorWindow.Checkerboard(4) : new SolidColorBrush(StepRenderer.ToColor(bgra));

    static uint? PickColor(uint current)
    {
        using var dlg = new Forms.ColorDialog { FullOpen = true, Color = System.Drawing.Color.FromArgb((int)(current | 0xFF000000)) };
        return dlg.ShowDialog() == Forms.DialogResult.OK ? 0xFF000000 | (uint)(dlg.Color.ToArgb() & 0xFFFFFF) : null;
    }
}
