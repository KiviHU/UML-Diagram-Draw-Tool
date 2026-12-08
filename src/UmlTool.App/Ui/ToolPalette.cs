using System.Numerics;
using Hexa.NET.ImGui;
using UmlTool.App.Localization;
using UmlTool.Core.Model;
using UmlTool.Rendering;

namespace UmlTool.App.Ui;

/// <summary>
/// Az eszközpaletta: a modellböngészővel egy dokkolóhelyen álló fül. Legfelül a mindig elérhető Kijelölés eszköz áll, alatta
/// az aktív diagram típusához tartozó eszközök függőlegesen, lenyitható csoportokban (elemek, kapcsolatok, jegyzetek), így
/// például az osztály és az asszociáció külön szakaszba kerül. Az eszközök listája diagramtípusonként más.
/// </summary>
public sealed class ToolPalette
{
    private const float ButtonHeight = 26f;

    private readonly AppState _state;

    public ToolPalette(AppState state) => _state = state;

    private static readonly CanvasToolKind[] ElementTools =
    {
        CanvasToolKind.AddClass, CanvasToolKind.AddInterface,
        CanvasToolKind.AddEnumeration, CanvasToolKind.AddPackage,
    };

    private static readonly CanvasToolKind[] RelationshipTools =
    {
        CanvasToolKind.Association, CanvasToolKind.Aggregation, CanvasToolKind.Composition,
        CanvasToolKind.Generalization, CanvasToolKind.Realization, CanvasToolKind.Dependency,
    };

    private static readonly CanvasToolKind[] StateElementTools =
    {
        CanvasToolKind.AddState, CanvasToolKind.AddCompositeState, CanvasToolKind.AddSubmachineState,
        CanvasToolKind.AddInitial, CanvasToolKind.AddFinal, CanvasToolKind.AddChoice, CanvasToolKind.AddJunction,
        CanvasToolKind.AddFork, CanvasToolKind.AddJoin, CanvasToolKind.AddTerminate,
        CanvasToolKind.AddShallowHistory, CanvasToolKind.AddDeepHistory, CanvasToolKind.AddEntryPoint, CanvasToolKind.AddExitPoint,
    };

    private static readonly CanvasToolKind[] StateRelationshipTools = { CanvasToolKind.Transition };

    private static readonly CanvasToolKind[] ActivityElementTools =
    {
        CanvasToolKind.AddAction, CanvasToolKind.AddCallActivity,
        CanvasToolKind.AddActivityInitial, CanvasToolKind.AddActivityFinal, CanvasToolKind.AddFlowFinal,
        CanvasToolKind.AddDecision, CanvasToolKind.AddMerge, CanvasToolKind.AddActivityFork, CanvasToolKind.AddActivityJoin,
        CanvasToolKind.AddAcceptEvent, CanvasToolKind.AddSendSignal, CanvasToolKind.AddAcceptTime,
        CanvasToolKind.AddPartition, CanvasToolKind.AddInterruptibleRegion,
    };

    private static readonly CanvasToolKind[] ActivityRelationshipTools =
    {
        CanvasToolKind.ControlFlow, CanvasToolKind.ObjectFlow, CanvasToolKind.InterruptingFlow, CanvasToolKind.ExceptionFlow,
    };

    private static readonly CanvasToolKind[] ActivityDataTools =
    {
        CanvasToolKind.AddObject, CanvasToolKind.AddDataStore, CanvasToolKind.AddCentralBuffer, CanvasToolKind.AddActivityParameter,
        CanvasToolKind.AddInputPin, CanvasToolKind.AddOutputPin, CanvasToolKind.AddValuePin,
        CanvasToolKind.AddExpansionInput, CanvasToolKind.AddExpansionOutput,
    };

    private static readonly CanvasToolKind[] UseCaseElementTools =
    {
        CanvasToolKind.AddUseCaseActor, CanvasToolKind.AddUseCase, CanvasToolKind.AddSubject,
    };

    private static readonly CanvasToolKind[] UseCaseConnectionTools =
    {
        CanvasToolKind.UseCaseAssociation, CanvasToolKind.UseCaseGeneralization,
        CanvasToolKind.UseCaseInclude, CanvasToolKind.UseCaseExtend,
    };

    private static readonly CanvasToolKind[] SequenceElementTools =
    {
        CanvasToolKind.AddLifeline, CanvasToolKind.AddActor,
    };

    private static readonly CanvasToolKind[] SequenceMessageTools =
    {
        CanvasToolKind.MessageSync, CanvasToolKind.MessageAsync, CanvasToolKind.MessageReply,
        CanvasToolKind.MessageCreate, CanvasToolKind.MessageDestroy,
    };

    private static readonly CanvasToolKind[] FragmentTools =
    {
        CanvasToolKind.FragmentAlt, CanvasToolKind.FragmentOpt, CanvasToolKind.FragmentLoop, CanvasToolKind.FragmentPar,
        CanvasToolKind.FragmentOperand,
    };

    private static readonly CanvasToolKind[] NoteTools =
    {
        CanvasToolKind.AddNote, CanvasToolKind.AddConstraint, CanvasToolKind.NoteLink,
    };

    /// <summary>A diagramtípus elemeinek eszközei (a Kijelölés és a jegyzetek nélkül): a vászon jobb gombos menüje is ezeket kínálja.</summary>
    public static CanvasToolKind[] ElementToolsOf(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => StateElementTools,
        DiagramKind.Activity => ActivityElementTools.Concat(ActivityDataTools).ToArray(),
        DiagramKind.Sequence => SequenceElementTools,
        DiagramKind.UseCase => UseCaseElementTools,
        _ => ElementTools,
    };

    private static CanvasToolKind[] RelationshipToolsOf(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => StateRelationshipTools,
        DiagramKind.Activity => ActivityRelationshipTools,
        DiagramKind.Sequence => SequenceMessageTools,
        DiagramKind.UseCase => UseCaseConnectionTools,
        _ => RelationshipTools,
    };

    private static string RelationshipGroupKey(DiagramKind kind) => kind switch
    {
        DiagramKind.Sequence => "tools.group.messages",
        DiagramKind.Activity => "tools.group.flows",
        _ => "tools.group.relationships",
    };

    /// <param name="defaultDockId">
    /// A modellböngésző dokkolóhelye: ha a lapnak még nincs mentett helye (régi elrendezésű imgui.ini-vel indulva), ide, a
    /// modellböngésző mellé kerül fülként, nem lebegő ablakként.
    /// </param>
    public void Draw(uint defaultDockId)
    {
        if (defaultDockId != 0) ImGui.SetNextWindowDockID(defaultDockId, ImGuiCond.FirstUseEver);
        ImGui.Begin(Loc.Id("panel.tools", "panel_tools"));

        var kind = _state.ActiveDiagram?.Kind ?? DiagramKind.Class;

        // A Kijelölés a lap tetején áll, a csoportokon kívül: bármikor elérhető, akárhány csoport van lenyitva.
        ToolButton(CanvasToolKind.Select);
        ImGui.Separator();

        // Az aktivitásdiagramon az adatcsomópontok külön csoportban állnak (a jobb gombos menü mindet együtt kínálja).
        Group("tools.group.elements", "tools_elements", kind == DiagramKind.Activity ? ActivityElementTools : ElementToolsOf(kind));
        if (kind == DiagramKind.Activity) Group("tools.group.data", "tools_data", ActivityDataTools);
        Group(RelationshipGroupKey(kind), "tools_relationships", RelationshipToolsOf(kind));
        if (kind == DiagramKind.Sequence) Group("tools.group.fragments", "tools_fragments", FragmentTools);
        Group("tools.group.notes", "tools_notes", NoteTools);

        ImGui.End();
    }

    private void Group(string labelKey, string id, CanvasToolKind[] tools)
    {
        if (!ImGui.CollapsingHeader(Loc.Id(labelKey, id), ImGuiTreeNodeFlags.DefaultOpen)) return;
        foreach (var tool in tools) ToolButton(tool);
        ImGui.Spacing();
    }

    private void ToolButton(CanvasToolKind tool)
    {
        var active = _state.ActiveTool == tool;
        if (active) ImGui.PushStyleColor(ImGuiCol.Button, Pack(NotationStyle.Accent with { A = 150 }));
        ImGui.PushStyleVar(ImGuiStyleVar.ButtonTextAlign, new Vector2(0f, 0.5f));

        if (ImGui.Button(ToolLabel(tool) + "###tool_" + tool, new Vector2(ImGui.GetContentRegionAvail().X, ButtonHeight))) _state.ActiveTool = tool;

        ImGui.PopStyleVar();

        // A gomb bal szélén a jelölés kis ábrája; a címke előtti szóközök hagynak neki helyet.
        var min = ImGui.GetItemRectMin();
        var height = ImGui.GetItemRectSize().Y;
        ToolIcons.Draw(ImGui.GetWindowDrawList(), tool,
            new Vector2(min.X + ImGui.GetStyle().FramePadding.X, min.Y + (height - ToolIcons.Height) / 2f), ImGui.GetColorU32(ImGuiCol.Text));

        if (active) ImGui.PopStyleColor();
    }

    /// <summary>A gomb felirata: az ábra helyét kitöltő szóközök után az eszköz neve.</summary>
    private static string ToolLabel(CanvasToolKind tool) =>
        ToolIcons.LabelPadding(ImGui.CalcTextSize(" ").X) + Loc.T("tool." + tool.ToString().ToLowerInvariant());

    private static uint Pack(Color c) => ((uint)c.A << 24) | ((uint)c.B << 16) | ((uint)c.G << 8) | c.R;
}
