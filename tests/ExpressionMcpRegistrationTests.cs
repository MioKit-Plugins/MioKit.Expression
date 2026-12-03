using System.Text.Json;
using System.Text.Json.Schema;
using Expression.Interfaces;
using Expression.Models;
using Expression.Services;
using MioKit.Sdk;
using Serilog;
using Xunit;

namespace Expression.Tests;

public sealed class ExpressionMcpRegistrationTests
{
    [Fact]
    public async Task RegistersStableToolNamesAndReservesScriptExecutionForWriteCalls()
    {
        using var logger = new LoggerConfiguration().CreateLogger();
        var factory = new TestScriptFactory(logger);
        var store = new ExpressionSettingsStore(() => new() { JavaScriptEnabled = true }, _ => { });
        var lua = new LuaExpressionRuntime(new DisabledLuaService());
        using var evaluator = new SearchExpressionEvaluator(factory, lua, () => store.Current);
        var lifecycle = new ExpressionScriptLifecycle(factory.GetSearchEngine(), () => store, logger);
        var workbench = new ExpressionWorkbenchService(evaluator, lua, factory, lifecycle, () => store);
        var registry = new RecordingRegistry();

        new ExpressionMcpToolContributor(workbench).RegisterTools(registry);

        Assert.Equal("expression", registry.Module?.Id);
        var methods = registry.Methods.ToDictionary(method => method.Name);
        Assert.Equal(["calculate", "get_lua_config", "list_functions"], NamesWith(McpMethodAccess.Read));
        Assert.Equal(["apply_lua_config", "calculate_with_scripts", "check_lua"], NamesWith(McpMethodAccess.Write));
        Assert.All(methods.Values, method => Assert.Same(ExpressionMcpJsonContext.Default, method.JsonContext));
        Assert.Equal(["source", "enabled", "expectedRevision", "cancellationToken"],
            methods["apply_lua_config"].Handler.Method.GetParameters().Select(parameter => parameter.Name));

        var read = Assert.IsType<Func<string, CancellationToken, Task<CalculateResult>>>(methods["calculate"].Handler);
        var write = Assert.IsType<Func<string, CancellationToken, Task<CalculateResult>>>(methods["calculate_with_scripts"].Handler);
        var token = TestContext.Current.CancellationToken;
        Assert.Equal("7", (await read("1+2*3", token)).Result);
        Assert.False((await read("double(2)", token)).Success);
        Assert.Equal("4", (await write("double(2)", token)).Result);

        string[] NamesWith(McpMethodAccess access) => methods.Values.Where(method => method.Access == access)
            .Select(method => method.Name).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void GeneratedMetadataUsesTheSameNamesForSchemasAndStructuredResults()
    {
        var json = ExpressionMcpJsonContext.Default;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = json };
        var exporterOptions = new JsonSchemaExporterOptions { TreatNullObliviousAsNonNullable = true };

        var config = JsonSerializer.SerializeToElement(new LuaConfigDto("return {}", true, 42), json.LuaConfigDto);
        var configSchema = options.GetJsonSchemaAsNode(typeof(LuaConfigDto), exporterOptions)["properties"]!.AsObject();
        Assert.Equal(3, configSchema.Count);
        Assert.Contains("source", configSchema);
        Assert.Contains("enabled", configSchema);
        Assert.Contains("revision", configSchema);
        Assert.Equal("return {}", config.GetProperty("source").GetString());
        Assert.True(config.GetProperty("enabled").GetBoolean());
        Assert.Equal(42L, config.GetProperty("revision").GetInt64());

        var list = JsonSerializer.SerializeToElement(
            new ExpressionMcpFunctionList([new("double", "lua", true)]), json.ExpressionMcpFunctionList);
        var listSchema = options.GetJsonSchemaAsNode(typeof(ExpressionMcpFunctionList), exporterOptions);
        Assert.Equal("object", listSchema["type"]!.GetValue<string>());
        var function = list.GetProperty("functions")[0];
        Assert.Equal("double", function.GetProperty("name").GetString());
        Assert.True(function.GetProperty("isEffective").GetBoolean());

        var apply = JsonSerializer.SerializeToElement(new ApplyResult { Conflict = true, Revision = 43 }, json.ApplyResult);
        Assert.True(apply.GetProperty("conflict").GetBoolean());
        Assert.False(apply.GetProperty("saved").GetBoolean());
        Assert.Equal(43L, apply.GetProperty("revision").GetInt64());
    }

    private sealed class RecordingRegistry : IMcpToolRegistry, IMcpModuleRegistration
    {
        public McpModuleDefinition? Module { get; private set; }
        public IReadOnlyList<McpMethodDefinition> Methods { get; private set; } = [];

        public IMcpModuleRegistration RegisterModule(McpModuleDefinition module, IReadOnlyList<McpMethodDefinition> methods)
        {
            Module = module;
            Methods = methods;
            return this;
        }

        public IDisposable RegisterMethod(McpMethodDefinition method) => throw new NotSupportedException();
        public void Dispose() { }
    }

    private sealed class DisabledLuaService : ILuaScriptService
    {
        public IDisposable RegisterObject(string name, IReadOnlyDictionary<string, LuaScriptMethod> methods,
            LuaObjectScope scope = LuaObjectScope.Private) => throw new NotSupportedException();

        public ILuaScriptExecution CreateExecution(string source, LuaExecutionOptions? options = null) =>
            throw new NotSupportedException();
    }

    private sealed class TestScriptFactory(ILogger logger) : IScriptEngineFactory, IScriptEngine
    {
        public ILogger Logger => logger;
        public string EngineId => "test";
        public bool IsRunning => true;
        public IReadOnlySet<string> AvailableFunctions { get; } = new HashSet<string> { "double" };

        public IScriptEngine GetSearchEngine() => this;
        public IScriptEngine CreateDebugEngine() => throw new NotSupportedException();
        public bool CanInvoke(string functionName) => AvailableFunctions.Contains(functionName);
        public object? Invoke(string functionName, params object?[] args) => Convert.ToDecimal(args[0]) * 2;
        public Task<object?> InvokeAsync(string functionName, params object?[] args) => Task.FromResult(Invoke(functionName, args));
        public Task<bool> StartAsync(string? userScript = null) => throw new NotSupportedException();
        public Task<bool> RestartAsync(string? userScript = null) => throw new NotSupportedException();
        public Task StopAsync() => throw new NotSupportedException();
        public void Dispose() { }
        public event EventHandler<ScriptStateChangedEventArgs>? StateChanged { add { } remove { } }
        public event EventHandler<ScriptErrorEventArgs>? Error { add { } remove { } }
        public event EventHandler<ConsoleOutputEventArgs>? ConsoleOutput { add { } remove { } }
    }
}
