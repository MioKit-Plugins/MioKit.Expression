namespace Expression.Models;

public sealed record ExpressionSettingsSnapshot
{
    public bool ScriptEnabled { get; init; } = ExpressionSettings.Defaults.ScriptEnabled;
    public string ScriptContent { get; init; } = ExpressionSettings.Defaults.ScriptContent;
    public bool JavaScriptEnabled { get; init; }
    public bool LuaScriptEnabled { get; init; } = true;
    public string LuaScriptContent { get; init; } = string.Empty;
    public string[] LuaScriptFunctions { get; init; } = [];
    public int DecimalPrecision { get; init; } = ExpressionSettings.Defaults.DecimalPrecision;
    public bool UseThousandsSeparator { get; init; } = ExpressionSettings.Defaults.UseThousandsSeparator;
}
