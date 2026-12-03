using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A derékszögű élek kézzel mozgatható sarkai. Az útvonal felváltva vízszintes és függőleges szakaszokból áll; a két végső szakasz a
/// rögzítési pontokból merőlegesen indul, a belső szakaszok helyét (egy-egy vízszintes y vagy függőleges x) a
/// <see cref="DiagramEdge.Corners"/> őrzi. Így az útvonal a dobozok mozgatásakor a végeknél követi a dobozt, a belső szakaszok pedig
/// ott maradnak, ahová a felhasználó tette őket.
/// A szerkesztő műveletek (sarok, szakasz, illetve a végszakasz kitérője) az aktuális útvonalból új sarokösszeállítást adnak; ha az
/// eredmény érvénytelen (a végszakasz túl rövid vagy a dobozba fordulna), null.
/// </summary>
public static class EdgeBends
{
    /// <summary>A rögzítési pontból kilépő első és az oda érkező utolsó szakasz legkisebb hossza.</summary>
    public const float MinStub = 10f;

    /// <summary>A kitérő (jog) merőleges kilépő szakaszának hossza, ha a hely engedi.</summary>
    public const float JogStub = 20f;

    /// <summary>Ennél rövidebb szakaszra nem rajzolunk fogópontot (összeérnének a sarokfogókkal).</summary>
    public const float MinHandleSegment = 24f;

    private const float Epsilon = 1e-3f;

    /// <summary>
    /// A sarkokat követő útvonal a két rögzítési pont között. Null, ha a sarkok nem illenek a végekhez (a két oldal merőlegessége
    /// vagy a kilépés iránya miatt): ilyenkor az automatikus útvonal érvényes.
    /// </summary>
    public static List<Vector2>? Follow(Vector2 s, NodeSide sideS, Vector2 d, NodeSide sideD, IReadOnlyList<Vector2> corners)
    {
        var n = corners.Count;
        if (n == 0) return null;

        var startHorizontal = EdgeRouter.Normal(sideS).X != 0;
        var endHorizontal = EdgeRouter.Normal(sideD).X != 0;
        bool Horizontal(int segment) => segment % 2 == 0 == startHorizontal;
        // Az utolsó szakasz tengelye a cél oldalához kell hogy illeszkedjen.
        if (Horizontal(n) != endHorizontal) return null;

        float Line(int segment)
        {
            if (segment == 0) return startHorizontal ? s.Y : s.X;
            if (segment == n) return endHorizontal ? d.Y : d.X;
            return Horizontal(segment) ? corners[segment - 1].Y : corners[segment - 1].X;
        }

        var points = new List<Vector2> { s };
        for (var i = 1; i <= n; i++)
        {
            var previous = Line(i - 1);
            var next = Line(i);
            // A (i-1). szakasz vízszintes: a sarok y-ja az övé, x-e a következőé; függőlegesnél fordítva.
            points.Add(Horizontal(i - 1) ? new Vector2(next, previous) : new Vector2(previous, next));
        }
        points.Add(d);

        if (Vector2.Dot(points[1] - s, EdgeRouter.Normal(sideS)) < -Epsilon) return null;
        if (Vector2.Dot(points[^2] - d, EdgeRouter.Normal(sideD)) < -Epsilon) return null;
        return EdgeRouter.Simplify(points);
    }

    /// <summary>A mozgatható belső sarkok sorszámai (az útvonal pontjainak indexei): csak ha a sarok két szomszédja közül legalább az egyik belső szakasz.</summary>
    public static IEnumerable<int> MovableCorners(IReadOnlyList<Vector2> route)
    {
        var segments = route.Count - 1;
        // Három szakasztól van olyan sarok, amelynek legalább az egyik szomszédos szakasza szabad; a kétszakaszos L alak sarka teljesen kötött.
        if (segments < 3) yield break;
        for (var k = 1; k < segments; k++) yield return k;
    }

    /// <summary>A fogóval húzható szakaszok sorszámai: minden elég hosszú szakasz (a végsők is: azok kitérőt képeznek).</summary>
    public static IEnumerable<int> HandleSegments(IReadOnlyList<Vector2> route)
    {
        for (var k = 0; k + 1 < route.Count; k++)
            if (Vector2.Distance(route[k], route[k + 1]) >= MinHandleSegment) yield return k;
    }

    /// <summary>
    /// Az <paramref name="k"/>. belső sarok áthelyezése a megadott pontra. Szabad a sarok mindkét koordinátája, kivéve ha az egyik
    /// szomszédos szakasz a rögzítési pontból induló végső szakasz: annak vonala a ponthoz kötött, a sarok csak annak mentén csúszik.
    /// </summary>
    public static List<Vector2>? MoveCorner(IReadOnlyList<Vector2> route, int k, Vector2 target)
    {
        var segments = route.Count - 1;
        if (k < 1 || k >= segments) return null;

        var p = route.ToList();
        var previousHorizontal = IsHorizontal(p[k - 1], p[k]);
        var pinnedPrevious = k - 1 == 0;
        var pinnedNext = k == segments - 1;

        var x = p[k].X;
        var y = p[k].Y;
        if (previousHorizontal)
        {
            if (!pinnedPrevious) y = target.Y;
            if (!pinnedNext) x = target.X;
        }
        else
        {
            if (!pinnedPrevious) x = target.X;
            if (!pinnedNext) y = target.Y;
        }
        p[k] = new Vector2(x, y);

        // A szomszédos sarkok a közös szakasz mentén követik (a vonal helye a sarokkal együtt változik).
        if (previousHorizontal)
        {
            if (k - 1 > 0) p[k - 1] = new Vector2(p[k - 1].X, y);
            if (k + 1 < segments) p[k + 1] = new Vector2(x, p[k + 1].Y);
        }
        else
        {
            if (k - 1 > 0) p[k - 1] = new Vector2(x, p[k - 1].Y);
            if (k + 1 < segments) p[k + 1] = new Vector2(p[k + 1].X, y);
        }
        return Finish(p, route);
    }

    /// <summary>
    /// Az <paramref name="k"/>. szakasz merőleges eltolása a megadott koordinátára (vízszintes szakasznál y, függőlegesnél x). A belső
    /// szakasz egyszerűen elmozdul; a rögzítési pontból induló végső szakasz a helyén marad, és mellette kitérő (két új sarok) keletkezik.
    /// </summary>
    public static List<Vector2>? MoveSegment(IReadOnlyList<Vector2> route, int k, float coordinate)
    {
        var segments = route.Count - 1;
        if (k < 0 || k >= segments) return null;

        if (segments == 1) return JogBoth(route, coordinate);
        if (k == 0) return JogStart(route, coordinate);
        if (k == segments - 1)
        {
            // A végső szakasz a kezdőszakasz tükörképe: megfordítva ugyanazzal a művelettel.
            var reversed = route.Reverse().ToList();
            var result = JogStart(reversed, coordinate);
            // A megfordított útvonal sarkai fordított sorrendben adják az eredeti irányú sarkokat.
            return result?.AsEnumerable().Reverse().ToList();
        }

        var p = route.ToList();
        if (IsHorizontal(p[k], p[k + 1]))
        {
            p[k] = new Vector2(p[k].X, coordinate);
            p[k + 1] = new Vector2(p[k + 1].X, coordinate);
        }
        else
        {
            p[k] = new Vector2(coordinate, p[k].Y);
            p[k + 1] = new Vector2(coordinate, p[k + 1].Y);
        }
        return Finish(p, route);
    }

    /// <summary>A kezdő (a forrásból induló) szakasz kitérője: S, A, B, C... ahol A-B az új merőleges szakasz.</summary>
    private static List<Vector2>? JogStart(IReadOnlyList<Vector2> route, float coordinate)
    {
        if (route.Count < 3) return null;
        var p = route.ToList();
        var s = p[0];
        var first = p[1];
        var horizontal = IsHorizontal(s, first);
        var current = horizontal ? s.Y : s.X;
        if (MathF.Abs(coordinate - current) < 2f) return null;

        var along = horizontal ? first.X - s.X : first.Y - s.Y;
        if (MathF.Abs(along) < 2 * MinStub) return null;
        var jogAt = MathF.Sign(along) * MathF.Min(JogStub, MathF.Abs(along) / 2f);

        Vector2 a, b, c;
        if (horizontal)
        {
            a = new Vector2(s.X + jogAt, s.Y);
            b = new Vector2(s.X + jogAt, coordinate);
            c = new Vector2(first.X, coordinate);
        }
        else
        {
            a = new Vector2(s.X, s.Y + jogAt);
            b = new Vector2(coordinate, s.Y + jogAt);
            c = new Vector2(coordinate, first.Y);
        }
        p.RemoveAt(1);
        p.InsertRange(1, new[] { a, b, c });
        return Finish(p, route);
    }

    /// <summary>Az egyenes (két pontos) útvonal törése: mindkét vége kitérőt kap, köztük az új szakasz a megadott koordinátán fut.</summary>
    private static List<Vector2>? JogBoth(IReadOnlyList<Vector2> route, float coordinate)
    {
        var s = route[0];
        var d = route[^1];
        var horizontal = IsHorizontal(s, d);
        var current = horizontal ? s.Y : s.X;
        if (MathF.Abs(coordinate - current) < 2f) return null;

        var along = horizontal ? d.X - s.X : d.Y - s.Y;
        if (MathF.Abs(along) < 4 * MinStub) return null;
        var stub = MathF.Sign(along) * MathF.Min(JogStub, MathF.Abs(along) / 3f);

        List<Vector2> p;
        if (horizontal)
            p = new List<Vector2>
            {
                s, new(s.X + stub, s.Y), new(s.X + stub, coordinate), new(d.X - stub, coordinate), new(d.X - stub, d.Y), d,
            };
        else
            p = new List<Vector2>
            {
                s, new(s.X, s.Y + stub), new(coordinate, s.Y + stub), new(coordinate, d.Y - stub), new(d.X, d.Y - stub), d,
            };
        return Finish(p, route);
    }

    /// <summary>
    /// Az új pontsorból a sarkok (a két végpont nélkül), ha az érvényes: a végső szakaszok legalább <see cref="MinStub"/> hosszúak és a
    /// doboztól elfelé indulnak. Az eredeti útvonal végeinek iránya a mérce.
    /// </summary>
    private static List<Vector2>? Finish(List<Vector2> p, IReadOnlyList<Vector2> original)
    {
        if (p.Count < 3) return null;
        var simplified = EdgeRouter.Simplify(p);
        if (simplified.Count < 3) return null;

        var outFromStart = Direction(original[0], original[1]);
        var outFromEnd = Direction(original[^1], original[^2]);
        if (Vector2.Dot(simplified[1] - simplified[0], outFromStart) < MinStub - Epsilon) return null;
        if (Vector2.Dot(simplified[^2] - simplified[^1], outFromEnd) < MinStub - Epsilon) return null;
        return simplified.Skip(1).Take(simplified.Count - 2).ToList();
    }

    private static Vector2 Direction(Vector2 from, Vector2 to)
    {
        var d = to - from;
        return MathF.Abs(d.X) >= MathF.Abs(d.Y) ? new Vector2(MathF.Sign(d.X), 0) : new Vector2(0, MathF.Sign(d.Y));
    }

    /// <summary>Vízszintes-e a szakasz (az útvonalban a szakaszok tengelyirányúak).</summary>
    public static bool IsHorizontal(Vector2 a, Vector2 b) => MathF.Abs(a.Y - b.Y) <= MathF.Abs(a.X - b.X);
}
