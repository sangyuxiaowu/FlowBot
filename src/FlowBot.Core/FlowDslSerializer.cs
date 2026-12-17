using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace FlowBot.Core;

public sealed class FlowDslDocument
{
    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Date { get; set; } = string.Empty;

    public int Schema { get; set; } = 2;

    public string Mode { get; set; } = "easy";

    public string Language { get; set; } = FlowDslSerializer.LanguageVersion;

    public string BodyText { get; set; } = string.Empty;

    public FlowTrigger? Trigger { get; set; }

    public FlowDslEasySubsetAnalysis EasySubset { get; set; } = FlowDslEasySubsetAnalysis.Supported;

    public AutomationPlan Plan { get; set; } = new();
}

public sealed class FlowDslParseResult
{
    public FlowDslDocument Document { get; init; } = new();

    public string FormattedSource { get; init; } = string.Empty;

    public AutomationPlan Plan => Document.Plan;

    public FlowDslEasySubsetAnalysis EasySubset => Document.EasySubset;
}

public sealed class FlowDslEasySubsetAnalysis
{
    public static FlowDslEasySubsetAnalysis Supported { get; } = new()
    {
        IsSupported = true,
        Reasons = []
    };

    public bool IsSupported { get; init; }

    public IReadOnlyList<string> Reasons { get; init; } = [];
}

public sealed class FlowDslDiagnosticException : InvalidOperationException
{
    public FlowDslDiagnosticException(string message, int line, int column)
        : base($"{message}（第{line}行，第{column}列）")
    {
        Line = line;
        Column = column;
    }

    public int Line { get; }

    public int Column { get; }
}

public static class FlowDslSerializer
{
    public const string LanguageVersion = "flowbot-dsl-v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public static FlowDslParseResult Parse(string content)
    {
        var document = DeserializeDocument(content);
        return new FlowDslParseResult
        {
            Document = document,
            FormattedSource = Serialize(document)
        };
    }

    public static string Format(string content)
    {
        return Parse(content).FormattedSource;
    }

    public static FlowDslEasySubsetAnalysis AnalyzeEasySubset(string content)
    {
        return Parse(content).EasySubset;
    }

    public static bool LooksLikeDsl(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return false;
        }

        var trimmed = content.TrimStart();
        return trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith("flow main()", StringComparison.Ordinal);
    }

    public static string Serialize(AutomationPlan plan, string mode = "easy", DateTimeOffset? now = null)
    {
        if (!string.IsNullOrWhiteSpace(plan.SourceText))
        {
            var parsed = Parse(plan.SourceText).Document;
            parsed.Name = string.IsNullOrWhiteSpace(plan.Name) ? parsed.Name : plan.Name;
            parsed.Description = plan.Description ?? string.Empty;
            parsed.Trigger = plan.Trigger;
            parsed.Mode = string.IsNullOrWhiteSpace(plan.Mode) ? mode : plan.Mode;
            parsed.Date = (now ?? DateTimeOffset.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return Serialize(parsed);
        }

        var document = new FlowDslDocument
        {
            Name = plan.Name,
            Description = plan.Description,
            Date = (now ?? DateTimeOffset.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            Schema = 2,
            Mode = string.IsNullOrWhiteSpace(plan.Mode) ? (string.IsNullOrWhiteSpace(mode) ? "easy" : mode) : plan.Mode,
            Language = LanguageVersion,
            Trigger = plan.Trigger,
            Plan = Clone(plan)
        };

        document.Plan.Id = string.Empty;
        return Serialize(document);
    }

    public static string Serialize(FlowDslDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(document.Plan);

        var builder = new StringBuilder();
        WriteHeader(builder, "name", document.Name);
        WriteHeader(builder, "desc", document.Description);
        WriteHeader(builder, "date", string.IsNullOrWhiteSpace(document.Date)
            ? DateTimeOffset.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : document.Date);
        WriteHeader(builder, "schema", document.Schema.ToString(CultureInfo.InvariantCulture));
        WriteHeader(builder, "mode", string.IsNullOrWhiteSpace(document.Mode) ? "easy" : document.Mode);
        WriteHeader(builder, "lang", string.IsNullOrWhiteSpace(document.Language) ? LanguageVersion : document.Language);
        if (document.Trigger is not null)
        {
            WriteHeader(builder, "trigger", JsonSerializer.Serialize(document.Trigger, JsonOptions));
        }
        builder.AppendLine();

        if (!string.IsNullOrWhiteSpace(document.BodyText))
        {
            builder.AppendLine(document.BodyText.TrimEnd());
            return builder.ToString();
        }

        builder.AppendLine("flow main() {");
        WriteSteps(builder, document.Plan.Steps, 1);
        builder.AppendLine("}");
        return builder.ToString();
    }

    public static FlowDslDocument DeserializeDocument(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("流程内容不能为空。");
        }

        var parser = new Parser(content);
        return parser.ParseDocument();
    }

    public static AutomationPlan Deserialize(string content)
    {
        var parsed = Parse(content);
        var document = parsed.Document;
        var plan = document.Plan;
        if (string.IsNullOrWhiteSpace(plan.Name))
        {
            plan.Name = string.IsNullOrWhiteSpace(document.Name) ? "FlowBot 默认流程" : document.Name;
        }

        if (string.IsNullOrWhiteSpace(plan.Description))
        {
            plan.Description = document.Description ?? string.Empty;
        }

        plan.Mode = string.IsNullOrWhiteSpace(document.Mode) ? "easy" : document.Mode;
        plan.SourceText = NormalizeLineEndings(content);

        return plan;
    }

    public static AutomationPlan Clone(AutomationPlan plan)
    {
        return JsonSerializer.Deserialize<AutomationPlan>(JsonSerializer.Serialize(plan, JsonOptions), JsonOptions)
            ?? throw new InvalidOperationException("流程复制失败。");
    }

    private static void WriteHeader(StringBuilder builder, string key, string value)
    {
        builder.Append("// ");
        builder.Append(key);
        builder.Append(": ");
        builder.AppendLine((value ?? string.Empty).Replace("\r", " ").Replace("\n", " ").Trim());
    }

    private static string NormalizeLineEndings(string content)
    {
        return content.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    private static void WriteSteps(StringBuilder builder, IReadOnlyList<AutomationStep> steps, int indentLevel)
    {
        foreach (var step in steps)
        {
            WriteStep(builder, step, indentLevel);
        }
    }

    private static void WriteStep(StringBuilder builder, AutomationStep step, int indentLevel)
    {
        var indent = new string(' ', indentLevel * 2);
        switch (step.Kind)
        {
            case AutomationStepKind.TextCondition:
                builder.Append(indent).Append("if (textMatch(")
                    .Append(SerializeRegion(step.Region)).Append(", ")
                    .Append(Quote(step.ExpectedText)).Append(", ")
                    .Append(Quote(step.MatchMode.ToString())).Append(", ")
                    .Append(Quote(step.RecognitionMode.ToString())).AppendLine(")) {");
                WriteSteps(builder, step.WhenMatched, indentLevel + 1);
                if (step.WhenNotMatched.Count > 0)
                {
                    builder.Append(indent).AppendLine("}");
                    builder.Append(indent).AppendLine("else {");
                    WriteSteps(builder, step.WhenNotMatched, indentLevel + 1);
                }
                builder.Append(indent).AppendLine("}");
                break;

            case AutomationStepKind.RepeatUntilText:
                builder.Append(indent).Append("repeatUntilText(")
                    .Append(SerializeRegion(step.Region)).Append(", ")
                    .Append(Quote(step.ExpectedText)).Append(", ")
                    .Append(Quote(step.MatchMode.ToString())).Append(", ")
                    .Append(Quote(step.RecognitionMode.ToString())).Append(", ")
                    .Append(step.MaxAttempts.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.IntervalMilliseconds.ToString(CultureInfo.InvariantCulture)).AppendLine(") {");
                WriteSteps(builder, step.LoopSteps, indentLevel + 1);
                builder.Append(indent).AppendLine("}");
                break;

            case AutomationStepKind.Swipe:
                builder.Append(indent).Append("swipe(")
                    .Append(step.StartX.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.StartY.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.EndX.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.EndY.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).AppendLine(")");
                break;

            case AutomationStepKind.Tap:
                builder.Append(indent).Append("tap(")
                    .Append(step.X.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.Y.ToString(CultureInfo.InvariantCulture));
                if (step.UseLastOcrMatchPoint)
                {
                    builder.Append(", from: \"lastOcrMatch\"");
                }

                builder.AppendLine(")");
                break;

            case AutomationStepKind.Delay:
                builder.Append(indent).Append("delay(")
                    .Append(step.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).AppendLine(")");
                break;

            case AutomationStepKind.Tone:
                builder.Append(indent).Append("tone(")
                    .Append(Quote(step.ToneKind.ToString())).Append(", ")
                    .Append(step.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(step.UseSystemTone ? "true" : "false").AppendLine(")");
                break;

            case AutomationStepKind.Vibrate:
                builder.Append(indent).Append("vibrate(")
                    .Append(Quote(step.VibrationPattern.ToString())).Append(", ")
                    .Append(step.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).AppendLine(")");
                break;

            case AutomationStepKind.FindAndTap:
                builder.Append(indent).Append("findAndTap({ region: ")
                    .Append(SerializeRegion(step.Region))
                    .Append(", text: ").Append(Quote(step.FindText))
                    .Append(", className: ").Append(Quote(step.FindClassName))
                    .Append(", recognition: ").Append(Quote(step.RecognitionMode.ToString()))
                    .Append(", timeoutMs: ").Append(step.FindTimeoutMilliseconds.ToString(CultureInfo.InvariantCulture))
                    .AppendLine(" })");
                break;

            case AutomationStepKind.OcrBranchSwitch:
                builder.Append(indent).Append("ocrBranchSwitch({ region: ")
                    .Append(SerializeRegion(step.Region))
                    .Append(", overlapThresholdPercent: ").Append(step.OverlapThresholdPercent.ToString(CultureInfo.InvariantCulture))
                    .Append(", storeLastMatch: ").Append(step.StoreLastOcrMatchPoint ? "true" : "false")
                    .Append(", useDetection: ").Append(step.UseOcrDetection ? "true" : "false")
                    .AppendLine(" }) {");

                foreach (var branch in step.OcrBranches)
                {
                    builder.Append(indent).Append("  case (")
                        .Append(SerializeRegion(branch.Region)).Append(", ")
                        .Append(Quote(branch.ExpectedText)).Append(", ")
                        .Append(Quote(branch.MatchMode.ToString())).Append(", ")
                        .Append(Quote(string.IsNullOrWhiteSpace(branch.Name) ? $"分支 {step.OcrBranches.IndexOf(branch) + 1}" : branch.Name)).AppendLine(") {");
                    WriteSteps(builder, branch.Steps, indentLevel + 2);
                    builder.Append(indent).AppendLine("  }");
                }

                if (step.DefaultSteps.Count > 0)
                {
                    builder.Append(indent).AppendLine("  default {");
                    WriteSteps(builder, step.DefaultSteps, indentLevel + 2);
                    builder.Append(indent).AppendLine("  }");
                }

                builder.Append(indent).AppendLine("}");
                break;

            case AutomationStepKind.LaunchApp:
                builder.Append(indent).Append("launchApp({ packageName: ")
                    .Append(Quote(step.PackageName))
                    .Append(", action: ").Append(Quote(step.IntentAction))
                    .Append(", dataUri: ").Append(Quote(step.IntentDataUri))
                    .AppendLine(" })");
                break;

            case AutomationStepKind.SystemKey:
                builder.Append(indent).Append("systemKey(")
                    .Append(Quote(step.SystemKeyKind.ToString()))
                    .AppendLine(")");
                break;

            case AutomationStepKind.MediaMute:
                builder.Append(indent).Append("mediaMute(")
                    .Append(step.MediaMuted ? "true" : "false")
                    .AppendLine(")");
                break;

            default:
                throw new InvalidOperationException($"暂不支持将步骤类型 {step.Kind} 导出为 DSL。");
        }
    }

    private static string SerializeRegion(ScreenRegion region)
    {
        return $"{{ left: {region.Left.ToString(CultureInfo.InvariantCulture)}, top: {region.Top.ToString(CultureInfo.InvariantCulture)}, width: {region.Width.ToString(CultureInfo.InvariantCulture)}, height: {region.Height.ToString(CultureInfo.InvariantCulture)} }}";
    }

    private static string Quote(string? value)
    {
        return JsonSerializer.Serialize(value ?? string.Empty, JsonOptions);
    }

    private static string SerializeBody(IReadOnlyList<TopLevelDeclaration> declarations)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < declarations.Count; i++)
        {
            if (i > 0)
            {
                builder.AppendLine();
            }

            WriteDeclaration(builder, declarations[i]);
        }

        return builder.ToString().TrimEnd();
    }

    private static void WriteDeclaration(StringBuilder builder, TopLevelDeclaration declaration)
    {
        switch (declaration)
        {
            case RegionConstDeclaration constDeclaration:
                builder.Append("const ")
                    .Append(constDeclaration.Name)
                    .Append(" = ")
                    .Append(SerializeRegion(constDeclaration.Region))
                    .AppendLine(";");
                break;
            case IntConstDeclaration constDeclaration:
                builder.Append("const ")
                    .Append(constDeclaration.Name)
                    .Append(" = ")
                    .Append(constDeclaration.Value.ToString(CultureInfo.InvariantCulture))
                    .AppendLine(";");
                break;
            case FunctionDeclaration functionDeclaration:
                builder.Append(functionDeclaration.IsFlow ? "flow " : "function ")
                    .Append(functionDeclaration.Name)
                    .AppendLine("() {");
                WriteStatements(builder, functionDeclaration.Body, 1);
                builder.AppendLine("}");
                break;
            default:
                throw new InvalidOperationException("不支持的 DSL 顶层声明类型。");
        }
    }

    private static void WriteStatements(StringBuilder builder, IReadOnlyList<Statement> statements, int indentLevel)
    {
        foreach (var statement in statements)
        {
            WriteStatement(builder, statement, indentLevel);
        }
    }

    private static void WriteStatement(StringBuilder builder, Statement statement, int indentLevel)
    {
        var indent = new string(' ', indentLevel * 2);
        switch (statement)
        {
            case StepStatement stepStatement:
                WriteStep(builder, stepStatement.Step, indentLevel);
                break;
            case ConditionalStatement conditional:
                builder.Append(indent).Append("if (textMatch(")
                    .Append(SerializeRegion(conditional.ConditionStep.Region)).Append(", ")
                    .Append(Quote(conditional.ConditionStep.ExpectedText)).Append(", ")
                    .Append(Quote(conditional.ConditionStep.MatchMode.ToString())).Append(", ")
                    .Append(Quote(conditional.ConditionStep.RecognitionMode.ToString())).AppendLine(")) {");
                WriteStatements(builder, conditional.WhenMatched, indentLevel + 1);
                if (conditional.WhenNotMatched.Count > 0)
                {
                    builder.Append(indent).AppendLine("}");
                    builder.Append(indent).AppendLine("else {");
                    WriteStatements(builder, conditional.WhenNotMatched, indentLevel + 1);
                }

                builder.Append(indent).AppendLine("}");
                break;
            case RepeatUntilStatement repeatUntil:
                builder.Append(indent).Append("repeatUntilText(")
                    .Append(SerializeRegion(repeatUntil.TemplateStep.Region)).Append(", ")
                    .Append(Quote(repeatUntil.TemplateStep.ExpectedText)).Append(", ")
                    .Append(Quote(repeatUntil.TemplateStep.MatchMode.ToString())).Append(", ")
                    .Append(Quote(repeatUntil.TemplateStep.RecognitionMode.ToString())).Append(", ")
                    .Append(repeatUntil.TemplateStep.MaxAttempts.ToString(CultureInfo.InvariantCulture)).Append(", ")
                    .Append(repeatUntil.TemplateStep.IntervalMilliseconds.ToString(CultureInfo.InvariantCulture)).AppendLine(") {");
                WriteStatements(builder, repeatUntil.Body, indentLevel + 1);
                builder.Append(indent).AppendLine("}");
                break;
            case RepeatCountStatement repeatCount:
                builder.Append(indent).Append("repeat(")
                    .Append(repeatCount.Count.ToString(CultureInfo.InvariantCulture))
                    .AppendLine(") {");
                WriteStatements(builder, repeatCount.Body, indentLevel + 1);
                builder.Append(indent).AppendLine("}");
                break;
            case CallStatement call:
                builder.Append(indent).Append(call.FunctionName).AppendLine("()");
                break;
            case ReturnStatement:
                builder.Append(indent).AppendLine("return");
                break;
            case OcrBranchSwitchStatement ocrSwitch:
                builder.Append(indent).Append("ocrBranchSwitch({ region: ")
                    .Append(SerializeRegion(ocrSwitch.TemplateStep.Region))
                    .Append(", overlapThresholdPercent: ").Append(ocrSwitch.TemplateStep.OverlapThresholdPercent.ToString(CultureInfo.InvariantCulture))
                    .Append(", storeLastMatch: ").Append(ocrSwitch.TemplateStep.StoreLastOcrMatchPoint ? "true" : "false")
                    .Append(", useDetection: ").Append(ocrSwitch.TemplateStep.UseOcrDetection ? "true" : "false")
                    .AppendLine(" }) {");
                foreach (var branch in ocrSwitch.Branches)
                {
                    builder.Append(indent).Append("  case (")
                        .Append(SerializeRegion(branch.Region)).Append(", ")
                        .Append(Quote(branch.ExpectedText)).Append(", ")
                        .Append(Quote(branch.MatchMode.ToString())).Append(", ")
                        .Append(Quote(branch.Name)).AppendLine(") {");
                    WriteStatements(builder, branch.Body, indentLevel + 2);
                    builder.Append(indent).AppendLine("  }");
                }

                if (ocrSwitch.DefaultBody.Count > 0)
                {
                    builder.Append(indent).AppendLine("  default {");
                    WriteStatements(builder, ocrSwitch.DefaultBody, indentLevel + 2);
                    builder.Append(indent).AppendLine("  }");
                }

                builder.Append(indent).AppendLine("}");
                break;
            default:
                throw new InvalidOperationException("不支持的 DSL 语句类型。");
        }
    }

    private static FlowDslEasySubsetAnalysis AnalyzeEasySubset(IReadOnlyList<TopLevelDeclaration> declarations)
    {
        var reasons = new List<string>();
        var mainFlows = declarations.OfType<FunctionDeclaration>().Where(item => item.IsFlow && string.Equals(item.Name, "main", StringComparison.Ordinal)).ToList();
        if (mainFlows.Count != 1)
        {
            reasons.Add("Easy 模式要求且仅允许一个入口 flow main()。");
        }

        if (declarations.OfType<ConstDeclaration>().Any())
        {
            reasons.Add("Easy 模式不支持 const 常量声明。");
        }

        if (declarations.OfType<FunctionDeclaration>().Any(item => !item.IsFlow || !string.Equals(item.Name, "main", StringComparison.Ordinal)))
        {
            reasons.Add("Easy 模式不支持辅助函数或额外 flow/function 定义。");
        }

        if (mainFlows.Count == 1)
        {
            AnalyzeEasyStatements(mainFlows[0].Body, reasons);
        }

        return reasons.Count == 0
            ? FlowDslEasySubsetAnalysis.Supported
            : new FlowDslEasySubsetAnalysis
            {
                IsSupported = false,
                Reasons = reasons
            };
    }

    private static void AnalyzeEasyStatements(IReadOnlyList<Statement> statements, List<string> reasons)
    {
        foreach (var statement in statements)
        {
            switch (statement)
            {
                case StepStatement:
                    break;
                case ConditionalStatement conditional:
                    AnalyzeEasyStatements(conditional.WhenMatched, reasons);
                    AnalyzeEasyStatements(conditional.WhenNotMatched, reasons);
                    break;
                case RepeatUntilStatement repeatUntil:
                    AnalyzeEasyStatements(repeatUntil.Body, reasons);
                    break;
                case OcrBranchSwitchStatement ocrSwitch:
                    foreach (var branch in ocrSwitch.Branches)
                    {
                        AnalyzeEasyStatements(branch.Body, reasons);
                    }

                    AnalyzeEasyStatements(ocrSwitch.DefaultBody, reasons);
                    break;
                case RepeatCountStatement:
                    reasons.Add("Easy 模式不支持 repeat(count) 计数循环。");
                    break;
                case CallStatement:
                    reasons.Add("Easy 模式不支持函数调用。");
                    break;
                case ReturnStatement:
                    reasons.Add("Easy 模式不支持 return 提前返回。");
                    break;
                default:
                    reasons.Add("当前脚本包含 Easy 模式无法编辑的高级语法。");
                    break;
            }
        }
    }

    private sealed class Parser
    {
        private readonly string _content;
        private readonly string[] _lines;
        private int _index;
        private readonly Dictionary<string, ScreenRegion> _constRegions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _constIntegers = new(StringComparer.Ordinal);
        private readonly Dictionary<string, FunctionDeclaration> _functions = new(StringComparer.Ordinal);
        private readonly List<TopLevelDeclaration> _declarations = [];

        public Parser(string content)
        {
            _content = NormalizeLineEndings(content);
            _lines = _content.Split('\n');
        }

        public FlowDslDocument ParseDocument()
        {
            try
            {
                var document = new FlowDslDocument();
                ParseHeaders(document);
                var bodyStartIndex = _index;
                ParseTopLevelDeclarations();
                if (!_functions.TryGetValue("main", out var mainFlow) || !mainFlow.IsFlow)
                {
                    throw CreateDiagnostic("缺少入口 flow main()。");
                }

                document.Plan = new AutomationPlan
                {
                    Name = string.IsNullOrWhiteSpace(document.Name) ? "FlowBot 默认流程" : document.Name,
                    Description = document.Description ?? string.Empty,
                    Trigger = document.Trigger,
                    Steps = CompileFunction(mainFlow, new HashSet<string>(StringComparer.Ordinal))
                };
                document.BodyText = CaptureOriginalBodyText(bodyStartIndex);
                document.EasySubset = AnalyzeEasySubset(_declarations);
                return document;
            }
            catch (FlowDslDiagnosticException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw CreateDiagnostic(ex.Message);
            }
        }

        private string CaptureOriginalBodyText(int startLineIndex)
        {
            while (startLineIndex < _lines.Length && string.IsNullOrWhiteSpace(_lines[startLineIndex]))
            {
                startLineIndex++;
            }

            return startLineIndex >= _lines.Length ? string.Empty : string.Join("\n", _lines[startLineIndex..]);
        }

        private void ParseTopLevelDeclarations()
        {
            while (_index < _lines.Length)
            {
                SkipBlankLines();
                if (_index >= _lines.Length)
                {
                    break;
                }

                var line = GetDslLine(_index);
                if (line.StartsWith("const ", StringComparison.Ordinal))
                {
                    ParseConst(line);
                    _index++;
                    continue;
                }

                if (line.StartsWith("flow ", StringComparison.Ordinal) || line.StartsWith("function ", StringComparison.Ordinal))
                {
                    ParseFunction(line);
                    continue;
                }

                throw CreateDiagnostic($"无法解析顶层 DSL 声明：{line}");
            }
        }

        private void ParseConst(string line)
        {
            var statement = line.EndsWith(';') ? line[..^1].TrimEnd() : line;
            var body = statement["const ".Length..];
            var separatorIndex = body.IndexOf('=');
            if (separatorIndex <= 0)
            {
                throw CreateDiagnostic($"const 声明格式不正确：{line}");
            }

            var name = body[..separatorIndex].Trim();
            var value = body[(separatorIndex + 1)..].Trim();
            if (LooksLikeObjectLiteral(value))
            {
                var region = ParseRegion(value);
                _constRegions[name] = region;
                _declarations.Add(new RegionConstDeclaration(name, region));
                return;
            }

            var intValue = ParseInt(value);
            _constIntegers[name] = intValue;
            _declarations.Add(new IntConstDeclaration(name, intValue));
        }

        private void ParseFunction(string line)
        {
            var lineNumber = _index + 1;
            var isFlow = line.StartsWith("flow ", StringComparison.Ordinal);
            var prefix = isFlow ? "flow " : "function ";
            var signature = line[prefix.Length..].Trim();
            if (!signature.EndsWith('{'))
            {
                throw CreateDiagnostic($"函数定义格式不正确：{line}");
            }

            var header = signature[..^1].TrimEnd();
            var nameEnd = header.IndexOf('(');
            if (nameEnd <= 0 || !header.EndsWith(")", StringComparison.Ordinal))
            {
                throw CreateDiagnostic($"函数定义格式不正确：{line}");
            }

            var name = header[..nameEnd].Trim();
            _index++;
            var declaration = new FunctionDeclaration(name, isFlow, ParseBlockStatements(), lineNumber);
            _functions[name] = declaration;
            _declarations.Add(declaration);
        }

        private List<Statement> ParseBlockStatements()
        {
            var statements = new List<Statement>();
            while (_index < _lines.Length)
            {
                var line = GetDslLine(_index);
                if (string.IsNullOrWhiteSpace(line))
                {
                    _index++;
                    continue;
                }

                if (line == "}")
                {
                    _index++;
                    break;
                }

                if (line.StartsWith("if (textMatch(", StringComparison.Ordinal))
                {
                    statements.Add(ParseIfStatement(line));
                    continue;
                }

                if (line.StartsWith("repeatUntilText(", StringComparison.Ordinal))
                {
                    statements.Add(ParseRepeatUntilStatement(line));
                    continue;
                }

                if (line.StartsWith("repeat(", StringComparison.Ordinal))
                {
                    statements.Add(ParseRepeatCountStatement(line));
                    continue;
                }

                if (line.StartsWith("ocrBranchSwitch(", StringComparison.Ordinal))
                {
                    statements.Add(ParseOcrBranchSwitchStatement(line));
                    continue;
                }

                if (line == "return" || line == "return;")
                {
                    statements.Add(new ReturnStatement(_index + 1));
                    _index++;
                    continue;
                }

                if (line.StartsWith("swipe(", StringComparison.Ordinal)
                    || line.StartsWith("tap(", StringComparison.Ordinal)
                    || line.StartsWith("delay(", StringComparison.Ordinal)
                    || line.StartsWith("tone(", StringComparison.Ordinal)
                    || line.StartsWith("vibrate(", StringComparison.Ordinal)
                    || line.StartsWith("findAndTap(", StringComparison.Ordinal)
                    || line.StartsWith("launchApp(", StringComparison.Ordinal)
                    || line.StartsWith("systemKey(", StringComparison.Ordinal)
                    || line.StartsWith("mediaMute(", StringComparison.Ordinal))
                {
                    statements.Add(new StepStatement(ParseSingleStep(), _index + 1));
                    continue;
                }

                if (LooksLikeFunctionCall(line))
                {
                    statements.Add(new CallStatement(ParseCallName(line), _index + 1));
                    _index++;
                    continue;
                }

                throw CreateDiagnostic($"无法解析 DSL 行：{line}");
            }

            return statements;
        }

        private Statement ParseIfStatement(string line)
        {
            var lineNumber = _index + 1;
            var args = ParseCallArguments(line, "if (textMatch(", ")) {");
            var condition = new AutomationStep
            {
                Name = "文字条件判断",
                Kind = AutomationStepKind.TextCondition,
                Region = ParseRegionReference(args[0]),
                ExpectedText = ParseString(args[1]),
                MatchMode = ParseEnum<TextMatchMode>(args[2]),
                RecognitionMode = ParseEnum<TextRecognitionMode>(args[3])
            };

            _index++;
            var whenMatched = ParseBlockStatements();
            List<Statement> whenNotMatched = [];
            if (_index < _lines.Length && _lines[_index].Trim() == "else {")
            {
                _index++;
                whenNotMatched = ParseBlockStatements();
            }

            return new ConditionalStatement(condition, whenMatched, whenNotMatched, lineNumber);
        }

        private Statement ParseRepeatUntilStatement(string line)
        {
            var lineNumber = _index + 1;
            var args = ParseCallArguments(line, "repeatUntilText(", ") {");
            var repeatStep = new AutomationStep
            {
                Name = "重复直到文字出现",
                Kind = AutomationStepKind.RepeatUntilText,
                Region = ParseRegionReference(args[0]),
                ExpectedText = ParseString(args[1]),
                MatchMode = ParseEnum<TextMatchMode>(args[2]),
                RecognitionMode = ParseEnum<TextRecognitionMode>(args[3]),
                MaxAttempts = ParseInt(args[4]),
                IntervalMilliseconds = ParseInt(args[5])
            };

            _index++;
            return new RepeatUntilStatement(repeatStep, ParseBlockStatements(), lineNumber);
        }

        private Statement ParseRepeatCountStatement(string line)
        {
            var lineNumber = _index + 1;
            var args = ParseCallArguments(line, "repeat(", ") {");
            _index++;
            return new RepeatCountStatement(ParseInt(args[0]), ParseBlockStatements(), lineNumber);
        }

        private AutomationStep ParseSingleStep()
        {
            var line = _lines[_index].Trim();
            if (line.StartsWith("swipe(", StringComparison.Ordinal))
            {
                var step = ParseSwipe(line);
                _index++;
                return step;
            }

            if (line.StartsWith("tap(", StringComparison.Ordinal))
            {
                var step = ParseTap(line);
                _index++;
                return step;
            }

            if (line.StartsWith("delay(", StringComparison.Ordinal))
            {
                var step = ParseDelay(line);
                _index++;
                return step;
            }

            if (line.StartsWith("tone(", StringComparison.Ordinal))
            {
                var step = ParseTone(line);
                _index++;
                return step;
            }

            if (line.StartsWith("vibrate(", StringComparison.Ordinal))
            {
                var step = ParseVibrate(line);
                _index++;
                return step;
            }

            if (line.StartsWith("findAndTap(", StringComparison.Ordinal))
            {
                var step = ParseFindAndTap(line);
                _index++;
                return step;
            }

            if (line.StartsWith("launchApp(", StringComparison.Ordinal))
            {
                var step = ParseLaunchApp(line);
                _index++;
                return step;
            }

            if (line.StartsWith("systemKey(", StringComparison.Ordinal))
            {
                var step = ParseSystemKey(line);
                _index++;
                return step;
            }

            if (line.StartsWith("mediaMute(", StringComparison.Ordinal))
            {
                var args = ParseCallArguments(line, "mediaMute(", ")");
                if (args.Count != 1)
                {
                    throw CreateDiagnostic("mediaMute 需要一个布尔参数。");
                }

                _index++;
                return new AutomationStep
                {
                    Name = "系统媒体静音",
                    Kind = AutomationStepKind.MediaMute,
                    MediaMuted = ParseBool(args[0])
                };
            }

            throw CreateDiagnostic($"无法解析步骤：{line}");
        }

        private List<AutomationStep> CompileFunction(FunctionDeclaration function, HashSet<string> callStack)
        {
            if (!callStack.Add(function.Name))
            {
                throw CreateDiagnostic($"检测到递归调用：{function.Name}", function.Line - 1);
            }

            try
            {
                var compiled = CompileStatements(function.Body, callStack);
                return compiled.Steps;
            }
            finally
            {
                callStack.Remove(function.Name);
            }
        }

        private CompileResult CompileStatements(IReadOnlyList<Statement> statements, HashSet<string> callStack)
        {
            var steps = new List<AutomationStep>();
            foreach (var statement in statements)
            {
                switch (statement)
                {
                    case StepStatement stepStatement:
                        steps.Add(stepStatement.Step);
                        break;
                    case ConditionalStatement conditional:
                        var conditionalStep = CloneStep(conditional.ConditionStep);
                        conditionalStep.WhenMatched = CompileStatements(conditional.WhenMatched, callStack).Steps;
                        conditionalStep.WhenNotMatched = CompileStatements(conditional.WhenNotMatched, callStack).Steps;
                        steps.Add(conditionalStep);
                        break;
                    case RepeatUntilStatement repeatUntil:
                        var repeatUntilStep = CloneStep(repeatUntil.TemplateStep);
                        repeatUntilStep.LoopSteps = CompileStatements(repeatUntil.Body, callStack).Steps;
                        steps.Add(repeatUntilStep);
                        break;
                    case RepeatCountStatement repeatCount:
                        for (var i = 0; i < repeatCount.Count; i++)
                        {
                            var result = CompileStatements(repeatCount.Body, callStack);
                            steps.AddRange(result.Steps);
                            if (result.ShouldReturn)
                            {
                                return new CompileResult(steps, true);
                            }
                        }
                        break;
                    case CallStatement call:
                        if (!_functions.TryGetValue(call.FunctionName, out var calledFunction))
                        {
                            throw CreateDiagnostic($"未定义函数：{call.FunctionName}", call.Line - 1);
                        }

                        var nestedCallStack = new HashSet<string>(callStack, StringComparer.Ordinal);
                        var callResult = new CompileResult(CompileFunction(calledFunction, nestedCallStack), false);
                        steps.AddRange(callResult.Steps);
                        if (callResult.ShouldReturn)
                        {
                            return new CompileResult(steps, false);
                        }
                        break;
                    case OcrBranchSwitchStatement ocrSwitch:
                        var ocrSwitchStep = CloneStep(ocrSwitch.TemplateStep);
                        foreach (var branch in ocrSwitch.Branches)
                        {
                            ocrSwitchStep.OcrBranches.Add(new OcrBranchCase
                            {
                                Name = string.IsNullOrWhiteSpace(branch.Name) ? $"分支 {ocrSwitchStep.OcrBranches.Count + 1}" : branch.Name,
                                Region = branch.Region,
                                ExpectedText = branch.ExpectedText,
                                MatchMode = branch.MatchMode,
                                Steps = CompileStatements(branch.Body, callStack).Steps
                            });
                        }

                        ocrSwitchStep.DefaultSteps = CompileStatements(ocrSwitch.DefaultBody, callStack).Steps;
                        steps.Add(ocrSwitchStep);
                        break;
                    case ReturnStatement:
                        return new CompileResult(steps, true);
                    default:
                        throw CreateDiagnostic("不支持的 DSL 语句类型。", statement.Line - 1);
                }
            }

            return new CompileResult(steps, false);
        }

        private void ParseHeaders(FlowDslDocument document)
        {
            while (_index < _lines.Length)
            {
                var line = _lines[_index].Trim();
                if (!line.StartsWith("//", StringComparison.Ordinal))
                {
                    break;
                }

                var separatorIndex = line.IndexOf(':');
                if (separatorIndex > 2)
                {
                    var key = line[2..separatorIndex].Trim();
                    var value = line[(separatorIndex + 1)..].Trim();
                    switch (key)
                    {
                        case "name":
                            document.Name = value;
                            break;
                        case "desc":
                            document.Description = value;
                            break;
                        case "date":
                            document.Date = value;
                            break;
                        case "schema":
                            if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var schema))
                            {
                                document.Schema = schema;
                            }
                            break;
                        case "mode":
                            document.Mode = value;
                            break;
                        case "lang":
                            document.Language = value;
                            break;
                        case "trigger":
                            document.Trigger = JsonSerializer.Deserialize<FlowTrigger>(value, JsonOptions)
                                ?? throw new InvalidOperationException("触发器配置不能为空。");
                            break;
                    }
                }

                _index++;
            }
        }

        private AutomationStep ParseSwipe(string line)
        {
            var args = ParseCallArguments(line, "swipe(", ")");
            return new AutomationStep
            {
                Name = "滑动屏幕",
                Kind = AutomationStepKind.Swipe,
                StartX = ParseInt(args[0]),
                StartY = ParseInt(args[1]),
                EndX = ParseInt(args[2]),
                EndY = ParseInt(args[3]),
                DurationMilliseconds = ParseInt(args[4])
            };
        }

        private AutomationStep ParseTap(string line)
        {
            var args = ParseCallArguments(line, "tap(", ")");
            var step = new AutomationStep
            {
                Name = "点击坐标",
                Kind = AutomationStepKind.Tap,
                X = ParseInt(args[0]),
                Y = ParseInt(args[1])
            };

            if (args.Count > 2 && args[2].Contains("lastOcrMatch", StringComparison.Ordinal))
            {
                step.UseLastOcrMatchPoint = true;
            }

            return step;
        }

        private AutomationStep ParseDelay(string line)
        {
            var args = ParseCallArguments(line, "delay(", ")");
            return new AutomationStep
            {
                Name = "等待延时",
                Kind = AutomationStepKind.Delay,
                DurationMilliseconds = ParseInt(args[0])
            };
        }

        private AutomationStep ParseTone(string line)
        {
            var args = ParseCallArguments(line, "tone(", ")");
            return new AutomationStep
            {
                Name = "播放提示音",
                Kind = AutomationStepKind.Tone,
                ToneKind = ParseEnum<ToneKind>(args[0]),
                DurationMilliseconds = ParseInt(args[1]),
                UseSystemTone = ParseBool(args[2])
            };
        }

        private AutomationStep ParseVibrate(string line)
        {
            var args = ParseCallArguments(line, "vibrate(", ")");
            return new AutomationStep
            {
                Name = "震动提醒",
                Kind = AutomationStepKind.Vibrate,
                VibrationPattern = ParseEnum<VibrationPattern>(args[0]),
                DurationMilliseconds = ParseInt(args[1])
            };
        }

        private AutomationStep ParseFindAndTap(string line)
        {
            var body = ExtractSuffix(line, "findAndTap(", ")").Trim();
            var map = ParseObject(body);
            return new AutomationStep
            {
                Name = "查找并点击",
                Kind = AutomationStepKind.FindAndTap,
                Region = ParseRegionReference(map["region"]),
                FindText = ParseString(map["text"]),
                FindClassName = ParseString(map["className"]),
                RecognitionMode = ParseEnum<TextRecognitionMode>(map["recognition"]),
                FindTimeoutMilliseconds = ParseInt(map["timeoutMs"])
            };
        }

        private AutomationStep ParseLaunchApp(string line)
        {
            var body = ExtractSuffix(line, "launchApp(", ")").Trim();
            var map = ParseObject(body);
            map.TryGetValue("action", out var actionValue);
            map.TryGetValue("dataUri", out var dataUriValue);

            return new AutomationStep
            {
                Name = "启动应用",
                Kind = AutomationStepKind.LaunchApp,
                PackageName = ParseString(map["packageName"]),
                IntentAction = actionValue is null ? string.Empty : ParseString(actionValue),
                IntentDataUri = dataUriValue is null ? string.Empty : ParseString(dataUriValue)
            };
        }

        private AutomationStep ParseSystemKey(string line)
        {
            var args = ParseCallArguments(line, "systemKey(", ")");
            return new AutomationStep
            {
                Name = "发送系统按键",
                Kind = AutomationStepKind.SystemKey,
                SystemKeyKind = ParseEnum<SystemKeyKind>(args[0])
            };
        }

        private OcrBranchSwitchStatement ParseOcrBranchSwitchStatement(string line)
        {
            var lineNumber = _index + 1;
            var body = ExtractSuffix(line, "ocrBranchSwitch(", ") {").Trim();
            var map = ParseObject(body);
            var step = new AutomationStep
            {
                Name = "OCR 多分支判断",
                Kind = AutomationStepKind.OcrBranchSwitch,
                Region = ParseRegionReference(map["region"]),
                RecognitionMode = TextRecognitionMode.PpOcrV6Small,
                OverlapThresholdPercent = ParseInt(map["overlapThresholdPercent"]),
                StoreLastOcrMatchPoint = ParseBool(map["storeLastMatch"]),
                UseOcrDetection = ParseBool(map["useDetection"])
            };

            var branches = new List<OcrBranchSyntax>();
            List<Statement> defaultBody = [];

            _index++;
            while (_index < _lines.Length)
            {
                var current = GetDslLine(_index);
                if (string.IsNullOrWhiteSpace(current))
                {
                    _index++;
                    continue;
                }

                if (current == "}")
                {
                    _index++;
                    break;
                }

                if (current.StartsWith("case (", StringComparison.Ordinal))
                {
                    var args = ParseCallArguments(current, "case (", ") {");
                    if (args.Count is < 3 or > 4)
                    {
                        throw CreateDiagnostic($"OCR 分支 case 参数数量无效：{current}");
                    }

                    var branchName = args.Count == 4 ? ParseString(args[3]) : $"分支 {branches.Count + 1}";
                    var branch = new OcrBranchCase
                    {
                        Name = branchName,
                        Region = ParseRegionReference(args[0]),
                        ExpectedText = ParseString(args[1]),
                        MatchMode = ParseEnum<TextMatchMode>(args[2])
                    };
                    _index++;
                    branches.Add(new OcrBranchSyntax(branch.Name, branch.Region, branch.ExpectedText, branch.MatchMode, ParseBlockStatements()));
                    continue;
                }

                if (current == "default {")
                {
                    _index++;
                    defaultBody = ParseBlockStatements();
                    continue;
                }

                throw CreateDiagnostic($"无法解析 OCR 分支 DSL 行：{current}");
            }

            return new OcrBranchSwitchStatement(step, branches, defaultBody, lineNumber);
        }

        private static List<string> ParseCallArguments(string line, string prefix, string suffix)
        {
            var body = ExtractSuffix(line, prefix, suffix);
            return SplitTopLevel(body, ',');
        }

        private static string ExtractSuffix(string line, string prefix, string suffix)
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal) || !line.EndsWith(suffix, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"DSL 语句格式不正确：{line}");
            }

            return line.Substring(prefix.Length, line.Length - prefix.Length - suffix.Length).Trim();
        }

        private static List<string> SplitTopLevel(string text, char separator)
        {
            var parts = new List<string>();
            var builder = new StringBuilder();
            var braceDepth = 0;
            var parenDepth = 0;
            var inString = false;
            for (var i = 0; i < text.Length; i++)
            {
                var ch = text[i];
                if (ch == '"' && (i == 0 || text[i - 1] != '\\'))
                {
                    inString = !inString;
                }

                if (!inString)
                {
                    if (ch == '{') braceDepth++;
                    if (ch == '}') braceDepth--;
                    if (ch == '(') parenDepth++;
                    if (ch == ')') parenDepth--;
                    if (ch == separator && braceDepth == 0 && parenDepth == 0)
                    {
                        parts.Add(builder.ToString().Trim());
                        builder.Clear();
                        continue;
                    }
                }

                builder.Append(ch);
            }

            var last = builder.ToString().Trim();
            if (last.Length > 0)
            {
                parts.Add(last);
            }

            return parts;
        }

        private static Dictionary<string, string> ParseObject(string text)
        {
            var trimmed = text.Trim();
            if (!trimmed.StartsWith("{", StringComparison.Ordinal) || !trimmed.EndsWith("}", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"对象字面量格式不正确：{text}");
            }

            var body = trimmed[1..^1].Trim();
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var pair in SplitTopLevel(body, ','))
            {
                var separatorIndex = pair.IndexOf(':');
                if (separatorIndex <= 0)
                {
                    continue;
                }

                var key = pair[..separatorIndex].Trim();
                var value = pair[(separatorIndex + 1)..].Trim();
                map[key] = value;
            }

            return map;
        }

        private ScreenRegion ParseRegionReference(string text)
        {
            var trimmed = text.Trim();
            if (_constRegions.TryGetValue(trimmed, out var region))
            {
                return new ScreenRegion
                {
                    Left = region.Left,
                    Top = region.Top,
                    Width = region.Width,
                    Height = region.Height
                };
            }

            return ParseRegion(trimmed);
        }

        private static bool LooksLikeObjectLiteral(string text)
        {
            var trimmed = text.Trim();
            return trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal);
        }

        private ScreenRegion ParseRegion(string text)
        {
            var map = ParseObject(text);
            return new ScreenRegion
            {
                Left = ParseInt(map["left"]),
                Top = ParseInt(map["top"]),
                Width = ParseInt(map["width"]),
                Height = ParseInt(map["height"])
            };
        }

        private static string ParseString(string text)
        {
            return JsonSerializer.Deserialize<string>(text, JsonOptions) ?? string.Empty;
        }

        private int ParseInt(string text)
        {
            var trimmed = text.Trim();
            if (_constIntegers.TryGetValue(trimmed, out var constValue))
            {
                return constValue;
            }

            return int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
        }

        private static bool ParseBool(string text)
        {
            return bool.Parse(text);
        }

        private TEnum ParseEnum<TEnum>(string text)
            where TEnum : struct, Enum
        {
            var value = ParseString(text);
            if (Enum.TryParse<TEnum>(value, ignoreCase: true, out var result))
            {
                return result;
            }

            throw CreateDiagnostic($"无法识别枚举值 {value}。");
        }

        private void SkipBlankLines()
        {
            while (_index < _lines.Length && string.IsNullOrWhiteSpace(GetDslLine(_index)))
            {
                _index++;
            }
        }

        private void ExpectLine(string expected)
        {
            if (_index >= _lines.Length || _lines[_index].Trim() != expected)
            {
                var actual = _index < _lines.Length ? _lines[_index].Trim() : "<EOF>";
                throw CreateDiagnostic($"期望 DSL 行为 {expected}，实际为 {actual}。");
            }

            _index++;
        }

        private static bool LooksLikeFunctionCall(string line)
        {
            return line.EndsWith(")", StringComparison.Ordinal)
                && !line.Contains(' ')
                && line.IndexOf('(') > 0;
        }

        private static string ParseCallName(string line)
        {
            return line[..line.IndexOf('(')].Trim();
        }

        private static AutomationStep CloneStep(AutomationStep step)
        {
            return FlowDslSerializer.Clone(new AutomationPlan { Steps = [step] }).Steps[0];
        }

        private FlowDslDiagnosticException CreateDiagnostic(string message, int? lineIndex = null, int column = 1)
        {
            var safeLineIndex = Math.Clamp(lineIndex ?? _index, 0, Math.Max(_lines.Length - 1, 0));
            return new FlowDslDiagnosticException(message, safeLineIndex + 1, Math.Max(1, column));
        }

        private string GetDslLine(int lineIndex)
        {
            return StripLineComment(_lines[lineIndex]).Trim();
        }

        private static string StripLineComment(string line)
        {
            var inString = false;
            for (var i = 0; i < line.Length - 1; i++)
            {
                var ch = line[i];
                if (ch == '"' && (i == 0 || line[i - 1] != '\\'))
                {
                    inString = !inString;
                }

                if (!inString && ch == '/' && line[i + 1] == '/')
                {
                    return line[..i];
                }
            }

            return line;
        }
    }

    private abstract record TopLevelDeclaration;

    private abstract record ConstDeclaration(string Name) : TopLevelDeclaration;

    private sealed record RegionConstDeclaration(string Name, ScreenRegion Region) : ConstDeclaration(Name);

    private sealed record IntConstDeclaration(string Name, int Value) : ConstDeclaration(Name);

    private sealed record FunctionDeclaration(string Name, bool IsFlow, List<Statement> Body, int Line) : TopLevelDeclaration;

    private sealed record CompileResult(List<AutomationStep> Steps, bool ShouldReturn);

    private abstract record Statement(int Line);

    private sealed record StepStatement(AutomationStep Step, int Line) : Statement(Line);

    private sealed record ConditionalStatement(AutomationStep ConditionStep, List<Statement> WhenMatched, List<Statement> WhenNotMatched, int Line) : Statement(Line);

    private sealed record RepeatUntilStatement(AutomationStep TemplateStep, List<Statement> Body, int Line) : Statement(Line);

    private sealed record RepeatCountStatement(int Count, List<Statement> Body, int Line) : Statement(Line);

    private sealed record OcrBranchSwitchStatement(AutomationStep TemplateStep, List<OcrBranchSyntax> Branches, List<Statement> DefaultBody, int Line) : Statement(Line);

    private sealed record OcrBranchSyntax(string Name, ScreenRegion Region, string ExpectedText, TextMatchMode MatchMode, List<Statement> Body);

    private sealed record CallStatement(string FunctionName, int Line) : Statement(Line);

    private sealed record ReturnStatement(int Line) : Statement(Line);
}