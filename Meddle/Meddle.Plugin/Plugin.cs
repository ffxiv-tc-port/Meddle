using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Meddle.Plugin.Services;
using Meddle.Plugin.Utils;
using Meddle.Utils.Files.SqPack;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OtterTex;

namespace Meddle.Plugin;

public sealed class Plugin : IDalamudPlugin
{
    public static readonly string DefaultExportDirectory = Path.Combine(Path.GetTempPath(), "Meddle.Export");
    private readonly IHost? app;
    private readonly ILogger pluginLog;
    public static ILogger<Plugin> Logger { get; private set; } = NullLogger<Plugin>.Instance;
    public static INotificationManager NotificationManager { get; private set; } = null!;

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        var service = new Service();
        pluginInterface.Inject(service);
        
        var dLogger = service.GetLog() ?? throw new InvalidOperationException("Service log is null");
        pluginLog = new PluginSerilogWrapper(dLogger.Logger);
        pluginLog.LogDebug("Meddle Plugin initializing...");
        Meddle.Utils.Global.Logger = pluginLog;
        
        try
        {
#if HAS_LOCAL_CS
            FFXIVClientStructs.Interop.Generated.Addresses.Register();
            InteropGenerator.Runtime.Resolver.GetInstance.Setup();
            InteropGenerator.Runtime.Resolver.GetInstance.Resolve();
#endif
            
            var config = pluginInterface.GetPluginConfig() as Configuration;
            if (config == null)
            {
                // 新安裝不自動彈出更新紀錄視窗（內容與連結是上游的）；既有使用者的設定照舊。
                config = new Configuration();
                config.UpdateConfig.ShowUpdateWindow = false;
            }
            pluginInterface.Inject(config);
            config.Migrate(pluginLog);
            
            Alloc.Init();

            var host = Host.CreateDefaultBuilder();
            host.ConfigureLogging(logging =>
            {
                logging.ClearProviders();
                logging.SetMinimumLevel(LogLevel.Trace);
                var loggerProvider = new PluginLoggerProvider(config);
                pluginInterface.Inject(loggerProvider);
                logging.AddProvider(loggerProvider);
            });

            host.ConfigureServices(services =>
            {
                services.Configure<ConsoleLifetimeOptions>(options => options.SuppressStatusMessages = true);
                service.RegisterServices(services);
                services
                    .AddServices(pluginInterface)    
                    .AddSingleton(config)
                    .AddUi()
                    .AddSingleton(new SqPack(GetGameDirectory()));
            });

            app = host.Build();
            Logger = app.Services.GetRequiredService<ILogger<Plugin>>();
            NotificationManager = app.Services.GetRequiredService<INotificationManager>();
            Meddle.Utils.Global.Logger = app.Services.GetRequiredService<ILogger<Meddle.Utils.Global>>();
            NativeDll.Initialize(app.Services.GetRequiredService<IDalamudPluginInterface>().AssemblyLocation.DirectoryName);

            app.Start();
        }
        catch (Exception e)
        {
            pluginLog.LogError(e, "Failed to initialize plugin");
            // 先釋放已經建立的部分（可能含已啟用的 hook），再往外擲，讓 Dalamud 顯示載入失敗。
            Dispose();
            throw;
        }
    }

    // 工作目錄可能被別的元件改掉，優先用遊戲執行檔所在的資料夾。
    private static string GetGameDirectory()
    {
        var processDirectory = Path.GetDirectoryName(Environment.ProcessPath);
        return processDirectory != null && Directory.Exists(Path.Combine(processDirectory, "sqpack"))
                   ? processDirectory
                   : Environment.CurrentDirectory;
    }

    public void Dispose()
    {
        app?.StopAsync();
        app?.WaitForShutdown();
        app?.Dispose();
        pluginLog.LogDebug("Plugin disposed");
        Alloc.Dispose();
    }
}
