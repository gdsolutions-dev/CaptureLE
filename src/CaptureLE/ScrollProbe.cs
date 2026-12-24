using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace CaptureLE;

/// <summary>Une fenêtre a-t-elle un ascenseur ? Styles Win32 d'abord, puis UI Automation (Chrome, Word, l'Explorateur
/// dessinent leurs barres sans les styles Win32).
/// <para>C'est l'application sondée qui répond à chaque requête UI Automation, sur son thread d'interface. L'ancien parcours
/// complet (FindAll Descendants) pouvait la figer plusieurs minutes (Power BI Desktop, SSMS), même après la capture.
/// Le sondage est donc borné : seuls les éléments sous le centre de la fenêtre, en nombre et en durée limités.</para></summary>
static class ScrollProbe
{
    const int MaxDepth = 8, MaxElements = 120, MaxHwndDepth = 10;
    static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(800);

    /// <summary>Applications à l'arbre UI Automation trop lourd : aucun sondage, flèche verticale toujours proposée.</summary>
    static readonly HashSet<string> Heavy = new(StringComparer.OrdinalIgnoreCase) { "PBIDesktop", "Ssms" };

    /// <summary>Applications dont un sondage a dépassé le délai : traitées comme <see cref="Heavy"/> jusqu'à la fin de la session.
    /// Un seul appel UI Automation ne s'interrompt pas (28 s mesurées sur Power BI Desktop), le délai ne protège donc que les suivants.</summary>
    static readonly HashSet<string> Slow = new(StringComparer.OrdinalIgnoreCase);

    public static (bool Vertical, bool Horizontal) Scrollable(IntPtr hwnd)
    {
        var app = ProcessName(hwnd);
        if (app is not null && (Heavy.Contains(app) || IsSlow(app))) return (true, false);
        var clock = Stopwatch.StartNew();
        try { return Probe(hwnd, clock); }
        finally { if (app is not null && clock.Elapsed > Budget) lock (Slow) Slow.Add(app); }
    }

    static bool IsSlow(string app) { lock (Slow) return Slow.Contains(app); }

    static (bool Vertical, bool Horizontal) Probe(IntPtr hwnd, Stopwatch clock)
    {
        if (!Responds(hwnd) || !GetWindowRect(hwnd, out var r)) return (false, false); // appli figée : pas de flèche
        var center = new POINT { X = (r.Left + r.Right) / 2, Y = (r.Top + r.Bottom) / 2 };

        // 1. Styles Win32 des fenêtres empilées sous le centre : instantané, l'application n'est pas sollicitée.
        var chain = HwndChain(hwnd, center);
        bool v = false, h = false;
        foreach (var w in chain)
        {
            int style = GetWindowLong(w, GWL_STYLE);
            v |= (style & WS_VSCROLL) != 0;
            h |= (style & WS_HSCROLL) != 0;
        }
        if (v || h) return (v, h);

        // 2. UI Automation : descente guidée par le point central depuis la fenêtre enfant la plus profonde.
        int seen = 0;
        bool Spent() => ++seen > MaxElements || clock.Elapsed > Budget;
        try
        {
            using (Request().Activate())
            {
                for (int i = chain.Count - 1; i >= 0 && !(v && h); i--) // fenêtres de la plus profonde à la fenêtre principale
                {
                    if (Spent()) return (v, h);
                    Check(AutomationElement.FromHandle(chain[i]), ref v, ref h);
                }
                var current = AutomationElement.FromHandle(chain[^1]);
                for (int d = 0; d < MaxDepth && current is not null && !(v && h); d++)
                {
                    AutomationElement? next = null;
                    foreach (AutomationElement child in current.FindAll(TreeScope.Children, Condition.TrueCondition))
                    {
                        if (Spent()) return (v, h);
                        var b = child.Cached.BoundingRectangle;
                        if (b.IsEmpty || !b.Contains(center.X, center.Y)) continue;
                        Check(child, ref v, ref h);
                        next ??= child;
                    }
                    current = next;
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or ElementNotAvailableException or ArgumentException)
        {
            // fenêtre disparue ou appli qui ne répond pas : on garde ce qui a été trouvé
        }
        return (v, h);
    }

    /// <summary>Une seule requête par niveau : rectangle et état de défilement de tous les enfants d'un coup.</summary>
    static CacheRequest Request()
    {
        var cr = new CacheRequest();
        cr.Add(AutomationElement.BoundingRectangleProperty);
        cr.Add(AutomationElement.IsScrollPatternAvailableProperty);
        cr.Add(ScrollPattern.Pattern);
        cr.Add(ScrollPattern.VerticallyScrollableProperty);
        cr.Add(ScrollPattern.HorizontallyScrollableProperty);
        return cr;
    }

    static void Check(AutomationElement el, ref bool v, ref bool h)
    {
        if (el.GetCachedPropertyValue(AutomationElement.IsScrollPatternAvailableProperty) is not true) return;
        if (el.GetCachedPattern(ScrollPattern.Pattern) is not ScrollPattern sp) return;
        v |= sp.Cached.VerticallyScrollable;
        h |= sp.Cached.HorizontallyScrollable;
    }

    /// <summary>La fenêtre puis ses fenêtres enfants successives sous le point, de la plus haute à la plus profonde.</summary>
    static List<IntPtr> HwndChain(IntPtr hwnd, POINT screen)
    {
        var chain = new List<IntPtr> { hwnd };
        for (var cur = hwnd; chain.Count < MaxHwndDepth;)
        {
            var p = screen;
            if (!ScreenToClient(cur, ref p)) break;
            var child = ChildWindowFromPointEx(cur, p, CWP_SKIPINVISIBLE | CWP_SKIPDISABLED | CWP_SKIPTRANSPARENT);
            if (child == IntPtr.Zero || child == cur) break;
            chain.Add(child);
            cur = child;
        }
        return chain;
    }

    /// <summary>L'application traite-t-elle ses messages ? Évite de lancer UI Automation sur une appli déjà occupée.</summary>
    static bool Responds(IntPtr hwnd) =>
        !IsHungAppWindow(hwnd) && SendMessageTimeout(hwnd, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 300, out _) != IntPtr.Zero;

    static string? ProcessName(IntPtr hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    const int GWL_STYLE = -16, WS_VSCROLL = 0x00200000, WS_HSCROLL = 0x00100000;
    const uint CWP_SKIPINVISIBLE = 0x1, CWP_SKIPDISABLED = 0x2, CWP_SKIPTRANSPARENT = 0x4, SMTO_ABORTIFHUNG = 0x2;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref POINT p);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr parent, POINT p, uint flags);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
}
