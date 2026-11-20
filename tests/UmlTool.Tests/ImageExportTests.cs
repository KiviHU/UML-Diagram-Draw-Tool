using System.IO.Compression;
using System.Numerics;
using System.Xml.Linq;
using UmlTool.App;
using UmlTool.Core.Commands;
using UmlTool.Core.Model;
using UmlTool.Rendering;
using Xunit;

namespace UmlTool.Tests;

/// <summary>A tesztek közös betűje: a mellékelt Noto Sans (a repó Assets mappájából); hiányában a szöveges tesztek kimaradnak.</summary>
internal static class TestFont
{
    private static readonly Lazy<FontMetrics?> Instance = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "UmlTool.App", "Assets", "NotoSans-Regular.ttf");
            if (File.Exists(candidate)) return FontMetrics.TryLoad(candidate);
            dir = dir.Parent;
        }
        return null;
    });

    public static FontMetrics Get() => Instance.Value ?? throw new InvalidOperationException("Hiányzik az Assets/NotoSans-Regular.ttf.");
}

public class ImageExportTests
{
    private static readonly Color Red = new(220, 0, 0);
    private static readonly Color Black = new(0, 0, 0);
    private static readonly Color None = Color.Transparent;

    private static (int R, int G, int B) Pixel(byte[] rgba, int width, int x, int y)
    {
        var at = (y * width + x) * 4;
        return (rgba[at], rgba[at + 1], rgba[at + 2]);
    }

    // ---- PNG ----

    private static (int Width, int Height, byte[] Pixels) DecodePng(byte[] png)
    {
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, png.Take(8).ToArray());

        var position = 8;
        int width = 0, height = 0;
        using var idat = new MemoryStream();
        var sawEnd = false;
        while (position < png.Length)
        {
            var length = (png[position] << 24) | (png[position + 1] << 16) | (png[position + 2] << 8) | png[position + 3];
            var type = System.Text.Encoding.ASCII.GetString(png, position + 4, 4);
            var data = png.AsSpan(position + 8, length).ToArray();
            if (type == "IHDR")
            {
                width = (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];
                height = (data[4] << 24) | (data[5] << 16) | (data[6] << 8) | data[7];
                Assert.Equal((8, 6), ((int)data[8], (int)data[9])); // 8 bites RGBA
            }
            else if (type == "IDAT") idat.Write(data);
            else if (type == "IEND") sawEnd = true;
            position += 12 + length;
        }
        Assert.True(sawEnd);
        Assert.Equal(png.Length, position);

        idat.Position = 0;
        using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        var scanlines = raw.ToArray();
        Assert.Equal(height * (1 + width * 4), scanlines.Length);

        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            Assert.Equal(0, scanlines[y * (1 + width * 4)]); // szűrő nélkül
            Array.Copy(scanlines, y * (1 + width * 4) + 1, pixels, y * width * 4, width * 4);
        }
        return (width, height, pixels);
    }

    [Fact]
    public void PngEncoder_ProducesAValidRoundTrippableImage()
    {
        var rgba = new byte[3 * 2 * 4];
        for (var i = 0; i < rgba.Length; i += 4) { rgba[i] = (byte)i; rgba[i + 1] = 7; rgba[i + 2] = 9; rgba[i + 3] = 255; }

        var png = PngEncoder.Encode(3, 2, rgba);
        var (width, height, pixels) = DecodePng(png);

        Assert.Equal((3, 2), (width, height));
        Assert.Equal(rgba, pixels);
        // Az IEND-darab CRC-je ismert állandó (AE 42 60 82).
        Assert.Equal(new byte[] { 0xAE, 0x42, 0x60, 0x82 }, png.TakeLast(4).ToArray());
    }

    [Fact]
    public void PngEncoder_RejectsWrongSizes()
    {
        Assert.Throws<ArgumentException>(() => PngEncoder.Encode(2, 2, new byte[3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => PngEncoder.Encode(0, 2, Array.Empty<byte>()));
    }

    // ---- raszter ----

    [Fact]
    public void Raster_FillsRectanglesAndLeavesTheRestOnTheBackground()
    {
        foreach (var super in new[] { 1, 3 })
        {
            var surface = new RasterDrawSurface(40, 30, Vector2.Zero, 1f, null, Color.White, super);
            surface.Rect(new Vector2(10, 10), new Vector2(30, 20), None, Red);
            var pixels = surface.ToRgba();

            Assert.Equal((220, 0, 0), Pixel(pixels, 40, 20, 15));
            Assert.Equal((255, 255, 255), Pixel(pixels, 40, 5, 5));
            Assert.Equal((255, 255, 255), Pixel(pixels, 40, 35, 25));
        }
    }

    [Fact]
    public void Raster_MapsWorldCoordinatesWithOriginAndScale()
    {
        var surface = new RasterDrawSurface(40, 40, new Vector2(100, 200), 2f, null, Color.White, 1);
        surface.Rect(new Vector2(105, 205), new Vector2(110, 210), None, Red); // a világ (5..10) × (5..10) → képpont (10..20)
        var pixels = surface.ToRgba();

        Assert.Equal((220, 0, 0), Pixel(pixels, 40, 15, 15));
        Assert.Equal((255, 255, 255), Pixel(pixels, 40, 5, 5));
        Assert.Equal((255, 255, 255), Pixel(pixels, 40, 25, 25));
    }

    [Fact]
    public void Raster_SupersamplingGivesIntermediateTonesOnDiagonalEdges()
    {
        var plain = new RasterDrawSurface(30, 30, Vector2.Zero, 1f, null, Color.White, 1);
        var smooth = new RasterDrawSurface(30, 30, Vector2.Zero, 1f, null, Color.White, 3);
        var triangle = new[] { new Vector2(2, 2), new Vector2(28, 8), new Vector2(5, 27) };
        plain.Polygon(triangle, None, Black);
        smooth.Polygon(triangle, None, Black);

        static int Intermediate(byte[] rgba) => Enumerable.Range(0, rgba.Length / 4).Count(i => rgba[i * 4] is > 20 and < 235);
        Assert.Equal(0, Intermediate(plain.ToRgba()));
        Assert.True(Intermediate(smooth.ToRgba()) > 10);
    }

    [Fact]
    public void Raster_EllipseIsFilledInsideAndEmptyAtTheCorners()
    {
        var surface = new RasterDrawSurface(60, 40, Vector2.Zero, 1f, null, Color.White, 2);
        surface.Ellipse(new Vector2(30, 20), new Vector2(25, 15), Black, Red);
        var pixels = surface.ToRgba();

        Assert.Equal((220, 0, 0), Pixel(pixels, 60, 30, 20));
        Assert.Equal((255, 255, 255), Pixel(pixels, 60, 3, 3));
        Assert.Equal((255, 255, 255), Pixel(pixels, 60, 56, 36));
        Assert.True(Pixel(pixels, 60, 5, 20).R < 120); // a bal szél a körvonalon
    }

    [Fact]
    public void Raster_LinesPolylinesAndAlphaBlending()
    {
        var surface = new RasterDrawSurface(40, 20, Vector2.Zero, 1f, null, Color.White, 2);
        surface.Line(new Vector2(0, 10), new Vector2(40, 10), Black, 2f);
        surface.Rect(new Vector2(5, 2), new Vector2(15, 6), None, new Color(0, 0, 0, 128)); // félig átlátszó fekete
        var pixels = surface.ToRgba();

        Assert.True(Pixel(pixels, 40, 20, 10).R < 60);   // a vonal sötét
        Assert.Equal((255, 255, 255), Pixel(pixels, 40, 20, 16));
        var mid = Pixel(pixels, 40, 10, 4).R;
        Assert.InRange(mid, 100, 160);                    // az átlátszó fekete közepes szürke
    }

    [Fact]
    public void Raster_ClippingRestrictsDrawing()
    {
        var surface = new RasterDrawSurface(40, 20, Vector2.Zero, 1f, null, Color.White, 1);
        surface.PushClip(new Vector2(10, 0), new Vector2(20, 20));
        surface.Rect(new Vector2(0, 0), new Vector2(40, 20), None, Red);
        surface.PopClip();
        surface.Rect(new Vector2(30, 0), new Vector2(40, 5), None, Black);
        var pixels = surface.ToRgba();

        Assert.Equal((220, 0, 0), Pixel(pixels, 40, 15, 10));
        Assert.Equal((255, 255, 255), Pixel(pixels, 40, 5, 10));
        Assert.Equal((255, 255, 255), Pixel(pixels, 40, 25, 10));
        Assert.Equal((0, 0, 0), Pixel(pixels, 40, 35, 2)); // a vágás megszűnése után újra rajzol
    }

    [Fact]
    public void Raster_TextDrawsGlyphsWithinItsMeasuredBox()
    {
        var font = TestFont.Get();
        var surface = new RasterDrawSurface(120, 40, Vector2.Zero, 1f, font, Color.White, 3);
        var size = surface.MeasureText("Hello", 16f);

        surface.Text(new Vector2(10, 8), "Hello", Black, 16f);
        var pixels = surface.ToRgba();

        var dark = new List<(int X, int Y)>();
        for (var y = 0; y < 40; y++)
            for (var x = 0; x < 120; x++)
                if (Pixel(pixels, 120, x, y).R < 128) dark.Add((x, y));

        Assert.NotEmpty(dark);
        Assert.True(dark.Min(p => p.X) >= 8 && dark.Max(p => p.X) <= 10 + size.X + 2);
        Assert.True(dark.Min(p => p.Y) >= 8 && dark.Max(p => p.Y) <= 8 + size.Y + 2);
        Assert.True(size.X > 20 && size.X < 40); // öt betű 16 képpont sormagasságon
    }

    [Fact]
    public void Raster_TextSupportsHungarianAccents_AndMeasuresMoreForLongerText()
    {
        var font = TestFont.Get();
        var surface = new RasterDrawSurface(200, 40, Vector2.Zero, 1f, font, Color.White, 2);

        Assert.True(surface.MeasureText("Egy hosszabb szöveg", 13f).X > surface.MeasureText("Egy", 13f).X);
        surface.Text(new Vector2(4, 4), "őűáéí «include»", Black, 13f);
        var pixels = surface.ToRgba();
        Assert.True(Enumerable.Range(0, pixels.Length / 4).Any(i => pixels[i * 4] < 100));
    }

    [Fact]
    public void Raster_RejectsEmptyImages()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RasterDrawSurface(0, 10, Vector2.Zero, 1f, null, Color.White));
    }

    // ---- SVG ----

    [Fact]
    public void Svg_WritesShapesWithColorsAndOffsets()
    {
        var surface = new SvgDrawSurface(new Vector2(100, 50), new Vector2(200, 100), null, Color.White);
        surface.Rect(new Vector2(110, 60), new Vector2(150, 90), Black, Red, 2f);
        surface.RoundRect(new Vector2(110, 60), new Vector2(150, 90), 8f, Black, Color.Transparent);
        surface.Ellipse(new Vector2(120, 70), new Vector2(10, 5), Black, Red);
        surface.Line(new Vector2(100, 50), new Vector2(120, 70), Black);
        surface.Polyline(new[] { new Vector2(100, 50), new Vector2(110, 60), new Vector2(120, 55) }, Black);
        surface.Polygon(new[] { new Vector2(100, 50), new Vector2(110, 60), new Vector2(120, 55) }, Black, new Color(10, 20, 30, 128));
        var svg = surface.ToSvg();

        var document = XDocument.Parse(svg); // jól formált XML
        XNamespace ns = "http://www.w3.org/2000/svg";
        Assert.Equal("0 0 200 100", (string?)document.Root!.Attribute("viewBox"));

        var rect = document.Descendants(ns + "rect").Skip(1).First(); // az első a háttér
        Assert.Equal(("10", "10", "40", "30"), ((string?)rect.Attribute("x"), (string?)rect.Attribute("y"), (string?)rect.Attribute("width"), (string?)rect.Attribute("height")));
        Assert.Equal("#dc0000", (string?)rect.Attribute("fill"));
        Assert.Equal("2", (string?)rect.Attribute("stroke-width"));
        Assert.Equal("none", (string?)document.Descendants(ns + "rect").Skip(2).First().Attribute("fill")); // átlátszó kitöltés
        Assert.Equal("8", (string?)document.Descendants(ns + "rect").Skip(2).First().Attribute("rx"));
        Assert.Single(document.Descendants(ns + "ellipse"));
        Assert.Single(document.Descendants(ns + "line"));
        Assert.Single(document.Descendants(ns + "polyline"));
        var polygon = document.Descendants(ns + "polygon").Single();
        Assert.Equal("0.502", (string?)polygon.Attribute("fill-opacity"));
        Assert.Equal("0,0 10,10 20,5", (string?)polygon.Attribute("points"));
    }

    [Fact]
    public void Svg_TextIsEscapedAndPlacedOnTheBaseline()
    {
        var font = TestFont.Get();
        var surface = new SvgDrawSurface(Vector2.Zero, new Vector2(100, 50), font, Color.White);
        surface.Text(new Vector2(10, 20), "a < b & «c»", Black, 13f);
        var document = XDocument.Parse(surface.ToSvg());
        XNamespace ns = "http://www.w3.org/2000/svg";

        var text = document.Descendants(ns + "text").Single();
        Assert.Equal("a < b & «c»", text.Value);
        var baseline = float.Parse((string)text.Attribute("y")!, System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(baseline, 20 + 8, 20 + 14); // a doboz teteje + az emelkedés
        Assert.Equal("#000000", (string?)text.Attribute("fill"));
    }

    [Fact]
    public void Svg_ClipGroupsAreBalanced_EvenWhenLeftOpen()
    {
        var surface = new SvgDrawSurface(Vector2.Zero, new Vector2(50, 50), null, Color.White);
        surface.PushClip(Vector2.Zero, new Vector2(10, 10));
        surface.PushClip(new Vector2(1, 1), new Vector2(5, 5));
        surface.Rect(Vector2.Zero, new Vector2(20, 20), Black, Red);
        surface.PopClip();
        surface.PopClip();
        surface.PopClip(); // felesleges lezárás: nincs hatása
        surface.PushClip(Vector2.Zero, new Vector2(2, 2)); // nyitva marad

        var document = XDocument.Parse(surface.ToSvg()); // az XML jól formált
        XNamespace ns = "http://www.w3.org/2000/svg";
        Assert.Equal(3, document.Descendants(ns + "clipPath").Count());
        Assert.Equal(3, document.Descendants(ns + "g").Count());
    }

    // ---- diagram export ----

    private static (UmlModel Model, Diagram Diagram) ClassScene()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "Kutya-macska", DiagramKind.Class);
        model.Diagrams.Add(diagram);
        var dog = new UmlClass(ElementId.New()) { Name = "Kutya" };
        var cat = new UmlClass(ElementId.New()) { Name = "Macska" };
        ClassDiagramCommands.CreateClass(model, diagram, dog, new Vector2(0, 0)).Execute();
        ClassDiagramCommands.CreateClass(model, diagram, cat, new Vector2(400, 200)).Execute();
        ClassDiagramCommands.Connect(model, diagram, new UmlAssociation(ElementId.New(), dog.Id, cat.Id) { Multiplicity2 = "0..*" }).Execute();
        return (model, diagram);
    }

    private static INotationRenderer NotationFor(DiagramKind kind) => kind switch
    {
        DiagramKind.StateMachine => new StateNotation(),
        DiagramKind.Activity => new ActivityNotation(),
        DiagramKind.Sequence => new SequenceNotation(),
        DiagramKind.UseCase => new UseCaseNotation(),
        _ => new ClassNotation(),
    };

    [Fact]
    public void Exporter_Svg_ContainsTheDiagramTextAndIsWellFormed()
    {
        var (model, diagram) = ClassScene();
        var svg = DiagramExporter.ToSvg(diagram, model, NotationFor(diagram.Kind), TestFont.Get());

        var document = XDocument.Parse(svg);
        XNamespace ns = "http://www.w3.org/2000/svg";
        var texts = document.Descendants(ns + "text").Select(t => t.Value).ToList();
        Assert.Contains("Kutya", texts);
        Assert.Contains("Macska", texts);
        Assert.Contains("0..*", texts);
        Assert.NotEmpty(document.Descendants(ns + "polyline"));
        Assert.DoesNotContain("stroke=\"#", svg.Split("</svg>")[0].Split('\n')[2]); // az első elem a fehér háttér
    }

    [Fact]
    public void Exporter_Bounds_CoverNodesEdgesAndTheMargin()
    {
        var (model, diagram) = ClassScene();
        var notation = NotationFor(diagram.Kind);
        diagram.Nodes[1].Position = new Vector2(900 - diagram.Nodes[1].Size.X, -300); // egy csomópont a többin túl

        var (min, max) = DiagramExporter.Bounds(diagram, model, notation)!.Value;

        Assert.True(min.X <= 0 - DiagramExporter.Margin + 0.01f);
        Assert.True(min.Y <= -300 - DiagramExporter.Margin + 0.01f);
        Assert.True(max.X >= 900 + DiagramExporter.Margin - 0.01f);
        var nodeMax = diagram.Nodes.Max(n => n.Position.X + n.Size.X);
        Assert.True(max.X >= nodeMax + DiagramExporter.Margin - 0.01f);
    }

    [Fact]
    public void Exporter_Png_HasTheSizeOfTheBoundsTimesTheScale_WhiteCornersAndInk()
    {
        var (model, diagram) = ClassScene();
        var notation = NotationFor(diagram.Kind);
        var (min, max) = DiagramExporter.Bounds(diagram, model, notation)!.Value;

        var png = DiagramExporter.ToPng(diagram, model, notation, TestFont.Get(), scale: 1.5f);
        var (width, height, pixels) = DecodePng(png);

        Assert.Equal((int)MathF.Ceiling((max.X - min.X) * 1.5f), width);
        Assert.Equal((int)MathF.Ceiling((max.Y - min.Y) * 1.5f), height);
        Assert.Equal((255, 255, 255), Pixel(pixels, width, 0, 0));
        Assert.Equal((255, 255, 255), Pixel(pixels, width, width - 1, height - 1));
        Assert.True(Enumerable.Range(0, width * height).Count(i => pixels[i * 4] < 100) > 200); // a doboz körvonala és a szöveg
    }

    [Fact]
    public void Exporter_Png_ClampsHugeImages()
    {
        var (model, diagram) = ClassScene();
        diagram.Nodes[1].Position = new Vector2(60000, 100);

        var png = DiagramExporter.ToPng(diagram, model, NotationFor(diagram.Kind), null, scale: 4f);
        var (width, height, _) = DecodePng(png);

        Assert.True(width <= 8192 && height <= 8192);
    }

    [Fact]
    public void Exporter_EmptyDiagramsAreRejected()
    {
        var model = new UmlModel();
        var diagram = new Diagram(ElementId.New(), "üres", DiagramKind.Class);
        model.Diagrams.Add(diagram);

        Assert.Null(DiagramExporter.Bounds(diagram, model, new ClassNotation()));
        Assert.Throws<InvalidOperationException>(() => DiagramExporter.ToSvg(diagram, model, new ClassNotation(), null));
        Assert.Throws<InvalidOperationException>(() => DiagramExporter.ToPng(diagram, model, new ClassNotation(), null));
    }

    [Theory]
    [InlineData(DiagramKind.StateMachine)]
    [InlineData(DiagramKind.Activity)]
    [InlineData(DiagramKind.Sequence)]
    [InlineData(DiagramKind.UseCase)]
    public void Exporter_HandlesEveryDiagramKind(DiagramKind kind)
    {
        var state = new AppState();
        state.NewDiagram(kind);
        var diagram = state.ActiveDiagram!;
        var model = state.Model;

        switch (kind)
        {
            case DiagramKind.StateMachine:
                var machine = model.Elements.OfType<UmlStateMachine>().Single();
                var region = model.Elements.OfType<UmlRegion>().Single();
                var initial = StateMachineCommands.Place(model, diagram, new UmlPseudostate(ElementId.New(), PseudostateKind.Initial), new Vector2(10, 10), null, false, "x")!;
                initial.Execute();
                var stateElement = new UmlState(ElementId.New()) { Name = "Tétlen" };
                StateMachineCommands.Place(model, diagram, stateElement, new Vector2(150, 10), new Vector2(120, 60), false, "x")!.Execute();
                Assert.NotNull(machine);
                Assert.NotNull(region);
                break;

            case DiagramKind.Activity:
                var activity = Activities.Of(model, diagram)!;
                ActivityCommands.AddNode(model, diagram, activity, ActivityNodeKind.Initial, new Vector2(10, 10)).Execute();
                ActivityCommands.AddNode(model, diagram, activity, ActivityNodeKind.Action, new Vector2(10, 100), "Lépés").Execute();
                break;

            case DiagramKind.Sequence:
                var interaction = Sequences.Of(model, diagram)!;
                var a = SequenceCommands.AddLifeline(model, diagram, interaction, new Vector2(0, SequenceGeometry.LifelineTop), "a", "A");
                a.Command.Execute();
                var b = SequenceCommands.AddLifeline(model, diagram, interaction, new Vector2(300, SequenceGeometry.LifelineTop), "b", "B");
                b.Command.Execute();
                SequenceCommands.AddMessage(model, diagram, interaction, a.Lifeline.Id, b.Lifeline.Id, MessageKind.Sync, "kér()", 1).Command.Execute();
                break;

            case DiagramKind.UseCase:
                UseCaseCommands.CreateActor(model, diagram, new Vector2(0, 0), "Utas", ActorRole.Primary).Command.Execute();
                UseCaseCommands.CreateUseCase(model, diagram, new Vector2(200, 0), "Check-in").Command.Execute();
                break;
        }

        var notation = NotationFor(kind);
        var svg = DiagramExporter.ToSvg(diagram, model, notation, TestFont.Get());
        var png = DiagramExporter.ToPng(diagram, model, notation, TestFont.Get(), scale: 1f);

        XDocument.Parse(svg);
        var (width, height, pixels) = DecodePng(png);
        Assert.True(width > 50 && height > 20);
        Assert.True(Enumerable.Range(0, width * height).Any(i => pixels[i * 4] < 120)); // van rajta valami
    }

    // ---- rajzolási sorrend ----

    private sealed class OrderRecorder : INotationRenderer
    {
        public readonly List<string> Calls = new();
        public DiagramKind Kind => DiagramKind.Class;
        public Vector2 Measure(DiagramNode node, UmlModel model, IDrawSurface surface) => Vector2.One;
        public void DrawBackdrop(Diagram diagram, UmlModel model, IDrawSurface surface) => Calls.Add("backdrop");
        public void DrawNode(DiagramNode node, UmlModel model, IDrawSurface surface, bool selected) => Calls.Add(selected ? "node*" : "node");
        public void DrawEdge(DiagramEdge edge, Diagram diagram, UmlModel model, IDrawSurface surface, bool selected) => Calls.Add(selected ? "edge*" : "edge");
    }

    [Fact]
    public void Painter_DrawsTheBackdropFirst_EdgesUnderNodesForClassesAndOnTopForTheOthers()
    {
        var (model, diagram) = ClassScene();

        var classes = new OrderRecorder();
        DiagramPainter.Paint(diagram, model, classes, new RecordingSurface());
        Assert.Equal(new[] { "backdrop", "edge", "node", "node" }, classes.Calls.ToArray());

        var states = new OrderRecorder();
        var stateDiagram = new Diagram(diagram.Id, "s", DiagramKind.StateMachine);
        stateDiagram.Nodes.AddRange(diagram.Nodes);
        stateDiagram.Edges.AddRange(diagram.Edges);
        DiagramPainter.Paint(stateDiagram, model, states, new RecordingSurface());
        Assert.Equal(new[] { "backdrop", "node", "node", "edge" }, states.Calls.ToArray());
    }

    [Fact]
    public void Painter_PassesTheSelectionToTheNotation_AndOrdersNodesByZ()
    {
        var (model, diagram) = ClassScene();
        diagram.Nodes[0].ZOrder = 5;
        var recorder = new OrderRecorder();

        DiagramPainter.Paint(diagram, model, recorder, new RecordingSurface(),
            nodeSelected: id => id == diagram.Nodes[0].ElementId, edgeSelected: _ => true);

        Assert.Equal(new[] { "backdrop", "edge*", "node", "node*" }, recorder.Calls.ToArray()); // a magasabb Z később, kijelölve
    }
}
