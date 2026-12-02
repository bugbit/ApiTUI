namespace ApiTUI.Application.Ports;

public interface IApiTuiApp
{
    Task RunAsync(CancellationToken cancellationToken);
}
