using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Expression.Models;

namespace Expression.Services;

public sealed partial class LuaExpressionRuntime(ILuaScriptService lua)
{
    private const int MaxExecutionSourceBytes = 256 * 1024;
    private const int ExecutionTimeoutMilliseconds = 2_000;
    private const string SourcePrefix = "local function initialize_expression()\n";
    private const string Initialize = "\nend\nlocal expression = initialize_expression()\n"
        + "if type(expression) ~= 'table' then error('Lua 脚本必须通过 return 返回自定义函数表') end\n";
    private const string InspectFunctions = """
        local names = {}
        for name, value in pairs(expression) do
            if type(name) == "string" and type(value) == "function"
                and name:match("^[A-Za-z_][A-Za-z0-9_]*$") then
                names[#names + 1] = name
            end
        end
        return table.unpack(names)
        """;

    private static readonly string DefaultSource = ReadBuiltInSource();
    private static readonly FrozenSet<string> DefaultFunctions = BuiltInFunctionDeclaration()
        .Matches(DefaultSource)
        .Select(match => match.Groups[1].Value)
        .ToFrozenSet(StringComparer.Ordinal);

    public string BuiltInSource => DefaultSource;

    public IReadOnlySet<string> BuiltInFunctions => DefaultFunctions;

    public async Task<LuaScriptCheckResult> CheckAsync(
        string source,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(source))
        {
            return new LuaScriptCheckResult
            {
                Success = true,
                Message = "Lua 脚本检查通过",
                Status = nameof(LuaScriptStatus.Succeeded),
            };
        }

        var execution = await RunAsync(source, InspectFunctions, mapDiagnostic: true, cancellationToken)
            .ConfigureAwait(false);
        var result = execution.Result;
        var success = result.Status == LuaScriptStatus.Succeeded;
        return new LuaScriptCheckResult
        {
            Success = success,
            Message = success ? "Lua 脚本检查通过" : FailureMessage(result),
            Functions = success
                ? result.Values.Select(value => value.GetString()!).Order(StringComparer.Ordinal).ToArray()
                : [],
            Output = result.Output,
            Status = result.Status.ToString(),
            Line = execution.Line,
            Column = execution.Line.HasValue ? result.Diagnostic?.Column : null,
        };
    }

    public async Task<object?> InvokeAsync(
        string source,
        string name,
        object?[] arguments,
        CancellationToken cancellationToken = default,
        Action<string>? log = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(arguments);
        if (!FunctionName().IsMatch(name))
            throw new ArgumentException("Lua 函数名只能包含英文字母、数字和下划线，且不能以数字开头。", nameof(name));

        var jsonArguments = LuaLongString(JsonSerializer.Serialize(arguments));
        var argumentCount = arguments.Length.ToString(CultureInfo.InvariantCulture);
        var invoke = $$"""
            local fn = expression["{{name}}"]
            if type(fn) ~= "function" then error("找不到 Lua 函数 {{name}}") end
            local args = mio.web.json_decode({{jsonArguments}})
            for index = 1, {{argumentCount}} do
                if args[index] == mio.web.json_null then args[index] = nil end
            end
            local result = fn(table.unpack(args, 1, {{argumentCount}}))
            return result
            """;
        var useBuiltIn = string.IsNullOrWhiteSpace(source);
        var execution = await RunAsync(useBuiltIn ? DefaultSource : source, invoke, !useBuiltIn, cancellationToken)
            .ConfigureAwait(false);
        var result = execution.Result;
        if (result.Output.Length > 0)
            log?.Invoke(result.Output);
        if (result.Status != LuaScriptStatus.Succeeded)
        {
            var message = FailureMessage(result);
            if (execution.Line is int line)
                message = $"第 {line} 行：{message}";
            throw new InvalidOperationException(message);
        }

        if (result.Values.Count == 0)
            return null;

        var value = result.Values[0];
        return value.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
            JsonValueKind.Number => value.GetDouble(),
            _ => throw new InvalidOperationException("Lua 函数必须返回数字、文本、布尔值或 nil。"),
        };
    }

    private async Task<(LuaScriptResult Result, int? Line)> RunAsync(
        string source, string operation, bool mapDiagnostic, CancellationToken cancellationToken)
    {
        var chunk = string.Concat(SourcePrefix, source, Initialize, operation);
        if (Encoding.UTF8.GetByteCount(chunk) > MaxExecutionSourceBytes)
        {
            return (new LuaScriptResult(LuaScriptStatus.CompileError, [], string.Empty,
                new LuaScriptDiagnostic("Lua 脚本与运行参数总长度必须小于或等于 256 KiB。", null, null)), null);
        }

        var execution = lua.CreateExecution(chunk, new LuaExecutionOptions
        {
            Permissions = LuaScriptPermissions.None,
            ExecutionTimeout = TimeSpan.FromMilliseconds(ExecutionTimeoutMilliseconds),
        });
        var result = await execution.RunAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (!mapDiagnostic || result.Diagnostic?.Line is not int chunkLine)
            return (result, null);

        // The initializer declaration occupies the first line of the generated chunk.
        var line = chunkLine - 1;
        return (result, line >= 1 && line <= CountLineBreaks(source) + 1 ? line : null);
    }

    private static string FailureMessage(LuaScriptResult result)
    {
        var message = result.Status switch
        {
            LuaScriptStatus.CompileError => "Lua 脚本语法错误",
            LuaScriptStatus.RuntimeError => "Lua 脚本运行失败",
            LuaScriptStatus.Canceled => "Lua 脚本执行已取消",
            LuaScriptStatus.TimedOut => "Lua 脚本执行超时",
            LuaScriptStatus.Busy => "Lua 运行服务繁忙，请稍后重试",
            _ => "Lua 脚本执行失败",
        };
        return string.IsNullOrWhiteSpace(result.Diagnostic?.Message)
            ? message
            : $"{message}：{result.Diagnostic.Message}";
    }

    private static string LuaLongString(string value)
    {
        // JSON arrays end in ']'. At least one '=' prevents that bracket from
        // overlapping the Lua string delimiter.
        var equals = "=";
        while (value.Contains($"]{equals}]", StringComparison.Ordinal))
            equals += "=";

        return $"[{equals}[{value}]{equals}]";
    }

    private static int CountLineBreaks(string source) =>
        Regex.Count(source, "\r\n|\r|\n");

    private static string ReadBuiltInSource()
    {
        using var stream = typeof(LuaExpressionRuntime).Assembly.GetManifestResourceStream("Expression.Assets.expression.lua")
            ?? throw new InvalidOperationException("找不到内置 Lua 脚本。");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    [GeneratedRegex(@"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex FunctionName();

    [GeneratedRegex(@"(?m)^function expression\.([A-Za-z_][A-Za-z0-9_]*)\(", RegexOptions.CultureInvariant)]
    private static partial Regex BuiltInFunctionDeclaration();
}
