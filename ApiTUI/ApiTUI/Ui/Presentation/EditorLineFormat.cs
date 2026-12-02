using System.Globalization;
using System.Text;
using ApiTUI.Common;
using ApiTUI.Domain;
using ApiTUI.Localization;

namespace ApiTUI.Ui.Presentation;

internal static class EditorLineFormat
{
    internal static string RenderHeaders(IEnumerable<HeaderValue> entries) =>
        string.Join('\n', entries.Select(entry => Render(entry.Name.ToString(), ":", entry.Value.Text, entry.Enabled)));

    internal static string RenderVars(IEnumerable<VarValue> entries) =>
        string.Join('\n', entries.Select(entry => Render(entry.Name.Value, " =", entry.Value.Text, entry.Enabled)));

    internal static Result<IReadOnlyList<HeaderValue>> ParseHeaders(string text) =>
        Parse<HeaderValue>(text, ':', UiMessageKeys.HeaderLineInvalid, (name, value, enabled) =>
            HeaderName.Create(name) is HeaderName valid ? HeaderValue.Create(valid, value, enabled) : default);

    internal static Result<IReadOnlyList<VarValue>> ParseVars(string text) =>
        Parse<VarValue>(text, '=', UiMessageKeys.VarOutLineInvalid, (name, value, enabled) =>
            VarName.Create(name) is VarName valid ? VarValue.Create(valid, value, enabled) : default);

    private static string Render(string name, string separator, string? value, bool enabled) =>
        (enabled ? "" : "//") + name + separator + (value is null ? "" : " " + Escape(value));

    private static string Escape(string value)
    {
        var output = new StringBuilder();
        for (var index = 0; index < value.Length; index++)
        {
            var character = value[index];
            if (index + 1 < value.Length && char.IsSurrogatePair(character, value[index + 1]))
            {
                output.Append(character).Append(value[++index]);
                continue;
            }

            output.Append(character switch
            {
                '\\' => @"\\",
                '\n' => @"\n",
                '\r' => @"\r",
                '\t' => @"\t",
                _ when char.IsControl(character) || char.IsSurrogate(character) || character is '\u2028' or '\u2029' =>
                    @"\u" + ((int)character).ToString("X4", CultureInfo.InvariantCulture),
                _ => character.ToString(),
            });
        }

        return output.ToString();
    }

    private static Result<IReadOnlyList<T>> Parse<T>(string text, char separator, string invalidLine,
        Func<string, StringWithVars, bool, Result<T>> create)
    {
        var entries = new List<T>();
        using var reader = new StringReader(text);
        for (var number = 1; reader.ReadLine() is { } line; number++)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var enabled = !line.StartsWith("//", StringComparison.Ordinal);
            var contents = enabled ? line : line[2..];
            var split = contents.IndexOf(separator);
            if (split < 0)
            {
                return new Error(ErrorsReasons.InvalidInput, invalidLine, number);
            }

            var name = contents[..split];
            if (separator == '=' && name.EndsWith(' '))
            {
                name = name[..^1];
            }

            var tail = contents[(split + 1)..];
            string? value = null;
            if (tail.Length > 0 && !TryUnescape(tail.AsSpan(tail[0] == ' ' ? 1 : 0), out value))
            {
                return new Error(ErrorsReasons.InvalidInput, UiMessageKeys.EditorEscapeInvalid, number);
            }

            if (create(name, new StringWithVars(value), enabled) is not T entry)
            {
                return new Error(ErrorsReasons.InvalidInput, invalidLine, number);
            }

            entries.Add(entry);
        }

        return entries.AsReadOnly();
    }

    private static bool TryUnescape(ReadOnlySpan<char> input, out string? value)
    {
        var output = new StringBuilder();
        value = null;
        for (var index = 0; index < input.Length; index++)
        {
            var character = input[index];
            if (character != '\\')
            {
                output.Append(character);
                continue;
            }

            if (++index == input.Length)
            {
                return false;
            }

            switch (input[index])
            {
                case '\\': output.Append('\\'); break;
                case 'n': output.Append('\n'); break;
                case 'r': output.Append('\r'); break;
                case 't': output.Append('\t'); break;
                case 'u' when index + 4 < input.Length &&
                    ushort.TryParse(input.Slice(index + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code):
                    output.Append((char)code);
                    index += 4;
                    break;
                default: return false;
            }
        }

        value = output.ToString();
        return true;
    }
}
