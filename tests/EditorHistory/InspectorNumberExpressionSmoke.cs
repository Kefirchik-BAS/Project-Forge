using ProjectForge.Editor;

internal static class InspectorNumberExpressionSmoke
{
    /// <summary>Validate precedence, numeric culture, relative edits, invalid input and bounded evaluation.</summary>
    internal static void Run()
    {
        var valid = new (string Expression, double Current, double Expected)[]
        {
            ("2+3*4", 0, 14), ("(2+3)*4", 0, 20), ("10-3-2", 0, 5),
            ("12/3/2", 0, 2), ("--2", 0, 2), ("-(3+4)", 0, -7),
            (" .5 + ,25 ", 0, 0.75), ("1e2 + 5E-1", 0, 100.5),
            ("1.", 0, 1), ("+=32", 10, 42), ("-= (2+3)*4", 10, -10),
            ("*=1,5", 2, 3), ("/=2+2", 16, 4), ("+=-3", 5, 2),
            ("123.456789012345", 0, 123.456789012345), ("-0", 5, 0)
        };
        foreach (var (expression, current, expected) in valid)
            if (!InspectorNumberExpression.TryEvaluate(expression, current, out var value) || value != expected)
                throw new Exception($"Inspector expression {expression}: expected {expected}, got {value}");
        string[] invalid = ["", " ", "NaN", "Infinity", "1/0", "0/(1-1)", "1e309", "1e308*10/10",
            "1,2.3", "1,2,3", "1e", "1e+", ".", ",", "1 2", "2(3)", "(2+3", "2+3)",
            "2**3", "3//2", "1;2", "System.Math.PI", "x", "0x12", "++", "a=1", "+=", "/=0",
            new string('(', 17) + "1" + new string(')', 17), new string('-', 17) + "1",
            new string(' ', InspectorNumberExpression.MaximumLength) + "1"];
        foreach (string expression in invalid)
            if (InspectorNumberExpression.TryEvaluate(expression, 2, out _))
                throw new Exception($"Invalid inspector expression accepted: {expression}");
        if (InspectorNumberExpression.TryEvaluate(null, 0, out _) ||
            InspectorNumberExpression.TryEvaluate("+=1", double.NaN, out _) ||
            InspectorNumberExpression.TryEvaluate("*=2", double.MaxValue, out _) ||
            !InspectorNumberExpression.TryEvaluate(new string('(', 16) + "1" + new string(')', 16), 0, out var nested) || nested != 1)
            throw new Exception("Inspector expression boundary");
        Console.WriteLine("Inspector numeric expressions: precedence, locale, relative operations, finite results, bounded input/depth PASS");
    }
}
