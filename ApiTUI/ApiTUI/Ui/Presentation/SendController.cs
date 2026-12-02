using ApiTUI.Application.Ports;
using ApiTUI.Application.SendApiRequest;
using ApiTUI.Common;
using ApiTUI.Domain;
using ApiTUI.Localization;

namespace ApiTUI.Ui.Presentation;

internal sealed class SendController(IApiRequestWriter writer, SendApiRequestUseCase sender, Messages messages)
{
    private readonly IApiRequestWriter _writer = writer;
    private readonly SendApiRequestUseCase _sender = sender;
    private readonly Messages _messages = messages;
    private readonly object _gate = new();
    private CancellationTokenSource? _active;

    internal async Task<ResponseViewModel?> SendAsync(ApiRequest request, ApiEnvironmentId? environmentId,
        CancellationToken cancellationToken)
    {
        CancellationTokenSource source;
        lock (_gate)
        {
            if (_active is not null)
            {
                return null;
            }

            _active = source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        }

        try
        {
            return await Task.Run(async () =>
            {
                await _writer.SaveAsync(request, source.Token).ConfigureAwait(false);
                var result = await _sender.ExecuteAsync(request, environmentId, source.Token).ConfigureAwait(false);
                return ResponseViewModel.FromResult(result, _messages);
            }, source.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            return new ResponseViewModel(_messages.Get(UiMessageKeys.RequestCancelled));
        }
        catch (Exception exception)
        {
            return new ResponseViewModel(_messages.Get(UiMessageKeys.UnexpectedError, exception.Message), IsError: true);
        }
        finally
        {
            lock (_gate)
            {
                _active = null;
                source.Dispose();
            }
        }
    }

    internal void Cancel()
    {
        lock (_gate)
        {
            _active?.Cancel();
        }
    }
}
