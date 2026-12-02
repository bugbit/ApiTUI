using ApiTUI.Application.Ports;
using ApiTUI.Domain;

namespace ApiTUI.Ui.Presentation;

internal sealed record WorkspaceNode(string Title, ApiRequest? Request, IReadOnlyList<WorkspaceNode> Children)
{
    public override string ToString() => Title;
}

internal static class WorkspaceTreeBuilder
{
    internal static IReadOnlyList<WorkspaceNode> Build(IApiWorkspaceReader reader) =>
        reader.GetCollections().Select(collection =>
            new WorkspaceNode(collection.Name.Value, null, Children(reader, collection.Id))).ToArray();

    private static WorkspaceNode[] Children(IApiWorkspaceReader reader, Identifier parent) =>
        reader.GetFolders(parent).Select(folder => new WorkspaceNode(folder.Name.Value, null, Children(reader, folder.Id)))
            .Concat(reader.GetRequests(parent).Select(request =>
                new WorkspaceNode($"{request.Method.ToString().ToUpperInvariant()} {request.Name.Value}", request, [])))
            .ToArray();
}
