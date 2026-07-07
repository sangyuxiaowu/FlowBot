namespace FlowBot.App;

public static class ExecutionLogSettings
{
    private const string SaveRecognitionSnapshotsKey = "execution_log_save_recognition_snapshots";

    public static bool SaveRecognitionSnapshots
    {
        get => Preferences.Default.Get(SaveRecognitionSnapshotsKey, false);
        set => Preferences.Default.Set(SaveRecognitionSnapshotsKey, value);
    }
}