using System.Text.Json;
using System.Text.RegularExpressions;
using Expression.Services;
using MioKit.Sdk;
using Xunit;

namespace Expression.Tests;

public sealed class LuaExpressionRuntimeTests
{
    [Fact]
    public async Task CheckUsesOnlyUserExportsAndReportsSourceRelativeDiagnostics()
    {
        const string source = "local value = 3\r\nreturn { custom = function() return value end }";
        var service = new RecordingLuaService(new(LuaScriptStatus.CompileError, [], "trace\n",
            new LuaScriptDiagnostic("syntax message", 3, 7)));
        var runtime = new LuaExpressionRuntime(service);

        var failure = await runtime.CheckAsync(source, TestContext.Current.CancellationToken);
        Assert.False(failure.Success);
        Assert.Equal("CompileError", failure.Status);
        Assert.Contains("syntax message", failure.Message, StringComparison.Ordinal);
        Assert.Equal("trace\n", failure.Output);
        Assert.Equal(2, failure.Line);
        Assert.Equal(7, failure.Column);
        Assert.Contains(source, service.Source, StringComparison.Ordinal);
        Assert.DoesNotContain("function expression.add", service.Source, StringComparison.Ordinal);

        service.Result = Success(JsonSerializer.SerializeToElement("zebra"), JsonSerializer.SerializeToElement("custom"));
        var success = await runtime.CheckAsync(source, TestContext.Current.CancellationToken);
        Assert.True(success.Success);
        Assert.Equal(["custom", "zebra"], success.Functions);
        Assert.Null(success.Line);

        var blank = await runtime.CheckAsync("  ", TestContext.Current.CancellationToken);
        Assert.True(blank.Success);
        Assert.Empty(blank.Functions);
        Assert.Equal(2, service.CreateCount);
    }

    [Fact]
    public async Task InvocationTransportsArgumentsAsDataAndPreservesNilPositions()
    {
        const string input = "表情😀 ]=] ]==] \"quoted\"\nreturn 999";
        var arguments = new object?[] { input, null, false, 3.5m };
        var service = new RecordingLuaService(Success(JsonSerializer.SerializeToElement(input)) with { Output = "log\n" });
        var runtime = new LuaExpressionRuntime(service);
        var logs = new List<string>();
        var token = TestContext.Current.CancellationToken;

        var value = await runtime.InvokeAsync("return { echo = function(text) return text end }",
            "echo", arguments, token, logs.Add);

        Assert.Equal(input, value);
        Assert.Equal("log\n", Assert.Single(logs));
        Assert.Equal(LuaScriptPermissions.None, service.Options!.Permissions);
        Assert.Equal(TimeSpan.FromSeconds(2), service.Options.ExecutionTimeout);
        Assert.Equal(token, service.Token);
        Assert.Contains("table.unpack(args, 1, 4)", service.Source, StringComparison.Ordinal);
        Assert.Contains("mio.web.json_null", service.Source, StringComparison.Ordinal);

        var literal = Regex.Match(service.Source, @"json_decode\(\[(=+)\[(.*?)\]\1\]\)");
        Assert.True(literal.Success);
        Assert.Equal("===", literal.Groups[1].Value);
        var transported = JsonSerializer.Deserialize<JsonElement[]>(literal.Groups[2].Value)!;
        Assert.Equal(input, transported[0].GetString());
        Assert.Equal(JsonValueKind.Null, transported[1].ValueKind);
        Assert.False(transported[2].GetBoolean());
        Assert.Equal(3.5m, transported[3].GetDecimal());
    }

    [Fact]
    public async Task BuiltInInvocationUsesPublishedSourceAndReportsFailures()
    {
        var service = new RecordingLuaService(Success(JsonSerializer.SerializeToElement(6)));
        var runtime = new LuaExpressionRuntime(service);
        var token = TestContext.Current.CancellationToken;

        Assert.Equal(6m, await runtime.InvokeAsync(string.Empty, "add", [1, 2, 3], token));
        Assert.Contains(runtime.BuiltInSource, service.Source, StringComparison.Ordinal);
        Assert.True(runtime.BuiltInFunctions.SetEquals([
            "add", "avg", "factorial", "fib", "fromBase", "isPrime", "maximum", "minimum",
            "multiply", "percent", "random", "randomInt", "roundTo", "toBase",
        ]));

        service.Result = new(LuaScriptStatus.TimedOut, [], "", null);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => runtime.InvokeAsync("", "add", [], token));
        Assert.Contains("超时", error.Message, StringComparison.Ordinal);

        await Assert.ThrowsAsync<ArgumentException>(
            () => runtime.InvokeAsync("", "x'); error('s')", [], token));
        Assert.Equal(2, service.CreateCount);
    }

    [Fact]
    public async Task OversizedUtf8SourceAndCancellationDoNotCreateExecution()
    {
        var service = new RecordingLuaService(Success());
        var runtime = new LuaExpressionRuntime(service);

        var result = await runtime.CheckAsync(new string('中', 90_000), TestContext.Current.CancellationToken);
        Assert.False(result.Success);
        Assert.Contains("256 KiB", result.Message, StringComparison.Ordinal);

        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => runtime.InvokeAsync("", "add", [], cancellation.Token));
        Assert.Equal(0, service.CreateCount);
    }

    private static LuaScriptResult Success(params JsonElement[] values) =>
        new(LuaScriptStatus.Succeeded, values, "", null);

    private sealed class RecordingLuaService(LuaScriptResult result) : ILuaScriptService
    {
        public LuaScriptResult Result { get; set; } = result;
        public string Source { get; private set; } = "";
        public LuaExecutionOptions? Options { get; private set; }
        public CancellationToken Token { get; private set; }
        public int CreateCount { get; private set; }

        public IDisposable RegisterObject(string name, IReadOnlyDictionary<string, LuaScriptMethod> methods,
            LuaObjectScope scope = LuaObjectScope.Private) => throw new NotSupportedException();

        public ILuaScriptExecution CreateExecution(string source, LuaExecutionOptions? options = null)
        {
            Source = source;
            Options = options;
            CreateCount++;
            return new Execution(this);
        }

        private sealed class Execution(RecordingLuaService owner) : ILuaScriptExecution
        {
            public Task<LuaScriptResult> RunAsync(CancellationToken cancellationToken = default)
            {
                owner.Token = cancellationToken;
                return Task.FromResult(owner.Result);
            }
        }
    }
}
