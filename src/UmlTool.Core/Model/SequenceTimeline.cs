namespace UmlTool.Core.Model;

public enum TimelineRowKind
{
    /// <summary>Egy üzenet sora.</summary>
    Message,
    /// <summary>A kombinált fragmens fejléce (az operátor füle és az első operandus őrfeltétele).</summary>
    FrameHeader,
    /// <summary>A második és további operandusok fejléce (szaggatott elválasztó és az őrfeltétel).</summary>
    OperandHeader,
    /// <summary>Üres operandus helyőrzője (hogy az üres ág is látszik és elérhető legyen).</summary>
    EmptyOperand,
    /// <summary>A fragmens alsó széle.</summary>
    FrameEnd,
}

/// <summary>
/// Az idővonal egy sora. A <see cref="ContainerId"/> az a tároló (az interakció vagy egy operandus), amelybe egy ide beszúrt
/// üzenet kerülne.
/// </summary>
public sealed record TimelineRow(int Index, TimelineRowKind Kind, ElementId ContainerId, int Depth,
    UmlMessage? Message = null, UmlCombinedFragment? Fragment = null, UmlOperand? Operand = null);

/// <summary>Az operandus sorai: az első sor (az első operandusnál a fejléc utáni, a többinél a saját fejléc) és az utolsó.</summary>
public sealed record OperandSpan(UmlOperand Operand, int FirstRow, int LastRow);

/// <summary>A fragmens keretének sorai (a fejléctől az alsó szélig) és a beágyazási mélysége.</summary>
public sealed record FrameSpan(UmlCombinedFragment Fragment, int FirstRow, int LastRow, int Depth, IReadOnlyList<OperandSpan> Operands);

/// <summary>
/// A szekvenciadiagram függőleges szerkezete: az üzenetek időrendben, a kombinált fragmensek kerete köréjük, soronként egy
/// egységnyi magassággal. A diagram minden függőleges koordinátája ebből adódik (sor × sormagasság), így a modellben nincs
/// tárolt y érték, és a beszúrás, törlés vagy átrendezés után a kép magától igazodik.
/// Csak a <c>visible</c> szűrőnek megfelelő üzenetek vesznek részt (a diagramról levett üzenet nem foglal helyet).
/// </summary>
public sealed class SequenceTimeline
{
    private readonly List<TimelineRow> _rows = new();
    private readonly List<FrameSpan> _frames = new();
    private readonly Dictionary<ElementId, int> _messageRows = new();
    private readonly ElementId _interaction;

    private SequenceTimeline(ElementId interaction) => _interaction = interaction;

    public IReadOnlyList<TimelineRow> Rows => _rows;
    public IReadOnlyList<FrameSpan> Frames => _frames;
    public int Count => _rows.Count;
    public ElementId InteractionId => _interaction;

    public static SequenceTimeline Build(UmlModel model, ElementId interaction, Func<UmlMessage, bool>? visible = null)
    {
        var timeline = new SequenceTimeline(interaction);
        var messages = Sequences.Messages(model, interaction).Where(m => visible?.Invoke(m) ?? true).ToList();
        timeline.Flatten(model, messages, interaction, depth: 0);
        return timeline;
    }

    /// <summary>Az üzenet sora; -1, ha az üzenet nincs az idővonalon.</summary>
    public int RowOf(ElementId message) => _messageRows.TryGetValue(message, out var row) ? row : -1;

    public FrameSpan? FrameOf(ElementId fragment) => _frames.FirstOrDefault(f => f.Fragment.Id == fragment);

    /// <summary>A sorban álló legbelső keret (az a fragmens, amelynek a fejléce és az alsó széle közé esik a sor); null, ha nincs.</summary>
    public FrameSpan? InnermostFrameAt(int row) =>
        _frames.Where(f => row >= f.FirstRow && row <= f.LastRow).OrderByDescending(f => f.Depth).FirstOrDefault();

    /// <summary>A legbelső operandus, amelynek a sora a megadott (fejlécet is beleértve); null, ha a sor az interakció szintjén áll.</summary>
    public OperandSpan? InnermostOperandAt(int row)
    {
        OperandSpan? best = null;
        var bestDepth = -1;
        foreach (var frame in _frames)
        {
            foreach (var span in frame.Operands)
            {
                if (row < span.FirstRow || row > span.LastRow || frame.Depth <= bestDepth) continue;
                best = span;
                bestDepth = frame.Depth;
            }
        }
        return best;
    }

    /// <summary>
    /// Beszúrási pont: az új üzenet a <paramref name="row"/> sorba kerülne (a jelenlegi sor lejjebb csúszik). Az eredmény a tároló
    /// (az interakció vagy egy operandus) és az az üzenet, amely után az új üzenet következik (null: az idővonal elejére).
    /// A sor a [0, Count] tartományba szorul; a Count az idővonal végét jelenti.
    /// </summary>
    public (ElementId Container, UmlMessage? After) InsertionPoint(int row)
    {
        row = Math.Clamp(row, 0, _rows.Count);
        var container = row >= _rows.Count ? _interaction : _rows[row].ContainerId;
        var after = _rows.Take(row).Select(r => r.Message).LastOrDefault(m => m is not null);
        return (container, after);
    }

    /// <summary>
    /// Sorszám egy a <paramref name="row"/> sorba kerülő elemnek: a fölötte és az alatta álló üzenetek, illetve üres keretek
    /// közé. A <paramref name="ignore"/> üzenet (az éppen áthúzott) nem számít.
    /// </summary>
    public (double Order, double? Next) OrderAt(UmlModel model, int row, ElementId? ignore = null)
    {
        double? Key(TimelineRow r) => r.Kind switch
        {
            TimelineRowKind.Message when r.Message!.Id != ignore => r.Message.Order,
            TimelineRowKind.FrameHeader when !Sequences.MessagesWithin(model, r.Fragment!).Any() => r.Fragment!.EmptyOrder,
            _ => null,
        };

        row = Math.Clamp(row, 0, _rows.Count);
        var before = _rows.Take(row).Select(Key).LastOrDefault(k => k is not null);
        var next = _rows.Skip(row).Select(Key).FirstOrDefault(k => k is not null);
        var order = (before, next) switch
        {
            ({ } a, { } b) => (a + b) / 2.0,
            ({ } a, null) => a + 1,
            (null, { } b) => b - 1,
            _ => 1,
        };
        return (order, next);
    }

    // ---- építés ----

    private void Flatten(UmlModel model, List<UmlMessage> visible, ElementId container, int depth)
    {
        var visibleIds = visible.Select(m => m.Id).ToHashSet();

        // A tároló gyermekei: az üzenetek a sorszámukkal, a fragmensek az első látható üzenetük sorszámával rendeződnek.
        var children = new List<(double Key, UmlElement Element)>();
        foreach (var child in Sequences.ChildrenOf(model, container))
        {
            if (child is UmlMessage message)
            {
                if (visibleIds.Contains(message.Id)) children.Add((message.Order, message));
                continue;
            }

            var orders = Sequences.MessagesWithin(model, child).Where(m => visibleIds.Contains(m.Id)).Select(m => m.Order).ToList();
            children.Add((orders.Count == 0 ? (child as UmlCombinedFragment)?.EmptyOrder ?? double.MaxValue : orders.Min(), child));
        }

        foreach (var (_, element) in children.OrderBy(c => c.Key))
        {
            switch (element)
            {
                case UmlMessage message:
                    _messageRows[message.Id] = _rows.Count;
                    _rows.Add(new TimelineRow(_rows.Count, TimelineRowKind.Message, container, depth, Message: message));
                    break;

                case UmlCombinedFragment fragment:
                    FlattenFragment(model, visible, fragment, container, depth);
                    break;
            }
        }
    }

    private void FlattenFragment(UmlModel model, List<UmlMessage> visible, UmlCombinedFragment fragment, ElementId container, int depth)
    {
        var operands = Sequences.Operands(model, fragment.Id);
        var firstRow = _rows.Count;
        _rows.Add(new TimelineRow(firstRow, TimelineRowKind.FrameHeader, container, depth, Fragment: fragment));

        var spans = new List<OperandSpan>();
        for (var i = 0; i < operands.Count; i++)
        {
            var operand = operands[i];
            var start = _rows.Count;
            if (i > 0)
                _rows.Add(new TimelineRow(start, TimelineRowKind.OperandHeader, operand.Id, depth + 1, Fragment: fragment, Operand: operand));

            var before = _rows.Count;
            Flatten(model, visible, operand.Id, depth + 1);
            if (_rows.Count == before)
                _rows.Add(new TimelineRow(before, TimelineRowKind.EmptyOperand, operand.Id, depth + 1, Fragment: fragment, Operand: operand));

            spans.Add(new OperandSpan(operand, start, _rows.Count - 1));
        }

        // Az alsó szél a fragmens utolsó operandusához tartozik (a szél elé beszúrt üzenet az utolsó ág végére kerül).
        var endContainer = operands.Count > 0 ? operands[^1].Id : container;
        var lastRow = _rows.Count;
        _rows.Add(new TimelineRow(lastRow, TimelineRowKind.FrameEnd, endContainer, depth, Fragment: fragment));
        _frames.Add(new FrameSpan(fragment, firstRow, lastRow, depth, spans));
    }
}
