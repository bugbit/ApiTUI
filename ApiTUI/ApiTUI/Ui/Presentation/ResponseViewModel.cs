using System.Globalization;
using System.Text;
using System.Text.Json;
using ApiTUI.Application.SendApiRequest;
using ApiTUI.Common;
using ApiTUI.Localization;

namespace ApiTUI.Ui.Presentation;

internal sealed record ResponseViewModel(string Status, string Body = "", string Headers = "", string Vars = "", int? StatusCode = null, bool IsError = false)
{
    private const int BodyLimit = 1024 * 1024;

    internal static ResponseViewModel FromResult(Result<ApiResponse> result, Messages messages)
    {
        if (result is Error error)
        {
            return new ResponseViewModel(messages.Format(error), IsError: true);
        }

        var response = (ApiResponse)result.Value;
        var bytes = Encoding.UTF8.GetByteCount(response.Body);
        var body = bytes <= BodyLimit ? FormatBody(response.Body) : response.Body;
        if (Encoding.UTF8.GetByteCount(body) > BodyLimit)
        {
            var end = 0;
            var size = 0;
            foreach (var rune in body.EnumerateRunes())
            {
                if (size + rune.Utf8SequenceLength > BodyLimit)
                {
                    break;
                }

                size += rune.Utf8SequenceLength;
                end += rune.Utf16SequenceLength;
            }

            body = body[..end] + Environment.NewLine + messages.Get(UiMessageKeys.Truncated);
        }

        var vars = response.AssignedVars.Select(variable => messages.Get(UiMessageKeys.VariableValue,
            variable.Name.Value, variable.Value.Text ?? ""))
            .Concat(response.VarOutErrors.Select(error => messages.Get(UiMessageKeys.VarOutFailed,
                error.Name.Value, messages.Format(error.Error))));
        var status = $"{response.StatusCode} {response.ReasonPhrase}".TrimEnd();
        return new ResponseViewModel(
            $"{status} · {messages.Get(UiMessageKeys.Milliseconds, (long)response.Duration.TotalMilliseconds)} · {Size(bytes, messages)}",
            body, string.Join(Environment.NewLine, response.Headers.Select(header => $"{header.Key}: {header.Value}")),
            string.Join(Environment.NewLine, vars), response.StatusCode);
    }

    private static string Size(int count, Messages messages)
    {
        var (number, unit) = count switch
        {
            >= BodyLimit => (count / (double)BodyLimit, UiMessageKeys.Megabytes),
            >= 1024 => (count / 1024d, UiMessageKeys.Kilobytes),
            _ => ((double)count, UiMessageKeys.Bytes),
        };
        var culture = (NumberFormatInfo)CultureInfo.InvariantCulture.NumberFormat.Clone();
        culture.NumberDecimalSeparator = messages.Language == "es" ? "," : ".";
        return messages.Get(unit, number.ToString("0.#", culture));
    }

    private static string FormatBody(string text)
    {
        try
        {
            using var json = JsonDocument.Parse(text);
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            {
                json.RootElement.WriteTo(writer);
            }

            return Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException)
        {
            return text;
        }
    }
}
