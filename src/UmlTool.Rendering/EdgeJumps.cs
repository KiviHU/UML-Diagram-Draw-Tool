using System.Numerics;

namespace UmlTool.Rendering;

/// <summary>
/// Átugró ívek az élek kereszteződéseinél: ahol két él vonala keresztezi egymást, az egyik egy kis félkörrel átível a másik fölött, így
/// biztosan látszik, hogy nem csatlakoznak. Derékszögű keresztezésnél a vízszintes él ível át; ferdénél a később rajzolt.
/// A jelölésrajzolók nem tudnak az ívekről: az él rajzolásakor ezt a felületet kapják, amely az él saját útvonalával egybeeső
/// vonalszakaszokat (a vonal és a szaggatott vonal darabjai) az ívekkel kiegészítve adja tovább. A nyílhegyek, rombuszok és a
/// címkék érintetlenek maradnak, és a végpontok közelében nincs ív.
/// </summary>
public sealed class EdgeJumpSurface : IDrawSurface
{
    /// <summary>Az ív sugara világegységben.</summary>
    public const float Radius = 5f;

    /// <summary>A kereszteződés ennél közelebb nem lehet az útvonal végpontjához (ott a nyílhegy vagy a rombusz áll).</summary>
    private const float EndClearance = 26f;

    /// <summary>A kereszteződés ennél közelebb nem lehet a szakasz végéhez (a sarokhoz): ott az ív a sarokra lógna.</summary>
    private const float CornerClearance = Radius + 3f;

    private const int ArcSteps = 10;
    private const float OnRouteTolerance = 0.75f;

    private readonly IDrawSurface _inner;
    private readonly IReadOnlyList<Vector2> _route;
    private readonly Dictionary<int, List<Jump>> _jumps = new();
    private readonly HashSet<Jump> _drawn = new();

    private sealed record Jump(int Segment, Vector2 Center, Vector2 Direction);

    /// <param name="inner">A tényleges rajzfelület.</param>
    /// <param name="route">A most rajzolt él útvonala.</param>
    /// <param name="index">Az él sorszáma a rajzolási sorrendben (a később rajzolt ível át a ferde keresztezéseknél).</param>
    /// <param name="others">A többi él útvonala a sorszámukkal.</param>
    public EdgeJumpSurface(IDrawSurface inner, IReadOnlyList<Vector2> route, int index,
        IReadOnlyList<(int Index, IReadOnlyList<Vector2> Route)> others)
    {
        _inner = inner;
        _route = route;
        FindJumps(index, others);
    }

    /// <summary>Igaz, ha az útvonalnak van legalább egy átugrása (különben a burkoló felesleges).</summary>
    public bool HasJumps => _jumps.Count > 0;

    /// <summary>
    /// Az él rajzfelülete: ha az élnek nincs átugrása, maga a megadott felület. Az útvonalakat az élek sorrendjében kapja.
    /// </summary>
    public static IDrawSurface For(IDrawSurface surface, int index, IReadOnlyList<IReadOnlyList<Vector2>> routes)
    {
        if (routes[index].Count < 2) return surface;
        var others = new List<(int, IReadOnlyList<Vector2>)>();
        for (var i = 0; i < routes.Count; i++)
            if (i != index && routes[i].Count >= 2) others.Add((i, routes[i]));
        var jumping = new EdgeJumpSurface(surface, routes[index], index, others);
        return jumping.HasJumps ? jumping : surface;
    }

    // ---- az átugrások helye ----

    private void FindJumps(int index, IReadOnlyList<(int Index, IReadOnlyList<Vector2> Route)> others)
    {
        var routeLength = 0f;
        for (var i = 0; i + 1 < _route.Count; i++) routeLength += Vector2.Distance(_route[i], _route[i + 1]);

        for (var i = 0; i + 1 < _route.Count; i++)
        {
            var a = _route[i];
            var b = _route[i + 1];
            var length = Vector2.Distance(a, b);
            if (length < 2 * CornerClearance) continue;
            var direction = (b - a) / length;

            var found = new List<Jump>();
            foreach (var (otherIndex, other) in others)
            {
                for (var j = 0; j + 1 < other.Count; j++)
                {
                    if (!Intersect(a, b, other[j], other[j + 1], out var at, out var otherAt)) continue;
                    if (Vector2.Distance(at, a) < CornerClearance || Vector2.Distance(at, b) < CornerClearance) continue;
                    if (Vector2.Distance(at, _route[0]) < EndClearance || Vector2.Distance(at, _route[^1]) < EndClearance) continue;
                    if (Vector2.Distance(at, other[j]) < 1f || Vector2.Distance(at, other[j + 1]) < 1f) continue;
                    // A másik él végén is nyílhegy vagy rombusz állhat: oda sem teszünk ívet.
                    if (Vector2.Distance(at, other[0]) < EndClearance || Vector2.Distance(at, other[^1]) < EndClearance) continue;

                    if (!Hops(a, b, other[j], other[j + 1], index, otherIndex)) continue;
                    // Két közeli kereszteződés íve összeérne: a második kimarad.
                    if (found.Any(f => Vector2.Distance(f.Center, at) < 2 * Radius + 2f)) continue;
                    found.Add(new Jump(i, at, direction));
                }
            }
            if (found.Count > 0) _jumps[i] = found;
        }
    }

    /// <summary>Az (a,b) szakasz átível-e a (c,d) fölött: a vízszintes a függőleges fölött, egyéb esetben a később rajzolt.</summary>
    private static bool Hops(Vector2 a, Vector2 b, Vector2 c, Vector2 d, int index, int otherIndex)
    {
        var horizontal = MathF.Abs(b.Y - a.Y) < 1e-3f;
        var vertical = MathF.Abs(b.X - a.X) < 1e-3f;
        var otherHorizontal = MathF.Abs(d.Y - c.Y) < 1e-3f;
        var otherVertical = MathF.Abs(d.X - c.X) < 1e-3f;
        if (horizontal && otherVertical) return true;
        if (vertical && otherHorizontal) return false;
        return index > otherIndex;
    }

    /// <summary>A két szakasz szigorúan belső metszéspontja (a párhuzamosak és a csak érintők nem metszenek).</summary>
    private static bool Intersect(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out Vector2 at, out float otherAt)
    {
        at = default;
        otherAt = 0f;
        var r = b - a;
        var s = d - c;
        var denominator = r.X * s.Y - r.Y * s.X;
        if (MathF.Abs(denominator) < 1e-6f) return false;

        var ac = c - a;
        var t = (ac.X * s.Y - ac.Y * s.X) / denominator;
        var u = (ac.X * r.Y - ac.Y * r.X) / denominator;
        if (t <= 0f || t >= 1f || u <= 0f || u >= 1f) return false;
        at = a + r * t;
        otherAt = u;
        return true;
    }

    // ---- rajzolás ----

    public void Line(Vector2 a, Vector2 b, Color color, float thickness = 1f)
    {
        var segment = SegmentOf(a, b);
        if (segment < 0 || !_jumps.TryGetValue(segment, out var jumps))
        {
            _inner.Line(a, b, color, thickness);
            return;
        }

        foreach (var piece in Cut(a, b, jumps))
        {
            if (piece.Arc is { } arc) _inner.Polyline(arc, color, thickness);
            else _inner.Line(piece.From, piece.To, color, thickness);
        }
    }

    public void Polyline(ReadOnlySpan<Vector2> points, Color color, float thickness = 1f, bool closed = false)
    {
        if (closed || points.Length < 2)
        {
            _inner.Polyline(points, color, thickness, closed);
            return;
        }

        var result = new List<Vector2> { points[0] };
        var any = false;
        for (var i = 0; i + 1 < points.Length; i++)
        {
            var a = points[i];
            var b = points[i + 1];
            var segment = SegmentOf(a, b);
            if (segment < 0 || !_jumps.TryGetValue(segment, out var jumps))
            {
                result.Add(b);
                continue;
            }

            any = true;
            foreach (var piece in Cut(a, b, jumps))
            {
                if (piece.Arc is { } arc) result.AddRange(arc);
                else result.Add(piece.To);
            }
            // A szakasz vége mindig pontosan a megadott pont.
            result[^1] = b;
        }
        _inner.Polyline(any ? result.ToArray() : points.ToArray(), color, thickness);
    }

    private readonly record struct Piece(Vector2 From, Vector2 To, Vector2[]? Arc);

    /// <summary>
    /// Az (a,b) szakasz darabolása az átugrások mentén: a vonal az ív előtt véget ér, az ív a kereszteződés fölött halad át, utána folytatódik.
    /// Egy ívet csak egyszer rajzolunk (a szaggatott vonal több darabja is érintheti ugyanazt az átugrást).
    /// </summary>
    private List<Piece> Cut(Vector2 a, Vector2 b, List<Jump> jumps)
    {
        var length = Vector2.Distance(a, b);
        var direction = length < 1e-4f ? new Vector2(1, 0) : (b - a) / length;
        var pieces = new List<Piece>();
        var cursor = 0f;

        foreach (var jump in jumps.OrderBy(j => Vector2.Dot(j.Center - a, direction)))
        {
            var center = Vector2.Dot(jump.Center - a, direction);
            var low = center - Radius;
            var high = center + Radius;
            if (high <= 0f || low >= length) continue;

            if (low > cursor + 0.01f) pieces.Add(new Piece(a + direction * cursor, a + direction * MathF.Min(low, length), null));
            if (_drawn.Add(jump)) pieces.Add(new Piece(default, default, Arc(jump, direction)));
            cursor = MathF.Max(cursor, high);
        }
        if (cursor < length - 0.01f) pieces.Add(new Piece(a + direction * cursor, b, null));
        return pieces;
    }

    /// <summary>Az átugrás félköre: a kereszteződés két oldalán a vonalról indul, és a vonal "felső" (vagy jobb) oldalára domborodik.</summary>
    private static Vector2[] Arc(Jump jump, Vector2 along)
    {
        // A dombor iránya az élirány felől függetlenül ugyanarra az oldalra néz (vízszintesen felfelé, függőlegesen jobbra).
        var bump = new Vector2(-along.Y, along.X);
        if (bump.Y > 1e-3f || (MathF.Abs(bump.Y) <= 1e-3f && bump.X < 0f)) bump = -bump;

        var points = new Vector2[ArcSteps + 1];
        for (var i = 0; i <= ArcSteps; i++)
        {
            var angle = MathF.PI * i / ArcSteps;
            points[i] = jump.Center - along * (Radius * MathF.Cos(angle)) + bump * (Radius * MathF.Sin(angle));
        }
        return points;
    }

    /// <summary>Az útvonal melyik szakaszával esik egybe az (a,b) vonaldarab; -1, ha egyikkel sem (nyílhegy, jelölő stb.).</summary>
    private int SegmentOf(Vector2 a, Vector2 b)
    {
        for (var i = 0; i + 1 < _route.Count; i++)
        {
            var p = _route[i];
            var q = _route[i + 1];
            var length = Vector2.Distance(p, q);
            if (length < 1e-3f) continue;
            var direction = (q - p) / length;
            var normal = new Vector2(-direction.Y, direction.X);
            if (MathF.Abs(Vector2.Dot(a - p, normal)) > OnRouteTolerance || MathF.Abs(Vector2.Dot(b - p, normal)) > OnRouteTolerance) continue;

            var ta = Vector2.Dot(a - p, direction);
            var tb = Vector2.Dot(b - p, direction);
            if (ta >= -OnRouteTolerance && ta <= length + OnRouteTolerance && tb >= -OnRouteTolerance && tb <= length + OnRouteTolerance)
                return i;
        }
        return -1;
    }

    // ---- a többi hívás változatlanul továbbmegy ----

    public void Rect(Vector2 min, Vector2 max, Color stroke, Color fill, float thickness = 1f) => _inner.Rect(min, max, stroke, fill, thickness);

    public void RoundRect(Vector2 min, Vector2 max, float radius, Color stroke, Color fill, float thickness = 1f) =>
        _inner.RoundRect(min, max, radius, stroke, fill, thickness);

    public void Ellipse(Vector2 center, Vector2 radii, Color stroke, Color fill, float thickness = 1f) =>
        _inner.Ellipse(center, radii, stroke, fill, thickness);

    public void Polygon(ReadOnlySpan<Vector2> points, Color stroke, Color fill, float thickness = 1f) =>
        _inner.Polygon(points, stroke, fill, thickness);

    public void Text(Vector2 position, string text, Color color, float size = 13f) => _inner.Text(position, text, color, size);

    public Vector2 MeasureText(string text, float size = 13f) => _inner.MeasureText(text, size);

    public void PushClip(Vector2 min, Vector2 max) => _inner.PushClip(min, max);

    public void PopClip() => _inner.PopClip();
}
