using ApiTUI.Adapters.Identity;
using ApiTUI.Adapters.Http;
using ApiTUI.Adapters.Persistence;
using ApiTUI.Application.Ports;
using ApiTUI.Application.SendApiRequest;
using ApiTUI.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace ApiTUI;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddApiTui(this IServiceCollection services, string? language = null, bool demo = false)
    {
        services
            .AddSingleton(new Messages(language))
            .AddSingleton<IIdGenerator, GuidIdGenerator>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(_ => new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
            {
                Timeout = Timeout.InfiniteTimeSpan,
            })
            .AddSingleton(new HttpSenderOptions(TimeSpan.FromSeconds(100)))
            .AddSingleton<IHttpSender, HttpClientSender>()
            .AddSingleton<InMemoryApiStore>()
            .AddSingleton<IApiEnvironmentReader>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiCollectionReader>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiFolderReader>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiEnvironmentWriter>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiCollectionWriter>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiFolderWriter>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiWorkspaceReader>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<IApiRequestWriter>(provider => provider.GetRequiredService<InMemoryApiStore>())
            .AddSingleton<DemoWorkspaceSeeder>()
            .AddSingleton<SendApiRequestUseCase>();

        return demo ? services.AddSingleton<IApiTuiApp, SendApiRequestConsoleDemo>() : services.AddSingleton<IApiTuiApp, ApiTuiApp>();
    }
}
