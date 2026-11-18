using System.Xml;

namespace UmlTool.Interop.Xmi;

public enum XmiDiagramKind { Class, StateMachine, Activity }

/// <summary>Az XMI fájl tartalma alapján eldönti, melyik importer olvassa: osztály-, vagy ha nincs osztály, állapotgép-diagram.</summary>
public static class XmiFileKind
{
    private const string XmiNamespace = "http://schema.omg.org/spec/XMI/2.1";

    public static XmiDiagramKind Detect(string path)
    {
        var hasStateMachine = false;
        var hasActivity = false;
        using var reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            var type = reader.GetAttribute("type", XmiNamespace);
            switch (type)
            {
                case "uml:Class" or "uml:Interface" or "uml:Enumeration" or "uml:Association":
                    return XmiDiagramKind.Class;
                case "uml:StateMachine":
                    hasStateMachine = true;
                    break;
                case "uml:Activity":
                    hasActivity = true;
                    break;
            }
        }
        if (hasStateMachine) return XmiDiagramKind.StateMachine;
        return hasActivity ? XmiDiagramKind.Activity : XmiDiagramKind.Class;
    }
}
