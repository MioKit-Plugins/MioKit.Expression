using System.ComponentModel;
using Expression.Models;
using Serilog;

namespace Expression.Services;

[JsService("ExpressionService")]
public partial class ExpressionJsService : ObservableObject, IDisposable
{
    private readonly ExpressionWorkbenchService workbench;
    private readonly ExpressionPlugin plugin;
    private readonly ExpressionSettingsStore store;
    private readonly ILogger logger;
    private bool lastGlobalCalculateEnabled;

    public ExpressionJsService(ExpressionWorkbenchService workbench, ExpressionPlugin plugin)
        : this(workbench, plugin, plugin.Context.Logger) { }

    internal ExpressionJsService(ExpressionWorkbenchService workbench, ExpressionPlugin plugin, ILogger logger)
    {
        this.workbench = workbench;
        this.plugin = plugin;
        this.logger = logger.ForContext<ExpressionJsService>();
        store = workbench.Store;
        lastGlobalCalculateEnabled = GlobalCalculateEnabled;
        plugin.PropertyChanged += OnPluginPropertyChanged;
        store.Changed += OnConfigurationChanged;
    }

    public bool GlobalCalculateEnabled
    {
        get => plugin.GetAllowCalculateWithoutAttach() == true;
        set
        {
            if (GlobalCalculateEnabled != value)
                plugin.SetAllowCalculateWithoutAttach(value);
        }
    }

    public event EventHandler<ExpressionLogEventArgs>? LogEmitted;
    public event EventHandler<ExpressionConfigurationChangedEventArgs>? ConfigurationChanged;

    public ExpressionWorkbenchSettingsDto GetWorkbenchSettings() => workbench.GetWorkbenchSettings();

    public ExpressionFunctionInfo[] ListFunctions() => workbench.ListFunctions();

    public string GetBuiltInScript() => ExpressionSettings.GetBuiltInScript();

    public string GetLuaReference() => """
        -- 应用后，在搜索框中输入 double(21) 得到 42。
        -- 内置函数包括 add、multiply、avg、maximum、minimum、factorial、
        -- fib、isPrime、toBase、fromBase、roundTo、percent、random、randomInt。
        return {
            double = function(n)
                return n * 2
            end
        }
        """;

    public async Task<LuaScriptCheckResult> CheckScript(string language, string source)
    {
        try
        {
            return await workbench.CheckDraftAsync(language, source, message => EmitLog("info", message))
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Failed to check expression draft");
            return new() { Message = ex.Message };
        }
    }

    public async Task<CalculateResult> TestScript(
        string language, string source, string expression, int decimalPrecision, bool useThousandsSeparator)
    {
        try
        {
            var result = await workbench.TestDraftAsync(language, source, expression, decimalPrecision,
                useThousandsSeparator, message => EmitLog("info", message)).ConfigureAwait(false);
            if (result.Success)
                EmitLog("info", $"{expression} = {result.Result}");
            else
                EmitLog("error", result.Error ?? "计算失败");
            return result;
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Failed to calculate expression draft");
            EmitLog("error", ex.Message);
            return new() { Error = ex.Message };
        }
    }

    public Task<ApplyResult> ApplyWorkbenchSettings(
        string javaScriptSource, string luaSource, int decimalPrecision, bool useThousandsSeparator,
        bool scriptEnabled, bool javaScriptEnabled, bool luaScriptEnabled, long expectedRevision) =>
        workbench.ApplyWorkbenchAsync(javaScriptSource, luaSource, decimalPrecision, useThousandsSeparator,
            scriptEnabled, javaScriptEnabled, luaScriptEnabled, expectedRevision);

    private void OnPluginPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        var enabled = GlobalCalculateEnabled;
        if (lastGlobalCalculateEnabled == enabled) return;
        lastGlobalCalculateEnabled = enabled;
        OnPropertyChanged(nameof(GlobalCalculateEnabled));
    }

    private void OnConfigurationChanged(object? sender, SettingChangedEventArgs e)
    {
        try
        {
            ConfigurationChanged?.Invoke(this, new() { Revision = e.Revision });
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Failed to notify the expression workbench of a configuration change");
        }
    }

    private void EmitLog(string level, string message) =>
        LogEmitted?.Invoke(this, new() { Level = level, Message = message });

    void IDisposable.Dispose()
    {
        plugin.PropertyChanged -= OnPluginPropertyChanged;
        store.Changed -= OnConfigurationChanged;
    }
}
