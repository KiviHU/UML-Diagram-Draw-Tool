using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Layout;

public enum LayoutDirection
{
    /// <summary>Mindkét irányt kiszámolja, és a kényelmesebb (a célarányhoz közelebbi) oldalarányút választja.</summary>
    Auto,
    /// <summary>A rangok fentről lefelé követik egymást (az általánosítás szülője felül áll).</summary>
    TopDown,
    /// <summary>A rangok balról jobbra követik egymást (az általánosítás szülője bal oldalt áll).</summary>
    LeftRight,
}

public sealed class LayoutOptions
{
    public LayoutDirection Direction { get; init; } = LayoutDirection.Auto;

    /// <summary>Két szomszédos doboz távolsága egy renden belül.</summary>
    public float NodeGap { get; init; } = 48f;

    /// <summary>Két rang távolsága.</summary>
    public float RankGap { get; init; } = 72f;

    /// <summary>Az egymással nem összefüggő részdiagramok távolsága.</summary>
    public float ComponentGap { get; init; } = 72f;

    /// <summary>A kívánt szélesség/magasság arány (Auto irányválasztásnál).</summary>
    public float TargetAspect { get; init; } = 1.6f;

    /// <summary>A pozíciók ehhez a rácshoz igazodnak; 0 = nincs igazítás.</summary>
    public float Grid { get; init; } = 8f;
}

/// <summary>Az elrendezés eredménye: a csomópontok bal felső sarka és az élek töréspontjai. Nem módosítja a diagramot.</summary>
public sealed class LayoutResult
{
    public LayoutResult(IReadOnlyDictionary<ElementId, Vector2> positions,
        IReadOnlyDictionary<ElementId, IReadOnlyList<Vector2>> waypoints, LayoutDirection direction,
        IReadOnlyDictionary<ElementId, Vector2>? sizes = null)
    {
        Positions = positions;
        Waypoints = waypoints;
        Direction = direction;
        Sizes = sizes;
    }

    /// <summary>
    /// Csomópont → új méret, csak azoknál, amelyeknek a mérete változik (például az összetett állapot a benne álló
    /// elemekhez igazodik). Null, ha az elrendezés a méreteket nem érinti.
    /// </summary>
    public IReadOnlyDictionary<ElementId, Vector2>? Sizes { get; }

    /// <summary>Csomópont (elemazonosító) → új bal felső sarok.</summary>
    public IReadOnlyDictionary<ElementId, Vector2> Positions { get; }

    /// <summary>Él (elemazonosító) → töréspontok a forrástól a cél felé; üres lista = egyenes él.</summary>
    public IReadOnlyDictionary<ElementId, IReadOnlyList<Vector2>> Waypoints { get; }

    /// <summary>A ténylegesen használt irány (Auto esetén a kiválasztott).</summary>
    public LayoutDirection Direction { get; }

    /// <summary>Közvetlenül a diagramra írja az eredményt (importnál, ahol nincs mit visszavonni).</summary>
    public void ApplyTo(Diagram diagram)
    {
        foreach (var node in diagram.Nodes)
        {
            if (Positions.TryGetValue(node.ElementId, out var position)) node.Position = position;
            if (Sizes is not null && Sizes.TryGetValue(node.ElementId, out var size)) node.Size = size;
        }

        foreach (var edge in diagram.Edges)
        {
            if (!Waypoints.TryGetValue(edge.ElementId, out var points)) continue;
            edge.Waypoints.Clear();
            edge.Waypoints.AddRange(points);
        }
    }
}

/// <summary>Automatikus elrendezés. A csomópontok méretét nem változtatja, csak a helyüket és az élek töréspontjait.</summary>
public interface IDiagramLayout
{
    LayoutResult Compute(Diagram diagram, UmlModel model);

    void Apply(Diagram diagram, UmlModel model) => Compute(diagram, model).ApplyTo(diagram);
}
