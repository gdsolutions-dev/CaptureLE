namespace CaptureLE.Core;

public readonly record struct PointI(int X, int Y);

public readonly record struct RectI(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(PointI p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;

    public RectI Intersect(RectI o)
    {
        int x = Math.Max(X, o.X), y = Math.Max(Y, o.Y);
        int r = Math.Min(Right, o.Right), b = Math.Min(Bottom, o.Bottom);
        return r <= x || b <= y ? default : new RectI(x, y, r - x, b - y);
    }

    /// <summary>Plus petit rectangle qui contient les deux.</summary>
    public RectI Union(RectI o)
    {
        int x = Math.Min(X, o.X), y = Math.Min(Y, o.Y);
        return new RectI(x, y, Math.Max(Right, o.Right) - x, Math.Max(Bottom, o.Bottom) - y);
    }

    public static RectI FromPoints(int x1, int y1, int x2, int y2) =>
        new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));
}
