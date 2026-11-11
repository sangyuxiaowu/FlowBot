using FlowBot.Core;

namespace FlowBot.App;

/// <summary>
/// 流程编排的持久化存储。界面与通知栏前台服务共用，保证“当前默认流程”一致。
/// </summary>
public static class PlanStore
{
    private static readonly string StoreDirectory = Path.Combine(FileSystem.AppDataDirectory, "plans");
    private static readonly string CurrentPlanIdFilePath = Path.Combine(StoreDirectory, "current-plan.txt");
    private const string MetadataExtension = ".meta";
    private static readonly object SyncRoot = new();

    public sealed class PlanStoreState
    {
        public string? CurrentPlanId { get; set; }

        public string? CurrentPlanName { get; set; }

        public List<AutomationPlan> Plans { get; set; } = [];
    }

    public static PlanStoreState Load()
    {
        lock (SyncRoot)
        {
            return LoadCore();
        }
    }

    private static PlanStoreState LoadCore()
    {
        try
        {
            var state = LoadFromDslFiles();
            if (state.Plans.Count > 0)
            {
                return state;
            }
        }
        catch
        {
            // 文件仓储损坏则回退到默认模板。
        }

        var fallback = AutomationPlanTemplates.CreateDefault();
        PlanIdentityService.EnsurePlanIds([fallback]);
        Save([fallback], fallback.Id);
        return LoadFromDslFiles();
    }

    public static void Save(IReadOnlyList<AutomationPlan> plans, string? currentPlanId)
    {
        lock (SyncRoot)
        {
            SaveCore(plans, currentPlanId);
        }
    }

    private static void SaveCore(IReadOnlyList<AutomationPlan> plans, string? currentPlanId)
    {
        var mutablePlans = plans.ToList();
        PlanIdentityService.EnsurePlanIds(mutablePlans);

        Directory.CreateDirectory(StoreDirectory);

        var expectedFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var plan in mutablePlans)
        {
            var filePath = GetPlanFilePath(plan.Id);
            var metadataPath = GetMetadataFilePath(plan.Id);
            WriteIfChanged(filePath, FlowDslSerializer.Serialize(plan, "easy"));
            WriteIfChanged(metadataPath, SerializeMetadata(plan));
            expectedFileNames.Add(Path.GetFileName(filePath));
            expectedFileNames.Add(Path.GetFileName(metadataPath));
        }

        foreach (var filePath in Directory.GetFiles(StoreDirectory))
        {
            var fileName = Path.GetFileName(filePath);
            if (string.Equals(fileName, Path.GetFileName(CurrentPlanIdFilePath), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!expectedFileNames.Contains(fileName))
            {
                File.Delete(filePath);
            }
        }

        var currentPlan = mutablePlans.FirstOrDefault(plan => string.Equals(plan.Id, currentPlanId, StringComparison.Ordinal))
            ?? mutablePlans.FirstOrDefault();
        WriteIfChanged(CurrentPlanIdFilePath, currentPlan?.Id ?? string.Empty);
    }

    private static void WriteIfChanged(string filePath, string content)
    {
        if (File.Exists(filePath) && string.Equals(File.ReadAllText(filePath), content, StringComparison.Ordinal))
        {
            return;
        }

        var temporaryPath = filePath + ".tmp";
        File.WriteAllText(temporaryPath, content);
        File.Move(temporaryPath, filePath, true);
    }

    /// <summary>
    /// 获取当前默认流程（通知栏“执行”按钮触发的流程）。
    /// </summary>
    public static AutomationPlan? GetCurrentPlan()
    {
        var state = Load();
        if (state.Plans.Count == 0)
        {
            return null;
        }

        var currentPlanId = ResolveCurrentPlanId(state);
        return state.Plans.FirstOrDefault(p => string.Equals(p.Id, currentPlanId, StringComparison.Ordinal)) ?? state.Plans[0];
    }

    private static string? ResolveCurrentPlanId(PlanStoreState state)
    {
        if (!string.IsNullOrWhiteSpace(state.CurrentPlanId)
            && state.Plans.Any(plan => string.Equals(plan.Id, state.CurrentPlanId, StringComparison.Ordinal)))
        {
            return state.CurrentPlanId;
        }

        if (!string.IsNullOrWhiteSpace(state.CurrentPlanName))
        {
            var matchedByName = state.Plans.FirstOrDefault(plan => string.Equals(plan.Name, state.CurrentPlanName, StringComparison.Ordinal));
            if (matchedByName is not null)
            {
                return matchedByName.Id;
            }
        }

        return state.Plans.FirstOrDefault()?.Id;
    }

    private static PlanStoreState LoadFromDslFiles()
    {
        var state = new PlanStoreState();
        if (!Directory.Exists(StoreDirectory))
        {
            return state;
        }

        var planFiles = Directory.GetFiles(StoreDirectory, $"*{FlowPlanFileService.Extension}")
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var filePath in planFiles)
        {
            var plan = FlowPlanFileService.DeserializePlan(File.ReadAllText(filePath));
            plan.Id = Path.GetFileNameWithoutExtension(filePath);
            ApplyMetadata(plan, GetMetadataFilePath(plan.Id));
            if (string.IsNullOrWhiteSpace(plan.Name))
            {
                plan.Name = $"流程 {state.Plans.Count + 1}";
            }

            state.Plans.Add(plan);
        }

        PlanIdentityService.EnsurePlanIds(state.Plans);
        state.CurrentPlanId = File.Exists(CurrentPlanIdFilePath) ? File.ReadAllText(CurrentPlanIdFilePath).Trim() : null;
        state.CurrentPlanId = ResolveCurrentPlanId(state);
        state.CurrentPlanName = state.Plans.FirstOrDefault(plan => string.Equals(plan.Id, state.CurrentPlanId, StringComparison.Ordinal))?.Name;
        return state;
    }

    private static string GetPlanFilePath(string planId)
    {
        return Path.Combine(StoreDirectory, $"{planId}{FlowPlanFileService.Extension}");
    }

    private static string GetMetadataFilePath(string planId)
    {
        return Path.Combine(StoreDirectory, $"{planId}{MetadataExtension}");
    }

    private static string SerializeMetadata(AutomationPlan plan)
    {
        return $"screenshot:{EscapeMetadataValue(plan.ScreenshotImagePath)}{Environment.NewLine}"
            + $"mode:{EscapeMetadataValue(string.IsNullOrWhiteSpace(plan.Mode) ? "easy" : plan.Mode)}{Environment.NewLine}"
            + $"enabled:{plan.IsEnabled}{Environment.NewLine}";
    }

    private static void ApplyMetadata(AutomationPlan plan, string metadataPath)
    {
        if (!File.Exists(metadataPath))
        {
            return;
        }

        foreach (var rawLine in File.ReadAllLines(metadataPath))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var separatorIndex = line.IndexOf(':');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = UnescapeMetadataValue(line[(separatorIndex + 1)..].Trim());
            if (string.Equals(key, "screenshot", StringComparison.OrdinalIgnoreCase))
            {
                plan.ScreenshotImagePath = value;
                continue;
            }

            if (string.Equals(key, "mode", StringComparison.OrdinalIgnoreCase))
            {
                plan.Mode = string.IsNullOrWhiteSpace(value) ? "easy" : value;
                continue;
            }

            if (string.Equals(key, "enabled", StringComparison.OrdinalIgnoreCase)
                && bool.TryParse(value, out var isEnabled))
            {
                plan.IsEnabled = isEnabled;
            }
        }
    }

    private static string EscapeMetadataValue(string value)
    {
        return (value ?? string.Empty).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
    }

    private static string UnescapeMetadataValue(string value)
    {
        return (value ?? string.Empty).Replace("\\n", "\n", StringComparison.Ordinal).Replace("\\\\", "\\", StringComparison.Ordinal);
    }
}
