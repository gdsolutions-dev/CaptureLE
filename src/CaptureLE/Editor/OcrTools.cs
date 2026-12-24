using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CaptureLE.Core;
using Windows.Graphics.Imaging;
using OcrEngine = Windows.Media.Ocr.OcrEngine;
using OcrLine = CaptureLE.Core.OcrLine;
using OcrWord = CaptureLE.Core.OcrWord;
using Windows.Security.Cryptography;

namespace CaptureLE.Editor;

/// <summary>Reconnaissance de texte avec l'OCR intégré à Windows (langues installées dans Windows, sans dépendance).</summary>
static class OcrService
{
    public static async Task<List<OcrLine>> RecognizeAsync(PixelBuffer img)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? throw new InvalidOperationException("Aucune langue de reconnaissance de texte n'est installée dans Windows (Paramètres > Heure et langue > Langue).");
        // L'OCR refuse les images trop grandes, lit mal les petits caractères (on agrandit x2 les petites captures)
        // et préfère un fond opaque.
        double scale = Math.Min(1, OcrEngine.MaxImageDimension / (double)Math.Max(img.Width, img.Height));
        if (scale == 1 && Math.Max(img.Width, img.Height) * 2 <= Math.Min(OcrEngine.MaxImageDimension, 4000)) scale = 2;
        var white = await Task.Run(() =>
        {
            var src = scale != 1 ? ImageOps.Resize(img, (int)(img.Width * scale), (int)(img.Height * scale)) : img;
            var w = new PixelBuffer(src.Width, src.Height);
            Array.Fill(w.Pixels, (byte)255);
            w.BlendOver(src, 0, 0, 100);
            return w;
        });
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(white.Pixels),
            BitmapPixelFormat.Bgra8, white.Width, white.Height, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        return result.Lines.Select(l => new OcrLine(l.Words.Select(w => new OcrWord(w.Text, new RectI(
            (int)(w.BoundingRect.X / scale), (int)(w.BoundingRect.Y / scale),
            (int)Math.Ceiling(w.BoundingRect.Width / scale), (int)Math.Ceiling(w.BoundingRect.Height / scale)))).ToList())).ToList();
    }
}

/// <summary>Saisir le texte : glisser sur une zone (ou cliquer pour toute l'image) ; le texte reconnu est copié.</summary>
sealed class GrabTextTool : DragCreateTool
{
    readonly StackPanel _panel = new();
    readonly TextBox _result = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 160, MaxHeight = 360,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(6), Margin = new Thickness(0, 6, 0, 0) };
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    public GrabTextTool(EditorContext ctx) : base(ctx)
    {
        _panel.Children.Add(new TextBlock { Text = "Glissez sur la zone dont vous voulez le texte, ou cliquez pour toute l'image. Le texte est copié dans le presse-papiers.", TextWrapping = TextWrapping.Wrap });
        _panel.Children.Add(Ui.Header("Texte reconnu"));
        _panel.Children.Add(_result);
        _panel.Children.Add(_status);
    }

    public override string Name => "Saisir le texte";
    public override string IconKey => "IconGrabText";
    public override FrameworkElement Options => _panel;
    public override bool InMoreMenu => true;

    protected override IEditorObject? Create(PointI a, PointI b) => null;
    protected override RectI? PreviewRect(PointI a, PointI b) => RectI.FromPoints(a.X, a.Y, b.X, b.Y);

    bool _busy;

    protected override async void OnDragged(PointI a, PointI b)
    {
        if (_busy || Ctx.Document is not { } doc) return;
        _busy = true;
        var image = doc.Compose();
        var area = RectI.FromPoints(a.X, a.Y, b.X, b.Y).Intersect(image.Bounds);
        if (area.Width >= 8 && area.Height >= 8) image = ImageOps.Crop(image, area);
        _status.Text = "Lecture du texte…";
        try
        {
            var lines = await OcrService.RecognizeAsync(image);
            _result.Text = string.Join(Environment.NewLine, lines.Select(l => l.Text));
            if (_result.Text.Length == 0) { _status.Text = "Aucun texte reconnu dans cette zone."; return; }
            try
            {
                Clipboard.SetText(_result.Text);
                _status.Text = $"{lines.Count} ligne(s) copiée(s) dans le presse-papiers.";
            }
            catch (System.Runtime.InteropServices.COMException) { _status.Text = "Texte lu, mais le presse-papiers est occupé : copiez-le depuis la zone ci-dessus."; }
        }
        catch (Exception ex) { _status.Text = "Lecture impossible : " + ex.Message; }
        finally { _busy = false; }
    }
}

/// <summary>Masquage intelligent : lit le texte de la capture et floute automatiquement les données sensibles cochées.</summary>
sealed class RedactTool : PanelTool
{
    static readonly (SensitiveKinds Kind, string Label)[] Kinds =
    [
        (SensitiveKinds.Email, "Adresses e-mail"), (SensitiveKinds.Phone, "Numéros de téléphone"), (SensitiveKinds.Url, "Adresses web"),
        (SensitiveKinds.Iban, "IBAN"), (SensitiveKinds.CardNumber, "Numéros de carte bancaire"), (SensitiveKinds.IpAddress, "Adresses IP"),
    ];

    readonly StackPanel _panel = new();
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };

    public RedactTool(EditorContext ctx) : base(ctx)
    {
        _panel.Children.Add(Ui.Header("À masquer"));
        foreach (var (kind, label) in Kinds)
        {
            var box = new CheckBox { Content = label, Style = Ui.Style("ToggleSwitch"), Margin = new Thickness(0, 4, 0, 4),
                IsChecked = ((SensitiveKinds)ctx.Settings.RedactKinds).HasFlag(kind) };
            box.Click += (_, _) =>
            {
                var k = (SensitiveKinds)ctx.Settings.RedactKinds;
                ctx.Settings.RedactKinds = (int)(box.IsChecked == true ? k | kind : k & ~kind);
                ctx.SaveSettings();
            };
            _panel.Children.Add(box);
        }
        var go = new Button { Content = "Masquer automatiquement", Style = Ui.Style("PrimaryButton"), Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        go.Click += async (_, _) => { go.IsEnabled = false; try { await Run(); } finally { go.IsEnabled = true; } };
        _panel.Children.Add(go);
        _panel.Children.Add(_status);
        _panel.Children.Add(Ui.Dyn(new TextBlock { Text = "Les zones trouvées sont pixelisées ; vérifiez le résultat, la lecture automatique peut en oublier. Ctrl+Z annule tout d'un coup.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) }, TextBlock.ForegroundProperty, "MutedTextBrush"));
    }

    public override string Name => "Masquage intelligent";
    public override string IconKey => "IconRedact";
    public override FrameworkElement Options => _panel;

    async Task Run()
    {
        if (Ctx.Document is not { } doc) return;
        _status.Text = "Recherche des données sensibles…";
        try
        {
            var basis = doc.Base;
            var kinds = (SensitiveKinds)Ctx.Settings.RedactKinds;
            var lines = await OcrService.RecognizeAsync(doc.Compose());
            var zones = await Task.Run(() => SensitiveData.Find(lines, kinds));
            if (!ReferenceEquals(doc.Base, basis) || doc != Ctx.Document)
            {
                _status.Text = "L'image a changé pendant la lecture : relancez le masquage.";
                return;
            }
            var blurs = zones.Select(z => doc.CreateBlur(new RectI(z.X - 3, z.Y - 3, z.Width + 6, z.Height + 6), BlurMode.Pixelate, 70))
                .OfType<IEditorObject>().ToList();
            doc.AddMany(blurs);
            _status.Text = blurs.Count == 0 ? "Aucune donnée sensible trouvée." : $"{blurs.Count} zone(s) masquée(s).";
        }
        catch (Exception ex) { _status.Text = "Lecture impossible : " + ex.Message; }
    }
}

/// <summary>Simplifier : chaque ligne de texte devient une barre arrondie (style maquette, sans contenu lisible).</summary>
sealed class SimplifyTool : PanelTool
{
    static readonly (string, uint)[] Colors = [("Gris clair", 0xFFD5D9E0), ("Gris", 0xFF9AA3AE), ("Bleu", 0xFF90CAF9), ("Noir", 0xFF37474F)];
    readonly StackPanel _panel = new();
    readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
    uint _color = Colors[0].Item2;

    public SimplifyTool(EditorContext ctx) : base(ctx)
    {
        _panel.Children.Add(new TextBlock { Text = "Remplace chaque ligne de texte par une barre : l'interface reste reconnaissable, le contenu n'est plus lisible.", TextWrapping = TextWrapping.Wrap });
        _panel.Children.Add(Ui.Header("Couleur des barres"));
        var wrap = new WrapPanel();
        var buttons = new List<System.Windows.Controls.Primitives.ToggleButton>();
        foreach (var (name, c) in Colors)
        {
            var b = new System.Windows.Controls.Primitives.ToggleButton { Style = Ui.Style("Swatch"), ToolTip = name, Background = new SolidColorBrush(StepRenderer.ToColor(c)), IsChecked = c == _color };
            System.Windows.Automation.AutomationProperties.SetName(b, "Barres : " + name);
            b.Click += (_, _) => { _color = c; foreach (var o in buttons) o.IsChecked = o == b; };
            buttons.Add(b);
            wrap.Children.Add(b);
        }
        _panel.Children.Add(wrap);
        var go = new Button { Content = "Simplifier le texte", Style = Ui.Style("PrimaryButton"), Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        go.Click += async (_, _) => { go.IsEnabled = false; try { await Run(); } finally { go.IsEnabled = true; } };
        _panel.Children.Add(go);
        _panel.Children.Add(_status);
    }

    public override string Name => "Simplifier";
    public override string IconKey => "IconSimplify";
    public override FrameworkElement Options => _panel;

    async Task Run()
    {
        if (Ctx.Document is not { } doc) return;
        _status.Text = "Lecture du texte…";
        try
        {
            var basis = doc.Base;
            var bars = Simplify.Bars(await OcrService.RecognizeAsync(doc.Compose()));
            if (!ReferenceEquals(doc.Base, basis) || doc != Ctx.Document)
            {
                _status.Text = "L'image a changé pendant la lecture : relancez.";
                return;
            }
            var style = new ShapeStyle(ShapeKind.RoundedRectangle, 0, _color, 0, 100, false);
            doc.AddMany(bars.Select(r => (IEditorObject)new ShapeObject(r, style)));
            _status.Text = bars.Count == 0 ? "Aucun texte trouvé." : $"{bars.Count} ligne(s) simplifiée(s). Ctrl+Z pour annuler.";
        }
        catch (Exception ex) { _status.Text = "Lecture impossible : " + ex.Message; }
    }
}
