namespace FlowBot.App;

public static class PendingFlowImportStore
{
    private static string? _pendingContent;

    public static event Action? PendingChanged;

    public static void Set(string content)
    {
        _pendingContent = content;
        PendingChanged?.Invoke();
    }

    public static string? Consume()
    {
        var content = _pendingContent;
        _pendingContent = null;
        return content;
    }
}