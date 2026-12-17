namespace FlowBot.Core;

public enum AutomationStepKind
{
    TextCondition,
    RepeatUntilText,
    Swipe,
    Tap,
    Delay,
    Tone,
    Vibrate,
    FindAndTap,
    OcrBranchSwitch,
    LaunchApp,
    SystemKey,
    MediaMute
}

public enum SystemKeyKind
{
    Back,
    Home,
    Recents,
    Notifications,
    QuickSettings,
    PowerDialog
}

public enum ToneKind
{
    Beep,
    Confirm,
    Alert,
    Error
}

public enum VibrationPattern
{
    Short,
    Double,
    Long,
    Success,
    Warning
}

public enum TextMatchMode
{
    Contains,
    Equals,
    StartsWith,
    EndsWith
}

public enum TextRecognitionMode
{
    AccessibilityText,
    PpOcrV6Small
}

public enum TriggerRecognitionMode
{
    AccessibilityText,
    PpOcrV6Small,
    Image
}

public sealed class FlowTrigger
{
    public bool Enabled { get; set; }

    public bool Repeat { get; set; }

    public TriggerRecognitionMode RecognitionMode { get; set; }

    public ScreenRegion Region { get; set; } = new();

    public string ExpectedText { get; set; } = string.Empty;

    public TextMatchMode MatchMode { get; set; } = TextMatchMode.Contains;

    public int IntervalMilliseconds { get; set; } = 500;

    public int SimilarityPercent { get; set; } = 95;

    public string TemplatePngBase64 { get; set; } = string.Empty;
}

/// <summary>
/// 提供步骤类型、文本匹配模式的中文显示名称，并支持显示名与枚举之间的相互转换。
/// </summary>
public static class AutomationDisplayNames
{
    private static readonly IReadOnlyDictionary<AutomationStepKind, string> StepKindNames =
        new Dictionary<AutomationStepKind, string>
        {
            [AutomationStepKind.TextCondition] = "文字条件判断",
            [AutomationStepKind.RepeatUntilText] = "重复直到文字出现",
            [AutomationStepKind.Swipe] = "滑动屏幕",
            [AutomationStepKind.Tap] = "点击坐标",
            [AutomationStepKind.Delay] = "等待延时",
            [AutomationStepKind.Tone] = "播放提示音",
            [AutomationStepKind.Vibrate] = "震动提醒",
            [AutomationStepKind.FindAndTap] = "查找并点击",
            [AutomationStepKind.OcrBranchSwitch] = "OCR 多分支判断",
            [AutomationStepKind.LaunchApp] = "启动应用",
            [AutomationStepKind.SystemKey] = "发送系统按键",
            [AutomationStepKind.MediaMute] = "系统媒体静音"
        };

    private static readonly IReadOnlyDictionary<SystemKeyKind, string> SystemKeyKindNames =
        new Dictionary<SystemKeyKind, string>
        {
            [SystemKeyKind.Back] = "返回",
            [SystemKeyKind.Home] = "桌面",
            [SystemKeyKind.Recents] = "最近任务",
            [SystemKeyKind.Notifications] = "通知栏",
            [SystemKeyKind.QuickSettings] = "快捷设置",
            [SystemKeyKind.PowerDialog] = "电源菜单"
        };

    private static readonly IReadOnlyDictionary<ToneKind, string> ToneKindNames =
        new Dictionary<ToneKind, string>
        {
            [ToneKind.Beep] = "短促提示音",
            [ToneKind.Confirm] = "确认提示音",
            [ToneKind.Alert] = "提醒提示音",
            [ToneKind.Error] = "错误提示音"
        };

    private static readonly IReadOnlyDictionary<VibrationPattern, string> VibrationPatternNames =
        new Dictionary<VibrationPattern, string>
        {
            [VibrationPattern.Short] = "短震动",
            [VibrationPattern.Double] = "双击震动",
            [VibrationPattern.Long] = "长震动",
            [VibrationPattern.Success] = "成功节奏",
            [VibrationPattern.Warning] = "警告节奏"
        };

    private static readonly IReadOnlyDictionary<TextMatchMode, string> MatchModeNames =
        new Dictionary<TextMatchMode, string>
        {
            [TextMatchMode.Contains] = "包含",
            [TextMatchMode.Equals] = "完全相等",
            [TextMatchMode.StartsWith] = "以…开头",
            [TextMatchMode.EndsWith] = "以…结尾"
        };

    private static readonly IReadOnlyDictionary<TextRecognitionMode, string> RecognitionModeNames =
        new Dictionary<TextRecognitionMode, string>
        {
            [TextRecognitionMode.AccessibilityText] = "无障碍文本",
            [TextRecognitionMode.PpOcrV6Small] = "PP-OCRv6 小模型"
        };

    public static IReadOnlyList<string> StepKindDisplayNames { get; } = StepKindNames.Values.ToList();

    public static IReadOnlyList<string> MatchModeDisplayNames { get; } = MatchModeNames.Values.ToList();

    public static IReadOnlyList<string> RecognitionModeDisplayNames { get; } = RecognitionModeNames.Values.ToList();

    public static IReadOnlyList<string> ToneKindDisplayNames { get; } = ToneKindNames.Values.ToList();

    public static IReadOnlyList<string> VibrationPatternDisplayNames { get; } = VibrationPatternNames.Values.ToList();

    public static IReadOnlyList<string> SystemKeyKindDisplayNames { get; } = SystemKeyKindNames.Values.ToList();

    public static string ToDisplayName(AutomationStepKind kind) =>
        StepKindNames.TryGetValue(kind, out var name) ? name : kind.ToString();

    public static string ToDisplayName(TextMatchMode mode) =>
        MatchModeNames.TryGetValue(mode, out var name) ? name : mode.ToString();

    public static string ToDisplayName(TextRecognitionMode mode) =>
        RecognitionModeNames.TryGetValue(mode, out var name) ? name : mode.ToString();

    public static string ToDisplayName(ToneKind kind) =>
        ToneKindNames.TryGetValue(kind, out var name) ? name : kind.ToString();

    public static string ToDisplayName(VibrationPattern pattern) =>
        VibrationPatternNames.TryGetValue(pattern, out var name) ? name : pattern.ToString();

    public static string ToDisplayName(SystemKeyKind kind) =>
        SystemKeyKindNames.TryGetValue(kind, out var name) ? name : kind.ToString();

    public static AutomationStepKind ToStepKind(string? displayName)
    {
        foreach (var pair in StepKindNames)
        {
            if (string.Equals(pair.Value, displayName, StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        return AutomationStepKind.TextCondition;
    }

    public static TextMatchMode ToMatchMode(string? displayName)
    {
        foreach (var pair in MatchModeNames)
        {
            if (string.Equals(pair.Value, displayName, StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        return TextMatchMode.Contains;
    }

    public static TextRecognitionMode ToRecognitionMode(string? displayName)
    {
        foreach (var pair in RecognitionModeNames)
        {
            if (string.Equals(pair.Value, displayName, StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        return TextRecognitionMode.AccessibilityText;
    }

    public static ToneKind ToToneKind(string? displayName)
    {
        foreach (var pair in ToneKindNames)
        {
            if (string.Equals(pair.Value, displayName, StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        return ToneKind.Beep;
    }

    public static VibrationPattern ToVibrationPattern(string? displayName)
    {
        foreach (var pair in VibrationPatternNames)
        {
            if (string.Equals(pair.Value, displayName, StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        return VibrationPattern.Short;
    }

    public static SystemKeyKind ToSystemKeyKind(string? displayName)
    {
        foreach (var pair in SystemKeyKindNames)
        {
            if (string.Equals(pair.Value, displayName, StringComparison.Ordinal))
            {
                return pair.Key;
            }
        }

        return SystemKeyKind.Back;
    }
}

public sealed class ScreenRegion
{
    public int Left { get; set; }

    public int Top { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public bool Intersects(int left, int top, int right, int bottom)
    {
        var regionRight = Left + Width;
        var regionBottom = Top + Height;
        return !(right < Left || bottom < Top || left > regionRight || top > regionBottom);
    }
}

public sealed class ScreenPoint
{
    public float X { get; set; }

    public float Y { get; set; }
}

public sealed class OcrBranchCase
{
    public string Name { get; set; } = string.Empty;

    public ScreenRegion Region { get; set; } = new();

    public TextMatchMode MatchMode { get; set; } = TextMatchMode.Contains;

    public string ExpectedText { get; set; } = string.Empty;

    public List<AutomationStep> Steps { get; set; } = [];
}

public sealed class OcrTextCandidate
{
    public string Text { get; set; } = string.Empty;

    public List<ScreenPoint> QuadPoints { get; set; } = [];

    public int CenterX { get; set; }

    public int CenterY { get; set; }
}

public sealed class AutomationStep
{
    public string Name { get; set; } = string.Empty;

    public AutomationStepKind Kind { get; set; }

    public ScreenRegion Region { get; set; } = new();

    public TextMatchMode MatchMode { get; set; } = TextMatchMode.Contains;

    public TextRecognitionMode RecognitionMode { get; set; } = TextRecognitionMode.AccessibilityText;

    public string ExpectedText { get; set; } = string.Empty;

    public List<AutomationStep> WhenMatched { get; set; } = [];

    public List<AutomationStep> WhenNotMatched { get; set; } = [];

    public List<AutomationStep> LoopSteps { get; set; } = [];

    public int MaxAttempts { get; set; } = 5;

    public int IntervalMilliseconds { get; set; } = 800;

    public int StartX { get; set; }

    public int StartY { get; set; }

    public int EndX { get; set; }

    public int EndY { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int DurationMilliseconds { get; set; } = 300;

    public bool UseSystemTone { get; set; } = true;

    public ToneKind ToneKind { get; set; } = ToneKind.Beep;

    public VibrationPattern VibrationPattern { get; set; } = VibrationPattern.Short;

    public string FindClassName { get; set; } = string.Empty;

    public string FindText { get; set; } = string.Empty;

    public int FindTimeoutMilliseconds { get; set; } = 3000;

    public List<OcrBranchCase> OcrBranches { get; set; } = [];

    public List<AutomationStep> DefaultSteps { get; set; } = [];

    public int OverlapThresholdPercent { get; set; } = 70;

    public bool StoreLastOcrMatchPoint { get; set; }

    public bool UseOcrDetection { get; set; } = true;

    public bool UseLastOcrMatchPoint { get; set; }

    public string PackageName { get; set; } = string.Empty;

    public string IntentAction { get; set; } = string.Empty;

    public string IntentDataUri { get; set; } = string.Empty;

    public SystemKeyKind SystemKeyKind { get; set; } = SystemKeyKind.Back;

    public bool MediaMuted { get; set; } = true;
}

public sealed class AutomationPlan
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = "FlowBot 默认流程";

    public bool IsEnabled { get; set; } = true;

    public string Description { get; set; } = string.Empty;

    public string Mode { get; set; } = "easy";

    public string SourceText { get; set; } = string.Empty;

    public string ScreenshotImagePath { get; set; } = string.Empty;

    public FlowTrigger? Trigger { get; set; }

    public List<AutomationStep> Steps { get; set; } = [];
}

public sealed class AutomationExecutionResult
{
    public AutomationExecutionResult(bool succeeded, IReadOnlyList<AutomationExecutionDetail> details)
    {
        Succeeded = succeeded;
        Details = details;
        Messages = details.Select(item => item.Text).ToList();
    }

    public bool Succeeded { get; }

    public IReadOnlyList<string> Messages { get; }

    public IReadOnlyList<AutomationExecutionDetail> Details { get; }
}

public sealed class AutomationExecutionDetail
{
    public AutomationExecutionDetail(string text, string? imagePath = null)
    {
        Text = text;
        ImagePath = imagePath ?? string.Empty;
    }

    public string Text { get; }

    public string ImagePath { get; }
}

public static class AutomationPlanTemplates
{
    public static AutomationPlan CreateDefault()
    {
        return new AutomationPlan
        {
            Description = "包含文字条件判断与 OCR 多分支判断两个示例；其中 OCR 多分支当前使用 PP-OCRv6 小模型。",
            Steps =
            [
                new()
                {
                    Name = "识别目标区域按钮文字",
                    Kind = AutomationStepKind.TextCondition,
                    Region = new ScreenRegion
                    {
                        Left = 120,
                        Top = 420,
                        Width = 420,
                        Height = 180
                    },
                    MatchMode = TextMatchMode.Contains,
                    ExpectedText = "跳过",
                    WhenMatched =
                    [
                        new AutomationStep
                        {
                            Name = "点击跳过按钮",
                            Kind = AutomationStepKind.Tap,
                            X = 820,
                            Y = 260
                        },
                        new AutomationStep
                        {
                            Name = "播放系统提示音",
                            Kind = AutomationStepKind.Tone,
                            DurationMilliseconds = 250,
                            UseSystemTone = true
                        }
                    ],
                    WhenNotMatched =
                    [
                        new AutomationStep
                        {
                            Name = "等待界面刷新",
                            Kind = AutomationStepKind.Delay,
                            DurationMilliseconds = 800
                        },
                        new AutomationStep
                        {
                            Name = "向上滑动一小段",
                            Kind = AutomationStepKind.Swipe,
                            StartX = 540,
                            StartY = 1500,
                            EndX = 540,
                            EndY = 1100,
                            DurationMilliseconds = 350
                        }
                    ]
                },
                new()
                {
                    Name = "识别奖励区域并按入口分流",
                    Kind = AutomationStepKind.OcrBranchSwitch,
                    RecognitionMode = TextRecognitionMode.PpOcrV6Small,
                    Region = new ScreenRegion
                    {
                        Left = 80,
                        Top = 300,
                        Width = 920,
                        Height = 1280
                    },
                    OverlapThresholdPercent = 70,
                    StoreLastOcrMatchPoint = true,
                    OcrBranches =
                    [
                        new OcrBranchCase
                        {
                            Name = "金币双倍",
                            Region = new ScreenRegion
                            {
                                Left = 120,
                                Top = 420,
                                Width = 280,
                                Height = 120
                            },
                            MatchMode = TextMatchMode.Contains,
                            ExpectedText = "2倍",
                            Steps =
                            [
                                new AutomationStep
                                {
                                    Name = "点击金币双倍入口",
                                    Kind = AutomationStepKind.Tap,
                                    UseLastOcrMatchPoint = true
                                },
                                new AutomationStep
                                {
                                    Name = "等待广告打开",
                                    Kind = AutomationStepKind.Delay,
                                    DurationMilliseconds = 800
                                }
                            ]
                        },
                        new OcrBranchCase
                        {
                            Name = "复活入口",
                            Region = new ScreenRegion
                            {
                                Left = 420,
                                Top = 420,
                                Width = 280,
                                Height = 120
                            },
                            MatchMode = TextMatchMode.Contains,
                            ExpectedText = "复活",
                            Steps =
                            [
                                new AutomationStep
                                {
                                    Name = "点击复活入口",
                                    Kind = AutomationStepKind.Tap,
                                    UseLastOcrMatchPoint = true
                                }
                            ]
                        }
                    ],
                    DefaultSteps =
                    [
                        new AutomationStep
                        {
                            Name = "未命中时等待",
                            Kind = AutomationStepKind.Delay,
                            DurationMilliseconds = 500
                        }
                    ]
                }
            ]
        };
    }
}
