using Expression.Interfaces;
using Expression.Models;

namespace Expression.Services;

internal sealed class ExpressionFunctions
{
    private readonly LuaExpressionRuntime? lua;
    private readonly IScriptEngine? javaScript;
    private readonly string luaSource = string.Empty;
    private readonly HashSet<string> luaFunctions = new(StringComparer.Ordinal);
    private readonly bool useLuaBuiltIns;
    private readonly Action<string>? log;

    internal ExpressionFunctions(IScriptEngine? javaScript) => this.javaScript = javaScript;

    internal ExpressionFunctions(
        ExpressionSettingsSnapshot settings, LuaExpressionRuntime lua, IScriptEngine javaScript)
    {
        if (!settings.ScriptEnabled) return;

        this.lua = lua;
        if (settings.LuaScriptEnabled)
        {
            luaSource = settings.LuaScriptContent;
            luaFunctions.UnionWith(settings.LuaScriptFunctions);
        }
        this.javaScript = settings.JavaScriptEnabled ? javaScript : null;
        useLuaBuiltIns = !settings.JavaScriptEnabled;
    }

    internal ExpressionFunctions(
        LuaExpressionRuntime lua, string source, string[] functions, Action<string>? log)
    {
        this.lua = lua;
        luaSource = source;
        luaFunctions.UnionWith(functions);
        useLuaBuiltIns = true;
        this.log = log;
    }

    internal bool Contains(string name) =>
        luaFunctions.Contains(name) ||
        javaScript?.CanInvoke(name) == true ||
        (useLuaBuiltIns && lua!.BuiltInFunctions.Contains(name));

    internal Task<object?> InvokeAsync(string name, object?[] arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (luaFunctions.Contains(name))
            return lua!.InvokeAsync(luaSource, name, arguments, cancellationToken, log);
        if (javaScript?.CanInvoke(name) == true)
            return javaScript.InvokeAsync(name, arguments);
        if (useLuaBuiltIns && lua!.BuiltInFunctions.Contains(name))
            return lua.InvokeAsync(string.Empty, name, arguments, cancellationToken, log);
        throw new InvalidOperationException($"脚本函数 {name} 当前不可用");
    }

    internal ExpressionFunctionInfo[] List()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var functions = new List<ExpressionFunctionInfo>();
        Add(luaFunctions, "lua");
        if (javaScript?.IsRunning == true) Add(javaScript.AvailableFunctions, "javascript");
        if (useLuaBuiltIns) Add(lua!.BuiltInFunctions, "builtin_lua");
        return functions.OrderBy(static entry => entry.Name, StringComparer.Ordinal).ToArray();

        void Add(IEnumerable<string> names, string source)
        {
            foreach (var name in names)
                functions.Add(new(name, source, seen.Add(name)));
        }
    }
}
