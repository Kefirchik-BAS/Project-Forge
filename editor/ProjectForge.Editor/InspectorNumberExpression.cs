using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Evaluates bounded numeric inspector expressions, without interpreting executable code or project names.</summary>
internal static class InspectorNumberExpression
{
    internal const int MaximumLength = 256;
    private const int MaximumDepth = 16;

    /// <summary>Parse arithmetic or a relative assignment against the field's exact authored value.</summary>
    internal static bool TryEvaluate(string? input, double current, out double result)
    {
        result = 0;
        if (input is null || input.Length > MaximumLength) return false;
        string text = input.Trim();
        char relative = text.Length >= 2 && text[1] == '=' && "+-*/".Contains(text[0]) ? text[0] : '\0';
        var parser = new Parser(text, relative == '\0' ? 0 : 2);
        if (!parser.TrySum(0, out var value) || !parser.AtEnd) return false;
        if (relative != '\0' && (!double.IsFinite(current) || !TryBinary(current, relative, value, out value))) return false;
        result = value;
        return true;
    }

    /// <summary>Reject division by zero and non-finite intermediate results, not just the final value.</summary>
    private static bool TryBinary(double left, char op, double right, out double value)
    {
        value = op switch
        {
            '+' => left + right,
            '-' => left - right,
            '*' => left * right,
            '/' when right != 0 => left / right,
            _ => double.NaN
        };
        return double.IsFinite(value);
    }

    private sealed class Parser(string text, int start)
    {
        private int _index = start;

        /// <summary>Only trailing whitespace may follow a complete arithmetic expression.</summary>
        internal bool AtEnd { get { SkipWhitespace(); return _index == text.Length; } }

        /// <summary>Skip whitespace between grammar tokens.</summary>
        private void SkipWhitespace()
        {
            while (_index < text.Length && char.IsWhiteSpace(text[_index])) _index++;
        }

        /// <summary>Consume one operator from the allowed set at the current position.</summary>
        private bool TryOperator(string allowed, out char op)
        {
            SkipWhitespace();
            op = _index < text.Length ? text[_index] : '\0';
            if (!allowed.Contains(op)) return false;
            _index++;
            return true;
        }

        /// <summary>Addition/subtraction are left-associative and evaluated after products.</summary>
        internal bool TrySum(int depth, out double value)
        {
            if (!TryProduct(depth, out value)) return false;
            while (TryOperator("+-", out var op))
                if (!TryProduct(depth, out var right) || !TryBinary(value, op, right, out value)) return false;
            return true;
        }

        /// <summary>Multiplication and division bind more tightly than addition/subtraction.</summary>
        private bool TryProduct(int depth, out double value)
        {
            if (!TryFactor(depth, out value)) return false;
            while (TryOperator("*/", out var op))
                if (!TryFactor(depth, out var right) || !TryBinary(value, op, right, out value)) return false;
            return true;
        }

        /// <summary>Handle signs and parentheses with an explicit recursion limit.</summary>
        private bool TryFactor(int depth, out double value)
        {
            value = 0;
            if (depth > MaximumDepth) return false;
            if (TryOperator("+-", out var sign))
            {
                if (!TryFactor(depth + 1, out value)) return false;
                if (sign == '-') value = -value;
                return true;
            }
            if (TryOperator("(", out _))
                return TrySum(depth + 1, out value) && TryOperator(")", out _);
            return TryNumber(out value);
        }

        /// <summary>Scan a decimal literal with optional exponent, supporting dot or comma as decimal separator.</summary>
        private bool TryNumber(out double value)
        {
            value = 0;
            SkipWhitespace();
            int begin = _index;
            bool hasDigits = ReadDigits();
            if (_index < text.Length && text[_index] is '.' or ',')
            {
                _index++;
                hasDigits |= ReadDigits();
            }
            if (!hasDigits) return false;
            if (_index < text.Length && text[_index] is 'e' or 'E')
            {
                _index++;
                if (_index < text.Length && text[_index] is '+' or '-') _index++;
                if (!ReadDigits()) return false;
            }
            string literal = text[begin.._index].Replace(',', '.');
            return double.TryParse(literal, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);
        }

        /// <summary>Read ASCII digits only, to match the invariant numeric parser.</summary>
        private bool ReadDigits()
        {
            int begin = _index;
            while (_index < text.Length && text[_index] is >= '0' and <= '9') _index++;
            return _index != begin;
        }
    }
}
