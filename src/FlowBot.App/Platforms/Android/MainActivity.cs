using Android.App;
using Android;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.Net;
using Android.OS;
using Android.Provider;
using Android.Views;

namespace FlowBot.App;

[Activity(Theme = "@style/FlowBot.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(
	[Intent.ActionView],
	Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
	DataSchemes = ["content", "file"],
	DataMimeTypes = [FlowPlanFileService.MimeType])]
[IntentFilter(
	[Intent.ActionView],
	Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
	DataSchemes = ["content", "file"],
	DataPathPatterns = [".*\\.fbot", ".*\\..*\\.fbot", ".*\\..*\\..*\\.fbot"])]
public class MainActivity : MauiAppCompatActivity
{
	private const int NotificationPermissionRequestCode = 1001;

	private bool _hasRequestedNotificationPermissionThisSession;
	private bool _notificationPermissionRequestInProgress;
	private bool _hasShownNotificationSettingsPromptThisSession;
	private Microsoft.Maui.Controls.Application? _application;

	protected override void OnCreate(Bundle? savedInstanceState)
	{
		base.OnCreate(savedInstanceState);
		_application = Microsoft.Maui.Controls.Application.Current;
		if (_application is not null)
		{
			_application.RequestedThemeChanged += OnRequestedThemeChanged;
		}

		ApplySystemBarColors();
		RequestNotificationPermissionIfNeeded();
		HandleImportIntent(Intent);
	}

	protected override void OnResume()
	{
		base.OnResume();
		Window?.DecorView.Post(ApplySystemBarColors);
		RequestNotificationPermissionIfNeeded();
		if (FloatingButtonSettings.IsEnabled)
		{
			FlowBotFloatingMenu.EnsureVisible();
		}
	}

	public override void OnConfigurationChanged(Configuration newConfig)
	{
		base.OnConfigurationChanged(newConfig);
		Window?.DecorView.Post(ApplySystemBarColors);
	}

	protected override void OnDestroy()
	{
		if (_application is not null)
		{
			_application.RequestedThemeChanged -= OnRequestedThemeChanged;
			_application = null;
		}

		base.OnDestroy();
	}

	private void OnRequestedThemeChanged(object? sender, AppThemeChangedEventArgs e)
	{
		Window?.DecorView.Post(ApplySystemBarColors);
	}

	protected override void OnNewIntent(Intent? intent)
	{
		base.OnNewIntent(intent);
		HandleImportIntent(intent);
	}

	private static void HandleImportIntent(Intent? intent)
	{
		if (intent?.Action != Intent.ActionView || intent.Data is null)
		{
			return;
		}

		try
		{
			var resolver = Android.App.Application.Context.ContentResolver;
			using var stream = resolver?.OpenInputStream(intent.Data);
			if (stream is null)
			{
				return;
			}

			using var reader = new StreamReader(stream);
			PendingFlowImportStore.Set(reader.ReadToEnd());
		}
		catch
		{
		}
	}

	private void ApplySystemBarColors()
	{
		if (Window is null)
		{
			return;
		}

		var isDark = _application?.RequestedTheme switch
		{
			AppTheme.Dark => true,
			AppTheme.Light => false,
			_ => (Resources?.Configuration?.UiMode & UiMode.NightMask) == UiMode.NightYes
		};
		if (!OperatingSystem.IsAndroidVersionAtLeast(35))
		{
			Window.SetStatusBarColor(Android.Graphics.Color.ParseColor(isDark ? "#0B1220" : "#3E9AFF"));
			Window.SetNavigationBarColor(Android.Graphics.Color.ParseColor(isDark ? "#0B1220" : "#F2F8FF"));
		}

		if (OperatingSystem.IsAndroidVersionAtLeast(30))
		{
			var lightBars = (int)(WindowInsetsControllerAppearance.LightStatusBars | WindowInsetsControllerAppearance.LightNavigationBars);
			Window.InsetsController?.SetSystemBarsAppearance(isDark ? 0 : lightBars, lightBars);
		}
		else if (OperatingSystem.IsAndroidVersionAtLeast(23))
		{
			var flags = Window.DecorView.SystemUiFlags;
			if (isDark)
			{
				flags &= ~SystemUiFlags.LightStatusBar;
			}
			else
			{
				flags |= SystemUiFlags.LightStatusBar;
			}

			if (OperatingSystem.IsAndroidVersionAtLeast(26))
			{
				if (isDark)
				{
					flags &= ~SystemUiFlags.LightNavigationBar;
				}
				else
				{
					flags |= SystemUiFlags.LightNavigationBar;
				}
			}

			Window.DecorView.SystemUiFlags = flags;
		}
	}

	private void RequestNotificationPermissionIfNeeded()
	{
		if (!OperatingSystem.IsAndroidVersionAtLeast(33)
			|| _notificationPermissionRequestInProgress
			|| _hasRequestedNotificationPermissionThisSession
			|| CheckSelfPermission(Manifest.Permission.PostNotifications) == Permission.Granted)
		{
			return;
		}

		_hasRequestedNotificationPermissionThisSession = true;
		_notificationPermissionRequestInProgress = true;
		RequestPermissions([Manifest.Permission.PostNotifications], NotificationPermissionRequestCode);
	}

	public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
	{
		base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
		if (requestCode == NotificationPermissionRequestCode)
		{
			_notificationPermissionRequestInProgress = false;
			if (OperatingSystem.IsAndroidVersionAtLeast(33)
				&& CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
			{
				ShowNotificationSettingsPrompt();
			}
		}
	}

	private void ShowNotificationSettingsPrompt()
	{
		if (_hasShownNotificationSettingsPromptThisSession || IsFinishing || IsDestroyed)
		{
			return;
		}

		_hasShownNotificationSettingsPromptThisSession = true;
		var dialog = new AlertDialog.Builder(this).Create();
		if (dialog is null)
		{
			return;
		}

		dialog.SetTitle("开启通知权限");
		dialog.SetMessage("FlowBot 需要通知权限来显示前台执行入口和运行提醒。当前系统不再弹出授权框，请在应用通知设置中手动开启。");
		dialog.SetButton((int)DialogButtonType.Positive, "去开启", (_, _) => OpenNotificationSettings());
		dialog.SetButton((int)DialogButtonType.Negative, "稍后", (_, _) => { });
		dialog.Show();
	}

	private void OpenNotificationSettings()
	{
		var intent = OperatingSystem.IsAndroidVersionAtLeast(26)
			? new Intent(Settings.ActionAppNotificationSettings).PutExtra(Settings.ExtraAppPackage, PackageName)
			: new Intent(Settings.ActionApplicationDetailsSettings).SetData(Android.Net.Uri.Parse($"package:{PackageName}"));
		StartActivity(intent);
	}
}
