using System.Diagnostics;
using System.Text.RegularExpressions;
using Expression.Interfaces;
using Expression.Models;
using NCalc;
using Serilog;

namespace Expression.Services;

public class ExpressionEvaluator : IDisposable
{
    private static readonly Regex PureNumberRegex = new(
        @"^\s*[+-]?\d+(\.\d+)?([eE][+-]?\d+)?\s*$", RegexOptions.Compiled);
    private static readonly Regex PercentRegex = new(
        """
        '(?:\\.|[^'\\])*' | "(?:\\.|[^"\\])*" | \[[^\]]*\] | \{[^}]*\} | \#[^\#]*\#
        | (?<![\w.]) (?<number> (?:\d+(?:\.\d*)?|\.\d+) (?:[eE][+-]?\d+)? ) \s*%
        """,
        RegexOptions.Compiled | RegexOptions.IgnorePatternWhitespace);
    private static readonly Regex ModuloOperandRegex = new(
        """\G\s*(?:[\d.(\[\{'"#]|(?!(?:and|or|xor|in|like|not)\b)[\p{L}_])""",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly HashSet<string> BuiltInFunctions = new(StringComparer.OrdinalIgnoreCase)
    {
        "abs", "acos", "asin", "atan", "ceiling", "cos", "exp", "floor",
        "ieeeremainder", "log", "log10", "max", "min", "pow", "round",
        "sign", "sin", "sqrt", "tan", "truncate", "if", "in"
    };

    private readonly ILogger logger;
    private readonly IScriptEngine? scriptEngine;
    private readonly bool ownsScriptEngine;
    private bool disposed;

    public ExpressionEvaluator(IScriptEngine? scriptEngine, bool ownsScriptEngine, ILogger logger)
    {
        this.scriptEngine = scriptEngine;
        this.ownsScriptEngine = ownsScriptEngine;
        this.logger = logger.ForContext<ExpressionEvaluator>();
    }

    protected IScriptEngine? ScriptEngine => scriptEngine;

    internal virtual ExpressionFunctions GetFunctions() => new(scriptEngine);

    public bool CanExecute(string expression) => CanExecute(expression, GetFunctions());

    internal bool CanExecute(string expression, ExpressionFunctions functions)
    {
        if (string.IsNullOrWhiteSpace(expression)) return false;
        try
        {
            var source = PreprocessExpression(expression.Trim());
            if (PureNumberRegex.IsMatch(source)) return false;

            var parsed = new NCalc.Expression(source);
            return !parsed.HasErrors() && parsed.GetFunctionNames()
                .All(name => BuiltInFunctions.Contains(name) || functions.Contains(name));
        }
        catch (Exception ex)
        {
            logger.Debug(ex, "Expression search candidate could not be parsed");
            return false;
        }
    }

    public Task<EvaluationResult> EvaluateContextAsync(Models.ExpressionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return EvaluateToResultAsync(context.ParsedExpression,
            context.Parameters.ToDictionary(pair => pair.Key, pair => pair.Value));
    }

    public Task<EvaluationResult> EvaluateToResultAsync(
        string expression, IDictionary<string, object?>? parameters = null) =>
        EvaluateToResultAsync(expression, parameters, GetFunctions(), CancellationToken.None);

    public Task<ExpressionResult> EvaluateAsync(string expression) => EvaluateAsync(expression, null);

    public Task<ExpressionResult> EvaluateAsync(string expression, IDictionary<string, object?>? parameters) =>
        EvaluateAsync(expression, parameters, GetFunctions(), CancellationToken.None);

    internal async Task<ExpressionResult> EvaluateAsync(
        string expression, IDictionary<string, object?>? parameters, ExpressionFunctions functions,
        CancellationToken cancellationToken)
    {
        var evaluation = await EvaluateToResultAsync(expression, parameters, functions, cancellationToken)
            .ConfigureAwait(false);
        return evaluation.Success
            ? ExpressionResult.Ok(expression, evaluation.Value)
            : ExpressionResult.Fail(expression ?? string.Empty, evaluation.Error!.Message);
    }

    private async Task<EvaluationResult> EvaluateToResultAsync(
        string expression, IDictionary<string, object?>? parameters, ExpressionFunctions functions,
        CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(expression))
            return Failure(ErrorCodes.EmptyInput, "表达式不能为空");

        var invokedScript = false;
        try
        {
            var source = PreprocessExpression(expression.Trim());
            var parsed = new NCalc.Expression(source);
            if (parsed.HasErrors())
                return Failure(ErrorCodes.InvalidSyntax, parsed.Error?.Message ?? "表达式语法错误");

            object? value;
            try
            {
                value = await EvaluateCoreAsync(ExpressionOptions.IgnoreCaseAtBuiltInFunctions |
                    ExpressionOptions.DecimalAsDefault).ConfigureAwait(false);
            }
            // Retry arithmetic overflow only before any script function has run.
            catch (OverflowException) when (!invokedScript)
            {
                value = await EvaluateCoreAsync(ExpressionOptions.IgnoreCaseAtBuiltInFunctions).ConfigureAwait(false);
            }
            return EvaluationResult.Ok(value, value?.ToString(), stopwatch.Elapsed);

            async Task<object?> EvaluateCoreAsync(ExpressionOptions options)
            {
                var calculation = new NCalc.Expression(source) { Options = options };
                calculation.EvaluateAsyncFunction += async (name, args) =>
                {
                    if (!functions.Contains(name)) return;
                    var values = new object?[args.Parameters.Count];
                    for (var i = 0; i < values.Length; i++)
                        values[i] = await args.Parameters.EvaluateAsync(i).ConfigureAwait(false);

                    invokedScript = true;
                    args.Result = await functions.InvokeAsync(name, values, args.CancellationToken)
                        .ConfigureAwait(false);
                };

                if (parameters is not null)
                {
                    foreach (var (key, parameter) in parameters)
                        calculation.Parameters[key] = parameter;
                }

                var result = await calculation.EvaluateAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (result is System.Collections.IEnumerable and not string)
                    throw new InvalidOperationException("表达式结果不是有效的计算值");
                return result;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.Error(ex, "Expression evaluation failed");
            return Failure(ErrorCodes.EvaluationFailed, ex.Message, ex);
        }

        EvaluationResult Failure(string code, string message, Exception? exception = null) =>
            EvaluationResult.Fail(new ExpressionError
            {
                Code = code,
                Message = message,
                Context = expression,
                InnerException = exception
            }, stopwatch.Elapsed);
    }

    private static string PreprocessExpression(string expression) =>
        PercentRegex.Replace(expression, match =>
        {
            var number = match.Groups["number"];
            if (!number.Success || ModuloOperandRegex.IsMatch(expression, match.Index + match.Length))
                return match.Value;
            // A signed right operand can be grouped, leaving 10% - 2 as percentage subtraction.
            return $"({number.Value}/100.0)";
        });

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (disposed) return;
        if (disposing && ownsScriptEngine) scriptEngine?.Dispose();
        disposed = true;
    }
}
