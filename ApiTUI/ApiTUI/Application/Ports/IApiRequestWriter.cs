using ApiTUI.Domain;

namespace ApiTUI.Application.Ports;

public interface IApiRequestWriter
{
    Task SaveAsync(ApiRequest request, CancellationToken cancellationToken);
}
