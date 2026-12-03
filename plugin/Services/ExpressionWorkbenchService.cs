using System.Globalization;
using Expression.Interfaces;
using Expression.Models;
using Serilog;

namespace Expression.Services;

public sealed class ExpressionWorkbenchService
{
    private readonly SearchExpressionEvaluator evaluator;
    private readonly LuaExpressionRuntime lua;
    private readonly IScriptEngineFactory javaScript;
    private readonly ExpressionScriptLifecycle lifecycle;
    private readonly Func<ExpressionSettingsStore> getStore;
    private readonly ILogger logger;

    public ExpressionWorkbenchService(
        SearchExpressionEvaluator evaluator, LuaExpressionRuntime lua, IScriptEngineFactory javaScript,
        ExpressionScriptLifecycle lifecycle)
        : this(evaluator, lua, javaScript, lifecycle, () => ExpressionSettings.Store) { }

    internal ExpressionWorkbenchService(
        SearchExpressionEvaluator evaluator, LuaExpressionRuntime lua, IScriptEngineFactory javaScript,
        ExpressionScriptLifecycle lifecycle, Func<ExpressionSettingsStore> getStore)
    {
        this.evaluator = evaluator;
        this.lua = lua;
        this.javaScript = javaScript;
        this.lifecycle = lifecycle;
        this.getStore = getStore;
        logger = javaScript.Logger.ForContext<ExpressionWorkbenchService>();
    }

    internal ExpressionSettingsStore Store => getStore();

    public ExpressionWorkbenchSettingsDto GetWorkbenchSettings()
    {
        var (settings, revision) = Store.Read();
        return new()
        {
            ScriptContent = settings.ScriptContent,
            LuaScriptContent = settings.LuaScriptContent,
            ScriptEnabled = settings.ScriptEnabled,
            JavaScriptEnabled = settings.JavaScriptEnabled,
            LuaScriptEnabled = settings.LuaScriptEnabled,
            DecimalPrecision = settings.DecimalPrecision,
            UseThousandsSeparator = settings.UseThousandsSeparator,
            Revision = revision
        };
    }

    public LuaConfigDto GetLuaConfig()
    {
        var (settings, revision) = Store.Read();
        return new(settings.LuaScriptContent, settings.LuaScriptEnabled, revision);
    }

    public ExpressionFunctionInfo[] ListFunctions() => evaluator.GetFunctions(Store.Current).List();

    internal Task<ExpressionResult> EvaluateWithScriptsAsync(string expression, CancellationToken cancellationToken) =>
        evaluator.EvaluateAsync(expression, null, evaluator.GetFunctions(Store.Current), cancellationToken);

    public Task<CalculateResult> CalculateAsync(
        string expression, bool withScripts, CancellationToken cancellationToken = default)
    {
        var settings = Store.Current;
        var functions = withScripts ? evaluator.GetFunctions(settings) : new ExpressionFunctions(null);
        return CalculateAsync(expression, functions, settings.DecimalPrecision,
            settings.UseThousandsSeparator, cancellationToken);
    }

    public async Task<LuaScriptCheckResult> CheckLuaAsync(
        string source, CancellationToken cancellationToken = default)
    {
        try
        {
            return await lua.CheckAsync(source, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Expression Lua check failed");
            return new() { Status = "RuntimeError", Message = ex.Message };
        }
    }

    internal Task<LuaScriptCheckResult> CheckDraftAsync(string language, string source, Action<string> log) =>
        language switch
        {
            "lua" => CheckLuaAsync(source),
            "javascript" => CheckJavaScriptAsync(source, log),
            _ => throw new ArgumentException("不支持的脚本语言", nameof(language))
        };

    internal async Task<CalculateResult> TestDraftAsync(
        string language, string source, string expression, int precision, bool thousands, Action<string> log)
    {
        var validation = ExpressionSettings.ValidateDecimalPrecision(precision);
        if (!validation.IsValid) return new() { Error = validation.ErrorMessage };
        if (string.IsNullOrWhiteSpace(expression)) return new() { Error = "表达式不能为空" };

        if (language == "lua")
        {
            var check = await CheckLuaAsync(source).ConfigureAwait(false);
            if (check.Output.Length > 0) log(check.Output);
            if (!check.Success) return new() { Error = WithLine(check) };
            return await CalculateAsync(expression, new ExpressionFunctions(lua, source, check.Functions, log),
                precision, thousands, CancellationToken.None).ConfigureAwait(false);
        }

        if (language != "javascript") return new() { Error = "不支持的脚本语言" };
        using var debug = new DebugExpressionEvaluator(javaScript);
        var error = await StartJavaScriptDraftAsync(debug, source, log).ConfigureAwait(false);
        if (error is not null) return new() { Error = error };

        return await CalculateAsync(expression, debug.GetFunctions(), precision, thousands, CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task<LuaScriptCheckResult> CheckJavaScriptAsync(string source, Action<string> log)
    {
        using var debug = new DebugExpressionEvaluator(javaScript);
        var error = await StartJavaScriptDraftAsync(debug, source, log).ConfigureAwait(false);
        return new()
        {
            Success = error is null,
            Message = error ?? "JavaScript 脚本检查通过",
            Functions = debug.AvailableFunctions.Order(StringComparer.Ordinal).ToArray()
        };
    }

    private static async Task<string?> StartJavaScriptDraftAsync(
        DebugExpressionEvaluator debug, string source, Action<string> log)
    {
        debug.ConsoleOutput += (_, args) => log(args.Message);
        string? error = null;
        debug.Error += (_, args) => error = args.Exception?.Message ?? args.Message;
        var started = await Task.Run(() => debug.StartAsync(ExpressionSettings.GetFullScriptContent(source)))
            .ConfigureAwait(false);
        return started ? null : error ?? "JavaScript 脚本无法加载";
    }

    public Task<ApplyResult> ApplyLuaAsync(
        string source, bool enabled, long expectedRevision, CancellationToken cancellationToken = default) =>
        ApplyAsync(settings => settings with { LuaScriptContent = source, LuaScriptEnabled = enabled },
            expectedRevision, reloadJavaScript: false, cancellationToken);

    internal Task<ApplyResult> ApplyWorkbenchAsync(
        string javaScriptSource, string luaSource, int precision, bool thousands, bool scriptEnabled,
        bool javaScriptEnabled, bool luaScriptEnabled, long expectedRevision) =>
        ApplyAsync(settings => settings with
        {
            ScriptContent = javaScriptSource,
            LuaScriptContent = luaSource,
            DecimalPrecision = precision,
            UseThousandsSeparator = thousands,
            ScriptEnabled = scriptEnabled,
            JavaScriptEnabled = javaScriptEnabled,
            LuaScriptEnabled = luaScriptEnabled
        }, expectedRevision, reloadJavaScript: true, CancellationToken.None);

    private async Task<ApplyResult> ApplyAsync(
        Func<ExpressionSettingsSnapshot, ExpressionSettingsSnapshot> update, long expectedRevision,
        bool reloadJavaScript, CancellationToken cancellationToken)
    {
        var store = Store;
        var savedRevision = expectedRevision;
        var saved = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (current, revision) = store.Read();
            if (revision != expectedRevision) throw new ExpressionSettingsConflictException(revision);
            var next = update(current);
            ExpressionSettingsStore.Validate(next);
            if (next.LuaScriptContent != current.LuaScriptContent || (next.LuaScriptEnabled && !current.LuaScriptEnabled))
            {
                var check = await CheckLuaAsync(next.LuaScriptContent, cancellationToken).ConfigureAwait(false);
                if (!check.Success) return new() { Message = WithLine(check), Revision = revision };
                if (!current.LuaScriptFunctions.SequenceEqual(check.Functions))
                    next = next with { LuaScriptFunctions = check.Functions };
            }

            var change = store.Update(_ =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return next;
            }, expectedRevision);
            savedRevision = change?.Revision ?? revision;
            saved = true;

            if (reloadJavaScript && (change?.JavaScriptChanged == true ||
                (next.ScriptEnabled && next.JavaScriptEnabled)))
            {
                var reloaded = await (change?.JavaScriptChanged == true
                    ? lifecycle.WaitForPendingReloadAsync()
                    : lifecycle.EnsureCurrentScriptAsync()).ConfigureAwait(false);
                if (!reloaded)
                    return new() { Saved = true, Revision = savedRevision, Message = "设置已保存，但 JavaScript 脚本加载失败" };
            }

            return new() { Success = true, Saved = true, Revision = savedRevision, Message = "设置已保存" };
        }
        catch (ExpressionSettingsConflictException ex)
        {
            return new() { Conflict = true, Revision = ex.Revision, Message = ex.Message };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.Warning(ex, "Failed to apply expression settings");
            return new() { Saved = saved, Revision = savedRevision, Message = ex.Message };
        }
    }

    private async Task<CalculateResult> CalculateAsync(
        string expression, ExpressionFunctions functions, int precision, bool thousands,
        CancellationToken cancellationToken)
    {
        var result = await evaluator.EvaluateAsync(expression, null, functions, cancellationToken)
            .ConfigureAwait(false);
        return result.Success
            ? new()
            {
                Success = true,
                Result = ExpressionResultFormatter.Format(result.Value, precision, thousands, CultureInfo.CurrentCulture)
            }
            : new() { Error = result.ErrorMessage };
    }

    private static string WithLine(LuaScriptCheckResult check) =>
        check.Line is int line ? $"Lua 第 {line} 行：{check.Message}" : check.Message;
}
