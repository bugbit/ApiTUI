using ApiTUI.Application.Ports;
using ApiTUI.Common;
using ApiTUI.Domain;

namespace ApiTUI.Adapters.Persistence;

public sealed class DemoWorkspaceSeeder(IIdGenerator idGenerator, InMemoryApiStore store)
{
    public const string BaseUrl = "http://localhost:5080";
    public const string LoginBody = """{"username":"user2","password":"user2"}""";
    public const string TokenVarName = "token";
    public const string TokenVarOut = "Bearer {{response.json.token}}";

    private readonly IIdGenerator _idGenerator = idGenerator;
    private readonly InMemoryApiStore _store = store;

    public async Task<Result<Sample>> SeedAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = PrepareSample();
        if (result is Error error)
        {
            return error;
        }

        var sample = (Sample)result.Value;
        _store.Add(sample.Collection);
        _store.Add(sample.Environment);
        await _store.SaveAsync(sample.Login, cancellationToken);
        await _store.SaveAsync(sample.Tasks, cancellationToken);
        return sample;
    }

    private Result<Sample> PrepareSample()
    {
        var loginId = _idGenerator.NextApiRequestId();
        if (loginId is Error loginIdError)
        {
            return loginIdError;
        }

        var tasksId = _idGenerator.NextApiRequestId();
        if (tasksId is Error tasksIdError)
        {
            return tasksIdError;
        }

        var collectionId = _idGenerator.NextApiCollectionId();
        if (collectionId is Error collectionIdError)
        {
            return collectionIdError;
        }

        var environmentId = _idGenerator.NextApiEnvironmentId();
        if (environmentId is Error environmentIdError)
        {
            return environmentIdError;
        }

        // La URL se guarda como variable de la colección para probar la resolución de {{url}} al enviar.
        var urlName = VarName.Create("url");
        if (urlName is Error urlNameError)
        {
            return urlNameError;
        }

        var urlVariable = VarValue.Create((VarName)urlName.Value, new StringWithVars(BaseUrl));
        if (urlVariable is Error urlVariableError)
        {
            return urlVariableError;
        }

        var collection = ApiCollection.Create((ApiCollectionId)collectionId.Value, "TodoApi", [(VarValue)urlVariable.Value]);
        if (collection is Error collectionError)
        {
            return collectionError;
        }

        var tokenName = VarName.Create(TokenVarName);
        if (tokenName is Error tokenNameError)
        {
            return tokenNameError;
        }

        var tokenVariable = VarValue.Create((VarName)tokenName.Value, new StringWithVars(string.Empty));
        if (tokenVariable is Error tokenVariableError)
        {
            return tokenVariableError;
        }

        var environment = ApiEnvironment.Create((ApiEnvironmentId)environmentId.Value, "Demo", [(VarValue)tokenVariable.Value]);
        if (environment is Error environmentError)
        {
            return environmentError;
        }

        var tokenVarOut = VarValue.Create((VarName)tokenName.Value, new StringWithVars(TokenVarOut));
        if (tokenVarOut is Error tokenVarOutError)
        {
            return tokenVarOutError;
        }

        var accept = CreateJsonHeader("Accept");
        if (accept is Error acceptError)
        {
            return acceptError;
        }

        var contentType = CreateJsonHeader("Content-Type");
        if (contentType is Error contentTypeError)
        {
            return contentTypeError;
        }

        var login = ApiRequest.CreateInCollection((ApiRequestId)loginId.Value, (ApiCollectionId)collectionId.Value, "Login",
            RequestMethod.Post, new StringWithVars("{{url}}/login"), [(HeaderValue)accept.Value, (HeaderValue)contentType.Value],
            new StringWithVars(LoginBody), varsOut: [(VarValue)tokenVarOut.Value]);
        if (login is Error loginError)
        {
            return loginError;
        }

        var authorization = CreateHeader("Authorization", "{{token}}");
        if (authorization is Error authorizationError)
        {
            return authorizationError;
        }

        var tasks = ApiRequest.CreateInCollection((ApiRequestId)tasksId.Value, (ApiCollectionId)collectionId.Value, "Tasks",
            RequestMethod.Get, new StringWithVars("{{url}}/tasks"), [(HeaderValue)accept.Value, (HeaderValue)authorization.Value]);
        if (tasks is Error tasksError)
        {
            return tasksError;
        }



        return new Sample((ApiRequest)login.Value, (ApiRequest)tasks.Value, (ApiCollection)collection.Value, (ApiEnvironment)environment.Value);
    }

    private static Result<HeaderValue> CreateJsonHeader(string name) => CreateHeader(name, "application/json");

    private static Result<HeaderValue> CreateHeader(string name, string value)
    {
        return HeaderName.Create(name) switch
        {
            Error error => error,
            HeaderName headerName => HeaderValue.Create(headerName, new StringWithVars(value)),
        };
    }

    public sealed record Sample(ApiRequest Login, ApiRequest Tasks, ApiCollection Collection, ApiEnvironment Environment);
}
