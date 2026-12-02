using ApiTUI.Adapters.Persistence;
using ApiTUI.Application.Ports;
using ApiTUI.Application.SendApiRequest;
using ApiTUI.Common;
using ApiTUI.Localization;
using ApiTUI.Ui.Presentation;
using ApiTUI.Ui.Views;
using Terminal.Gui.Views;
using TerminalApplication = Terminal.Gui.App.Application;

namespace ApiTUI;

public sealed class ApiTuiApp(SendApiRequestUseCase sender, IApiWorkspaceReader workspace, IApiRequestWriter writer,
    Messages messages, DemoWorkspaceSeeder seeder) : IApiTuiApp
{
    private readonly SendApiRequestUseCase _sender = sender;
    private readonly IApiWorkspaceReader _workspace = workspace;
    private readonly IApiRequestWriter _writer = writer;
    private readonly Messages _messages = messages;
    private readonly DemoWorkspaceSeeder _seeder = seeder;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var seed = await _seeder.SeedAsync(cancellationToken);
        if (seed is Error error)
        {
            Console.Error.WriteLine(_messages.Format(error));
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        Task pending;
        using (var app = TerminalApplication.Create())
        {
            app.Init();
            using var window = new MainWindow(app, _messages, new SendController(_writer, _sender, _messages),
                WorkspaceTreeBuilder.Build(_workspace), _workspace.GetEnvironments(), cancellationToken);
            using var stop = cancellationToken.Register(() => app.Invoke(window.RequestHostStop));
            try
            {
                app.Run(window, exception =>
                {
                    MessageBox.ErrorQuery(app, _messages.Get(UiMessageKeys.ErrorTitle),
                        _messages.Get(UiMessageKeys.UnexpectedError, exception.Message), _messages.Get(UiMessageKeys.Ok));
                    return true;
                });
            }
            finally
            {
                window.StopSending();
                pending = window.PendingSend;
            }
        }

        await pending.ConfigureAwait(false);
    }
}
