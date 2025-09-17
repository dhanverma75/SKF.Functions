using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using SKF.Functions.Services;
using SKF.Functions.Options;
using Microsoft.Identity.Client;

var host = new HostBuilder()
    .ConfigureFunctionsWorkerDefaults()
    .ConfigureAppConfiguration(config =>
    {
        config.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
              .AddJsonFile("local.settings.json", optional: true, reloadOnChange: true)
              .AddEnvironmentVariables();
    })
    .ConfigureServices((ctx, services) =>
    {
        var cfg = ctx.Configuration;

        services.Configure<OpenAIOptions>(cfg);
        services.Configure<DataOptions>(cfg);
        //services.Configure<CacheOptions>(cfg);

        services.AddHttpClient();

        services.AddSingleton<DataRepository>();
        services.AddSingleton<OpenAIExtractionService>();
        services.AddSingleton<CacheService>();
    })
    .Build();

await host.RunAsync();
