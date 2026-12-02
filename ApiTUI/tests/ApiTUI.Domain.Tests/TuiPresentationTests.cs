using ApiTUI.Adapters.Identity;
using ApiTUI.Adapters.Persistence;
using ApiTUI.Application.Ports;
using ApiTUI.Application.SendApiRequest;
using ApiTUI.Common;
using ApiTUI.Localization;
using ApiTUI.Ui.Presentation;

namespace ApiTUI.Domain.Tests;

public sealed class TuiPresentationTests
{
    [Fact]
    public void HeaderFormat_RoundTripsNamesDuplicatesAndValues()
    {
        var name = HeaderName.Create("#Trace").AssertSuccess();
        var values = new string?[] { null, "", " x := \n\r\t\\\u0000😀 " };
        var headers = values.Select((value, index) =>
            HeaderValue.Create(name, new StringWithVars(value), index != 1).AssertSuccess()).ToArray();

        var text = EditorLineFormat.RenderHeaders(headers);

        Assert.StartsWith("#Trace:\n//#Trace: \n", text);
        Assert.Equal(headers, EditorLineFormat.ParseHeaders("\n " + "\r\n" + text).AssertSuccess());
    }

    [Theory]
    [InlineData("Header", UiMessageKeys.HeaderLineInvalid)]
    [InlineData("Bad Name: value", UiMessageKeys.HeaderLineInvalid)]
    [InlineData(@"Good: \p", UiMessageKeys.EditorEscapeInvalid)]
    [InlineData(@"Good: \u01", UiMessageKeys.EditorEscapeInvalid)]
    public void HeaderFormat_ReportsLine(string line, string code)
    {
        var error = EditorLineFormat.ParseHeaders("\n\n" + line).AssertFailure();

        Assert.Equal(code, error.Code);
        Assert.Equal(3, Assert.Single(error.Args));
    }

    [Fact]
    public void VarsFormat_RoundTripsNullEmptyEscapesAndEnabled()
    {
        var vars = new[] { Var("plain", null), Var("empty", ""), Var("multiline", "  \r\n{{response}}\\\t\u0001 ", false) };

        Assert.Equal(vars, EditorLineFormat.ParseVars(EditorLineFormat.RenderVars(vars)).AssertSuccess());
        var error = EditorLineFormat.ParseVars("name").AssertFailure();
        Assert.Equal(UiMessageKeys.VarOutLineInvalid, error.Code);
        Assert.Equal(1, Assert.Single(error.Args));
    }

    [Fact]
    public void RequestEditor_PreservesIdentityLocationAndUntouchedLists()
    {
        var ids = new GuidIdGenerator();
        var folder = ApiFolderId.Create("folder").AssertSuccess();
        var original = ApiRequest.CreateInFolder(ids.NextApiRequestId().AssertSuccess(), folder, "Request",
            headers: EditorLineFormat.ParseHeaders("#Trace: ").AssertSuccess(),
            varsOut: [Var("one", "\r\n"), Var("two", null, false)]).AssertSuccess();

        var initial = RequestEditorModel.FromRequest(original);
        var edited = (initial with { Url = "https://example.test", Method = RequestMethod.Post }).ToRequest(original).AssertSuccess();

        Assert.Equal(original.Id, edited.Id);
        Assert.Equal(folder, edited.FolderId);
        Assert.Same(original.Headers, edited.Headers);
        Assert.Same(original.VarsOut, edited.VarsOut);
        Assert.Same(original.Body, edited.Body);

        var changed = (initial with { VarsOutText = @"one = changed" + "\n//two =" }).ToRequest(original).AssertSuccess();
        Assert.Equal(new[] { Var("one", "changed"), Var("two", null, false) }, changed.VarsOut);
        Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<VarValue>>(
            (initial with { VarsOutText = "" }).ToRequest(original).AssertSuccess().VarsOut));
        Assert.Equal(DomainErrorCodes.VarValueListDuplicated,
            (initial with { VarsOutText = "one = x\none = y" }).ToRequest(original).AssertFailure().Code);

        var noOutputs = ApiRequest.CreateInFolder(ids.NextApiRequestId().AssertSuccess(), folder, "Other").AssertSuccess();
        Assert.Null(RequestEditorModel.FromRequest(noOutputs).ToRequest(noOutputs).AssertSuccess().VarsOut);
    }

    [Theory]
    [InlineData("Content-Type:application/json", "application/json")]
    [InlineData("Nombre:", null)]
    [InlineData("Nombre: ", "")]
    [InlineData("Nombre:  x ", " x ")]
    public void HeaderFormat_AllowsOptionalSeparatorSpace(string line, string? value)
    {
        Assert.Equal(value, Assert.Single(EditorLineFormat.ParseHeaders(line).AssertSuccess()).Value.Text);
    }

    [Theory]
    [InlineData("token=abc", "abc")]
    [InlineData("token =", null)]
    [InlineData("token = ", "")]
    public void VarsFormat_AllowsOptionalSeparatorSpace(string line, string? value)
    {
        Assert.Equal(value, Assert.Single(EditorLineFormat.ParseVars(line).AssertSuccess()).Value.Text);
    }

    [Fact]
    public void EditorFormat_RendersEmojiLiterallyAndEscapesUnpairedSurrogates()
    {
        var variable = Var("token", "😀:\uD800x\uDC00\u2028\u2029");

        var text = EditorLineFormat.RenderVars([variable]);

        Assert.Equal(@"token = 😀:\uD800x\uDC00\u2028\u2029", text);
        Assert.Equal(variable, Assert.Single(EditorLineFormat.ParseVars(text).AssertSuccess()));
    }

    [Fact]
    public void RequestEditor_DetectsAnyChangeComparedToLoadedRequest()
    {
        var request = ApiRequest.CreateInCollection(ApiRequestId.Create("request").AssertSuccess(),
            ApiCollectionId.Create("collection").AssertSuccess(), "Request").AssertSuccess();
        var initial = RequestEditorModel.FromRequest(request);

        Assert.False(initial.HasChangesComparedTo(request));
        Assert.True((initial with { Method = RequestMethod.Post }).HasChangesComparedTo(request));
        Assert.True((initial with { Url = "https://example.test" }).HasChangesComparedTo(request));
        Assert.True((initial with { HeadersText = "Accept:application/json" }).HasChangesComparedTo(request));
        Assert.True((initial with { BodyText = "{}" }).HasChangesComparedTo(request));
        Assert.True((initial with { VarsOutText = "token=abc" }).HasChangesComparedTo(request));
    }

    [Fact]
    public void ResponseModel_FormatsJsonAndReportsHeadersAndVars()
    {
        var messages = new Messages("en");
        var error = new Error(ErrorsReasons.InvalidInput, UiMessageKeys.HeaderLineInvalid, 2);
        var response = new ApiResponse(200, "OK", [new("Content-Type", "application/json")], """{"ok":true}""", TimeSpan.FromMilliseconds(42))
        {
            AssignedVars = [Var("value", "abc")],
            VarOutErrors = [new(VarName.Create("bad").AssertSuccess(), error)],
        };

        var view = ResponseViewModel.FromResult(response, messages);

        Assert.Equal("200 OK · 42 ms · 11 B", view.Status);
        Assert.Equal("{\n  \"ok\": true\n}", view.Body.ReplaceLineEndings("\n"));
        Assert.Equal("Content-Type: application/json", view.Headers);
        Assert.Contains("Variable value = abc", view.Vars);
        Assert.Contains("Invalid header on line 2.", view.Vars);
        var failed = ResponseViewModel.FromResult(error, messages);
        Assert.True(failed.IsError);
        Assert.Equal("Invalid header on line 2.", failed.Status);
    }

    [Theory]
    [InlineData(2, "4 B")]
    [InlineData(768, "1,5 KB")]
    [InlineData(524289, "1 MB")]
    public void ResponseModel_UsesUtf8SizeAndPreservesPlainText(int characters, string size)
    {
        var text = new string('é', characters);
        var response = new ApiResponse(200, "OK", [], text, TimeSpan.Zero);

        var model = ResponseViewModel.FromResult(response, new Messages("es"));

        Assert.EndsWith(size, model.Status);
        if (characters < 524289)
        {
            Assert.Equal(text, model.Body);
        }
        else
        {
            Assert.Contains("[Respuesta truncada]", model.Body);
        }
    }

    [Fact]
    public async Task Workspace_SeedsAndListsNestedRequestsAndReplacesById()
    {
        var ids = new GuidIdGenerator();
        var store = new InMemoryApiStore();
        var sample = (await new DemoWorkspaceSeeder(ids, store).SeedAsync(CancellationToken.None)).AssertSuccess();
        Assert.Equal("TodoApi", sample.Collection.Name.Value);
        Assert.Equal("Demo", Assert.Single(store.GetEnvironments()).Name.Value);
        Assert.Equal("", Assert.Single(sample.Environment.Variables).Value.Text);
        Assert.Equal("Bearer {{response.json.token}}", Assert.Single(
            Assert.IsAssignableFrom<IReadOnlyList<VarValue>>(sample.Login.VarsOut)).Value.Text);

        var root = ApiFolder.CreateInCollection(ApiFolderId.Create("root").AssertSuccess(), sample.Collection.Id, "Folder").AssertSuccess();
        var child = ApiFolder.CreateInFolder(ApiFolderId.Create("child").AssertSuccess(), root.Id, "Child").AssertSuccess();
        store.Add(root);
        store.Add(child);
        var request = ApiRequest.CreateInFolder(ids.NextApiRequestId().AssertSuccess(), child.Id, "Nested").AssertSuccess();
        await store.SaveAsync(request, CancellationToken.None);
        var edited = (RequestEditorModel.FromRequest(sample.Tasks) with { Method = RequestMethod.Head }).ToRequest(sample.Tasks).AssertSuccess();
        await store.SaveAsync(edited, CancellationToken.None);

        var tree = Assert.Single(WorkspaceTreeBuilder.Build(store));
        Assert.Equal(new[] { "Folder", "POST Login", "HEAD Tasks" }, tree.Children.Select(node => node.Title));
        Assert.Same(request, Assert.Single(Assert.Single(tree.Children[0].Children).Children).Request);
        Assert.Same(edited, store.GetRequests(sample.Collection.Id)[1]);
    }

    [Fact]
    public async Task SendController_SavesEditsRejectsConcurrentSendAndCanCancel()
    {
        var store = new InMemoryApiStore();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        var sample = (await new DemoWorkspaceSeeder(new GuidIdGenerator(), store).SeedAsync(token)).AssertSuccess();
        var sender = new BlockingSender();
        var controller = new SendController(store, new SendApiRequestUseCase(sender, TimeProvider.System, store, store, store,
            store, store, store), new Messages("en"));
        var edited = (RequestEditorModel.FromRequest(sample.Login) with { Url = "http://localhost:5080/updated" })
            .ToRequest(sample.Login).AssertSuccess();

        var pending = controller.SendAsync(edited, sample.Environment.Id, token);
        var captured = await sender.Entered.Task.WaitAsync(token);
        Assert.Equal("http://localhost:5080/updated", captured.Url.AbsoluteUri);
        Assert.Same(edited, store.GetRequests(sample.Collection.Id)[0]);
        Assert.Null(await controller.SendAsync(sample.Tasks, sample.Environment.Id, token));
        controller.Cancel();
        Assert.Equal("Request cancelled", (await pending)?.Status);
    }

    private static VarValue Var(string name, string? value, bool enabled = true) =>
        VarValue.Create(VarName.Create(name).AssertSuccess(), new StringWithVars(value), enabled).AssertSuccess();

    private sealed class BlockingSender : IHttpSender
    {
        internal TaskCompletionSource<HttpRequestData> Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Result<HttpResponseData>> SendAsync(HttpRequestData request, CancellationToken cancellationToken)
        {
            Entered.TrySetResult(request);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseData(200, "OK", [], "");
        }
    }
}
