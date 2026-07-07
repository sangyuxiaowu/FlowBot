using Android.App;
using Android.Content;
using Android.OS;
using Android.Widget;
using AndroidX.Core.App;
using FlowBot.Core;

namespace FlowBot.App;

[Service(Enabled = true, Exported = false, ForegroundServiceType = Android.Content.PM.ForegroundService.TypeSpecialUse)]
public class FlowBotForegroundService : Service
{
    public const string ActionRefreshNotification = "flowbot.action.REFRESH_NOTIFICATION";
    public const string ActionRemoteEditorRunning = "flowbot.action.REMOTE_EDITOR_RUNNING";
    public const string ActionRunFlow = "flowbot.action.RUN_FLOW";
    private const string ChannelId = "flowbot.control";
    private const int NotificationId = 1001;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        EnsureChannel();
        if (RemoteEditorServer.IsUserEnabled)
        {
            RemoteEditorServer.Instance.Start();
        }

        var (titleText, statusText) = DescribeDefaultFlow();
        StartForegroundCompat(BuildNotification(titleText, statusText));

        if (intent?.Action == ActionRunFlow)
        {
            RunDefaultFlow();
        }

        return StartCommandResult.Sticky;
    }

    public static void Start(Context context, string action)
    {
        var intent = new Intent(context, typeof(FlowBotForegroundService));
        intent.SetAction(action);

        if (OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            context.StartForegroundService(intent);
        }
        else
        {
            context.StartService(intent);
        }
    }

    private void RunDefaultFlow()
    {
        var plan = PlanStore.GetCurrentPlan();
        if (plan is null)
        {
            UpdateNotification("暂无默认流程", "请先在应用中创建编排。");
            return;
        }

        UpdateNotification(plan.Name, "正在执行…");

        _ = Task.Run(async () =>
        {
            string resultText;
            try
            {
                var runner = new AutomationPlanRunner();
                var runtime = new AndroidAutomationRuntime();
                var result = await runner.RunAsync(plan, runtime);
                ExecutionLogStore.Append(plan.Name, result);
                resultText = result.Messages.Count > 0 ? result.Messages[^1] : "流程执行完成。";
            }
            catch (Exception ex)
            {
                resultText = $"执行失败：{ex.Message}";
                ExecutionLogStore.Append(plan.Name, false, [resultText]);
            }

            UpdateNotification(plan.Name, resultText);
        });
    }

    private void StartForegroundCompat(Notification notification)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            StartForeground(NotificationId, notification, Android.Content.PM.ForegroundService.TypeSpecialUse);
        }
        else
        {
            StartForeground(NotificationId, notification);
        }
    }

    private void UpdateNotification(string titleText, string statusText)
    {
        var manager = (NotificationManager?)GetSystemService(NotificationService);
        manager?.Notify(NotificationId, BuildNotification(titleText, statusText));
    }

    private static (string TitleText, string StatusText) DescribeDefaultFlow()
    {
        if (RemoteEditorServer.Instance.IsRunning)
        {
            return ("远程编辑已开启", RemoteEditorServer.Instance.PrimaryUrl);
        }

        var plan = PlanStore.GetCurrentPlan();
        return plan is null
            ? ("暂无默认流程", "请在应用中新建编排。")
            : (plan.Name, $"待执行 · {plan.Steps.Count} 个步骤");
    }

    private Notification BuildNotification(string titleText, string statusText)
    {
        var launchIntent = PackageManager?.GetLaunchIntentForPackage(PackageName!) ?? new Intent(this, typeof(MainActivity));
        launchIntent.AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);

        var contentIntent = PendingIntent.GetActivity(
            this,
            0,
            launchIntent,
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
            ?? throw new InvalidOperationException("无法创建通知栏启动意图。");

        var runActionIntent = new Intent(this, typeof(FlowBotForegroundService));
        runActionIntent.SetAction(ActionRunFlow);
        var runPendingIntent = OperatingSystem.IsAndroidVersionAtLeast(26)
            ? PendingIntent.GetForegroundService(this, 1, runActionIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)
            : PendingIntent.GetService(this, 1, runActionIntent, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable);

        var contentView = new RemoteViews(PackageName!, Resource.Layout.notification_flowbot);
        contentView.SetTextViewText(Resource.Id.notification_title, titleText);
        contentView.SetTextViewText(Resource.Id.notification_status, statusText);
        contentView.SetOnClickPendingIntent(Resource.Id.notification_action, runPendingIntent);
        contentView.SetOnClickPendingIntent(Resource.Id.notification_title, contentIntent);
        contentView.SetOnClickPendingIntent(Resource.Id.notification_status, contentIntent);

        var builder = new NotificationCompat.Builder(this, ChannelId);
        builder.SetSmallIcon(Resource.Mipmap.appicon);
        builder.SetContentTitle(titleText);
        builder.SetContentText(statusText);
        builder.SetOngoing(true);
        builder.SetContentIntent(contentIntent);
        builder.SetCustomContentView(contentView);
        builder.SetStyle(new NotificationCompat.DecoratedCustomViewStyle());
        builder.SetOnlyAlertOnce(true);
        builder.SetPriority((int)NotificationPriority.Low);
        return builder.Build() ?? throw new InvalidOperationException("无法构建通知栏。");
    }

    private void EnsureChannel()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26))
        {
            return;
        }

        var manager = (NotificationManager?)GetSystemService(NotificationService);
        if (manager?.GetNotificationChannel(ChannelId) is not null)
        {
            return;
        }

        var channel = new NotificationChannel(ChannelId, "FlowBot 控制", NotificationImportance.Low)
        {
            Description = "显示当前默认流程，并提供快捷执行入口。"
        };

        manager?.CreateNotificationChannel(channel);
    }
}
