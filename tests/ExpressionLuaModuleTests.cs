using System.Text.Json;
using Expression.Interfaces;
using Expression.Models;
using Expression.Services;
using MioKit.Sdk;
using Serilog;
using Xunit;

namespace Expression.Tests;

public sealed class ExpressionLuaModuleTests
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task PublishesDocumentedHostFunctionAndRevokesItOnStop()
    {
        await using var setup = new Scenario();
        var method = await setup.StartAsync();

        Assert.Equal("expression", setup.Lua.Name);
        Assert.Equal(LuaObjectScope.Host, setup.Lua.Scope);
        Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<string>>(method.Parameters));
        Assert.False(string.IsNullOrWhiteSpace(method.Description));
        Assert.False(string.IsNullOrWhiteSpace(method.ReturnType));

        await setup.Module.StopAsync(TestToken);
        Assert.Null(setup.Lua.Methods);
        Assert.Equal(1, setup.Lua.Revocations);

        await setup.StartAsync();
        Assert.Equal(2, setup.Lua.Registrations);
    }

    [Fact]
    public async Task ReturnsScalarsAndUsesConfiguredScriptFunctions()
    {
        await using var setup = new Scenario((chunk, _) =>
        {
            if (chunk.Contains("""expression["nilValue"]""", StringComparison.Ordinal))
                return Task.FromResult(LuaValue<object?>(null));

            Assert.Contains("""expression["double"]""", chunk, StringComparison.Ordinal);
            Assert.Contains("[21]", chunk, StringComparison.Ordinal);
            return Task.FromResult(LuaValue(42));
        });
        var calculate = (await setup.StartAsync()).Handler;

        Assert.Equal(1234.75m, (await Calculate("1200 + 34.75"))!.Value.GetDecimal());
        Assert.True((await Calculate("2 > 1"))!.Value.GetBoolean());
        Assert.Equal("中文", (await Calculate("'中文'"))!.Value.GetString());
        Assert.Equal(42, (await Calculate("double(21)"))!.Value.GetInt32());
        Assert.Equal(JsonValueKind.Null, (await Calculate("nilValue()"))?.ValueKind ?? JsonValueKind.Null);

        ValueTask<JsonElement?> Calculate(string source) => calculate([Json(source)], TestToken);
    }

    [Fact]
    public async Task RejectsInvalidArgumentsAndSurfacesEvaluationFailure()
    {
        await using var setup = new Scenario();
        var calculate = (await setup.StartAsync()).Handler;

        await Assert.ThrowsAsync<ArgumentException>(() => calculate([], TestToken).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => calculate([Json(123)], TestToken).AsTask());
        await Assert.ThrowsAsync<ArgumentException>(() => calculate([Json("1+1"), Json("2+2")], TestToken).AsTask());
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => calculate([Json("1 +")], TestToken).AsTask());
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public async Task CancellationReachesTheInFlightEvaluation()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestToken);
        var running = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var setup = new Scenario(async (_, token) =>
        {
            running.SetResult(token);
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return LuaValue(42);
        });
        var calculate = (await setup.StartAsync()).Handler;
        var pending = calculate([Json("double(21)")], cancellation.Token).AsTask();

        CancellationToken runToken;
        try { runToken = await running.Task.WaitAsync(TimeSpan.FromSeconds(5), TestToken); }
        finally { cancellation.Cancel(); }
        Assert.True(runToken.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    private static JsonElement Json<T>(T value) => JsonSerializer.SerializeToElement(value);

    private static LuaScriptResult LuaValue<T>(T value) =>
        new(LuaScriptStatus.Succeeded, [Json(value)], "", null);

    private sealed class Scenario : IAsyncDisposable
    {
        private readonly JavaScriptFactory javaScript = new();
        private readonly SearchExpressionEvaluator evaluator;
        internal readonly RecordingLua Lua;
        internal readonly ExpressionLuaModule Module;

        internal Scenario(Func<string, CancellationToken, Task<LuaScriptResult>>? run = null)
        {
            Lua = new RecordingLua(run);
            var settings = new ExpressionSettingsSnapshot
            {
                LuaScriptContent = "return { double = function(n) return n * 2 end, nilValue = function() end }",
                LuaScriptFunctions = ["double", "nilValue"],
                DecimalPrecision = 0,
                UseThousandsSeparator = true,
            };
            var store = new ExpressionSettingsStore(() => settings, _ => { });
            var lua = new LuaExpressionRuntime(Lua);
            evaluator = new SearchExpressionEvaluator(javaScript, lua, () => store.Current);
            var lifecycle = new ExpressionScriptLifecycle(javaScript.GetSearchEngine(), () => store, javaScript.Logger);
            var workbench = new ExpressionWorkbenchService(evaluator, lua, javaScript, lifecycle, () => store);
            Module = new ExpressionLuaModule(Lua, workbench);
        }

        internal async Task<LuaScriptMethodDefinition> StartAsync()
        {
            await Module.StartAsync(TestToken);
            var method = Assert.Single(Lua.Methods!);
            Assert.Equal("calculate", method.Key);
            return method.Value;
        }

        public async ValueTask DisposeAsync()
        {
            await Module.StopAsync();
            evaluator.Dispose();
            javaScript.Dispose();
        }
    }

    private sealed class RecordingLua(Func<string, CancellationToken, Task<LuaScriptResult>>? run) : ILuaScriptService
    {
        internal string? Name { get; private set; }
        internal LuaObjectScope Scope { get; private set; }
        internal IReadOnlyDictionary<string, LuaScriptMethodDefinition>? Methods { get; private set; }
        internal int Registrations { get; private set; }
        internal int Revocations { get; private set; }

        public IDisposable RegisterObjectWithDocumentation(string name,
            IReadOnlyDictionary<string, LuaScriptMethodDefinition> methods, LuaObjectScope scope = LuaObjectScope.Private)
        {
            Name = name;
            Scope = scope;
            Methods = methods;
            Registrations++;
            return new Registration(this);
        }

        public IDisposable RegisterObject(string name, IReadOnlyDictionary<string, LuaScriptMethod> methods,
            LuaObjectScope scope = LuaObjectScope.Private) => throw new NotSupportedException();

        public ILuaScriptExecution CreateExecution(string source, LuaExecutionOptions? options = null) =>
            new Execution(token => (run ?? throw new InvalidOperationException("Unexpected Lua execution"))(source, token));

        private sealed class Execution(Func<CancellationToken, Task<LuaScriptResult>> run) : ILuaScriptExecution
        {
            public Task<LuaScriptResult> RunAsync(CancellationToken cancellationToken = default) => run(cancellationToken);
        }

        private sealed class Registration(RecordingLua owner) : IDisposable
        {
            public void Dispose()
            {
                owner.Revocations++;
                owner.Methods = null;
            }
        }
    }

    private sealed class JavaScriptFactory : IScriptEngineFactory, IDisposable
    {
        private readonly ScriptEngine engine = new(new(() => throw new NotSupportedException("V8 is disabled")),
            "test", Log.Logger);

        public ILogger Logger => Log.Logger;
        public IScriptEngine GetSearchEngine() => engine;
        public IScriptEngine CreateDebugEngine() => throw new NotSupportedException();
        public void Dispose() => engine.Dispose();
    }
}
