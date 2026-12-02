using ApiTUI.Application.Ports;

namespace ApiTUI;

public class ApiTuiApp : IApiTuiApp
{
    public Task RunAsync(CancellationToken cancellationToken)
    {
        // Implementation for running the API app asynchronously
        return Task.CompletedTask;
    }
}
