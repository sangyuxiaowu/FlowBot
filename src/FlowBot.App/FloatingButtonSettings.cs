namespace FlowBot.App;

public static class FloatingButtonSettings
{
    private const string EnabledKey = "floating_button_enabled";
    private const string ConfiguredKey = "floating_button_configured";
    private const string PositionXKey = "floating_button_position_x";
    private const string PositionYKey = "floating_button_position_y";

    public static bool IsEnabled
    {
        get
        {
            if (Preferences.Default.Get(ConfiguredKey, false))
            {
                return Preferences.Default.Get(EnabledKey, false);
            }

            return FlowBotOverlay.HasPermission(Android.App.Application.Context);
        }
        set
        {
            Preferences.Default.Set(EnabledKey, value);
            Preferences.Default.Set(ConfiguredKey, true);
        }
    }

    public static int GetPositionX(int defaultValue) =>
        Preferences.Default.Get(PositionXKey, defaultValue);

    public static int GetPositionY(int defaultValue) =>
        Preferences.Default.Get(PositionYKey, defaultValue);

    public static void SavePosition(int x, int y)
    {
        Preferences.Default.Set(PositionXKey, x);
        Preferences.Default.Set(PositionYKey, y);
    }

    public static void ResetPosition()
    {
        Preferences.Default.Remove(PositionXKey);
        Preferences.Default.Remove(PositionYKey);
    }
}