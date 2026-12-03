using System.ComponentModel;
using System.Text.Json.Serialization;
using Expression.Models;

namespace Expression.Services;

internal sealed class ExpressionMcpToolContributor(ExpressionWorkbenchService workbench) : IMcpToolContributor
{
    public void RegisterTools(IMcpToolRegistry registry)
    {
        var json = ExpressionMcpJsonContext.Default;
        registry.RegisterModule(new("expression", "表达式计算", "计算表达式，查询可用函数，以及读取、检查和应用表达式工作台的 Lua 配置。"),
        [
            new("calculate", "使用 NCalc 运算符和内置函数计算表达式。", McpMethodAccess.Read, CalculateAsync,
                "计算只使用显式输入，不读取或写入剪贴板，也不执行脚本。返回按工作台设置格式化的结果或错误。", json),
            new("list_functions", "查看工作台当前可用的内置脚本函数和自定义函数。", McpMethodAccess.Read, ListFunctions,
                "每项包含函数名、来源和是否实际生效。读取已加载的函数清单，不执行脚本。", json),
            new("get_lua_config", "读取表达式工作台已保存的 Lua 源码、启用状态和修订号。", McpMethodAccess.Read,
                workbench.GetLuaConfig, "修订号在当前插件运行期间有效。应用配置前请重新读取。", json),
            new("calculate_with_scripts", "使用当前已应用的脚本函数计算表达式。", McpMethodAccess.Write,
                CalculateWithScriptsAsync, "可能执行已启用的 Lua 或兼容 JavaScript 函数。只使用显式表达式，不读取或写入剪贴板。", json),
            new("check_lua", "检查 Lua 草稿并列出它提供的函数。", McpMethodAccess.Write, CheckLuaAsync,
                "会运行脚本的初始化代码以检查导出函数，不保存或应用草稿。", json),
            new("apply_lua_config", "保存表达式工作台的 Lua 源码和启用状态。", McpMethodAccess.Write, ApplyLuaAsync,
                "修改源码或启用 Lua 时会运行初始化代码检查导出函数。修订冲突时请用 get_lua_config 重新读取后再提交。", json)
        ]);
    }

    private Task<CalculateResult> CalculateAsync(
        [Description("要计算的 NCalc 表达式，例如 1+2*3。")]
        string expression,
        CancellationToken cancellationToken) => workbench.CalculateAsync(expression, withScripts: false, cancellationToken);

    private Task<CalculateResult> CalculateWithScriptsAsync(
        [Description("要计算的 NCalc 表达式。可用函数见 list_functions。")]
        string expression,
        CancellationToken cancellationToken) => workbench.CalculateAsync(expression, withScripts: true, cancellationToken);

    private ExpressionMcpFunctionList ListFunctions() => new(workbench.ListFunctions());

    private Task<LuaScriptCheckResult> CheckLuaAsync(
        [Description("要检查的 Lua 源码。返回一张以函数名为键、以函数为值的表。")]
        string source,
        CancellationToken cancellationToken) => workbench.CheckLuaAsync(source, cancellationToken);

    private Task<ApplyResult> ApplyLuaAsync(
        [Description("要保存的 Lua 源码。")]
        string source,
        [Description("是否启用这份 Lua 脚本。")]
        bool enabled,
        [Description("刚从 get_lua_config 取得的 revision，用来检测并发更新。")]
        long expectedRevision,
        CancellationToken cancellationToken) => workbench.ApplyLuaAsync(source, enabled, expectedRevision, cancellationToken);
}

internal sealed record ExpressionMcpFunctionList(ExpressionFunctionInfo[] Functions);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(CalculateResult))]
[JsonSerializable(typeof(ExpressionMcpFunctionList))]
[JsonSerializable(typeof(LuaConfigDto))]
[JsonSerializable(typeof(LuaScriptCheckResult))]
[JsonSerializable(typeof(ApplyResult))]
internal partial class ExpressionMcpJsonContext : JsonSerializerContext
{
}
