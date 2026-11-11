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
    private static readonly object SyncRoot = new();
    private static readonly string StoreDirectory = Path.Combine(FileSystem.AppDataDirectory, "execution-logs");
    public const int MaxEntries = 100;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static IReadOnlyList<ExecutionLogEntry> Load()
    {
        lock (SyncRoot)
        {
            if (!Directory.Exists(StoreDirectory))
            {
                return [];
            }

            return Directory.EnumerateFiles(StoreDirectory, "*.json")
                .Select(LoadEntry)
                .OfType<ExecutionLogEntry>()
                .OrderByDescending(entry => entry.CreatedAt)
                .Take(MaxEntries)
                .ToList();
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
        var summary = details.Count > 0 ? details[^1].Text : (succeeded ? "流程执行完成。" : "流程执行失败。");

        var entry = new ExecutionLogEntry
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
        };

        lock (SyncRoot)
        {
            Directory.CreateDirectory(StoreDirectory);
            var filePath = Path.Combine(StoreDirectory, $"{entry.CreatedAt.UtcTicks:D19}-{Guid.NewGuid():N}.json");
            File.WriteAllText(filePath, JsonSerializer.Serialize(entry, JsonOptions));

            foreach (var expiredPath in Directory.EnumerateFiles(StoreDirectory, "*.json")
                .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal)
                .Skip(MaxEntries)
                .ToList())
            {
                DeleteEntry(expiredPath);
            }
        }
    }

    public static void Clear()
    {
        lock (SyncRoot)
        {
            if (!Directory.Exists(StoreDirectory))
            {
                return;
            }

            foreach (var filePath in Directory.EnumerateFiles(StoreDirectory, "*.json").ToList())
            {
                DeleteEntry(filePath);
            }
        }
    }

    private static ExecutionLogEntry? LoadEntry(string filePath)
    {
        try
        {
            return JsonSerializer.Deserialize<ExecutionLogEntry>(File.ReadAllText(filePath), JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static void DeleteEntry(string filePath)
    {
        if (LoadEntry(filePath) is { } entry)
        {
            DeleteImages(entry.Details);
        }

        File.Delete(filePath);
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

}
