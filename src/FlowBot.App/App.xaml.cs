namespace FlowBot.App;

public partial class App : Application
{
	public App()
	{
		InitializeComponent();
		FlowExecutionCoordinator.Instance.StateChanged += OnExecutionStateChanged;
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		return new Window(new AppShell());
	}

	protected override void OnStart()
	{
		base.OnStart();
		TrySyncFloatingMenu();
	}

	protected override void OnResume()
	{
		base.OnResume();
		TrySyncFloatingMenu();
	}

	private void OnExecutionStateChanged(object? sender, EventArgs e)
	{
		MainThread.BeginInvokeOnMainThread(TrySyncFloatingMenu);
	}

	private static void TrySyncFloatingMenu()
	{
		if (FloatingButtonSettings.IsEnabled)
		{
			FlowBotFloatingMenu.EnsureVisible();
			return;
		}

		FlowBotFloatingMenu.Hide();
	}
}
