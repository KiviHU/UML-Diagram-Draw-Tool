using System.Numerics;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>Egy csomópont legkisebb mérete és az, hogy átméretezhető-e (a kis pszeudoállapotoké nem).</summary>
public readonly record struct NodeSizing(Vector2 Min, bool Resizable)
{
    public static readonly NodeSizing Default = new(SelectTool.MinNodeSize, true);
}

/// <summary>Diagramtípusonként egy: kiszámolja egy csomópont méretét és kirajzolja.</summary>
public interface INotationRenderer
{
    DiagramKind Kind { get; }

    /// <summary>A csomópont szükséges mérete a tartalma alapján.</summary>
    Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface);

    /// <summary>A csomópont méretkorlátja; alapértelmezés az általános minimum, átméretezhetően.</summary>
    NodeSizing SizingOf(DiagramNode node, UmlModel model) => NodeSizing.Default;

    /// <summary>
    /// Találja-e a pont a csomópontot. Alapértelmezés a befoglaló téglalap; a háttérben álló, nagy elemek (partíció)
    /// csak a szegélyükön és a fejlécükön találhatók, így a belsejükben a keretes kijelölés és a mögöttük álló elemek elérhetők.
    /// </summary>
    bool HitsNode(DiagramNode node, UmlModel model, Vector2 point) => HitTester.Contains(node, point);

    /// <summary>
    /// Mint a másik <see cref="HitsNode(DiagramNode, UmlModel, Vector2)"/>, de a diagram ismeretében: a szekvenciadiagram életvonala
    /// a levezetett helyén és a szaggatott vonala mentén található. Alapértelmezés a diagramfüggetlen változat.
    /// </summary>
    bool HitsNode(DiagramNode node, Diagram diagram, UmlModel model, Vector2 point) => HitsNode(node, model, point);

    /// <summary>
    /// Az él vonala, ha a jelölés maga számolja (a szekvenciadiagram üzenetei a sorukból); null: az általános, a két doboz
    /// közti vonal (<see cref="EdgeGeometry.Route"/>).
    /// </summary>
    List<Vector2>? RouteOf(DiagramEdge edge, Diagram diagram, UmlModel model) => null;

    /// <summary>Szerkeszthetők-e az élek töréspontjai (a szekvenciadiagram üzenetei vízszintesek, nincs töréspontjuk).</summary>
    bool AllowsWaypoints => true;

    /// <summary>
    /// A csomópont rögzítési pontjainak kínálata (derékszögű diagramon): a kör és rombusz alakú elemeknél csak az oldalak közepe,
    /// mert a téglalap szélének többi pontja nem esik az alakra. Alapértelmezés: minden pont.
    /// </summary>
    PortStyle PortStyleOf(DiagramNode node, UmlModel model) => PortStyle.Full;

    /// <summary>
    /// A csomópontok és élek alatt álló háttér (például a fragmenskeretek): a rajzoló a diagram minden rajzolása elején hívja.
    /// </summary>
    void DrawBackdrop(Diagram diagram, UmlModel model, IDrawSurface surface) { }

    /// <summary>
    /// A diagram tartalmának befoglalója a nézet illesztéséhez. Alapértelmezés a csomópontok befoglalója; a szekvenciadiagramé a
    /// levezetett geometriából (fejek, életvonalak vége, keretek, üzenetek) adódik, mert a csomópontok csak a fejeket jelentik.
    /// </summary>
    (Vector2 Min, Vector2 Max)? ContentBounds(Diagram diagram, UmlModel model) => NodeFitter.Bounds(diagram);

    void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected);
    void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected);
}
