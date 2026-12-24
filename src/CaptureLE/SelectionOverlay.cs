using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using CaptureLE.Core;
using Forms = System.Windows.Forms;

namespace CaptureLE;

/// <summary>Écran figé + voile, une fenêtre par moniteur. Mode Zone : glisser ; mode Fenêtre : clic sur la fenêtre survolée
/// (ou l'écran si rien dessous). Dans les deux : Espace ou bouton = plein écran ; Échap / clic droit = annuler.
/// Mode Fenêtre : flèches orange sur la fenêtre survolée = capture défilante (vers le bas ou vers la droite).
/// Loupe sous le curseur (coordonnées, ou taille de la sélection) ; flèches = curseur au pixel (Maj : 10), Entrée = début / fin de zone.</summary>
sealed class SelectionOverlay : Window
{
    static readonly Brush ZoneBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0xA5, 0x2C));
    static readonly Brush WindowBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x00));
    const int LoupePx = 21, LoupeSize = 168; // pixels montrés de côté (impair : le pixel visé au centre), taille de la loupe (×8)
    const double TickGap = 50, TickLen = 88; // traits épais du viseur, à cette distance du curseur

    // ponytail: sélection de zone limitée au moniteur où le glisser commence ; à cheval sur deux écrans si besoin un jour.
    /// <summary>ToEditor : Maj tenue au moment de relâcher → la capture va dans l'Editor.</summary>
    public static Task<(PixelBuffer? Image, RectI Area, ScrollRequest? Scroll, bool ToEditor)> SelectAsync(PixelBuffer frozen, RectI virtualPx, IReadOnlyList<WindowInfo> windowsTopFirst, CaptureArea mode, Action<CaptureArea> modeChanged, bool magnifier = true, bool simplePointer = false, string? autoNote = null)
    {
        s_autoNote = autoNote;
        var tcs = new TaskCompletionSource<(PixelBuffer?, RectI, ScrollRequest?, bool)>();
        var overlays = new List<SelectionOverlay>();
        // Échap et Espace en raccourcis globaux le temps de la sélection : si une autre appli garde le clavier
        // (Windows refuse parfois de donner le premier plan), les touches arrivent quand même ici et pas chez elle.
        var keys = new List<HotkeyManager>();
        void Finish(PixelBuffer? image, RectI area, ScrollRequest? scroll)
        {
            if (tcs.Task.IsCompleted) return;
            foreach (var k in keys) k.Dispose();
            foreach (var w in overlays) w.Close();
            tcs.SetResult((image, area, scroll, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)));
        }
        void Done(PixelBuffer? image, RectI area) => Finish(image, area, null);
        void Scroll(ScrollRequest r) => Finish(null, r.Window, r);
        // Zone / Fenêtre changé dans la barre d'un écran : tous les écrans suivent, et le réglage est gardé.
        void SetMode(CaptureArea m)
        {
            foreach (var w in overlays) w.ApplyMode(m);
            modeChanged(m);
        }
        SelectionOverlay? UnderCursor() =>
            overlays.FirstOrDefault(w => w._monitor.Contains(new PointI(Forms.Cursor.Position.X, Forms.Cursor.Position.Y)));
        var esc = new HotkeyManager(() => Done(null, default));
        var space = new HotkeyManager(() => UnderCursor()?.Capture(UnderCursor()!._monitor));
        esc.TryRegister(new Hotkey(HotkeyModifiers.None, 0x1B));
        space.TryRegister(new Hotkey(HotkeyModifiers.None, 0x20));
        keys.AddRange([esc, space]);
        foreach (var screen in Forms.Screen.AllScreens)
        {
            var b = screen.Bounds;
            var mon = new RectI(b.X, b.Y, b.Width, b.Height);
            var crop = ImageConvert.Crop(frozen, new RectI(mon.X - virtualPx.X, mon.Y - virtualPx.Y, mon.Width, mon.Height));
            overlays.Add(new SelectionOverlay(frozen, virtualPx, mon, crop, windowsTopFirst, mode, SetMode, Done, Scroll) { _magnifier = magnifier, _simplePointer = simplePointer });
        }
        foreach (var w in overlays) w.Show();
        UnderCursor()?.Activate();
        return tcs.Task;
    }

    static string? s_autoNote; // rappel « enregistrement auto » dans la barre du haut (thread d'interface seulement)
    readonly PixelBuffer _frozen;
    readonly RectI _virtual, _monitor;
    readonly IReadOnlyList<RectI> _windows; // rectangles des fenêtres, celle du dessus en premier
    readonly IReadOnlyList<WindowInfo> _infos;
    readonly Dictionary<IntPtr, (bool V, bool H)> _scrollCache = new(); // sondage UI Automation, une fois par fenêtre
    bool _canScrollV, _canScrollH; // la fenêtre survolée a un ascenseur (flèches seulement dans ce cas)
    readonly Action<CaptureArea> _setMode;
    bool _windowMode;
    bool _dragZone; // mode Fenêtre : bouton enfoncé puis glissé → zone à partir du point d'appui, comme Snagit
    bool WindowPick => _windowMode && !_dragZone; // hover sur une fenêtre (clic = capture de la fenêtre)
    Button _zoneButton = null!, _windowButton = null!;
    TextBlock _hint = null!;
    // Bulle près du réticule : rappelle le mode actif et la touche Tab ; disparaît après quelques secondes.
    readonly TextBlock _badgeText = new() { Foreground = Brushes.White, FontSize = 13, FontWeight = FontWeights.SemiBold };
    readonly Border _badge = new()
    {
        CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 5, 10, 5),
        IsHitTestVisible = false, Visibility = Visibility.Collapsed,
    };
    readonly System.Windows.Threading.DispatcherTimer _badgeTimer = new() { Interval = TimeSpan.FromSeconds(2.5) };
    readonly Action<PixelBuffer?, RectI> _done; // image et zone (pixels physiques)
    readonly Action<ScrollRequest> _scroll;
    readonly Button _scrollDown, _scrollRight;
    readonly Canvas _canvas = new();
    readonly Image _image = new() { Stretch = Stretch.Fill };
    readonly Path _veil = new() { Fill = new SolidColorBrush(Color.FromArgb(128, 0, 0, 0)), IsHitTestVisible = false };
    readonly Rectangle _border = new() { StrokeThickness = 2, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    readonly ImageBrush _zoom = new() { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
    readonly TextBlock _info = new() { Foreground = Brushes.White, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 10) };
    readonly Grid _loupe = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Width = LoupeSize };
    // Viseur à la Snagit : lignes plein écran (grise + tirets orange) puis 4 traits épais autour du curseur.
    readonly Line[] _cross = Enumerable.Range(0, 8).Select(_ => new Line { IsHitTestVisible = false, Visibility = Visibility.Collapsed }).ToArray();
    readonly Border _toolbar;
    bool _magnifier = true, _simplePointer;
    Point? _start;
    string? _sizeText; // taille de la sélection / fenêtre survolée ; sinon la loupe montre les coordonnées
    RectI? _hover; // fenêtre survolée, pixels physiques

    SelectionOverlay(PixelBuffer frozen, RectI virtualPx, RectI monitor, PixelBuffer crop, IReadOnlyList<WindowInfo> windows, CaptureArea mode, Action<CaptureArea> setMode, Action<PixelBuffer?, RectI> done, Action<ScrollRequest> scroll)
    {
        _frozen = frozen; _virtual = virtualPx; _monitor = monitor; _infos = windows; _windows = windows.Select(w => w.Rect).ToList(); _setMode = setMode; _done = done; _scroll = scroll;
        _scrollDown = ScrollArrow(90, "Capture défilante vers le bas", false);
        _scrollRight = ScrollArrow(0, "Capture défilante vers la droite", true);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Cursor = Cursors.Cross;
        Background = Brushes.Black;
        _image.Source = ImageConvert.ToBitmapSource(crop);
        _zoom.ImageSource = _image.Source;
        _toolbar = Toolbar();
        ApplyMode(mode);
        BuildLoupe();
        _canvas.Children.Add(_image);
        _canvas.Children.Add(_veil);
        _canvas.Children.Add(_border);
        foreach (var l in _cross) _canvas.Children.Add(l);
        _canvas.Children.Add(_scrollDown);
        _canvas.Children.Add(_scrollRight);
        _canvas.Children.Add(_toolbar);
        _canvas.Children.Add(_loupe);
        _canvas.Children.Add(_badge);
        _badge.Child = _badgeText;
        _badge.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); // bleu de l'app, suit le thème
        _badgeTimer.Tick += (_, _) => { _badgeTimer.Stop(); _badge.Visibility = Visibility.Collapsed; };
        _canvas.Background = Brushes.Transparent;
        Content = _canvas;

        SourceInitialized += (_, _) => Place();
        Loaded += (_, _) => { Place(); Layout(); Highlight(null, ZoneBrush); ShowBadge(); };
        // Écran d'une autre échelle : la taille change après Loaded (changement de DPI), le voile doit suivre.
        SizeChanged += (_, _) => { Layout(); _hover = null; Highlight(null, ZoneBrush); };
        PreviewKeyDown += (_, e) =>
        {
            // Maj au début de l'appui : rappelle que le relâchement enverra la capture dans l'Editor.
            if (e.Key is Key.LeftShift or Key.RightShift)
            {
                if (!e.IsRepeat) ShowBadge("Maj : envoyer dans l'Editor");
                return;
            }
            // Tab bascule Zone / Fenêtre (répétitions automatiques ignorées ; le focus ne passe pas au bouton suivant).
            if (e.Key == Key.Tab)
            {
                if (!e.IsRepeat) _setMode(_windowMode ? CaptureArea.Region : CaptureArea.Window);
                e.Handled = true;
                return;
            }
            e.Handled = OnKey(e.Key);
        };
        MouseRightButtonDown += (_, _) => _done(null, default);
        MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(_canvas); CaptureMouse(); };
        MouseMove += (_, e) => OnMove(e.GetPosition(_canvas));
        MouseLeave += (_, _) => ShowCursor(false);
        MouseLeftButtonUp += (_, e) => Finish(e.GetPosition(_canvas));
    }

    double Scale => VisualTreeHelper.GetDpi(this).DpiScaleX;

    void Place() => NativeWindow.MoveTo(new WindowInteropHelper(this).Handle, _monitor.X, _monitor.Y, _monitor.Width, _monitor.Height);

    void Layout()
    {
        _image.Width = ActualWidth;
        _image.Height = ActualHeight;
        _toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(_toolbar, (ActualWidth - _toolbar.DesiredSize.Width) / 2);
        Canvas.SetTop(_toolbar, 14);
    }

    /// <summary>Barre du haut : Zone | Fenêtre (le mode actif en bleu, comme dans la fenêtre CaptureLE), puis Plein écran (capture tout de suite).</summary>
    Border Toolbar()
    {
        Button Make(string text, Action onClick)
        {
            var b = new Button { Content = text, Cursor = Cursors.Hand, Focusable = false, Margin = new Thickness(0, 0, 4, 0) };
            b.Click += (_, _) => onClick();
            return b;
        }
        _zoneButton = Make("Zone", () => _setMode(CaptureArea.Region));
        _windowButton = Make("Fenêtre", () => _setMode(CaptureArea.Window));
        var full = Make("Plein écran", () => Capture(_monitor));
        full.Style = (Style)Application.Current.FindResource("FlatButtonBase");
        full.Foreground = Brushes.White;
        full.Background = Brushes.Transparent;
        _hint = new TextBlock { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0), FontSize = 12 };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(_zoneButton);
        row.Children.Add(_windowButton);
        row.Children.Add(full);
        row.Children.Add(_hint);
        if (s_autoNote != null)
            row.Children.Add(new TextBlock
            {
                Text = "● " + s_autoNote, Foreground = new SolidColorBrush(Color.FromRgb(255, 107, 107)), FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 8, 0), FontSize = 12,
            });
        return new Border
        {
            Child = row, Padding = new Thickness(6), CornerRadius = new CornerRadius(10), Cursor = Cursors.Arrow,
            Background = new SolidColorBrush(Color.FromArgb(220, 30, 30, 34)),
        };
    }

    void ApplyMode(CaptureArea mode)
    {
        _windowMode = mode == CaptureArea.Window;
        var active = (Style)Application.Current.FindResource("PrimaryButton");
        var idle = (Style)Application.Current.FindResource("FlatButtonBase");
        foreach (var (b, on) in new[] { (_zoneButton, !_windowMode), (_windowButton, _windowMode) })
        {
            b.Style = on ? active : idle;
            if (on) { b.ClearValue(ForegroundProperty); b.ClearValue(BackgroundProperty); }
            else { b.Foreground = Brushes.White; b.Background = Brushes.Transparent; }
        }
        _hint.Text = (_windowMode ? "Clic : fenêtre · Glisser : zone" : "Glisser : zone") + "   ·   Espace : plein écran   ·   Échap : annuler";
        _hover = null;
        _start = null;
        _dragZone = false;
        if (_scrollDown != null) PlaceArrows();
        if (IsLoaded) { Layout(); Highlight(null, ZoneBrush); ShowBadge(); }
    }

    /// <summary>Affiche la bulle sur l'écran du curseur seulement, pendant quelques secondes.</summary>
    void ShowBadge(string? text = null)
    {
        var c = Forms.Cursor.Position;
        if (!_monitor.Contains(new PointI(c.X, c.Y))) return;
        _badgeText.Text = text ?? (_windowMode ? "Fenêtre" : "Zone") + "  ·  Tab : passer en " + (_windowMode ? "Zone" : "Fenêtre");
        _badge.Visibility = Visibility.Visible;
        PlaceBadge(new Point((c.X - _monitor.X) / Scale, (c.Y - _monitor.Y) / Scale));
        _badgeTimer.Stop();
        _badgeTimer.Start();
    }

    void PlaceBadge(Point p)
    {
        _badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double w = _badge.DesiredSize.Width;
        Canvas.SetLeft(_badge, p.X + 24 + w <= ActualWidth ? p.X + 24 : p.X - 24 - w); // bascule près du bord droit
        Canvas.SetTop(_badge, p.Y + 24);
    }

    // ponytail: les flèches ne marchent que si l'overlay a le clavier (Windows peut le refuser) ; hotkeys globales si ça gêne.
    bool OnKey(Key key)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1;
        var (dx, dy) = key switch { Key.Left => (-step, 0), Key.Right => (step, 0), Key.Up => (0, -step), Key.Down => (0, step), _ => (0, 0) };
        if (dx != 0 || dy != 0)
        {
            var c = Forms.Cursor.Position; // pixels physiques ; Windows envoie le MouseMove
            Forms.Cursor.Position = new System.Drawing.Point(c.X + dx, c.Y + dy);
            return true;
        }
        switch (key)
        {
            case Key.Escape: _done(null, default); return true;
            case Key.Space: Capture(_monitor); return true;
            case Key.Enter when _start is null && !_windowMode: _start = Mouse.GetPosition(_canvas); CaptureMouse(); return true;
            case Key.Enter: _start ??= Mouse.GetPosition(_canvas); Finish(Mouse.GetPosition(_canvas)); return true;
            default: return false;
        }
    }

    void BuildLoupe()
    {
        var lens = new Grid { Width = LoupeSize, Height = LoupeSize, VerticalAlignment = VerticalAlignment.Top };
        var zoomed = new Ellipse { Fill = _zoom };
        RenderOptions.SetBitmapScalingMode(zoomed, BitmapScalingMode.NearestNeighbor); // pixels nets
        const double cell = (double)LoupeSize / LoupePx, mid = LoupeSize / 2.0;
        var grid = new GeometryGroup();
        for (var i = 1; i < LoupePx; i++)
        {
            grid.Children.Add(new LineGeometry(new Point(i * cell, 0), new Point(i * cell, LoupeSize)));
            grid.Children.Add(new LineGeometry(new Point(0, i * cell), new Point(LoupeSize, i * cell)));
        }
        var clip = new EllipseGeometry(new Point(mid, mid), mid, mid);
        lens.Children.Add(new Ellipse { Fill = Brushes.Black });
        lens.Children.Add(zoomed);
        lens.Children.Add(new Path { Data = grid, Clip = clip, Stroke = new SolidColorBrush(Color.FromArgb(70, 128, 128, 128)), StrokeThickness = 1 });
        lens.Children.Add(new Path { Data = Geometry.Parse($"M{mid},0 V{LoupeSize} M0,{mid} H{LoupeSize}"), Clip = clip, Stroke = ZoneBrush, StrokeThickness = 1.5 });
        lens.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromRgb(0xDD, 0xDD, 0xDD)), StrokeThickness = 3 });
        _loupe.Children.Add(new Border // la loupe chevauche le haut du cartouche, la taille en bas
        {
            Child = _info, Margin = new Thickness(0, mid, 0, 0), Height = mid + 40, CornerRadius = new CornerRadius(8),
            Background = new SolidColorBrush(Color.FromArgb(235, 40, 40, 40)), BorderBrush = Brushes.Black, BorderThickness = new Thickness(1),
        });
        _loupe.Children.Add(lens);

        var gray = new SolidColorBrush(Color.FromArgb(160, 128, 128, 128));
        for (var i = 0; i < _cross.Length; i++)
        {
            var l = _cross[i];
            RenderOptions.SetEdgeMode(l, EdgeMode.Aliased);
            (l.Stroke, l.StrokeThickness) = i < 2 ? (gray, 1) : (ZoneBrush, i < 4 ? 1 : 4);
            if (i is 2 or 3) l.StrokeDashArray = [6, 6];
        }
    }

    void ShowCursor(bool on)
    {
        Visibility V(bool show) => on && show ? Visibility.Visible : Visibility.Collapsed;
        _loupe.Visibility = V(_magnifier);
        foreach (var l in _cross) l.Visibility = V(!_simplePointer);
    }

    void UpdateLoupe(Point p)
    {
        var px = ToPhysical(p);
        _zoom.Viewbox = new Rect(px.X - _monitor.X - LoupePx / 2, px.Y - _monitor.Y - LoupePx / 2, LoupePx, LoupePx);
        _info.Text = _sizeText ?? $"{px.X}, {px.Y}";
        ShowCursor(true);
        _loupe.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var (w, h) = (_loupe.DesiredSize.Width, _loupe.DesiredSize.Height);
        Canvas.SetLeft(_loupe, p.X - 16 - w >= 0 ? p.X - 16 - w : p.X + 16); // en bas à gauche, bascule près des bords
        Canvas.SetTop(_loupe, p.Y + 16 + h <= ActualHeight ? p.Y + 16 : p.Y - 16 - h);

        var (x, y, W, H) = (p.X, p.Y, ActualWidth, ActualHeight);
        (double, double, double, double)[] segs =
        [
            (0, y, W, y), (x, 0, x, H), (0, y, W, y), (x, 0, x, H),
            (x - TickGap - TickLen, y, x - TickGap, y), (x + TickGap, y, x + TickGap + TickLen, y),
            (x, y - TickGap - TickLen, x, y - TickGap), (x, y + TickGap, x, y + TickGap + TickLen),
        ];
        for (var i = 0; i < segs.Length; i++)
            (_cross[i].X1, _cross[i].Y1, _cross[i].X2, _cross[i].Y2) = segs[i];
        if (_badge.Visibility == Visibility.Visible) PlaceBadge(p); // la bulle suit le réticule tant qu'elle est là
    }

    PointI ToPhysical(Point p) => new(_monitor.X + (int)Math.Round(p.X * Scale), _monitor.Y + (int)Math.Round(p.Y * Scale));

    Rect ToLocal(RectI r) => new((r.X - _monitor.X) / Scale, (r.Y - _monitor.Y) / Scale, r.Width / Scale, r.Height / Scale);

    void OnMove(Point p)
    {
        // Mode Fenêtre : bouton enfoncé puis glissé au-delà de 4 px → on passe en zone à partir du point d'appui.
        if (_windowMode && !_dragZone && _start is { } down && (Math.Abs(p.X - down.X) > 4 || Math.Abs(p.Y - down.Y) > 4))
        {
            _dragZone = true;
            _hover = null;
            PlaceArrows();
        }
        if (!WindowPick)
        {
            if (_start is { } s) Highlight(new Rect(s, p), ZoneBrush);
        }
        else
        {
            var hover = WindowHit.At(_windows, ToPhysical(p));
            if (hover != _hover)
            {
                _hover = hover;
                Highlight(hover is { } h ? ToLocal(h) : null, WindowBrush);
                UpdateScrollable();
                PlaceArrows();
            }
        }
        UpdateLoupe(p);
    }

    /// <summary>Rond orange avec une flèche (tournée de angle degrés), comme dans Snagit.</summary>
    Button ScrollArrow(double angle, string tip, bool horizontal)
    {
        var arrow = new Path
        {
            Data = Geometry.Parse("M5,12 H18 M12,6 L18,12 L12,18"), Stroke = Brushes.White, StrokeThickness = 3,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Width = 24, Height = 24, RenderTransform = new RotateTransform(angle, 12, 12),
        };
        var face = new Grid { Width = 44, Height = 44 };
        face.Children.Add(new Ellipse { Fill = WindowBrush, Stroke = Brushes.White, StrokeThickness = 2 });
        face.Children.Add(arrow);
        var b = new Button { Content = face, ToolTip = tip, Cursor = Cursors.Hand, Focusable = false, Visibility = Visibility.Collapsed };
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
        System.Windows.Automation.AutomationProperties.SetName(b, tip);
        b.Click += (_, _) => { if (_hover is { } w) _scroll(new ScrollRequest(w, horizontal)); };
        return b;
    }

    /// <summary>Flèches au milieu du bord bas et du bord droit de la fenêtre survolée (mode Fenêtre seulement).</summary>
    void UpdateScrollable()
    {
        _canScrollV = _canScrollH = false;
        if (_hover is not { Width: >= 200, Height: >= 200 } w || _infos.FirstOrDefault(i => i.Rect == w) is not { } info) return;
        if (_scrollCache.TryGetValue(info.Hwnd, out var s)) { (_canScrollV, _canScrollH) = s; return; }
        _scrollCache[info.Hwnd] = default; // sondage en cours : pas de second lancement
        _ = ProbeAsync(info.Hwnd, w);
    }

    /// <summary>Sondage hors du thread d'interface : certaines applis (SSMS…) mettent plus d'une minute à répondre
    /// à UI Automation, ce qui figeait l'écran de sélection. Les flèches apparaissent quand la réponse arrive.</summary>
    async Task ProbeAsync(IntPtr hwnd, RectI window)
    {
        (bool V, bool H) s;
        try { s = await Task.Run(() => ScrollProbe.Scrollable(hwnd)); }
        catch (Exception) { return; } // délai dépassé ou autre : pas de flèche
        _scrollCache[hwnd] = s;
        if (_hover != window) return; // le pointeur est déjà ailleurs
        (_canScrollV, _canScrollH) = s;
        PlaceArrows();
    }

    void PlaceArrows()
    {
        bool show = WindowPick && _hover is { Width: >= 200, Height: >= 200 };
        _scrollDown.Visibility = show && _canScrollV ? Visibility.Visible : Visibility.Collapsed;
        _scrollRight.Visibility = show && _canScrollH ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        var r = ToLocal(_hover!.Value);
        Canvas.SetLeft(_scrollDown, r.X + r.Width / 2 - 22); Canvas.SetTop(_scrollDown, r.Bottom - 60);
        Canvas.SetLeft(_scrollRight, r.Right - 60); Canvas.SetTop(_scrollRight, r.Y + r.Height / 2 - 22);
    }

    void Highlight(Rect? sel, Brush stroke)
    {
        Geometry veil = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        if (sel is { } r && r.Width > 0 && r.Height > 0)
        {
            veil = new CombinedGeometry(GeometryCombineMode.Exclude, veil, new RectangleGeometry(r));
            _border.Stroke = stroke;
            _border.StrokeDashArray = WindowPick ? null : [3, 1.5]; // zone : tirets comme Snagit
            Canvas.SetLeft(_border, r.X); Canvas.SetTop(_border, r.Y);
            _border.Width = r.Width; _border.Height = r.Height;
            _border.Visibility = Visibility.Visible;
            _sizeText = $"{Math.Round(r.Width * Scale)} x {Math.Round(r.Height * Scale)}";
        }
        else
        {
            _border.Visibility = Visibility.Collapsed;
            _sizeText = null;
        }
        _veil.Data = veil;
    }

    void Finish(Point end)
    {
        if (_start is not { } s) return;
        bool pick = WindowPick;
        _start = null;
        _dragZone = false;
        ReleaseMouseCapture();
        if (pick) { Capture(WindowHit.At(_windows, ToPhysical(end)) ?? _monitor); return; } // la fenêtre dessous, sinon l'écran
        if (ScreenMath.SelectionToPhysical(s.X, s.Y, end.X, end.Y, Scale, _monitor.X, _monitor.Y) is { } z) Capture(z.Intersect(_monitor));
        else Highlight(null, ZoneBrush); // simple clic sans glisser : on attend une zone
    }

    /// <summary>Découpe le rectangle (pixels physiques) dans l'écran figé.</summary>
    void Capture(RectI target)
    {
        var r = WindowHit.ClipToScreen(target, _virtual);
        if (r.IsEmpty) { _done(null, default); return; }
        _done(ImageConvert.Crop(_frozen, new RectI(r.X - _virtual.X, r.Y - _virtual.Y, r.Width, r.Height)), r);
    }
}

/// <summary>Capture défilante demandée sur une fenêtre (pixels physiques).</summary>
sealed record ScrollRequest(RectI Window, bool Horizontal);
