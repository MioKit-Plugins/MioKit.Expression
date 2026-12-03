namespace Expression.Models;

public class ApplyResult
{
    public bool Success { get; set; }
    public bool Saved { get; set; }
    public bool Conflict { get; set; }
    public long Revision { get; set; }
    public string Message { get; set; } = string.Empty;
}

public class CalculateResult
{
    public bool Success { get; set; }
    public string Result { get; set; } = string.Empty;
    public string? Error { get; set; }
}

public sealed class ExpressionWorkbenchSettingsDto
{
    public string ScriptContent { get; init; } = string.Empty;
    public string LuaScriptContent { get; init; } = string.Empty;
    public int DecimalPrecision { get; init; }
    public bool UseThousandsSeparator { get; init; }
    public bool ScriptEnabled { get; init; }
    public bool JavaScriptEnabled { get; init; }
    public bool LuaScriptEnabled { get; init; }
    public long Revision { get; init; }
}

public sealed record ExpressionFunctionInfo(string Name, string Source, bool IsEffective);

public sealed record LuaConfigDto(string Source, bool Enabled, long Revision);

public sealed class LuaScriptCheckResult
{
    public bool Success { get; init; }
    public string Message { get; init; } = string.Empty;
    public string[] Functions { get; init; } = [];
    public string Output { get; init; } = string.Empty;
    public string? Status { get; init; }
    public int? Line { get; init; }
    public int? Column { get; init; }
}

public sealed class ExpressionConfigurationChangedEventArgs : EventArgs
{
    public long Revision { get; init; }
}

public sealed class ExpressionLogEventArgs : EventArgs
{
    public string Level { get; init; } = "info";
    public string Message { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; }
}
