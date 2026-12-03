using System.Text.Json;

namespace Expression.Services;

internal sealed class ExpressionLuaModule(ILuaScriptService lua, ExpressionWorkbenchService workbench)
    : IPluginLifecycleComponent
{
    private IDisposable? registration;

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        registration ??= lua.RegisterObjectWithDocumentation("expression",
            new Dictionary<string, LuaScriptMethodDefinition>
            {
                ["calculate"] = new(CalculateAsync, ["expression"],
                    "计算表达式，可调用工作台已启用的函数。计算失败时抛出 Lua 错误。",
                    "number|boolean|string|nil")
            }, LuaObjectScope.Host);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        Interlocked.Exchange(ref registration, null)?.Dispose();
        return Task.CompletedTask;
    }

    private async ValueTask<JsonElement?> CalculateAsync(
        IReadOnlyList<JsonElement> arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var expression = arguments.Count == 1 && arguments[0].ValueKind == JsonValueKind.String
            ? arguments[0].GetString()
            : null;
        if (string.IsNullOrWhiteSpace(expression))
            throw new ArgumentException("expression.calculate 需要一个非空的表达式字符串。");

        var result = await workbench.EvaluateWithScriptsAsync(expression, cancellationToken).ConfigureAwait(false);
        if (!result.Success)
            throw new InvalidOperationException(result.ErrorMessage ?? "表达式计算失败。");

        return result.Value switch
        {
            null => null,
            double number when !double.IsFinite(number) => throw NonFiniteResult(),
            float number when !float.IsFinite(number) => throw NonFiniteResult(),
            string or char or bool or sbyte or byte or short or ushort or int or uint or long or ulong
                or float or double or decimal or DateTime or DateTimeOffset or TimeSpan or Guid =>
                JsonSerializer.SerializeToElement(result.Value),
            _ => throw new InvalidOperationException("表达式结果无法转换为 Lua 标量。")
        };
    }

    private static InvalidOperationException NonFiniteResult() => new("表达式结果不是有限数字。");
}
