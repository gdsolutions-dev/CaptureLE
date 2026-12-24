using System.Collections.Immutable;

namespace CaptureLE.Core;

/// <summary>Une capture : image de base + pile d'objets, avec annuler/rétablir et état « modifié ».</summary>
public sealed class CaptureDocument(PixelBuffer basis)
{
    /// <summary>État annulable : l'image elle-même (recadrage, rotation…) et les objets posés dessus.</summary>
    sealed record State(PixelBuffer Base, ImmutableList<IEditorObject> Objects, ImageEffects Effects);

    /// <summary>Nombre maximal de pas annulables par capture (chaque pas sur l'image garde une copie de l'image).</summary>
    public const int MaxUndo = 40;

    readonly LinkedList<State> _undo = new(); // le plus ancien en tête, pour pouvoir l'oublier
    readonly Stack<State> _redo = new();
    State _state = new(basis, [], ImageEffects.None);
    ImmutableList<IEditorObject> _objects => _state.Objects;

    /// <summary>Document reconstitué (ouverture d'un projet) : propre, sans historique.</summary>
    public static CaptureDocument FromParts(PixelBuffer basis, IEnumerable<IEditorObject> objects, ImageEffects effects)
    {
        var doc = new CaptureDocument(basis);
        doc._state = new State(basis, [.. objects], effects);
        return doc;
    }

    public PixelBuffer Base => _state.Base;
    public IReadOnlyList<IEditorObject> Objects => _state.Objects;
    public bool IsDirty { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public event Action? Changed;

    public ImageEffects Effects => _state.Effects;

    /// <summary>Image affichée : image de base, annotations, puis effets (sauf l'ombre portée).</summary>
    public PixelBuffer Compose()
    {
        var img = ComposeBelow(_objects.Count);
        Effects.Apply(img);
        return img;
    }

    /// <summary>Image à copier ou enregistrer (avec l'ombre portée si demandée).</summary>
    public PixelBuffer Export() => Effects.Finish(Compose());

    /// <summary>Découpe une zone de l'image en morceau déplaçable ; le trou est comblé par la couleur environnante
    /// (ou rendu transparent). Un seul pas d'annulation.</summary>
    public ImageObject CutToObject(RectI area, bool transparentHole)
    {
        area = area.Intersect(Base.Bounds);
        var piece = new ImageObject(area, ImageOps.Crop(Base, area));
        var next = Base.Clone();
        uint fill = transparentHole ? 0 : ImageObject.SurroundingColor(Base, area);
        for (int y = area.Y; y < area.Bottom; y++)
            for (int x = area.X; x < area.Right; x++) next.SetBgra(x, y, fill);
        Push(_state with { Base = next, Objects = _objects.Add(piece) });
        return piece;
    }

    public void SetEffects(ImageEffects effects)
    {
        if (effects != Effects) Push(_state with { Effects = effects });
    }

    public PixelBuffer ComposeBelow(int index)
    {
        var img = Base.Clone();
        for (int i = 0; i < index && i < _objects.Count; i++)
            if (!ReferenceEquals(_objects[i], Hidden)) _objects[i].Render(img);
        return img;
    }

    /// <summary>Objet masqué à l'affichage pendant qu'on le modifie (ex. texte en cours de saisie) ; ni annulation ni « modifié ».</summary>
    public IEditorObject? Hidden { get; private set; }

    public void SetHidden(IEditorObject? o)
    {
        Hidden = o;
        Changed?.Invoke();
    }

    public BlurObject? CreateBlur(RectI r, BlurMode mode, int intensity)
    {
        var b = r.Intersect(Base.Bounds);
        return b.Width < 3 || b.Height < 3 ? null : new BlurObject(b, mode, intensity);
    }

    public FillObject CreateFill(int x, int y, int tolerance, uint bgra)
    {
        var mask = FloodFill.ComputeMask(Compose(), x, y, tolerance);
        return new FillObject(mask, FloodFill.Bounds(mask, Base.Width, Base.Height), bgra);
    }

    /// <summary>Un objet posé ou déplacé hors de l'image agrandit le canevas (transparent) pour le contenir.</summary>
    /// <returns>L'objet tel que rangé (décalé si le canevas a grandi vers la gauche ou le haut).</returns>
    public IEditorObject Add(IEditorObject o)
    {
        Set(_objects.Add(o), o);
        return _objects[^1];
    }

    /// <summary>Ajoute plusieurs objets en un seul pas d'annulation (masquage intelligent, simplifier…).</summary>
    public void AddMany(IEnumerable<IEditorObject> objects)
    {
        var list = objects.ToList();
        if (list.Count > 0) Set(_objects.AddRange(list));
    }

    /// <returns>Le nouvel objet tel que rangé (décalé si le canevas a grandi).</returns>
    public IEditorObject Replace(IEditorObject old, IEditorObject @new)
    {
        int i = IndexOf(old);
        Set(_objects.SetItem(i, @new), old.Bounds != @new.Bounds ? @new : null);
        return _objects[i];
    }

    /// <summary>Change le canevas : <paramref name="area"/> en coordonnées actuelles, plus petite (recadrage) ou plus grande
    /// (bandes de couleur <paramref name="fill"/>, 0 = transparent). Les objets restent modifiables, décalés d'autant.</summary>
    public void SetCanvas(RectI area, uint fill = 0)
    {
        if (area.IsEmpty || area == Base.Bounds) return;
        Push(OnCanvas(_state, area, fill));
    }

    static State OnCanvas(State s, RectI area, uint fill)
    {
        int dx = -area.X, dy = -area.Y;
        var objects = s.Objects.Select(o => o switch
        {
            IMovable m => m.Offset(dx, dy),
            EraserObject e => e with { Points = [.. e.Points.Select(p => new PointI(p.X + dx, p.Y + dy))] },
            FillObject f => f.OnCanvas(dx, dy, s.Base.Width, area.Width, area.Height),
            _ => throw new NotSupportedException(o.GetType().Name),
        });
        return s with { Base = ImageOps.Canvas(s.Base, area, fill), Objects = [.. objects] };
    }

    public void Remove(IEditorObject o) => Set(_objects.RemoveAt(IndexOf(o)));

    public void RemoveMany(IEnumerable<IEditorObject> objects) =>
        Set(objects.Select(IndexOf).OrderByDescending(i => i).Aggregate(_objects, (list, i) => list.RemoveAt(i)));

    /// <summary>Plusieurs remplacements (ex. restyler toutes les pastilles sélectionnées) en un seul pas d'annulation.</summary>
    public void ReplaceMany(IReadOnlyList<(IEditorObject Old, IEditorObject New)> changes)
    {
        var next = _objects;
        foreach (var (old, @new) in changes) next = next.SetItem(IndexOf(old), @new);
        Set(next);
    }

    public void Undo()
    {
        if (!CanUndo) return;
        _redo.Push(_state);
        var previous = _undo.Last!.Value;
        _undo.RemoveLast();
        Apply(previous);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        _undo.AddLast(_state);
        Apply(_redo.Pop());
    }

    /// <summary>Transforme l'image entière (pivoter, recadrer…) : les annotations y sont d'abord intégrées. Un seul pas d'annulation,
    /// qui rend les objets à nouveau modifiables.</summary>
    public void ApplyToImage(Func<PixelBuffer, PixelBuffer> op) => Push(new State(op(ComposeBelow(_objects.Count)), [], Effects)); // les effets restent réglables

    public void MarkClean() => IsDirty = false;

    // Référence, pas égalité de record : deux flous identiques restent deux objets distincts.
    int IndexOf(IEditorObject o)
    {
        for (int i = 0; i < _objects.Count; i++)
            if (ReferenceEquals(_objects[i], o)) return i;
        throw new ArgumentException("Objet absent du document.", nameof(o));
    }

    void Set(ImmutableList<IEditorObject> next, IEditorObject? placed = null)
    {
        var s = _state with { Objects = Renumber(next) };
        // Le cadre de l'objet, pas son trait ni son ombre : un rectangle tracé au ras du bord n'agrandit pas l'image.
        var core = placed is IRectObject r ? r.Rect : placed?.Bounds;
        if (core is { IsEmpty: false } b && s.Base.Bounds.Union(b) is var grown && grown != s.Base.Bounds) s = OnCanvas(s, grown, 0);
        Push(s);
    }

    void Push(State next)
    {
        _undo.AddLast(_state);
        if (_undo.Count > MaxUndo) _undo.RemoveFirst();
        _redo.Clear();
        Apply(next);
    }

    /// <summary>Les pastilles sont numérotées 1, 2, 3… dans l'ordre où elles ont été posées, sans trou.</summary>
    static ImmutableList<IEditorObject> Renumber(ImmutableList<IEditorObject> list)
    {
        int n = 0;
        for (int i = 0; i < list.Count; i++)
            if (list[i] is ISequenced s && s.Index != ++n) list = list.SetItem(i, s.WithIndex(n));
        return list;
    }

    void Apply(State next)
    {
        _state = next;
        IsDirty = true;
        Changed?.Invoke();
    }
}
