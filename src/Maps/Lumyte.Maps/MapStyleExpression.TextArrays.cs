namespace Lumyte.Maps;

/// <summary>Bounded ordinal UTF-16 string-array operations without implicit element coercion.</summary>
public sealed partial class MapStyleExpression
{
    private static object SplitText(object? input, object? delimiter, Evaluation context)
    {
        if (input is not string text || delimiter is not string separator)
        {
            throw new InvalidOperationException("split requires string input and separator.");
        }

        Bounded(text);
        Bounded(separator);
        int count = separator.Length == 0 ? text.Length : 1;
        int copied = text.Length;
        if (separator.Length > 0)
        {
            int offset = 0;
            while (text.IndexOf(separator, offset, StringComparison.Ordinal) is int found && found >= 0)
            {
                if (++count > 4096)
                {
                    throw new InvalidOperationException("split exceeds4096 output elements.");
                }

                copied -= separator.Length;
                offset = found + separator.Length;
            }
        }

        if (count > 4096 || (context.Remaining -= count) < 0)
        {
            throw new InvalidOperationException("split exceeds array or evaluation capacity.");
        }

        if (context.ProgressBudget is { } budget && (budget.StringCharacters -= copied) < 0)
        {
            throw new InvalidOperationException("split exceeds cumulative string capacity.");
        }

        if ((context.RemainingCollectionBytes -= 64L + (32L * count) + (2L * copied)) < 0)
        {
            throw new InvalidOperationException("split exceeds cumulative text-array scratch capacity.");
        }

        object?[] result = new object?[count];
        int start = 0;
        for (int index = 0; index < count; index++)
        {
            if (separator.Length == 0)
            {
                // JavaScript split("") separates UTF-16 units, including lone surrogates.
                result[index] = text.Substring(index, 1);
                continue;
            }

            int end = index == count - 1 ? text.Length : text.IndexOf(separator, start, StringComparison.Ordinal);
            result[index] = text.Substring(start, end - start);
            start = end + separator.Length;
        }

        return Array.AsReadOnly(result);
    }

    private static string JoinText(object? input, object? delimiter, Evaluation context)
    {
        if (input is not IReadOnlyList<object?> values || delimiter is not string separator || values.Count > 4096)
        {
            throw new InvalidOperationException("join requires a bounded string array and string separator.");
        }

        Bounded(separator);
        if ((context.Remaining -= values.Count) < 0)
        {
            throw new InvalidOperationException("join exceeds evaluation capacity.");
        }

        long length = (long)Math.Max(0, values.Count - 1) * separator.Length;
        for (int index = 0; index < values.Count; index++)
        {
            if (values[index] is not string text)
            {
                throw new InvalidOperationException("join elements must be strings, without implicit conversion.");
            }

            length += Bounded(text).Length;
            if (length > 16384)
            {
                throw new InvalidOperationException("join exceeds string output capacity.");
            }
        }

        if (context.ProgressBudget is { } budget && length > budget.StringCharacters)
        {
            throw new InvalidOperationException("join exceeds cumulative string capacity before allocation.");
        }

        if ((context.RemainingCollectionBytes -= 64 + (2 * length)) < 0)
        {
            throw new InvalidOperationException("join exceeds cumulative text-array scratch capacity.");
        }

        return string.Create((int)length, (values, separator), static (output, state) =>
        {
            int offset = 0;
            for (int index = 0; index < state.values.Count; index++)
            {
                if (index > 0)
                {
                    state.separator.AsSpan().CopyTo(output[offset..]);
                    offset += state.separator.Length;
                }

                string text = (string)state.values[index]!;
                text.AsSpan().CopyTo(output[offset..]);
                offset += text.Length;
            }
        });
    }
}
