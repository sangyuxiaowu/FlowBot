namespace FlowBot.App;

public static class FloatingButtonSettings
{
    private const string EnabledKey = "floating_button_enabled";
    private const string ConfiguredKey = "floating_button_configured";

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
}