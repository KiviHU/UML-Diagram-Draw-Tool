using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.Core.Model;
using UmlTool.Rendering;

namespace UmlTool.App.Ui;

/// <summary>
/// Az eszköztár gombjainak apró ábrái: a diagram jelölésének leegyszerűsített rajza (osztálydoboz, rombusz, nyílhegy, ...). Egy
/// <see cref="Width"/> x <see cref="Height"/> méretű mezőbe rajzolnak az ImGui rajzlistájára, a megadott színnel, így követik a témát.
/// </summary>
internal static class ToolIcons
{
    public const float Width = 28f;
    public const float Height = 18f;

    private const float Thin = 1.3f;
    private const float MidY = Height / 2f;

    /// <summary>Az ábra a megadott kicsinyítéssel (1 = eszköztár-méret); a vonalvastagság nem változik.</summary>
    public static void Draw(ImDrawListPtr list, CanvasToolKind tool, Vector2 origin, uint color, float scale = 1f)
    {
        var d = new Painter(list, origin, color, scale);
        switch (tool)
        {
            case CanvasToolKind.Select:
                list.AddText(origin + new Vector2(6f, 0f), color, Icons.Pointer);
                break;

            // ---- osztálydiagram ----
            case CanvasToolKind.AddClass:
                d.Rect(5, 1, 23, 17);
                d.Line(5, 6, 23, 6);
                d.Line(5, 11, 23, 11);
                break;
            case CanvasToolKind.AddInterface:
                d.Circle(17, MidY, 5);
                d.Line(3, MidY, 12, MidY);
                break;
            case CanvasToolKind.AddEnumeration:
                d.Rect(5, 1, 23, 17);
                d.Line(5, 6, 23, 6);
                d.Line(8, 9.5f, 18, 9.5f);
                d.Line(8, 13, 18, 13);
                break;
            case CanvasToolKind.AddPackage:
                d.Rect(4, 1, 13, 5);
                d.Rect(4, 5, 24, 17);
                break;
            case CanvasToolKind.Association:
            case CanvasToolKind.UseCaseAssociation:
                d.Line(2, MidY, 26, MidY);
                break;
            case CanvasToolKind.Aggregation:
                d.Line(10, MidY, 26, MidY);
                d.Diamond(2, MidY, 8, 4, false);
                break;
            case CanvasToolKind.Composition:
                d.Line(10, MidY, 26, MidY);
                d.Diamond(2, MidY, 8, 4, true);
                break;
            case CanvasToolKind.Generalization:
            case CanvasToolKind.UseCaseGeneralization:
                d.Line(2, MidY, 17, MidY);
                d.Triangle(17, MidY, 9, 5, false);
                break;
            case CanvasToolKind.Realization:
                d.Dashed(2, MidY, 17, MidY);
                d.Triangle(17, MidY, 9, 5, false);
                break;
            case CanvasToolKind.Dependency:
            case CanvasToolKind.UseCaseInclude:
            case CanvasToolKind.UseCaseExtend: // a nyíl a céltól a forrás felé nem fordul: a címke különbözteti meg
                d.Dashed(2, MidY, 25, MidY);
                d.OpenArrow(26, MidY, 1);
                break;

            // ---- állapotgép ----
            case CanvasToolKind.AddState:
                d.RoundRect(3, 3, 25, 15);
                break;
            case CanvasToolKind.AddCompositeState:
                d.RoundRect(2, 1, 26, 17);
                d.RoundRect(7, 8, 14, 14);
                d.RoundRect(16, 8, 23, 14);
                break;
            case CanvasToolKind.AddSubmachineState:
                d.RoundRect(3, 2, 25, 16);
                d.Rect(15, 10, 19, 13);
                d.Rect(20, 10, 24, 13);
                d.Line(19, 11.5f, 20, 11.5f);
                break;
            case CanvasToolKind.AddInitial:
            case CanvasToolKind.AddActivityInitial:
                d.Circle(14, MidY, 5, true);
                break;
            case CanvasToolKind.AddFinal:
            case CanvasToolKind.AddActivityFinal:
                d.Circle(14, MidY, 7);
                d.Circle(14, MidY, 3.6f, true);
                break;
            case CanvasToolKind.AddChoice:
            case CanvasToolKind.AddDecision:
                d.Diamond(14, MidY, 9, 7, false, centered: true);
                break;
            case CanvasToolKind.AddMerge:
                d.Diamond(14, MidY, 9, 7, false, centered: true);
                d.Line(14, 0, 14, 2);
                d.Line(14, 16, 14, 18);
                break;
            case CanvasToolKind.AddJunction:
                d.Circle(14, MidY, 3.5f, true);
                break;
            case CanvasToolKind.AddFork:
            case CanvasToolKind.AddActivityFork:
                d.Bar(3, 7, 25, 10);
                d.Line(14, 1, 14, 7);
                d.Line(8, 10, 8, 17);
                d.Line(20, 10, 20, 17);
                break;
            case CanvasToolKind.AddJoin:
            case CanvasToolKind.AddActivityJoin:
                d.Bar(3, 8, 25, 11);
                d.Line(8, 1, 8, 8);
                d.Line(20, 1, 20, 8);
                d.Line(14, 11, 14, 17);
                break;
            case CanvasToolKind.AddTerminate:
            case CanvasToolKind.AddFlowFinal:
                if (tool == CanvasToolKind.AddFlowFinal) d.Circle(14, MidY, 7);
                d.Line(9.5f, 4.5f, 18.5f, 13.5f);
                d.Line(18.5f, 4.5f, 9.5f, 13.5f);
                break;
            case CanvasToolKind.AddShallowHistory:
                d.Circle(14, MidY, 7);
                list.AddText(origin + new Vector2(10.5f, 0.5f), color, "H");
                break;
            case CanvasToolKind.AddDeepHistory:
                d.Circle(14, MidY, 7);
                list.AddText(origin + new Vector2(8f, 0.5f), color, "H*");
                break;
            case CanvasToolKind.AddEntryPoint:
                d.Circle(18, MidY, 4);
                d.Line(2, MidY, 14, MidY);
                break;
            case CanvasToolKind.AddExitPoint:
                d.Circle(10, MidY, 4);
                d.Line(7.5f, 6.5f, 12.5f, 11.5f);
                d.Line(12.5f, 6.5f, 7.5f, 11.5f);
                d.Line(14, MidY, 26, MidY);
                break;
            case CanvasToolKind.Transition:
            case CanvasToolKind.ControlFlow:
                d.Line(2, MidY, 24, MidY);
                d.FilledArrow(26, MidY, 1);
                break;

            // ---- aktivitás ----
            case CanvasToolKind.AddAction:
                d.RoundRect(3, 3, 25, 15, 5);
                break;
            case CanvasToolKind.AddCallActivity:
                d.RoundRect(3, 2, 25, 16, 5);
                d.Line(14, 6, 14, 12);
                d.Line(11, 8, 11, 12);
                d.Line(17, 8, 17, 12);
                d.Line(11, 8, 17, 8);
                break;
            case CanvasToolKind.AddObject:
                d.Rect(4, 3, 24, 15);
                break;
            case CanvasToolKind.AddAcceptEvent:
                d.Polygon(3, 3, 25, 3, 25, 15, 3, 15, 8, MidY);
                break;
            case CanvasToolKind.AddSendSignal:
                d.Polygon(3, 3, 20, 3, 26, MidY, 20, 15, 3, 15);
                break;
            case CanvasToolKind.AddAcceptTime:
                d.Polygon(8, 2, 20, 2, 14, MidY);
                d.Polygon(8, 16, 20, 16, 14, MidY);
                break;
            case CanvasToolKind.AddPartition:
                d.Rect(2, 1, 26, 17);
                d.Line(2, 5, 26, 5);
                d.Line(14, 5, 14, 17);
                break;

            // ---- szekvencia ----
            case CanvasToolKind.AddLifeline:
                d.Rect(6, 1, 22, 6);
                d.Dashed(14, 6, 14, 17);
                break;
            case CanvasToolKind.AddActor:
            case CanvasToolKind.AddUseCaseActor:
                d.Circle(14, 3.6f, 2.6f);
                d.Line(14, 6.2f, 14, 12);
                d.Line(9, 8.5f, 19, 8.5f);
                d.Line(14, 12, 10, 17);
                d.Line(14, 12, 18, 17);
                break;
            case CanvasToolKind.MessageSync:
                d.Line(2, MidY, 22, MidY);
                d.FilledArrow(26, MidY, 1);
                break;
            case CanvasToolKind.MessageAsync:
                d.Line(2, MidY, 25, MidY);
                d.OpenArrow(26, MidY, 1);
                break;
            case CanvasToolKind.MessageReply:
                d.Dashed(3, MidY, 26, MidY);
                d.OpenArrow(2, MidY, -1);
                break;
            case CanvasToolKind.MessageCreate:
                d.Dashed(2, MidY, 20, MidY);
                d.OpenArrow(21, MidY, 1);
                d.Rect(21, 4, 27, 14);
                break;
            case CanvasToolKind.MessageDestroy:
                d.Line(2, MidY, 17, MidY);
                d.Line(17, 4, 25, 14);
                d.Line(25, 4, 17, 14);
                break;

            // ---- kombinált fragmens: keret a bal felső operátorfüllel; az operátort a címke mondja meg ----
            case CanvasToolKind.FragmentAlt:
            case CanvasToolKind.FragmentOpt:
            case CanvasToolKind.FragmentLoop:
            case CanvasToolKind.FragmentPar:
                d.Rect(2, 2, 27, 16);
                d.Line(2, 8, 11, 8);
                d.Line(11, 8, 14, 5);
                d.Line(14, 5, 14, 2);
                if (tool is CanvasToolKind.FragmentAlt or CanvasToolKind.FragmentPar) d.Dashed(3, 12, 26, 12);
                break;

            case CanvasToolKind.FragmentOperand:
                d.Rect(2, 2, 27, 16);
                d.Dashed(3, 9, 26, 9);
                d.Line(7, 11, 7, 15);
                d.Line(5, 13, 9, 13);
                break;

            // ---- adatcsomópontok, pinek és további folyamok ----
            case CanvasToolKind.AddDataStore:
            case CanvasToolKind.AddCentralBuffer:
            case CanvasToolKind.AddActivityParameter:
                d.Rect(3, 3, 26, 15);
                d.Line(7, 7, 22, 7);
                if (tool == CanvasToolKind.AddDataStore) d.Line(3, 12, 26, 12);
                if (tool == CanvasToolKind.AddActivityParameter) d.Rect(1, 7, 5, 11);
                break;
            case CanvasToolKind.AddInputPin:
            case CanvasToolKind.AddOutputPin:
            case CanvasToolKind.AddValuePin:
                d.Rect(10, 4, 20, 14);
                if (tool == CanvasToolKind.AddInputPin) { d.Line(1, MidY, 9, MidY); d.OpenArrow(10, MidY, 1); }
                if (tool == CanvasToolKind.AddOutputPin) { d.Line(20, MidY, 27, MidY); d.OpenArrow(28, MidY, 1); }
                if (tool == CanvasToolKind.AddValuePin) d.Line(13, MidY, 17, MidY);
                break;
            case CanvasToolKind.AddExpansionInput:
            case CanvasToolKind.AddExpansionOutput:
                d.Rect(3, 6, 9, 12);
                d.Rect(9, 6, 15, 12);
                d.Rect(15, 6, 21, 12);
                d.Rect(21, 6, 27, 12);
                break;
            case CanvasToolKind.ObjectFlow:
                d.Rect(1, 6, 7, 12);
                d.Line(7, MidY, 25, MidY);
                d.OpenArrow(26, MidY, 1);
                break;
            case CanvasToolKind.ExceptionFlow:
                d.Line(2, 4, 12, 4);
                d.Line(12, 4, 9, 13);
                d.Line(9, 13, 20, MidY);
                d.Rect(21, 6, 27, 12);
                break;

            // ---- megszakítható régió és megszakító él ----
            case CanvasToolKind.AddInterruptibleRegion:
                d.RoundRect(3, 1, 25, 17, 4f);
                d.Dashed(3, 9, 25, 9);
                break;
            case CanvasToolKind.InterruptingFlow:
                d.Line(2, MidY, 10, MidY);
                d.Line(10, MidY, 13, 4);
                d.Line(13, 4, 15, 14);
                d.Line(15, 14, 18, MidY);
                d.Line(18, MidY, 26, MidY);
                d.OpenArrow(26, MidY, 1);
                break;

            // ---- jegyzet és megszorítás ----
            case CanvasToolKind.AddNote:
            case CanvasToolKind.AddConstraint:
                d.Polygon(4, 1, 19, 1, 24, 6, 24, 17, 4, 17);
                d.Line(19, 1, 19, 6);
                d.Line(19, 6, 24, 6);
                if (tool == CanvasToolKind.AddConstraint)
                {
                    d.Line(9, 8, 8, 9.5f);
                    d.Line(8, 9.5f, 9, 11);
                    d.Line(19, 8, 20, 9.5f);
                    d.Line(20, 9.5f, 19, 11);
                }
                else
                {
                    d.Line(8, 9, 20, 9);
                    d.Line(8, 12.5f, 16, 12.5f);
                }
                break;
            case CanvasToolKind.NoteLink:
                d.Dashed(2, MidY, 26, MidY);
                break;

            // ---- használati eset ----
            case CanvasToolKind.AddUseCase:
                d.Ellipse(14, MidY, 11, 7);
                break;
            case CanvasToolKind.AddSubject:
                d.Rect(3, 1, 25, 17);
                d.Line(3, 5, 25, 5);
                d.Ellipse(14, 11.5f, 7, 4);
                break;
        }
    }

    /// <summary>Az eszköz gombján a rajz mellett a címke is megjelenik: ennyi szóköz foglal helyet a rajznak.</summary>
    public static string LabelPadding(float spaceWidth, float scale = 1f) =>
        new(' ', (int)MathF.Ceiling((Width * scale + 6f) / Math.Max(1f, spaceWidth)));

    /// <summary>A modellböngészőben az elem típusát jelző ábra eszközneve; null, ha az elemnek nincs ábrája (tulajdonság, művelet, régió, ...).</summary>
    public static CanvasToolKind? ForElement(UmlElement element) => element switch
    {
        UmlClass => CanvasToolKind.AddClass,
        UmlInterface => CanvasToolKind.AddInterface,
        UmlEnumeration => CanvasToolKind.AddEnumeration,
        UmlPackage => CanvasToolKind.AddPackage,
        UmlAssociation a => a.Aggregation switch
        {
            AggregationKind.Shared => CanvasToolKind.Aggregation,
            AggregationKind.Composite => CanvasToolKind.Composition,
            _ => CanvasToolKind.Association,
        },
        UmlGeneralization => CanvasToolKind.Generalization,
        UmlRealization => CanvasToolKind.Realization,
        UmlDependency => CanvasToolKind.Dependency,
        UmlNote { IsConstraint: true } => CanvasToolKind.AddConstraint,
        UmlNote => CanvasToolKind.AddNote,
        UmlNoteLink => CanvasToolKind.NoteLink,
        UmlStateMachine => CanvasToolKind.AddCompositeState,
        UmlSubmachineState => CanvasToolKind.AddSubmachineState,
        UmlState => CanvasToolKind.AddState,
        UmlFinalState => CanvasToolKind.AddFinal,
        UmlPseudostate p => p.Kind switch
        {
            PseudostateKind.Initial => CanvasToolKind.AddInitial,
            PseudostateKind.Choice => CanvasToolKind.AddChoice,
            PseudostateKind.Junction => CanvasToolKind.AddJunction,
            PseudostateKind.Fork => CanvasToolKind.AddFork,
            PseudostateKind.Join => CanvasToolKind.AddJoin,
            PseudostateKind.Terminate => CanvasToolKind.AddTerminate,
            PseudostateKind.ShallowHistory => CanvasToolKind.AddShallowHistory,
            PseudostateKind.DeepHistory => CanvasToolKind.AddDeepHistory,
            PseudostateKind.EntryPoint => CanvasToolKind.AddEntryPoint,
            _ => CanvasToolKind.AddExitPoint,
        },
        UmlTransition => CanvasToolKind.Transition,
        UmlActivity => CanvasToolKind.AddAction,
        UmlActivityNode n => n.Kind switch
        {
            ActivityNodeKind.Action => CanvasToolKind.AddAction,
            ActivityNodeKind.CallActivity => CanvasToolKind.AddCallActivity,
            ActivityNodeKind.Initial => CanvasToolKind.AddActivityInitial,
            ActivityNodeKind.ActivityFinal => CanvasToolKind.AddActivityFinal,
            ActivityNodeKind.FlowFinal => CanvasToolKind.AddFlowFinal,
            ActivityNodeKind.Decision => CanvasToolKind.AddDecision,
            ActivityNodeKind.Merge => CanvasToolKind.AddMerge,
            ActivityNodeKind.Fork => CanvasToolKind.AddActivityFork,
            ActivityNodeKind.Join => CanvasToolKind.AddActivityJoin,
            ActivityNodeKind.Object => CanvasToolKind.AddObject,
            ActivityNodeKind.AcceptEvent => CanvasToolKind.AddAcceptEvent,
            ActivityNodeKind.SendSignal => CanvasToolKind.AddSendSignal,
            ActivityNodeKind.DataStore => CanvasToolKind.AddDataStore,
            ActivityNodeKind.CentralBuffer => CanvasToolKind.AddCentralBuffer,
            ActivityNodeKind.ActivityParameter => CanvasToolKind.AddActivityParameter,
            ActivityNodeKind.InputPin => CanvasToolKind.AddInputPin,
            ActivityNodeKind.OutputPin => CanvasToolKind.AddOutputPin,
            ActivityNodeKind.ValuePin => CanvasToolKind.AddValuePin,
            ActivityNodeKind.ExpansionInput => CanvasToolKind.AddExpansionInput,
            ActivityNodeKind.ExpansionOutput => CanvasToolKind.AddExpansionOutput,
            _ => CanvasToolKind.AddAcceptTime,
        },
        UmlPartition => CanvasToolKind.AddPartition,
        UmlActivityEdge { IsInterrupting: true } => CanvasToolKind.InterruptingFlow,
        UmlActivityEdge { IsExceptionHandler: true } => CanvasToolKind.ExceptionFlow,
        UmlActivityEdge { IsObjectFlow: true } => CanvasToolKind.ObjectFlow,
        UmlActivityEdge => CanvasToolKind.ControlFlow,
        UmlInterruptibleRegion => CanvasToolKind.AddInterruptibleRegion,
        UmlInteraction => CanvasToolKind.AddLifeline,
        UmlLifeline => CanvasToolKind.AddLifeline,
        UmlMessage m => m.Kind switch
        {
            MessageKind.Async => CanvasToolKind.MessageAsync,
            MessageKind.Reply => CanvasToolKind.MessageReply,
            MessageKind.Create => CanvasToolKind.MessageCreate,
            MessageKind.Destroy => CanvasToolKind.MessageDestroy,
            _ => CanvasToolKind.MessageSync,
        },
        UmlActor => CanvasToolKind.AddUseCaseActor,
        UmlUseCase => CanvasToolKind.AddUseCase,
        UmlSubject => CanvasToolKind.AddSubject,
        UmlInclude => CanvasToolKind.UseCaseInclude,
        UmlExtend => CanvasToolKind.UseCaseExtend,
        _ => null,
    };

    /// <summary>A diagram fajtáját jelző ábra eszközneve.</summary>
    public static CanvasToolKind ForDiagram(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => CanvasToolKind.AddState,
        DiagramKind.Activity => CanvasToolKind.AddAction,
        DiagramKind.Sequence => CanvasToolKind.AddLifeline,
        DiagramKind.UseCase => CanvasToolKind.AddUseCase,
        _ => CanvasToolKind.AddClass,
    };

    /// <summary>Kis rajzoló segéd: a koordináták az ikonmező bal felső sarkához viszonyítottak.</summary>
    private readonly struct Painter
    {
        private readonly ImDrawListPtr _list;
        private readonly Vector2 _origin;
        private readonly uint _color;
        private readonly float _scale;

        public Painter(ImDrawListPtr list, Vector2 origin, uint color, float scale)
        {
            _list = list;
            _origin = origin;
            _color = color;
            _scale = scale;
        }

        private Vector2 P(float x, float y) => _origin + new Vector2(x, y) * _scale;

        public void Line(float x1, float y1, float x2, float y2) => _list.AddLine(P(x1, y1), P(x2, y2), _color, Thin);

        public void Rect(float x1, float y1, float x2, float y2) => _list.AddRect(P(x1, y1), P(x2, y2), _color, 0f, ImDrawFlags.None, Thin);

        public void RoundRect(float x1, float y1, float x2, float y2, float rounding = 4f) =>
            _list.AddRect(P(x1, y1), P(x2, y2), _color, rounding * _scale, ImDrawFlags.None, Thin);

        public void Bar(float x1, float y1, float x2, float y2) => _list.AddRectFilled(P(x1, y1), P(x2, y2), _color, 1f);

        public void Circle(float cx, float cy, float r, bool filled = false)
        {
            if (filled) _list.AddCircleFilled(P(cx, cy), r * _scale, _color, 24);
            else _list.AddCircle(P(cx, cy), r * _scale, _color, 24, Thin);
        }

        public void Ellipse(float cx, float cy, float rx, float ry)
        {
            const int segments = 28;
            var previous = P(cx + rx, cy);
            for (var i = 1; i <= segments; i++)
            {
                var angle = i * MathF.Tau / segments;
                var next = P(cx + rx * MathF.Cos(angle), cy + ry * MathF.Sin(angle));
                _list.AddLine(previous, next, _color, Thin);
                previous = next;
            }
        }

        public void Dashed(float x1, float y1, float x2, float y2)
        {
            var from = new Vector2(x1, y1);
            var to = new Vector2(x2, y2);
            var length = Vector2.Distance(from, to);
            var step = Vector2.Normalize(to - from);
            for (var at = 0f; at < length; at += 5f)
                _list.AddLine(P(from.X + step.X * at, from.Y + step.Y * at),
                    P(from.X + step.X * MathF.Min(at + 3f, length), from.Y + step.Y * MathF.Min(at + 3f, length)), _color, Thin);
        }

        /// <summary>Rombusz: <paramref name="x"/> a bal csúcs (vagy a közép, ha <paramref name="centered"/>), <paramref name="w"/> a szélesség.</summary>
        public void Diamond(float x, float y, float w, float halfHeight, bool filled, bool centered = false)
        {
            var left = centered ? x - w : x;
            var right = centered ? x + w : x + w;
            var mid = centered ? x : x + w / 2f;
            var a = P(left, y);
            var b = P(mid, y - halfHeight);
            var c = P(right, y);
            var e = P(mid, y + halfHeight);
            if (filled) _list.AddQuadFilled(a, b, c, e, _color);
            else _list.AddQuad(a, b, c, e, _color, Thin);
        }

        /// <summary>Nyílhegy-háromszög: a hegye (tipX, y), balra nyúlik <paramref name="length"/> hosszan.</summary>
        public void Triangle(float tipX, float y, float length, float halfHeight, bool filled)
        {
            var tip = P(tipX, y);
            var b = P(tipX - length, y - halfHeight);
            var c = P(tipX - length, y + halfHeight);
            if (filled) _list.AddTriangleFilled(tip, b, c, _color);
            else _list.AddTriangle(tip, b, c, _color, Thin);
        }

        public void FilledArrow(float tipX, float y, int direction)
        {
            _list.AddTriangleFilled(P(tipX, y), P(tipX - 7 * direction, y - 3.5f), P(tipX - 7 * direction, y + 3.5f), _color);
        }

        public void OpenArrow(float tipX, float y, int direction)
        {
            _list.AddLine(P(tipX, y), P(tipX - 6 * direction, y - 3.5f), _color, Thin);
            _list.AddLine(P(tipX, y), P(tipX - 6 * direction, y + 3.5f), _color, Thin);
        }

        /// <summary>Zárt sokszög a megadott (x, y) csúcspárokból (3, 4 vagy 5 csúcs).</summary>
        public void Polygon(params float[] xy)
        {
            var count = xy.Length / 2;
            for (var i = 0; i < count; i++)
            {
                var j = (i + 1) % count;
                _list.AddLine(P(xy[2 * i], xy[2 * i + 1]), P(xy[2 * j], xy[2 * j + 1]), _color, Thin);
            }
        }
    }
}
