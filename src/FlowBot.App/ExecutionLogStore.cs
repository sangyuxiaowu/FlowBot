using System.Text.Json;
using FlowBot.Core;

namespace FlowBot.App;

public sealed class ExecutionLogEntry
{
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    public string PlanName { get; set; } = string.Empty;

    public bool Succeeded { get; set; }

    public string Summary { get; set; } = string.Empty;

    public List<ExecutionLogDetailEntry> Details { get; set; } = [];
}

public sealed class ExecutionLogDetailEntry
{
    public string Text { get; set; } = string.Empty;

    public string ImagePath { get; set; } = string.Empty;
}

public static class ExecutionLogStore
{
    private const string ExecutionLogStoreKey = "flowbot.execution.logs.v1";
    public const int MaxEntries = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static IReadOnlyList<ExecutionLogEntry> Load()
    {
        try
        {
            var json = Preferences.Default.Get(ExecutionLogStoreKey, string.Empty);
            if (string.IsNullOrWhiteSpace(json))
            {
                return [];
            }

            var entries = JsonSerializer.Deserialize<List<ExecutionLogEntry>>(json, JsonOptions);
            return entries?
                .OrderByDescending(entry => entry.CreatedAt)
                .ToList() ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void Append(string planName, AutomationExecutionResult result)
    {
        Append(planName, result.Succeeded, result.Details);
    }

    public static void Append(string planName, bool succeeded, IReadOnlyList<string> details)
    {
        Append(planName, succeeded, details.Select(text => new AutomationExecutionDetail(text)).ToList());
    }

    public static void Append(string planName, bool succeeded, IReadOnlyList<AutomationExecutionDetail> details)
    {
        var entries = Load().ToList();
        var summary = details.Count > 0 ? details[^1].Text : (succeeded ? "流程执行完成。" : "流程执行失败。");

        entries.Insert(0, new ExecutionLogEntry
        {
            CreatedAt = DateTimeOffset.Now,
            PlanName = planName,
            Succeeded = succeeded,
            Summary = summary,
            Details = details.Select(detail => new ExecutionLogDetailEntry
            {
                Text = detail.Text,
                ImagePath = detail.ImagePath
            }).ToList()
        });

        if (entries.Count > MaxEntries)
        {
            foreach (var removed in entries.Skip(MaxEntries))
            {
                DeleteImages(removed.Details);
            }

            entries = entries.Take(MaxEntries).ToList();
        }

        Save(entries);
    }

    public static void Clear()
    {
        foreach (var entry in Load())
        {
            DeleteImages(entry.Details);
        }

        Preferences.Default.Remove(ExecutionLogStoreKey);
    }

    private static void DeleteImages(IEnumerable<ExecutionLogDetailEntry> details)
    {
        foreach (var detail in details)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(detail.ImagePath) && File.Exists(detail.ImagePath))
                {
                    File.Delete(detail.ImagePath);
                }
            }
            catch
            {
            }
        }
    }

    private static void Save(IReadOnlyList<ExecutionLogEntry> entries)
    {
        var json = JsonSerializer.Serialize(entries, JsonOptions);
        Preferences.Default.Set(ExecutionLogStoreKey, json);
    }
}
