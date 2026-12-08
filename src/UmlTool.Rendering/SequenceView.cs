using System.Numerics;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;

namespace UmlTool.Rendering;

/// <summary>
/// A szekvenciadiagram levezetett geometriája: a függőleges koordináták az idővonal soraiból (sor × sormagasság), a vízszintesek
/// az életvonal-csomópontok helyéből adódnak. A modell nem tárol y értéket, ezért minden rajzolás, találatvizsgálat és
/// beszúrás ugyanebből a nézetből számol. Az eredményt a legutóbbi (diagram, modell, tartalom) hármasra szálanként gyorsítótárazza.
/// </summary>
public sealed class SequenceView
{
    public const float RowGap = 40f;
    public const float BarHalf = 5f;
    public const float SelfLoopWidth = 36f;
    public const float FrameTopInset = 4f;
    public const float FrameBottomInset = 8f;

    [ThreadStatic] private static SequenceView? _cache;

    private readonly Dictionary<ElementId, DiagramNode> _lifelines = new();
    private readonly Dictionary<ElementId, int> _createRow = new();
    private readonly Dictionary<ElementId, int> _destroyRow = new();
    private readonly List<(Activation Activation, int StartRow, int EndRow, int Index)> _activations = new();
    private readonly int _fingerprint;

    private SequenceView(Diagram diagram, UmlModel model, int fingerprint)
    {
        Diagram = diagram;
        Model = model;
        _fingerprint = fingerprint;
        Interaction = Sequences.Of(model, diagram);

        foreach (var node in diagram.Nodes)
            if (model.Find(node.ElementId) is UmlLifeline) _lifelines[node.ElementId] = node;

        var edgeIds = diagram.Edges.Select(e => e.ElementId).ToHashSet();
        bool Visible(UmlMessage m) => edgeIds.Contains(m.Id) && _lifelines.ContainsKey(m.Source) && _lifelines.ContainsKey(m.Target);
        Timeline = SequenceTimeline.Build(model, Interaction?.Id ?? diagram.Id, Visible);

        foreach (var row in Timeline.Rows.Where(r => r.Message is not null))
        {
            var message = row.Message!;
            if (message.Kind == MessageKind.Create) _createRow.TryAdd(message.Target, row.Index);
            if (message.Kind == MessageKind.Destroy) _destroyRow.TryAdd(message.Target, row.Index);
        }

        // A fejlécek alatti test teteje: a legalacsonyabb (nem később létrehozott) fej alja, legalább az alapfej magassága.
        var headerBottom = SequenceGeometry.LifelineTop + SequenceGeometry.LifelineSize.Y;
        foreach (var node in _lifelines.Values.Where(n => !_createRow.ContainsKey(n.ElementId)))
            headerBottom = Math.Max(headerBottom, SequenceGeometry.LifelineTop + node.Size.Y);
        BodyTop = headerBottom + 24f;

        if (Interaction is not null)
        {
            var rowOf = Timeline.Rows.Where(r => r.Message is not null).ToDictionary(r => r.Message!.Id, r => r.Index);
            var perLifeline = new Dictionary<ElementId, List<(int Start, int End)>>();
            foreach (var activation in Sequences.Activations(model, Interaction.Id))
            {
                if (!rowOf.TryGetValue(activation.StartMessage, out var start)) continue;
                var end = activation.EndMessage is not null
                    ? Timeline.Rows.Where(r => r.Message is { } m && m.Order <= activation.End).Select(r => r.Index).DefaultIfEmpty(start).Max()
                    : Math.Max(start, Timeline.Count - 1);
                if (!perLifeline.TryGetValue(activation.Lifeline, out var list)) perLifeline[activation.Lifeline] = list = new List<(int, int)>();
                // A beágyazott (átfedő) sávok lépcsőzve állnak: az index az őket megelőző, még nyitott sávok száma.
                var index = list.Count(other => other.End >= start);
                list.Add((start, end));
                _activations.Add((activation, start, end, index));
            }
        }
    }

    public Diagram Diagram { get; }
    public UmlModel Model { get; }
    public UmlInteraction? Interaction { get; }
    public SequenceTimeline Timeline { get; }

    /// <summary>A fejlécek alatti test felső széle: innen indul a sorok számozása.</summary>
    public float BodyTop { get; }

    public float BodyBottom => BodyTop + Math.Max(Timeline.Count, 2) * RowGap + RowGap;

    /// <summary>A diagramhoz tartozó nézet. Ugyanarra a tartalomra a korábbi példányt adja vissza.</summary>
    public static SequenceView Of(Diagram diagram, UmlModel model)
    {
        var fingerprint = Fingerprint(diagram, model);
        if (_cache is { } cached && ReferenceEquals(cached.Diagram, diagram) && ReferenceEquals(cached.Model, model)
            && cached._fingerprint == fingerprint)
            return cached;
        return _cache = new SequenceView(diagram, model, fingerprint);
    }

    private static int Fingerprint(Diagram diagram, UmlModel model)
    {
        var hash = new HashCode();
        foreach (var node in diagram.Nodes) { hash.Add(node.ElementId); hash.Add(node.Position); hash.Add(node.Size); }
        foreach (var edge in diagram.Edges) { hash.Add(edge.ElementId); hash.Add(edge.SourceNodeId); hash.Add(edge.TargetNodeId); }
        foreach (var element in model.Elements)
        {
            switch (element)
            {
                case UmlMessage m: hash.Add(m.Id); hash.Add(m.Order); hash.Add(m.OwnerId); hash.Add(m.Kind); hash.Add(m.Source); hash.Add(m.Target); hash.Add(m.BarOffset); hash.Add(m.ReplyPinned); break;
                case UmlOperand o: hash.Add(o.Id); hash.Add(o.OwnerId); hash.Add(o.Position); break;
                case UmlCombinedFragment f: hash.Add(f.Id); hash.Add(f.OwnerId); hash.Add(f.Operator); break;
                case UmlLifeline l: hash.Add(l.Id); hash.Add(l.IsActor); break;
            }
        }
        return hash.ToHashCode();
    }

    // ---- függőleges ----

    public float RowTop(int row) => BodyTop + row * RowGap;
    public float RowCenter(int row) => RowTop(row) + RowGap / 2f;

    /// <summary>A sor, amelybe a megadott y esik (a tartományon kívül a legközelebbi, a sorok után a Count).</summary>
    public int RowAtY(float y) => Math.Clamp((int)MathF.Floor((y - BodyTop) / RowGap), 0, Timeline.Count);

    /// <summary>
    /// Azok az üzenetek, amelyek sora a két magasság közé esik; egy sima kattintás (a két érték egyezik) a kattintott sor
    /// üzenetét adja.
    /// </summary>
    public IReadOnlyList<ElementId> MessagesBetween(float y1, float y2)
    {
        var top = Math.Min(y1, y2) - RowGap / 2f;
        var bottom = Math.Max(y1, y2) + RowGap / 2f;
        return Timeline.Rows.Where(r => r.Message is not null && RowCenter(r.Index) >= top && RowCenter(r.Index) < bottom)
            .Select(r => r.Message!.Id).ToList();
    }

    /// <summary>A tároló azon üzenetei és fragmensei, amelyek teteje a megadott magasság alatt van.</summary>
    public IReadOnlyList<UmlElement> ChildrenBelow(ElementId container, float y) =>
        Sequences.ChildrenOf(Model, container)
            .Where(child => child is UmlMessage
                ? Timeline.RowOf(child.Id) is var row && row >= 0 && RowCenter(row) > y
                : Timeline.FrameOf(child.Id) is { } frame && RowTop(frame.FirstRow) > y)
            .ToList();

    /// <summary>
    /// A keret, amelyet a pontnál meg lehet fogni: a bal felső operátorfül vagy a keret széle (a legbelső nyer); null, ha a
    /// pont egyiken sincs.
    /// </summary>
    public FrameSpan? FrameGripAt(Vector2 point)
    {
        const float edge = 6f;
        foreach (var frame in Timeline.Frames.OrderByDescending(f => f.Depth))
        {
            var (min, max) = FrameRect(frame);
            if (point.X < min.X - edge || point.X > max.X + edge || point.Y < min.Y - edge || point.Y > max.Y + edge) continue;
            var tab = point.X <= min.X + 50f && point.Y <= min.Y + 22f;
            var border = point.X <= min.X + edge || point.X >= max.X - edge || point.Y <= min.Y + edge || point.Y >= max.Y - edge;
            if (tab || border) return frame;
        }
        return null;
    }

    // ---- vízszintes ----

    public bool HasLifeline(ElementId lifeline) => _lifelines.ContainsKey(lifeline);

    public float LifelineX(ElementId lifeline) =>
        _lifelines.TryGetValue(lifeline, out var node) ? node.Position.X + node.Size.X / 2f : 0f;

    // ---- életvonal ----

    public bool IsCreated(ElementId lifeline) => _createRow.ContainsKey(lifeline);

    /// <summary>
    /// Az életvonal feje: a függőleges helyét az életvonal élettartama adja (a létrehozott életvonal feje a létrehozás
    /// magasságában áll), a csomópont Y értéke nem számít.
    /// </summary>
    public (Vector2 Min, Vector2 Max) HeaderRect(DiagramNode node)
    {
        var top = _createRow.TryGetValue(node.ElementId, out var row)
            ? RowCenter(row) - node.Size.Y / 2f
            : SequenceGeometry.LifelineTop;
        var left = node.Position.X;
        return (new Vector2(left, top), new Vector2(left + node.Size.X, top + node.Size.Y));
    }

    /// <summary>Az életvonal szaggatott vonalának kezdete és vége (y); a megszüntetés sorában véget ér.</summary>
    public (float Top, float Bottom) LineExtent(DiagramNode node)
    {
        var top = HeaderRect(node).Max.Y;
        var bottom = _destroyRow.TryGetValue(node.ElementId, out var row) ? RowCenter(row) : BodyBottom;
        return (top, bottom);
    }

    public int? DestroyRow(ElementId lifeline) => _destroyRow.TryGetValue(lifeline, out var row) ? row : null;

    /// <summary>A futási specifikációk sávjai: életvonal, felső és alsó y, és a lépcsőzés indexe.</summary>
    public IEnumerable<(ElementId Lifeline, float Top, float Bottom, int Index)> ActivationBars() =>
        _activations.Select(a => (a.Activation.Lifeline, RowCenter(a.StartRow), BarBottom(a.Activation, a.StartRow, a.EndRow), a.Index));

    private float BarBottom(Activation activation, int startRow, int endRow)
    {
        var offset = Model.Find(activation.StartMessage) is UmlMessage m ? m.BarOffset : 0f;
        var bottom = RowCenter(endRow) + offset;
        return offset == 0f ? bottom : Math.Clamp(bottom, RowCenter(startRow) + 10f, Math.Max(RowCenter(startRow) + 10f, BodyBottom));
    }

    /// <summary>
    /// Az üzenethez (hívás vagy a sáv alján álló válasz) tartozó sáv: a nyitó hívás, a sáv teteje, alja, magától adódó alja, és
    /// a sávot záró sorban álló válasz (null, ha nincs válasz). Null, ha az üzenethez nincs sáv.
    /// </summary>
    public (ElementId Call, float Top, float Bottom, float NaturalBottom, ElementId? Reply)? BarOf(ElementId message)
    {
        foreach (var a in _activations)
        {
            var reply = a.Activation.EndMessage is null
                ? null
                : Timeline.Rows.Where(r => r.Index == a.EndRow).Select(r => r.Message?.Id).FirstOrDefault();
            if (a.Activation.StartMessage != message && reply != message) continue;
            return (a.Activation.StartMessage, RowCenter(a.StartRow), BarBottom(a.Activation, a.StartRow, a.EndRow),
                RowCenter(a.EndRow), reply);
        }
        return null;
    }

    /// <summary>A rögzített válasz sávja: ha az üzenet egy rögzítést kérő hívás sávalji válasza.</summary>
    public (ElementId Call, float Top, float Bottom, float NaturalBottom, ElementId? Reply)? PinnedBarOf(ElementId reply) =>
        BarOf(reply) is { } bar && bar.Reply == reply && Model.Find(bar.Call) is UmlMessage { ReplyPinned: true } ? bar : null;

    /// <summary>
    /// A sáv, amelynek az alja a pontnál megfogható: a sávot nyitó üzenet, a sáv teteje és a magától adódó alja.
    /// </summary>
    public (ElementId Call, float Top, float Bottom, float NaturalBottom)? BarGripAt(Vector2 point)
    {
        foreach (var a in _activations.OrderByDescending(a => a.Index))
        {
            var left = LifelineX(a.Activation.Lifeline) - BarHalf + a.Index * BarHalf;
            var bottom = BarBottom(a.Activation, a.StartRow, a.EndRow);
            if (point.X >= left - 3f && point.X <= left + 2 * BarHalf + 3f && MathF.Abs(point.Y - bottom) <= 7f)
                return (a.Activation.StartMessage, RowCenter(a.StartRow), bottom, RowCenter(a.EndRow));
        }
        return null;
    }

    /// <summary>Az üzenet által nyitott vagy zárt futási specifikáció(k) téglalapja (a kijelölt üzenet kiemeléséhez).</summary>
    public IEnumerable<(Vector2 Min, Vector2 Max)> BarRectsOfMessage(ElementId message)
    {
        foreach (var a in _activations.Where(a => a.Activation.StartMessage == message || a.Activation.EndMessage == message))
        {
            var left = LifelineX(a.Activation.Lifeline) - BarHalf + a.Index * BarHalf;
            yield return (new Vector2(left, RowCenter(a.StartRow)),
                new Vector2(left + 2 * BarHalf, BarBottom(a.Activation, a.StartRow, a.EndRow)));
        }
    }

    /// <summary>Az életvonalon a sorban nyitott sávok száma (a sáv a hívás és a válasz soráig tart).</summary>
    private int ActivationsAt(ElementId lifeline, int row, float y) =>
        _activations.Count(a => a.Activation.Lifeline == lifeline && a.StartRow <= row
            && BarBottom(a.Activation, a.StartRow, a.EndRow) >= y);

    // ---- üzenetek ----

    /// <summary>
    /// Az üzenet vonala világkoordinátában: két pont (vízszintes vonal), önmagára mutatónál négy (jobbra kitérő hurok).
    /// A vég a sáv szélén áll, ha a sorban nyitott futási specifikáció van; a létrehozás a létrehozott fej szélén ér véget.
    /// Null, ha az üzenet nincs az idővonalon.
    /// </summary>
    public List<Vector2>? MessageRoute(UmlMessage message)
    {
        var row = Timeline.RowOf(message.Id);
        if (row < 0 || !_lifelines.TryGetValue(message.Source, out var source) || !_lifelines.TryGetValue(message.Target, out var target))
            return null;

        // A rögzített válasz a sáv aljával együtt mozog.
        var y = PinnedBarOf(message.Id)?.Bottom ?? RowCenter(row);
        var sourceX = LifelineX(message.Source);
        var targetX = LifelineX(message.Target);

        if (message.Source == message.Target)
        {
            var offset = BarExtent(message.Source, row, y, toRight: true);
            return new List<Vector2>
            {
                new(sourceX + offset, y - 8f), new(sourceX + offset + SelfLoopWidth, y - 8f),
                new(sourceX + offset + SelfLoopWidth, y + 8f), new(sourceX + offset, y + 8f),
            };
        }

        var toRight = targetX > sourceX;
        var start = sourceX + (toRight ? BarExtent(message.Source, row, y, true) : -BarExtent(message.Source, row, y, false));
        var end = message.Kind == MessageKind.Create
            ? targetX + (toRight ? -target.Size.X / 2f : target.Size.X / 2f)
            : targetX + (toRight ? -BarExtent(message.Target, row, y, false) : BarExtent(message.Target, row, y, true));

        return new List<Vector2> { new(start, y), new(end, y) };
    }

    /// <summary>Az életvonal közepétől a sáv széléig mért távolság a megadott oldalon; 0, ha a sorban nincs sáv.</summary>
    private float BarExtent(ElementId lifeline, int row, float y, bool toRight)
    {
        var open = ActivationsAt(lifeline, row, y);
        if (open == 0) return 0f;
        return toRight ? BarHalf + (open - 1) * BarHalf : BarHalf;
    }

    // ---- keretek ----

    /// <summary>A kombinált fragmens kerete világkoordinátában: a tartalmának életvonalaira és a sorainak tartományára illeszkedik.</summary>
    public (Vector2 Min, Vector2 Max) FrameRect(FrameSpan frame)
    {
        var xs = new List<float>();
        var selfLoop = false;
        foreach (var message in Sequences.MessagesWithin(Model, frame.Fragment))
        {
            if (Timeline.RowOf(message.Id) < 0) continue;
            xs.Add(LifelineX(message.Source));
            xs.Add(LifelineX(message.Target));
            if (message.Source == message.Target) selfLoop = true;
        }
        if (xs.Count == 0) xs.AddRange(_lifelines.Keys.Select(LifelineX));
        if (xs.Count == 0) xs.Add(0f);

        // A külső keretek szélesebbek a bennük állóknál.
        var innerDepth = Timeline.Frames.Where(f => f.FirstRow >= frame.FirstRow && f.LastRow <= frame.LastRow).Select(f => f.Depth).DefaultIfEmpty(frame.Depth).Max();
        var pad = 28f + 10f * (innerDepth - frame.Depth);
        var left = xs.Min() - pad;
        var right = xs.Max() + pad + (selfLoop ? SelfLoopWidth : 0f);
        return (new Vector2(left, RowTop(frame.FirstRow) + FrameTopInset), new Vector2(right, RowTop(frame.LastRow) + FrameBottomInset));
    }

    /// <summary>A pont alatti legbelső fragmenskeret; null, ha a pont egyik kereten sem belül.</summary>
    public FrameSpan? FrameAt(Vector2 world)
    {
        FrameSpan? best = null;
        foreach (var frame in Timeline.Frames)
        {
            var (min, max) = FrameRect(frame);
            if (world.X < min.X || world.X > max.X || world.Y < min.Y || world.Y > max.Y) continue;
            if (best is null || frame.Depth > best.Depth) best = frame;
        }
        return best;
    }

    /// <summary>Az operandus, amelynek a sorába a pont y koordinátája esik a megadott keretben (az őrfeltétel szerkesztéséhez).</summary>
    public OperandSpan? OperandAt(FrameSpan frame, float y)
    {
        var row = RowAtY(y);
        return frame.Operands.FirstOrDefault(o => row >= o.FirstRow && row <= o.LastRow) ?? frame.Operands.FirstOrDefault();
    }
}
