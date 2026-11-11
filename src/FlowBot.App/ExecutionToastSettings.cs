namespace FlowBot.App;

public static class ExecutionToastSettings
{
    private const string DisableExecutionToastsKey = "disable_execution_toasts";

    public static bool DisableExecutionToasts
    {
        get => Preferences.Default.Get(DisableExecutionToastsKey, false);
        set => Preferences.Default.Set(DisableExecutionToastsKey, value);
    }
}