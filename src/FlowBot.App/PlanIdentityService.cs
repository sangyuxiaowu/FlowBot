using FlowBot.Core;

namespace FlowBot.App;

public static class PlanIdentityService
{
    private const int ShortIdLength = 8;

    public static void EnsurePlanIds(IList<AutomationPlan> plans)
    {
        var usedIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var plan in plans)
        {
            var candidate = plan.Id?.Trim() ?? string.Empty;
            if (candidate.Length == 0 || !usedIds.Add(candidate))
            {
                plan.Id = CreateUniquePlanId(usedIds);
                usedIds.Add(plan.Id);
            }
            else
            {
                plan.Id = candidate;
            }
        }
    }

    public static string CreateUniquePlanId(IEnumerable<AutomationPlan> plans)
    {
        var usedIds = plans
            .Select(plan => plan.Id?.Trim())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Cast<string>();
        return CreateUniquePlanId(usedIds);
    }

    public static string CreateUniquePlanId(IEnumerable<string> usedIds)
    {
        var used = new HashSet<string>(usedIds, StringComparer.Ordinal);
        string candidate;
        do
        {
            candidate = Guid.NewGuid().ToString("N")[..ShortIdLength];
        }
        while (!used.Add(candidate));

        return candidate;
    }
}