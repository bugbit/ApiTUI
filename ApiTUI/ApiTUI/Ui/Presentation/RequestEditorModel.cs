using ApiTUI.Common;
using ApiTUI.Domain;

namespace ApiTUI.Ui.Presentation;

internal sealed record RequestEditorModel(
    RequestMethod Method, string Url, string HeadersText, string BodyText, string VarsOutText)
{
    internal static RequestEditorModel FromRequest(ApiRequest request) =>
        new(request.Method, request.Url.Text ?? "", EditorLineFormat.RenderHeaders(request.Headers),
            request.Body.Text ?? "", EditorLineFormat.RenderVars(request.VarsOut ?? []));

    internal bool HasChangesComparedTo(ApiRequest original) => this != FromRequest(original);

    internal Result<ApiRequest> ToRequest(ApiRequest original)
    {
        var initial = FromRequest(original);
        var headers = original.Headers;
        if (HeadersText != initial.HeadersText)
        {
            var parsed = EditorLineFormat.ParseHeaders(HeadersText);
            if (parsed is Error error)
            {
                return error;
            }

            headers = (IReadOnlyList<HeaderValue>)parsed.Value;
        }

        var vars = original.VarsOut;
        if (VarsOutText != initial.VarsOutText)
        {
            var parsed = EditorLineFormat.ParseVars(VarsOutText);
            if (parsed is Error error)
            {
                return error;
            }

            vars = (IReadOnlyList<VarValue>)parsed.Value;
            if (original.VarsOut is null && vars.Count == 0)
            {
                vars = null;
            }
        }

        return original.WithEditorValues(Method,
            Url == initial.Url ? original.Url : new StringWithVars(Url), headers,
            BodyText == initial.BodyText ? original.Body : new StringWithVars(BodyText), vars);
    }
}
