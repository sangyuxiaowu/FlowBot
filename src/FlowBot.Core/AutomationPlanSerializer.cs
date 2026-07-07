using System.Text.Json;

namespace FlowBot.Core;

public static class AutomationPlanSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static string Serialize(AutomationPlan plan)
    {
        return JsonSerializer.Serialize(plan, Options);
    }

    public static AutomationPlan Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException("编排内容不能为空。");
        }

        var plan = JsonSerializer.Deserialize<AutomationPlan>(json, Options);
        return plan ?? throw new InvalidOperationException("编排内容解析失败。");
    }
}
