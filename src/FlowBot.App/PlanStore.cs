using System.Text.Json;
using FlowBot.Core;

namespace FlowBot.App;

/// <summary>
/// 流程编排的持久化存储。界面与通知栏前台服务共用，保证“当前默认流程”一致。
/// </summary>
public static class PlanStore
{
    private const string PlanStoreKey = "flowbot.plan.store.v1";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public sealed class PlanStoreState
    {
        public string? CurrentPlanId { get; set; }

        public string? CurrentPlanName { get; set; }

        public List<AutomationPlan> Plans { get; set; } = [];
    }

    public static PlanStoreState Load()
    {
        try
        {
            var json = Preferences.Default.Get(PlanStoreKey, string.Empty);
            if (!string.IsNullOrWhiteSpace(json))
            {
                var state = JsonSerializer.Deserialize<PlanStoreState>(json, JsonOptions);
                if (state?.Plans is { Count: > 0 })
                {
                    for (var i = 0; i < state.Plans.Count; i++)
                    {
                        if (string.IsNullOrWhiteSpace(state.Plans[i].Name))
                        {
                            state.Plans[i].Name = $"流程 {i + 1}";
                        }
                    }

                    PlanIdentityService.EnsurePlanIds(state.Plans);
                    state.CurrentPlanId = ResolveCurrentPlanId(state);

                    return state;
                }
            }
        }
        catch
        {
            // 损坏的数据回退到默认模板。
        }

        var fallback = AutomationPlanTemplates.CreateDefault();
        return new PlanStoreState
        {
            CurrentPlanId = fallback.Id,
            CurrentPlanName = fallback.Name,
            Plans = [fallback]
        };
    }

    public static void Save(IReadOnlyList<AutomationPlan> plans, string? currentPlanId)
    {
        var mutablePlans = plans.ToList();
        PlanIdentityService.EnsurePlanIds(mutablePlans);

        var currentPlan = mutablePlans.FirstOrDefault(plan => string.Equals(plan.Id, currentPlanId, StringComparison.Ordinal))
            ?? mutablePlans.FirstOrDefault();

        var state = new PlanStoreState
        {
            CurrentPlanId = currentPlan?.Id,
            CurrentPlanName = currentPlan?.Name,
            Plans = mutablePlans
        };

        var json = JsonSerializer.Serialize(state, JsonOptions);
        Preferences.Default.Set(PlanStoreKey, json);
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
}
