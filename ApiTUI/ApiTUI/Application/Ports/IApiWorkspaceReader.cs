using ApiTUI.Domain;

namespace ApiTUI.Application.Ports;

public interface IApiWorkspaceReader
{
    IReadOnlyList<ApiCollection> GetCollections();
    IReadOnlyList<ApiEnvironment> GetEnvironments();
    IReadOnlyList<ApiFolder> GetFolders(Identifier parentId);
    IReadOnlyList<ApiRequest> GetRequests(Identifier parentId);
}
