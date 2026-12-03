using Expression.Interfaces;
using Expression.Models;

namespace Expression.Services;

/// <summary>
/// 搜索框表达式计算服务
/// 使用全局共享的搜索引擎，不负责其生命周期管理
/// </summary>
public class SearchExpressionEvaluator : ExpressionEvaluator
{
    private readonly IScriptEngine _searchEngine;
    private readonly LuaExpressionRuntime? lua;
    private readonly Func<ExpressionSettingsSnapshot>? getSettings;

    /// <summary>
    /// 通过工厂获取共享的搜索引擎
    /// </summary>
    /// <param name="factory">脚本引擎工厂</param>
    public SearchExpressionEvaluator(IScriptEngineFactory factory)
        : base(factory.GetSearchEngine(), ownsScriptEngine: false, factory.Logger)
    {
        _searchEngine = factory.GetSearchEngine();
    }

    public SearchExpressionEvaluator(IScriptEngineFactory factory, LuaExpressionRuntime lua)
        : this(factory, lua, () => ExpressionSettings.Store.Current) { }

    internal SearchExpressionEvaluator(
        IScriptEngineFactory factory, LuaExpressionRuntime lua, Func<ExpressionSettingsSnapshot> getSettings)
        : this(factory)
    {
        this.lua = lua;
        this.getSettings = getSettings;
    }

    internal override ExpressionFunctions GetFunctions() =>
        getSettings is null ? base.GetFunctions() : GetFunctions(getSettings());

    internal ExpressionFunctions GetFunctions(ExpressionSettingsSnapshot settings) =>
        lua is null ? base.GetFunctions() : new ExpressionFunctions(settings, lua, _searchEngine);

    /// <summary>
    /// 搜索引擎实例
    /// </summary>
    public IScriptEngine SearchEngine => _searchEngine;

    /// <summary>
    /// 可用的自定义函数
    /// </summary>
    public IReadOnlySet<string> AvailableFunctions => GetFunctions().List()
        .Where(static function => function.IsEffective)
        .Select(static function => function.Name)
        .ToHashSet(StringComparer.Ordinal);
}
