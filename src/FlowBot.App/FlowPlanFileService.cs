using Android.Content;
using Android.Provider;
using FlowBot.Core;
using Uri = Android.Net.Uri;

namespace FlowBot.App;

public static class FlowPlanFileService
{
    public const string Extension = ".fbot";

    public const string MimeType = "application/vnd.flowbot.plan";

    public static string CreateExportFileName(string planName)
    {
        var name = Path.GetFileNameWithoutExtension(planName);
        return SanitizeFileName($"{name}{Extension}");
    }

    public static string SerializePlanForExchange(AutomationPlan plan)
    {
        var exported = FlowDslSerializer.Clone(plan);
        exported.Id = string.Empty;
        return FlowDslSerializer.Serialize(exported, exported.Mode);
    }

    public static AutomationPlan DeserializePlan(string content)
    {
        var plan = FlowDslSerializer.Deserialize(content);
        if (string.IsNullOrWhiteSpace(plan.Name))
        {
            plan.Name = "导入流程";
        }

        if (string.IsNullOrWhiteSpace(plan.Mode))
        {
            plan.Mode = "easy";
        }

        return plan;
    }

    public static void AssignImportedPlanId(AutomationPlan plan, IEnumerable<AutomationPlan> existingPlans)
    {
        plan.Id = PlanIdentityService.CreateUniquePlanId(existingPlans);
    }

    public static string CreateUniquePlanName(IEnumerable<AutomationPlan> plans, string baseName)
    {
        var safeBaseName = string.IsNullOrWhiteSpace(baseName) ? "导入流程" : baseName.Trim();
        var candidate = safeBaseName;
        var index = 2;
        while (plans.Any(plan => string.Equals(plan.Name, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            candidate = $"{safeBaseName} {index}";
            index++;
        }

        return candidate;
    }

    public static async Task<string> ReadAllTextAsync(FileResult file)
    {
        await using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    public static Uri WriteTextToDownloads(string fileName, string content)
    {
        var resolver = Android.App.Application.Context.ContentResolver
            ?? throw new InvalidOperationException("无法访问系统文件服务。");

        if (OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            var values = new ContentValues();
            values.Put(MediaStore.IMediaColumns.DisplayName, fileName);
            values.Put(MediaStore.IMediaColumns.MimeType, MimeType);
            values.Put(MediaStore.IMediaColumns.RelativePath, Android.OS.Environment.DirectoryDownloads);
            var uri = resolver.Insert(MediaStore.Downloads.ExternalContentUri, values)
                ?? throw new InvalidOperationException("无法在 Download 目录创建导出文件。");

            using var output = resolver.OpenOutputStream(uri)
                ?? throw new InvalidOperationException("无法写入导出文件。");
            using var writer = new StreamWriter(output);
            writer.Write(content);
            return uri;
        }

        var downloads = Android.OS.Environment.GetExternalStoragePublicDirectory(Android.OS.Environment.DirectoryDownloads)
            ?? throw new InvalidOperationException("无法访问 Download 目录。");
        downloads.Mkdirs();
        var file = new Java.IO.File(downloads, fileName);
        File.WriteAllText(file.AbsolutePath, content);
        return Uri.FromFile(file) ?? throw new InvalidOperationException("无法创建导出文件路径。");
    }

    private static string SanitizeFileName(string fileName)
    {
        var invalidChars = Path.GetInvalidFileNameChars();
        var sanitized = new string(fileName.Select(ch => invalidChars.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(sanitized) ? $"flowbot-plan{Extension}" : sanitized;
    }
}