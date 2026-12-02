using System.Collections.ObjectModel;
using ApiTUI.Common;
using ApiTUI.Domain;
using ApiTUI.Localization;
using ApiTUI.Ui.Presentation;
using Terminal.Gui.App;
using Terminal.Gui.Drawing;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace ApiTUI.Ui.Views;

internal sealed class MainWindow : Window
{
    private static readonly RequestMethod[] Methods = Enum.GetValues<RequestMethod>();
    private readonly IApplication _app;
    private readonly Messages _messages;
    private readonly SendController _controller;
    private readonly CancellationToken _cancellationToken;
    private readonly ApiEnvironment[] _environments;
    private readonly TreeView<WorkspaceNode> _tree;
    private readonly DropDownList _environment;
    private readonly DropDownList _method;
    private readonly TextField _url = new();
    private readonly View _headers = Editor();
    private readonly View _body = Editor();
    private readonly View _vars = Editor();
    private readonly Label _status = new() { Width = Dim.Fill() };
    private readonly View _responseBody = Editor(true);
    private readonly View _responseHeaders = Editor(true);
    private readonly View _responseVars = Editor(true);
    private readonly Button _send;
    private readonly View _requestPanel;
    private readonly Dictionary<ApiRequestId, ApiRequest> _saved = new();
    private readonly object _lifetime = new();
    private bool _closed;
    private bool _quitPromptPending;
    private bool _quitApproved;
    private ApiRequest? _request;

    internal Task PendingSend { get; private set; } = Task.CompletedTask;

    internal MainWindow(IApplication app, Messages messages, SendController controller,
        IReadOnlyList<WorkspaceNode> nodes, IReadOnlyList<ApiEnvironment> environments, CancellationToken cancellationToken)
    {
        _app = app;
        _messages = messages;
        _controller = controller;
        _cancellationToken = cancellationToken;
        _environments = environments.ToArray();
        Title = "ApiTUI";
        Width = Dim.Fill();
        Height = Dim.Fill();

        var quit = Terminal.Gui.App.Application.GetDefaultKey(Command.Quit);
        var menus = new MenuBar([
            Menu(G(UiMessageKeys.FileMenu), new MenuItem { Title = G(UiMessageKeys.Quit), Action = () => _app.RequestStop(this) }),
            Menu(G(UiMessageKeys.RequestMenu), new MenuItem(G(UiMessageKeys.Send), Key.F5, StartSend),
                new MenuItem(G(UiMessageKeys.Cancel), Key.F6, Cancel)),
            Menu(G(UiMessageKeys.HelpMenu), new MenuItem { Title = G(UiMessageKeys.Shortcuts),
                Action = () => MessageBox.Query(_app, G(UiMessageKeys.Shortcuts), _messages.Get(UiMessageKeys.ShortcutHelp, quit), G(UiMessageKeys.Ok)) }),
        ]);

        var envLabel = new Label { Text = G(UiMessageKeys.Environment), X = 0, Y = 1 };
        _environment = Dropdown([G(UiMessageKeys.NoEnvironment), .. _environments.Select(item => item.Name.Value)]);
        _environment.X = Pos.Right(envLabel) + 1;
        _environment.Y = 1;
        _environment.Width = Dim.Fill();
        _environment.Text = _environments.Length == 1 ? _environments[0].Name.Value : G(UiMessageKeys.NoEnvironment);

        var statusBar = new StatusBar([
            new Shortcut(Key.F5, G(UiMessageKeys.Send), StartSend),
            new Shortcut(Key.F6, G(UiMessageKeys.Cancel), Cancel),
            new Shortcut(Key.F2, G(UiMessageKeys.Collections), () => _tree?.SetFocus()),
            new Shortcut(Key.Empty, _messages.Get(UiMessageKeys.QuitShortcut, quit), () => _app.RequestStop(this)),
        ])
        { Y = Pos.AnchorEnd(1) };

        var content = new View { Y = 2, Width = Dim.Fill(), Height = Dim.Fill(1), CanFocus = true };
        var collections = new FrameView { Title = G(UiMessageKeys.Collections), Width = Dim.Func(_ => Math.Max(16, content.Viewport.Width / 4), content), Height = Dim.Fill(), CanFocus = true };
        _tree = new TreeView<WorkspaceNode>(new DelegateTreeBuilder<WorkspaceNode>(node => node.Children, node => node.Children.Count > 0))
        {
            Width = Dim.Fill(),
            Height = Dim.Fill(),
            AspectGetter = node => node.Request is { } request && _saved.TryGetValue(request.Id, out var saved)
                ? $"{saved.Method.ToString().ToUpperInvariant()} {saved.Name.Value}" : node.Title,
        };
        _tree.AddObjects(nodes);
        foreach (var node in nodes)
        {
            _tree.Expand(node);
        }

        _tree.SelectionChanged += (_, _) => LoadSelection();
        collections.Add(_tree);

        var right = new View { X = Pos.Right(collections), Width = Dim.Fill(), Height = Dim.Fill(), CanFocus = true };
        _requestPanel = new FrameView { Title = G(UiMessageKeys.RequestPanel), Width = Dim.Fill(), Height = Dim.Percent(50), CanFocus = true };
        var response = new FrameView { Title = G(UiMessageKeys.ResponsePanel), Y = Pos.Bottom(_requestPanel), Width = Dim.Fill(), Height = Dim.Fill(), CanFocus = true };

        _method = Dropdown(Methods.Select(method => method.ToString().ToUpperInvariant()));
        _method.Width = 11;
        _method.Title = G(UiMessageKeys.Method);
        _send = new Button { Text = G(UiMessageKeys.Send), X = Pos.AnchorEnd(16), Width = 16, ShadowStyle = ShadowStyles.None };
        _send.Accepting += (_, _) => StartSend();
        _url.Title = G(UiMessageKeys.Url);
        _url.X = Pos.Right(_method) + 1;
        _url.Width = Dim.Fill(17);

        var editors = MakeTabs(1, WithHelp(_headers, UiMessageKeys.HeadersTab, UiMessageKeys.HeaderHelp),
            Page(_body, UiMessageKeys.BodyTab), WithHelp(_vars, UiMessageKeys.VarsTab, UiMessageKeys.VarsHelp));
        var responses = MakeTabs(1, Page(_responseBody, UiMessageKeys.BodyTab),
            Page(_responseHeaders, UiMessageKeys.HeadersTab), Page(_responseVars, UiMessageKeys.VarsTab));
        _requestPanel.Add(_method, _url, _send, editors);
        response.Add(_status, responses);
        right.Add(_requestPanel, response);
        content.Add(collections, right);
        Add(menus, envLabel, _environment, content, statusBar);
        _tree.SelectedObject = nodes.SelectMany(node => node.Children).FirstOrDefault(node => node.Request is not null);
        LoadSelection();
        _tree.SetFocus();
        IsRunningChanging += OnRunningChanging;
    }

    internal void StopSending()
    {
        lock (_lifetime)
        {
            _closed = true;
        }

        Cancel();
    }

    private void LoadSelection()
    {
        _request = _tree.SelectedObject?.Request;
        if (_request is { } original && _saved.TryGetValue(original.Id, out var updated))
        {
            _request = updated;
        }

        _requestPanel.Enabled = _request is not null;
        if (_request is null)
        {
            return;
        }

        var editor = RequestEditorModel.FromRequest(_request);
        _method.Text = editor.Method.ToString().ToUpperInvariant();
        _url.Text = editor.Url;
        _headers.Text = editor.HeadersText;
        _body.Text = editor.BodyText;
        _vars.Text = editor.VarsOutText;
    }

    private RequestEditorModel ReadEditor(ApiRequest original)
    {
        var method = Enum.TryParse<RequestMethod>(_method.Text, ignoreCase: true, out var selected) ? selected : original.Method;
        return new RequestEditorModel(method, _url.Text, _headers.Text, _body.Text, _vars.Text);
    }

    private void OnRunningChanging(object? sender, CancelEventArgs<bool> args)
    {
        if (args.NewValue || _quitApproved || _cancellationToken.IsCancellationRequested)
        {
            return;
        }

        if (_quitPromptPending)
        {
            args.Cancel = true;
            return;
        }

        if (_request is not { } original || !ReadEditor(original).HasChangesComparedTo(original))
        {
            return;
        }

        args.Cancel = true;
        _quitPromptPending = true;
        // Abre el diálogo después de que termine el intento de cierre actual.
        _app.AddTimeout(TimeSpan.Zero, ConfirmQuit);
    }

    private bool ConfirmQuit()
    {
        try
        {
            var confirmed = !_cancellationToken.IsCancellationRequested &&
                MessageBox.Query(_app, G(UiMessageKeys.Quit), G(UiMessageKeys.UnsentChanges),
                    G(UiMessageKeys.Yes), G(UiMessageKeys.No)) == 0;
            if (confirmed || _cancellationToken.IsCancellationRequested)
            {
                _quitApproved = true;
                _app.RequestStop(this);
            }
        }
        finally
        {
            _quitPromptPending = false;
        }

        return false;
    }

    internal void RequestHostStop()
    {
        if (_quitPromptPending && _app.TopRunnableView != this)
        {
            _app.RequestStop();
            return;
        }

        _app.RequestStop(this);
    }

    private void StartSend()
    {
        if (_request is not { } original || !_send.Enabled || !PendingSend.IsCompleted || _cancellationToken.IsCancellationRequested)
        {
            return;
        }

        var editor = ReadEditor(original);
        var edited = editor.ToRequest(original);
        if (edited is Error error)
        {
            ShowResponse(new ResponseViewModel(_messages.Format(error), IsError: true));
            return;
        }

        var environment = _environments.FirstOrDefault(item => item.Name.Value == _environment.Text)?.Id;
        _send.Text = G(UiMessageKeys.Sending);
        _send.Enabled = false;
        PendingSend = SendAndDisplayAsync((ApiRequest)edited.Value,
            editor, environment, _cancellationToken);
    }

    private async Task SendAndDisplayAsync(ApiRequest request, RequestEditorModel submitted, ApiEnvironmentId? environment,
        CancellationToken cancellationToken)
    {
        var response = await _controller.SendAsync(request, environment, cancellationToken).ConfigureAwait(false);
        lock (_lifetime)
        {
            if (_closed)
            {
                return;
            }

            _app.Invoke(() =>
            {
                if (_closed)
                {
                    return;
                }

                _saved[request.Id] = request;
                if (_request?.Id == request.Id)
                {
                    var current = ReadEditor(request);
                    var canonical = RequestEditorModel.FromRequest(request);
                    if (current.HeadersText == submitted.HeadersText && current.HeadersText != canonical.HeadersText)
                    {
                        _headers.Text = canonical.HeadersText;
                    }

                    if (current.VarsOutText == submitted.VarsOutText && current.VarsOutText != canonical.VarsOutText)
                    {
                        _vars.Text = canonical.VarsOutText;
                    }

                    _request = request;
                }

                _tree.SetNeedsDraw();
                _send.Text = G(UiMessageKeys.Send);
                _send.Enabled = true;
                if (response is not null)
                {
                    ShowResponse(response);
                }
            });
        }
    }

    private void Cancel() => _controller.Cancel();

    private void ShowResponse(ResponseViewModel response)
    {
        _status.Text = response.Status;
        _status.SetScheme(new Scheme
        {
            Normal = new Terminal.Gui.Drawing.Attribute(
            response.IsError || response.StatusCode >= 400 ? Color.Red :
            response.StatusCode is >= 200 and < 300 ? Color.Green : Color.White, Color.Black)
        });
        _responseBody.Text = response.IsError ? response.Status : response.Body;
        _responseHeaders.Text = response.Headers;
        _responseVars.Text = response.Vars;
    }

    private string G(string key) => _messages.Get(key);

    private static MenuItem Menu(string title, params MenuItem[] items) => new MenuBarItem(title, items);

    private static DropDownList Dropdown(IEnumerable<string> items) =>
        new() { Source = new ListWrapper<string>(new ObservableCollection<string>(items)) };

    // Las páginas se muestran también cuando el foco está en el árbol.
    private static View MakeTabs(int y, params View[] pages)
    {
        var container = new View { Y = y, Width = Dim.Fill(), Height = Dim.Fill(), CanFocus = true };
        var buttons = new List<Button>();
        foreach (var page in pages)
        {
            var button = new Button
            {
                Text = page.Title,
                X = buttons.Count == 0 ? 0 : Pos.Right(buttons[^1]),
                ShadowStyle = ShadowStyles.None,
            };
            buttons.Add(button);
            button.Accepting += (_, _) => Select(page);
            container.Add(button);
        }

        foreach (var page in pages)
        {
            page.Y = 1;
            page.Visible = page == pages[0];
            container.Add(page);
        }

        return container;

        void Select(View selected)
        {
            foreach (var page in pages)
            {
                page.Visible = page == selected;
            }

            selected.SetFocus();
        }
    }

    private static View Editor(bool readOnly = false)
    {
        // El sustituto de TextView requiere otra dependencia. Se conserva el control incluido.
#pragma warning disable CS0618
        return new TextView { Width = Dim.Fill(), Height = Dim.Fill(), ReadOnly = readOnly };
#pragma warning restore CS0618
    }

    private View Page(View view, string title)
    {
        view.Title = G(title);
        return view;
    }

    private View WithHelp(View editor, string title, string help)
    {
        var page = new View { Title = G(title), Width = Dim.Fill(), Height = Dim.Fill(), CanFocus = true };
        var label = new Label { Text = G(help) + "\n" + G(UiMessageKeys.NullHelp), Width = Dim.Fill(), Height = 2 };
        editor.Y = 2;
        page.Add(label, editor);
        return page;
    }
}
