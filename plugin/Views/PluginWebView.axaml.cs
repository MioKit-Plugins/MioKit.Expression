using Avalonia.Interactivity;
using Expression.Services;
using Serilog;
using Ti.Avalonia.Shadcn.Controls;

namespace Expression.Views;

public partial class PluginWebView : ShadWindow
{
    private ILogger logger = Log.ForContext<PluginWebView>();
    private ServiceProvider? bridgeProvider;
    private bool isClosed;

    public PluginWebView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnWindowClosed;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        if (isClosed) return;

        try
        {
            await WebView.EnsureCoreWebView2Async();
            if (isClosed) return;

            var componentContext = ExpressionRegister.Instance.ComponentContext;
            var plugin = componentContext.Resolve<ExpressionPlugin>();
            logger = plugin.Context.Logger.ForContext<PluginWebView>();
#if DEBUG
            var source = new Uri("http://localhost:5003");
#else
            var indexHtml = Path.Combine(plugin.Context.PluginPath, "ui", "dist", "index.html");
            if (!File.Exists(indexHtml)) throw new FileNotFoundException("找不到表达式工作台资源。");
            var source = new Uri(indexHtml);
#endif

            var services = new ServiceCollection();
            services.AddSingleton(componentContext.Resolve<ExpressionJsService>());
            services.AddSingleton(componentContext.Resolve<HotKeyCaptureJsService>());
            bridgeProvider = services.BuildServiceProvider();
            await WebView.InitializeBridgeAsync(services, bridgeProvider);
            if (isClosed) return;

            WebView.Source = source;
        }
        catch (OperationCanceledException) when (isClosed)
        {
        }
        catch (Exception error)
        {
            logger.Error(error, "Failed to initialize the expression workbench");
            if (isClosed) return;

            WebView.IsVisible = false;
            StartupErrorMessage.Text = error.Message;
            StartupErrorPanel.IsVisible = true;
        }
    }

    private async void OnWindowClosed(object? sender, EventArgs e)
    {
        isClosed = true;
        var provider = bridgeProvider;
        bridgeProvider = null;
        try
        {
            using (provider)
                await WebView.StopAsync();
        }
        catch (Exception error)
        {
            logger.Warning(error, "Failed to close the expression workbench WebView");
        }
    }
}
