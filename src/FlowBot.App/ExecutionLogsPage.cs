using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace FlowBot.App;

public partial class ExecutionLogsPage : ContentPage
{
    private const int DetailPageSize = 12;

    public ExecutionLogsPage()
    {
        InitializeComponent();
        SecondaryPageNavigation.Apply(this);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        LoadLogs();
    }

    private void LoadLogs()
    {
        var logs = ExecutionLogStore.Load();
        SummaryLabel.Text = logs.Count == 0 ? "暂无执行记录" : $"最近 {logs.Count} 条执行记录，最多保留 {ExecutionLogStore.MaxEntries} 条";
        LogsCollectionView.ItemsSource = logs.Select(log => new ExecutionLogListItem(
            log.PlanName,
            log.Succeeded,
            log.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
            log.Summary,
            log.Details.Select((detail, index) => new ExecutionLogDetailItem(index + 1, detail.Text, detail.ImagePath)).ToList())).ToList();
    }

    private async void OnClearLogsClicked(object sender, EventArgs e)
    {
        var confirmed = await DisplayAlertAsync("清空日志", "确定删除所有执行日志吗？", "清空", "取消");
        if (!confirmed)
        {
            return;
        }

        ExecutionLogStore.Clear();
        LoadLogs();
    }

    private void OnLogCardTapped(object sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: ExecutionLogListItem item })
        {
            item.IsExpanded = !item.IsExpanded;
        }
    }

    private void OnShowMoreDetailsClicked(object sender, EventArgs e)
    {
        if (sender is BindableObject { BindingContext: ExecutionLogListItem item })
        {
            item.ShowMoreDetails();
        }
    }

    private async void OnShowDetailImageClicked(object sender, EventArgs e)
    {
        if (sender is not BindableObject { BindingContext: ExecutionLogDetailItem item })
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(item.ImagePath) || !File.Exists(item.ImagePath))
        {
            await DisplayAlertAsync("提示", "这条日志截图已不存在。", "确定");
            return;
        }

        await Navigation.PushAsync(new LogImagePreviewPage(item.Text, item.ImagePath));
    }

    private sealed class ExecutionLogListItem : INotifyPropertyChanged
    {
        private bool _isExpanded;
        private int _visibleDetailCount;

        public ExecutionLogListItem(string title, bool succeeded, string subtitle, string summary, IReadOnlyList<ExecutionLogDetailItem> details)
        {
            Title = title;
            Succeeded = succeeded;
            Subtitle = subtitle;
            Summary = summary;
            Details = details;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public string Title { get; }

        public bool Succeeded { get; }

        public string Subtitle { get; }

        public string Summary { get; }

        public IReadOnlyList<ExecutionLogDetailItem> Details { get; }

        public IReadOnlyList<ExecutionLogDetailItem> VisibleDetails => IsExpanded ? Details.Take(_visibleDetailCount).ToList() : [];

        public string StatusText => Succeeded ? "成功" : "失败";

        public Color StatusColor => Succeeded ? Color.FromArgb("#047857") : Color.FromArgb("#B91C1C");

        public Color StatusBackground => Succeeded ? Color.FromArgb("#D1FAE5") : Color.FromArgb("#FEE2E2");

        public bool CanShowMoreDetails => IsExpanded && _visibleDetailCount < Details.Count;

        public string ShowMoreText => $"显示更多（{Math.Min(DetailPageSize, Details.Count - _visibleDetailCount)} 条）";

        public string DetailCountText => IsExpanded ? $"已展开 {Math.Min(_visibleDetailCount, Details.Count)}/{Details.Count} 条明细" : $"{Details.Count} 条明细，点击展开";

        public double ExpandIconRotation => IsExpanded ? 270 : 180;

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value)
                {
                    return;
                }

                _isExpanded = value;
                if (_isExpanded && _visibleDetailCount == 0)
                {
                    _visibleDetailCount = Math.Min(DetailPageSize, Details.Count);
                }

                OnPropertyChanged();
                OnDetailsDisplayChanged();
            }
        }

        public void ShowMoreDetails()
        {
            if (!IsExpanded || _visibleDetailCount >= Details.Count)
            {
                return;
            }

            _visibleDetailCount = Math.Min(Details.Count, _visibleDetailCount + DetailPageSize);
            OnDetailsDisplayChanged();
        }

        private void OnDetailsDisplayChanged()
        {
            OnPropertyChanged(nameof(VisibleDetails));
            OnPropertyChanged(nameof(CanShowMoreDetails));
            OnPropertyChanged(nameof(ShowMoreText));
            OnPropertyChanged(nameof(DetailCountText));
            OnPropertyChanged(nameof(ExpandIconRotation));
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    private sealed record ExecutionLogDetailItem(int Number, string Text, string ImagePath)
    {
        public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);
    }
}
