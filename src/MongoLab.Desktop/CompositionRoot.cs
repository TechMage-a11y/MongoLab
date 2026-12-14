using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MongoLab.Core.Abstractions;
using MongoLab.Data;
using MongoLab.Desktop.Logging;
using MongoLab.Desktop.ViewModels;
using NLog;
using NLog.Extensions.Logging;

namespace MongoLab.Desktop;

public static class CompositionRoot
{
    public static ServiceProvider Build()
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddEnvironmentVariables("MONGOLAB_")
            .Build();

        var services = new ServiceCollection();

        LogManager.Setup().SetupExtensions(e => e.RegisterTarget<UiLogTarget>("Ui"));

        services.AddLogging(builder =>
        {
            builder.ClearProviders();
            builder.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);
            builder.AddNLog();
        });

        services.Configure<MongoOptions>(configuration.GetSection(MongoOptions.SectionName));

        services.AddSingleton<MongoContext>();
        services.AddSingleton<IBookRepository, BookRepository>();
        services.AddSingleton<BookEditorViewModel>();
        services.AddSingleton<MainWindowViewModel>();

        return services.BuildServiceProvider();
    }
}

