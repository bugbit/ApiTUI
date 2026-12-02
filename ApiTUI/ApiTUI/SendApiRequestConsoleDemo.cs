using ApiTUI.Adapters.Persistence;
using ApiTUI.Application.Ports;
using ApiTUI.Application.SendApiRequest;
using ApiTUI.Common;
using ApiTUI.Domain;
using ApiTUI.Localization;

namespace ApiTUI;

// Prueba provisional por consola del caso de uso de envío.
// Hace login y consulta las tareas en la TodoApi local de ApiTUI/samples/TodoApi.
public sealed class SendApiRequestConsoleDemo(SendApiRequestUseCase sendApiRequest, DemoWorkspaceSeeder seeder, Messages messages, InMemoryApiStore store) : IApiTuiApp
{
    public const string BaseUrl = DemoWorkspaceSeeder.BaseUrl;
    public const string LoginUrl = BaseUrl + "/login";
    public const string TasksUrl = BaseUrl + "/tasks";
    public const string LoginBody = DemoWorkspaceSeeder.LoginBody;
    public const string TokenVarName = DemoWorkspaceSeeder.TokenVarName;
    public const string TokenVarOut = DemoWorkspaceSeeder.TokenVarOut;

    private readonly SendApiRequestUseCase _sendApiRequest = sendApiRequest;
    private readonly DemoWorkspaceSeeder _seeder = seeder;
    private readonly Messages _messages = messages;
    private readonly InMemoryApiStore _store = store;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var sampleResult = await _seeder.SeedAsync(cancellationToken);
        if (sampleResult is Error requestError)
        {
            WriteError(requestError);
            return;
        }

        var (login, tasks, _, environment) = (DemoWorkspaceSeeder.Sample)sampleResult.Value;
        var environmentId = environment.Id;
        Console.WriteLine(_messages.Get(UiMessageKeys.Request, $"POST {LoginUrl}"));
        var result = await _sendApiRequest.ExecuteAsync(login, environmentId, cancellationToken);
        if (result is Error resultError)
        {
            WriteError(resultError);
            return;
        }

        var response = (ApiResponse)result.Value;
        WriteResponse(response);

        foreach (var (name, error) in response.VarOutErrors)
        {
            Console.WriteLine(_messages.Get(UiMessageKeys.VarOutFailed, name.Value, _messages.Format(error)));
        }

        var updatedEnvironment = await _store.FindAsync(environmentId, cancellationToken);
        var token = updatedEnvironment?.Variables.FirstOrDefault(variable => variable.Name.Value == TokenVarName);
        Console.WriteLine(_messages.Get(UiMessageKeys.VariableValue, TokenVarName, token?.Value.Text ?? string.Empty));

        Console.WriteLine(_messages.Get(UiMessageKeys.Request, $"GET {TasksUrl}"));
        var tasksResult = await _sendApiRequest.ExecuteAsync(tasks, environmentId, cancellationToken);
        if (tasksResult is Error tasksError)
        {
            WriteError(tasksError);
            return;
        }

        WriteResponse((ApiResponse)tasksResult.Value);
    }

    private void WriteResponse(ApiResponse response)
    {
        Console.WriteLine(_messages.Get(UiMessageKeys.ResponseStatus, $"{response.StatusCode} {response.ReasonPhrase}".TrimEnd()));
        Console.WriteLine(_messages.Get(UiMessageKeys.ResponseDuration, (long)response.Duration.TotalMilliseconds));
        Console.WriteLine(_messages.Get(UiMessageKeys.ResponseHeaders));
        foreach (var (name, value) in response.Headers)
        {
            Console.WriteLine($"  {name}: {value}");
        }

        Console.WriteLine(_messages.Get(UiMessageKeys.ResponseBody));
        Console.WriteLine(response.Body);
    }

    private void WriteError(Error error) => Console.WriteLine(_messages.Get(UiMessageKeys.RequestFailed, _messages.Format(error)));
}
