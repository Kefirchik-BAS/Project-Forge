namespace ProjectForge.Editor;

/// <summary>Local, editable source recipes; generating text never compiles, binds or executes it.</summary>
internal static class CSharpSourceTemplates
{
    internal enum Kind { Empty, Rotate2D, GraphBridge }

    /// <summary>Return the chosen recipe for a filename-derived ASCII identifier, retaining keyword escaping.</summary>
    internal static string Create(string name, Kind kind)
    {
        if (name.Length is < 1 or > 63 || !(char.IsAsciiLetter(name[0]) || name[0] == '_') ||
            !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')) throw new ArgumentException(nameof(name));
        const string prefix = "// Project Forge · C#\nusing ProjectForge.GameSdk;\n";
        string declaration = "\nnamespace Game;\n\npublic sealed class @" + name + " : GameBehaviour";
        return kind switch
        {
            Kind.Empty => prefix + declaration + "\n{\n    protected override void OnStart()\n    {\n    }\n}\n",
            Kind.Rotate2D => prefix + "using System;\n" + declaration + "\n" + """
                {
                    /// <summary>Вращает обычный 2D-объект. Speed задаётся в инспекторе, по умолчанию 90°/с.</summary>
                    protected override void OnFixedUpdate(float seconds)
                    {
                        if (!float.IsFinite(seconds) || seconds <= 0 || !Entity.TryGet<Transform2D>(out var pose)) return;
                        int speed = TryReadIntParameter("Speed", out int input) ? Math.Clamp(input, -360, 360) : 90;
                        double angle = Math.IEEERemainder(Math.IEEERemainder(pose.RotationDegrees, 360) + speed * seconds, 360);
                        Entity.TrySet(pose with { RotationDegrees = angle });
                    }
                }
                """ + "\n",
            Kind.GraphBridge => prefix + declaration + ", IGraphIntSignalReceiver\n" + """
                {
                    private int? pending;

                    /// <summary>Принимает только стандартную адресную команду Int32 от визуального графа.</summary>
                    public bool ReceiveGraphIntSignal(string signal, int value)
                    {
                        if (signal != GraphIntEndpointCatalog.UserCommand) return false;
                        pending = value;
                        return true;
                    }

                    /// <summary>Возвращает последнее принятое значение в граф на следующем успешном фиксированном шаге.</summary>
                    protected override void OnFixedUpdate(float seconds)
                    {
                        if (pending is int value && TryEmitGraphIntEvent(GraphIntEndpointCatalog.UserEvent, value)) pending = null;
                    }
                }
                """ + "\n",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
