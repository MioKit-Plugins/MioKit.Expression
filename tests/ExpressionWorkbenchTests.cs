using System.Text.Json;
using Expression.Interfaces;
using Expression.Models;
using Expression.Services;
using MioKit.Sdk;
using Serilog;
using Xunit;

namespace Expression.Tests;

public sealed class ExpressionWorkbenchTests
{
    private const string LuaSource = "return { add = function(a, b) return a + b end }";
    private readonly CancellationToken token = TestContext.Current.CancellationToken;

    [Fact]
    public async Task ScriptedCalculationSupportsNestedCallsAndLuaTakesPriority()
    {
        var setup = Create(new() { JavaScriptEnabled = true, LuaScriptContent = LuaSource, LuaScriptFunctions = ["add"] },
            (chunk, _) =>
            {
                Assert.Contains("""expression["add"]""", chunk);
                Assert.Contains("[2,3]", chunk);
                return Task.FromResult(LuaResult(5));
            });

        var result = await setup.Service.CalculateAsync("double(add(2,3))", true, token);
        Assert.True(result.Success, result.Error);
        Assert.Equal("10", result.Result);
        Assert.Equal(["double"], setup.JavaScript.Calls);
        Assert.Collection(setup.Service.ListFunctions().Where(f => f.Name == "add"),
            entry => { Assert.Equal("lua", entry.Source); Assert.True(entry.IsEffective); },
            entry => { Assert.Equal("javascript", entry.Source); Assert.False(entry.IsEffective); });

        var read = await setup.Service.CalculateAsync("double(add(2,3))", false, token);
        Assert.False(read.Success);
        Assert.Equal(1, setup.Lua.Created);
        Assert.Single(setup.JavaScript.Calls);
        Assert.Equal("7", (await setup.Service.CalculateAsync("1+2*3", false, token)).Result);
    }

    [Fact]
    public async Task FailedLuaCallNeverFallsBackToTheLegacyFunction()
    {
        var setup = Create(new() { JavaScriptEnabled = true, LuaScriptContent = LuaSource, LuaScriptFunctions = ["add"] },
            (_, _) => Task.FromResult(new LuaScriptResult(LuaScriptStatus.RuntimeError, [], "",
                new LuaScriptDiagnostic("test failure", null, null))));

        var result = await setup.Service.CalculateAsync("add(2,3)", true, token);
        Assert.False(result.Success);
        Assert.Contains("test failure", result.Error);
        Assert.Empty(setup.JavaScript.Calls);
    }

    [Fact]
    public async Task LuaArgumentKeepsThePercentSignInsideAnExpressionString()
    {
        const string argument = "比例10%";
        var setup = Create(new() { LuaScriptContent = LuaSource, LuaScriptFunctions = ["add"] }, (chunk, _) =>
        {
            Assert.Contains(JsonSerializer.Serialize(new[] { argument }), chunk);
            return Task.FromResult(LuaResult(argument));
        });

        var result = await setup.Service.CalculateAsync($"add('{argument}')", true, token);
        Assert.True(result.Success, result.Error);
        Assert.Equal(argument, result.Result);
    }

    [Fact]
    public async Task LuaNilIsHandledAsAResultRatherThanAnUnknownFunction()
    {
        var setup = Create(new() { LuaScriptContent = LuaSource, LuaScriptFunctions = ["add"] },
            (_, _) => Task.FromResult(LuaResult<object?>(null)));

        var result = await setup.Service.CalculateAsync("add(2,3)", true, token);
        Assert.True(result.Success, result.Error);
        Assert.Equal("null", result.Result);
    }

    [Fact]
    public async Task LuaHelpersRemainAvailableWithJavaScriptOffAndFollowTheMasterSwitch()
    {
        var setup = Create(new(), (chunk, _) =>
        {
            Assert.Contains("function expression.add", chunk);
            return Task.FromResult(LuaResult(3));
        });

        Assert.False(setup.Service.GetWorkbenchSettings().JavaScriptEnabled);
        Assert.True(setup.Service.GetLuaConfig().Enabled);
        Assert.Equal("3", (await setup.Service.CalculateAsync("add(1,2)", true, token)).Result);
        Assert.Contains(setup.Service.ListFunctions(), f => f is { Name: "add", Source: "builtin_lua", IsEffective: true });
        setup.Store.Update(s => s with { ScriptEnabled = false });
        Assert.Empty(setup.Service.ListFunctions());
        Assert.False((await setup.Service.CalculateAsync("add(1,2)", true, token)).Success);
        Assert.Equal(1, setup.Lua.Created);
        Assert.Empty(setup.JavaScript.Calls);
    }

    [Fact]
    public async Task LuaCheckFailureAndConcurrentSaveLeaveCurrentConfigurationIntact()
    {
        var checking = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowCheck = new TaskCompletionSource<LuaScriptResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var setup = Create(new() { JavaScriptEnabled = true, ScriptContent = "legacy" }, (chunk, ct) =>
        {
            if (chunk.Contains("bad script", StringComparison.Ordinal))
                return Task.FromResult(new LuaScriptResult(LuaScriptStatus.CompileError, [], "", null));
            checking.SetResult();
            return allowCheck.Task.WaitAsync(ct);
        });
        var failure = await setup.Service.ApplyLuaAsync("bad script", true, 0, token);
        Assert.False(failure.Saved);
        Assert.Equal("", setup.Service.GetLuaConfig().Source);

        var first = setup.Service.ApplyLuaAsync(LuaSource, true, 0, token);
        await checking.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        setup.Store.Update(s => s with { DecimalPrecision = 2 });
        allowCheck.SetResult(LuaResult("add"));
        var conflict = await first;
        Assert.True(conflict.Conflict);
        Assert.False(conflict.Saved);
        Assert.Equal(1, conflict.Revision);
        Assert.Equal("", setup.Service.GetLuaConfig().Source);
        Assert.Equal("legacy", setup.Service.GetWorkbenchSettings().ScriptContent);
        Assert.Equal(2, setup.Service.GetWorkbenchSettings().DecimalPrecision);
    }

    [Fact]
    public async Task LuaApplyKeepsLegacyFieldsAndPublishesTheValidatedCatalog()
    {
        var setup = Create(new() { JavaScriptEnabled = true, ScriptContent = "legacy" },
            (_, _) => Task.FromResult(LuaResult("add")));

        var saved = await setup.Service.ApplyLuaAsync(LuaSource, true, 0, token);
        Assert.True(saved.Success);
        Assert.Equal(1, saved.Revision);
        Assert.Equal("legacy", setup.Service.GetWorkbenchSettings().ScriptContent);
        Assert.Equal(new LuaConfigDto(LuaSource, true, 1), setup.Service.GetLuaConfig());
        Assert.Equal(["add"], setup.Store.Current.LuaScriptFunctions);
        Assert.Contains(setup.Service.ListFunctions(), entry => entry is { Name: "add", Source: "lua", IsEffective: true });
    }

    private static LuaScriptResult LuaResult<T>(T value) =>
        new(LuaScriptStatus.Succeeded, [JsonSerializer.SerializeToElement(value)], "", null);

    private static (ExpressionWorkbenchService Service, ExpressionSettingsStore Store, TestLuaScriptService Lua,
        TestJavaScript JavaScript) Create(
        ExpressionSettingsSnapshot settings, Func<string, CancellationToken, Task<LuaScriptResult>> run)
    {
        var store = new ExpressionSettingsStore(() => settings, _ => { });
        var fakeLua = new TestLuaScriptService(run);
        var lua = new LuaExpressionRuntime(fakeLua);
        var javaScript = new TestJavaScript();
        var evaluator = new SearchExpressionEvaluator(javaScript, lua, () => store.Current);
        var lifecycle = new ExpressionScriptLifecycle(javaScript, () => store, javaScript.Logger);
        return (new ExpressionWorkbenchService(evaluator, lua, javaScript, lifecycle, () => store),
            store, fakeLua, javaScript);
    }

    private sealed class TestJavaScript : IScriptEngineFactory, IScriptEngine
    {
        public ILogger Logger => Log.Logger;
        public List<string> Calls { get; } = [];
        public string EngineId => "test";
        public bool IsRunning => true;
        public IReadOnlySet<string> AvailableFunctions { get; } = new HashSet<string> { "add", "double" };
        public bool CanInvoke(string functionName) => AvailableFunctions.Contains(functionName);
        public IScriptEngine GetSearchEngine() => this;
        public IScriptEngine CreateDebugEngine() => throw new NotSupportedException();
        public Task<bool> StartAsync(string? userScript = null) => Task.FromResult(true);
        public Task<bool> RestartAsync(string? userScript = null) => Task.FromResult(true);
        public Task StopAsync() => Task.CompletedTask;
        public object? Invoke(string functionName, params object?[] args)
        {
            Calls.Add(functionName);
            return functionName == "double" ? Convert.ToDecimal(args[0]) * 2 : -1m;
        }

        public Task<object?> InvokeAsync(string functionName, params object?[] args) =>
            Task.FromResult(Invoke(functionName, args));
        public event EventHandler<ScriptStateChangedEventArgs>? StateChanged { add { } remove { } }
        public event EventHandler<ScriptErrorEventArgs>? Error { add { } remove { } }
        public event EventHandler<ConsoleOutputEventArgs>? ConsoleOutput { add { } remove { } }
        public void Dispose() { }
    }
}

internal sealed class TestLuaScriptService(Func<string, CancellationToken, Task<LuaScriptResult>> run)
    : ILuaScriptService
{
    internal int Created { get; private set; }

    public ILuaScriptExecution CreateExecution(string source, LuaExecutionOptions? options = null)
    {
        Created++;
        return new Execution(ct => run(source, ct));
    }

    public IDisposable RegisterObject(
        string name, IReadOnlyDictionary<string, LuaScriptMethod> methods, LuaObjectScope scope = LuaObjectScope.Private) =>
        throw new NotSupportedException();

    private sealed class Execution(Func<CancellationToken, Task<LuaScriptResult>> run) : ILuaScriptExecution
    {
        public Task<LuaScriptResult> RunAsync(CancellationToken cancellationToken = default) => run(cancellationToken);
    }
}
