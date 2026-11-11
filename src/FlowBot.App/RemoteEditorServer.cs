using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Encodings.Web;
using System.Text;
using System.Text.Json;
using System.Globalization;
using FlowBot.Core;

namespace FlowBot.App;

public sealed class RemoteEditorServer : IDisposable
{
    private const int PreferredPort = 8787;
    private static readonly Lazy<Task<string>> EditorHtml = new(ReadEditorHtmlAsync);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly object _gate = new();
    private readonly AutomationPlanRunner _runner = new();
    private readonly AndroidAutomationRuntime _runtime = new();
    private static bool _isUserEnabled;

    private TcpListener? _listener;
    private CancellationTokenSource? _stopSource;
    private Task? _acceptLoop;

    public static RemoteEditorServer Instance { get; } = new();

    public bool IsRunning => _listener is not null;

    public static bool IsUserEnabled
    {
        get => _isUserEnabled;
        private set => _isUserEnabled = value;
    }

    public int Port { get; private set; }

    public string PrimaryUrl => GetAccessUrls().FirstOrDefault() ?? $"http://127.0.0.1:{Port}/";

    public IReadOnlyList<string> GetAccessUrls()
    {
        if (Port <= 0)
        {
            return [];
        }

        var interfaces = NetworkInterface.GetAllNetworkInterfaces()
            .Where(item => item.OperationalStatus == OperationalStatus.Up)
            .ToList();

        var preferredInterfaces = interfaces.Where(IsPreferredLanInterface).ToList();
        var addressInterfaces = preferredInterfaces.Count > 0 ? preferredInterfaces : interfaces;

        var addresses = addressInterfaces
            .SelectMany(item => item.GetIPProperties().UnicastAddresses)
            .Select(item => item.Address)
            .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
            .Select(address => $"http://{address}:{Port}/")
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return addresses.Count > 0 ? addresses : [$"http://127.0.0.1:{Port}/"];
    }

    private static bool IsPreferredLanInterface(NetworkInterface networkInterface)
    {
        var name = networkInterface.Name;
        return networkInterface.NetworkInterfaceType is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet
            || name.StartsWith("wlan", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("eth", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("ap", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("br", StringComparison.OrdinalIgnoreCase);
    }

    public void Start()
    {
        IsUserEnabled = true;
        if (_listener is not null)
        {
            return;
        }

        var port = PreferredPort;
        while (true)
        {
            try
            {
                _listener = new TcpListener(IPAddress.Any, port);
                _listener.Start();
                Port = port;
                break;
            }
            catch (SocketException) when (port < PreferredPort + 20)
            {
                port++;
            }
        }

        _stopSource = new CancellationTokenSource();
        _acceptLoop = Task.Run(() => AcceptLoopAsync(_stopSource.Token));
    }

    public void Stop()
    {
        IsUserEnabled = false;
        var listener = _listener;
        _listener = null;
        _stopSource?.Cancel();
        listener?.Stop();
        Port = 0;
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && _listener is { } listener)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(cancellationToken);
                _ = Task.Run(() => HandleClientAsync(client, cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                if (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(200, cancellationToken);
                }
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using var _ = client;
        NetworkStream? stream = null;
        try
        {
            stream = client.GetStream();
            var request = await ReadRequestAsync(stream, cancellationToken);
            if (request is null)
            {
                return;
            }

            await RouteAsync(stream, request.Method, request.Target, request.Body, cancellationToken);
        }
        catch (Exception ex)
        {
            try
            {
                stream ??= client.GetStream();
                if (stream.CanWrite)
                {
                    await WriteJsonAsync(stream, 500, CreateErrorResponse(ex), CancellationToken.None);
                }
            }
            catch
            {
            }
        }
        finally
        {
            stream?.Dispose();
        }
    }

    private static async Task<HttpRequest?> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
    {
        var headerBytes = new List<byte>();
        var singleByte = new byte[1];
        var delimiter = new byte[] { 13, 10, 13, 10 };
        var matched = 0;

        while (true)
        {
            var count = await stream.ReadAsync(singleByte.AsMemory(0, 1), cancellationToken);
            if (count == 0)
            {
                return null;
            }

            var current = singleByte[0];
            headerBytes.Add(current);
            matched = current == delimiter[matched] ? matched + 1 : current == delimiter[0] ? 1 : 0;
            if (matched == delimiter.Length)
            {
                break;
            }

            if (headerBytes.Count > 64 * 1024)
            {
                throw new InvalidOperationException("请求头过大。");
            }
        }

        var headerText = Encoding.ASCII.GetString(headerBytes.ToArray());
        var lines = headerText.Split("\r\n", StringSplitOptions.None);
        var requestParts = lines[0].Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
        if (requestParts.Length < 2)
        {
            throw new InvalidOperationException("请求格式无效。");
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var separator = line.IndexOf(':');
            if (separator > 0)
            {
                headers[line[..separator].Trim()] = line[(separator + 1)..].Trim();
            }
        }

        var contentLength = headers.TryGetValue("Content-Length", out var lengthText) && int.TryParse(lengthText, out var parsedLength)
            ? parsedLength
            : 0;
        var bodyBytes = new byte[contentLength];
        var read = 0;
        while (read < contentLength)
        {
            var count = await stream.ReadAsync(bodyBytes.AsMemory(read, contentLength - read), cancellationToken);
            if (count == 0)
            {
                throw new InvalidOperationException("请求内容不完整。");
            }

            read += count;
        }

        return new HttpRequest(requestParts[0], requestParts[1], Encoding.UTF8.GetString(bodyBytes));
    }

    private async Task RouteAsync(Stream stream, string method, string rawPath, string body, CancellationToken cancellationToken)
    {
        var path = rawPath.Split('?', 2)[0];
        var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray();

        if (method == "OPTIONS")
        {
            await WriteEmptyAsync(stream, 204, cancellationToken);
            return;
        }

        if (method == "GET" && path is "/" or "/index.html")
        {
            await WriteTextAsync(stream, 200, await EditorHtml.Value, "text/html; charset=utf-8", cancellationToken);
            return;
        }

        if (method == "GET" && TryResolvePackagedEditorAsset(path, out var assetPath))
        {
            await WritePackagedAssetAsync(stream, assetPath, cancellationToken);
            return;
        }

        if (method == "GET" && path == "/api/bootstrap")
        {
            var recognitionModes = CreateEnumOptions<TextRecognitionMode>(AutomationDisplayNames.ToDisplayName);
            await WriteJsonAsync(stream, 200, new
            {
                stepKinds = CreateEnumOptions<AutomationStepKind>(AutomationDisplayNames.ToDisplayName),
                matchModes = CreateEnumOptions<TextMatchMode>(AutomationDisplayNames.ToDisplayName),
                recognitionModes,
                ocrRecognitionModes = recognitionModes.Where(option => option.Value == (int)TextRecognitionMode.PpOcrV6Small).ToList(),
                toneKinds = CreateEnumOptions<ToneKind>(AutomationDisplayNames.ToDisplayName),
                vibrationPatterns = CreateEnumOptions<VibrationPattern>(AutomationDisplayNames.ToDisplayName),
                systemKeyKinds = CreateEnumOptions<SystemKeyKind>(AutomationDisplayNames.ToDisplayName)
            }, cancellationToken);
            return;
        }

        if (method == "GET" && path == "/api/plans")
        {
            await WriteJsonAsync(stream, 200, GetPlanList(), cancellationToken);
            return;
        }

        if (method == "GET" && path == "/api/accessibility-tree")
        {
            await WriteJsonAsync(stream, 200, GetAccessibilityTree(), cancellationToken);
            return;
        }

        if (method == "GET" && path == "/api/logs")
        {
            await WriteJsonAsync(stream, 200, GetExecutionLogs(), cancellationToken);
            return;
        }

        if (method == "GET" && path == "/api/execution")
        {
            await WriteJsonAsync(stream, 200, FlowExecutionCoordinator.Instance.GetState(), cancellationToken);
            return;
        }

        if (method == "POST" && path == "/api/execution/stop")
        {
            var stopped = FlowExecutionCoordinator.Instance.CancelCurrent();
            await WriteJsonAsync(stream, 200, new
            {
                stopped,
                message = stopped ? "已发送急停请求。" : "当前没有正在执行的流程。"
            }, cancellationToken);
            return;
        }

        if (method == "GET"
            && segments.Length == 6
            && segments[0] == "api"
            && segments[1] == "logs"
            && segments[3] == "details"
            && segments[5] == "image"
            && int.TryParse(segments[2], out var logIndex)
            && int.TryParse(segments[4], out var detailIndex))
        {
            await WriteExecutionLogImageAsync(stream, logIndex, detailIndex, cancellationToken);
            return;
        }

        if (method == "POST" && path == "/api/plans")
        {
            await WriteJsonAsync(stream, 200, CreatePlan(ReadJson<CreatePlanRequest>(body)), cancellationToken);
            return;
        }

        if (method == "POST" && path == "/api/plans/parse-exchange")
        {
            var parsed = FlowDslSerializer.Parse(body);
            await WriteJsonAsync(stream, 200, new ParseExchangeResponse(
                parsed.Plan,
                parsed.FormattedSource,
                new EasySubsetResponse(parsed.EasySubset.IsSupported, parsed.EasySubset.Reasons)), cancellationToken);
            return;
        }

        if (method == "POST" && path == "/api/plans/render-exchange")
        {
            var renderedPlan = ReadJson<AutomationPlan>(body);
            await WriteTextAsync(stream, 200, FlowPlanFileService.SerializePlanForExchange(renderedPlan), "text/plain; charset=utf-8", cancellationToken);
            return;
        }

        if (segments.Length >= 3 && segments[0] == "api" && segments[1] == "plans")
        {
            var planId = segments[2];
            if (method == "GET" && segments.Length == 3)
            {
                var plan = FindPlan(planId) ?? throw new InvalidOperationException("流程不存在。");
                await WriteJsonAsync(stream, 200, plan, cancellationToken);
                return;
            }

            if (method == "PUT" && segments.Length == 3)
            {
                await WriteJsonAsync(stream, 200, SavePlan(planId, ReadJson<AutomationPlan>(body)), cancellationToken);
                return;
            }

            if (method == "POST" && segments.Length == 4 && segments[3] == "screenshot")
            {
                await WriteJsonAsync(stream, 200, SaveScreenshot(planId, ReadJson<UploadScreenshotRequest>(body)), cancellationToken);
                return;
            }

            if (method == "POST" && segments.Length == 4 && segments[3] == "capture-screenshot")
            {
                await WriteJsonAsync(stream, 200, await CaptureScreenshotAsync(planId, cancellationToken), cancellationToken);
                return;
            }

            if (method == "GET" && segments.Length == 4 && segments[3] == "screenshot")
            {
                await WriteScreenshotAsync(stream, planId, cancellationToken);
                return;
            }

            if (method == "POST" && segments.Length == 4 && segments[3] == "test-step")
            {
                await WriteJsonAsync(stream, 200, await TestStepAsync(planId, ReadJson<AutomationStep>(body), cancellationToken), cancellationToken);
                return;
            }

            if (method == "POST" && segments.Length == 4 && segments[3] == "run")
            {
                var plan = FindPlan(planId) ?? throw new InvalidOperationException("流程不存在。");
                var result = FlowExecutionCoordinator.Instance.Start(plan);
                await WriteJsonAsync(stream, result.Started ? 200 : 409, new
                {
                    started = result.Started,
                    message = result.Message
                }, cancellationToken);
                return;
            }

            if (method == "GET" && segments.Length == 4 && segments[3] == "exchange")
            {
                var plan = FindPlan(planId) ?? throw new InvalidOperationException("流程不存在。");
                await WriteTextAsync(stream, 200, FlowPlanFileService.SerializePlanForExchange(plan), "text/plain; charset=utf-8", cancellationToken);
                return;
            }
        }

        await WriteJsonAsync(stream, 404, new ErrorResponse("接口不存在。"), cancellationToken);
    }

    private static IReadOnlyList<EnumOption> CreateEnumOptions<TEnum>(Func<TEnum, string> displayName)
        where TEnum : struct, Enum
    {
        return Enum.GetValues<TEnum>()
            .Select(value => new EnumOption(Convert.ToInt32(value), value.ToString(), displayName(value)))
            .ToList();
    }

    private PlanListResponse GetPlanList()
    {
        lock (_gate)
        {
            var state = PlanStore.Load();
            return new PlanListResponse(
                state.CurrentPlanId,
                state.Plans.Select(plan => new PlanSummary(
                    plan.Id,
                    plan.Name,
                    plan.Description,
                    plan.Steps.Count,
                    plan.IsEnabled,
                    !string.IsNullOrWhiteSpace(plan.ScreenshotImagePath) && File.Exists(plan.ScreenshotImagePath))).ToList());
        }
    }

    private static object GetAccessibilityTree()
    {
        var service = FlowBotAccessibilityService.Current
            ?? throw new InvalidOperationException("请先在系统无障碍设置中启用 FlowBot Automation 服务。");
        return new
        {
            capturedAt = DateTimeOffset.Now,
            root = service.GetNodeTree()
        };
    }

    private static object GetExecutionLogs()
    {
        var logs = ExecutionLogStore.Load();
        return new
        {
            maxEntries = ExecutionLogStore.MaxEntries,
            logs = logs.Select((log, logIndex) => new
            {
                log.CreatedAt,
                log.PlanName,
                log.Succeeded,
                log.Summary,
                details = log.Details.Select((detail, detailIndex) => new
                {
                    detail.Text,
                    hasImage = !string.IsNullOrWhiteSpace(detail.ImagePath) && File.Exists(detail.ImagePath),
                    imageUrl = !string.IsNullOrWhiteSpace(detail.ImagePath) && File.Exists(detail.ImagePath)
                        ? $"/api/logs/{logIndex}/details/{detailIndex}/image"
                        : string.Empty
                }).ToList()
            }).ToList()
        };
    }

    private static async Task WriteExecutionLogImageAsync(Stream stream, int logIndex, int detailIndex, CancellationToken cancellationToken)
    {
        var logs = ExecutionLogStore.Load();
        if (logIndex < 0 || logIndex >= logs.Count)
        {
            await WriteJsonAsync(stream, 404, new ErrorResponse("日志不存在。"), cancellationToken);
            return;
        }

        var details = logs[logIndex].Details;
        if (detailIndex < 0 || detailIndex >= details.Count)
        {
            await WriteJsonAsync(stream, 404, new ErrorResponse("日志明细不存在。"), cancellationToken);
            return;
        }

        var imagePath = details[detailIndex].ImagePath;
        if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
        {
            await WriteJsonAsync(stream, 404, new ErrorResponse("日志截图不存在。"), cancellationToken);
            return;
        }

        var bytes = await File.ReadAllBytesAsync(imagePath, cancellationToken);
        var contentType = Path.GetExtension(imagePath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => "image/png"
        };
        await WriteBytesAsync(stream, 200, bytes, contentType, cancellationToken);
    }

    private AutomationPlan? FindPlan(string planId)
    {
        lock (_gate)
        {
            return PlanStore.Load().Plans.FirstOrDefault(plan => string.Equals(plan.Id, planId, StringComparison.Ordinal));
        }
    }

    private AutomationPlan CreatePlan(CreatePlanRequest request)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new InvalidOperationException("流程名称不能为空。");
        }

        lock (_gate)
        {
            var state = PlanStore.Load();
            name = FlowPlanFileService.CreateUniquePlanName(state.Plans, name);
            var plan = new AutomationPlan
            {
                Id = PlanIdentityService.CreateUniquePlanId(state.Plans),
                Name = name,
                Description = request.Description?.Trim() ?? string.Empty
            };
            state.Plans.Add(plan);
            PlanStore.Save(state.Plans, state.CurrentPlanId ?? plan.Id);
            RefreshNotification();
            return plan;
        }
    }

    private AutomationPlan SavePlan(string originalPlanId, AutomationPlan incoming)
    {
        incoming.Name = incoming.Name.Trim();
        if (string.IsNullOrWhiteSpace(incoming.Name))
        {
            throw new InvalidOperationException("流程名称不能为空。");
        }

        lock (_gate)
        {
            var state = PlanStore.Load();
            var index = state.Plans.FindIndex(plan => string.Equals(plan.Id, originalPlanId, StringComparison.Ordinal));
            if (index < 0)
            {
                throw new InvalidOperationException("流程不存在。");
            }

            if (state.Plans.Select((plan, planIndex) => new { plan, planIndex })
                .Any(item => item.planIndex != index && string.Equals(item.plan.Name, incoming.Name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("流程名称已存在。");
            }

            if (string.IsNullOrWhiteSpace(incoming.ScreenshotImagePath))
            {
                incoming.ScreenshotImagePath = state.Plans[index].ScreenshotImagePath;
            }

            incoming.IsEnabled = state.Plans[index].IsEnabled;
            incoming.Id = state.Plans[index].Id;

            var currentPlanId = string.Equals(state.CurrentPlanId, originalPlanId, StringComparison.Ordinal) ? incoming.Id : state.CurrentPlanId;
            state.Plans[index] = incoming;
            PlanStore.Save(state.Plans, currentPlanId);
            RefreshNotification();
            return incoming;
        }
    }

    private object SaveScreenshot(string planId, UploadScreenshotRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ContentBase64))
        {
            throw new InvalidOperationException("截图内容不能为空。");
        }

        var bytes = Convert.FromBase64String(request.ContentBase64);
        var extension = Path.GetExtension(request.FileName);
        if (string.IsNullOrWhiteSpace(extension) || extension.Length > 8)
        {
            extension = ".png";
        }

        var targetPath = Path.Combine(FileSystem.AppDataDirectory, $"flow-screenshot-{Guid.NewGuid():N}{extension}");
        File.WriteAllBytes(targetPath, bytes);

        lock (_gate)
        {
            var state = PlanStore.Load();
            var plan = state.Plans.FirstOrDefault(item => string.Equals(item.Id, planId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException("流程不存在。");
            DeleteScreenshotFile(plan.ScreenshotImagePath);
            plan.ScreenshotImagePath = targetPath;
            PlanStore.Save(state.Plans, state.CurrentPlanId);
            RefreshNotification();
            return new { plan.Id, plan.Name, hasScreenshot = true };
        }
    }

    private async Task<object> CaptureScreenshotAsync(string planId, CancellationToken cancellationToken)
    {
        var service = FlowBotAccessibilityService.Current
            ?? throw new InvalidOperationException("请先在系统无障碍设置中启用 FlowBot Automation 服务。启用后可捕获手机当前屏幕作为流程截图。");

        var targetPath = Path.Combine(FileSystem.AppDataDirectory, $"flow-screenshot-{Guid.NewGuid():N}.png");
        using (var bitmap = await service.TakeScreenshotBitmapAsync(cancellationToken))
        await using (var output = File.Create(targetPath))
        {
            if (!bitmap.Compress(Android.Graphics.Bitmap.CompressFormat.Png!, 100, output))
            {
                throw new InvalidOperationException("无法保存当前屏幕截图。");
            }
        }

        lock (_gate)
        {
            var state = PlanStore.Load();
            var plan = state.Plans.FirstOrDefault(item => string.Equals(item.Id, planId, StringComparison.Ordinal))
                ?? throw new InvalidOperationException("流程不存在。");
            DeleteScreenshotFile(plan.ScreenshotImagePath);
            plan.ScreenshotImagePath = targetPath;
            PlanStore.Save(state.Plans, state.CurrentPlanId);
            RefreshNotification();
            return new { plan.Id, plan.Name, hasScreenshot = true };
        }
    }

    private async Task WriteScreenshotAsync(Stream stream, string planId, CancellationToken cancellationToken)
    {
        var plan = FindPlan(planId) ?? throw new InvalidOperationException("流程不存在。");
        if (string.IsNullOrWhiteSpace(plan.ScreenshotImagePath) || !File.Exists(plan.ScreenshotImagePath))
        {
            await WriteJsonAsync(stream, 404, new ErrorResponse("流程还没有上传测试截图。"), cancellationToken);
            return;
        }

        var bytes = await File.ReadAllBytesAsync(plan.ScreenshotImagePath, cancellationToken);
        var contentType = Path.GetExtension(plan.ScreenshotImagePath).ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => "image/png"
        };
        await WriteBytesAsync(stream, 200, bytes, contentType, cancellationToken);
    }

    private async Task<object> TestStepAsync(string planId, AutomationStep step, CancellationToken cancellationToken)
    {
        var plan = FindPlan(planId) ?? throw new InvalidOperationException("流程不存在。");
        var hasScreenshot = !string.IsNullOrWhiteSpace(plan.ScreenshotImagePath)
            && File.Exists(plan.ScreenshotImagePath);
        if (step.Kind is AutomationStepKind.TextCondition or AutomationStepKind.RepeatUntilText
            && step.RecognitionMode == TextRecognitionMode.PpOcrV6Small
            && hasScreenshot)
        {
            var stopwatch = Stopwatch.StartNew();
            var actualText = _runtime.RecognizeTextInImageRegion(plan.ScreenshotImagePath, step.Region, step.RecognitionMode);
            stopwatch.Stop();
            var matched = IsTextMatch(actualText, step.ExpectedText, step.MatchMode);
            return new
            {
                succeeded = matched,
                messages = new[]
                {
                    $"手机端截图 OCR：识别结果“{actualText}”。",
                    $"匹配规则={AutomationDisplayNames.ToDisplayName(step.MatchMode)}“{step.ExpectedText}”，结果={(matched ? "命中" : "未命中")}，耗时={stopwatch.Elapsed.TotalMilliseconds:0.##} ms。",
                    string.IsNullOrWhiteSpace(_runtime.LastTextRecognitionBackend) ? string.Empty : $"执行后端={_runtime.LastTextRecognitionBackend}。"
                }.Where(message => !string.IsNullOrWhiteSpace(message)).ToList()
            };
        }

        if (step.Kind == AutomationStepKind.FindAndTap
            && step.RecognitionMode == TextRecognitionMode.PpOcrV6Small
            && hasScreenshot)
        {
            var stopwatch = Stopwatch.StartNew();
            var preview = _runtime.PreviewFindAndTapInImage(plan.ScreenshotImagePath!, step.Region, step.FindText);
            stopwatch.Stop();
            return new
            {
                succeeded = preview.Matched,
                messages = new[]
                {
                    preview.Matched
                        ? $"流程截图 OCR：命中“{preview.MatchedText}”，点击 ({preview.TapX},{preview.TapY})。"
                        : $"流程截图 OCR：未命中“{step.FindText}”。",
                    $"候选文本={preview.CandidateSummary}。",
                    $"耗时={stopwatch.Elapsed.TotalMilliseconds:0.##} ms。",
                    string.IsNullOrWhiteSpace(_runtime.LastTextRecognitionBackend) ? string.Empty : $"执行后端={_runtime.LastTextRecognitionBackend}。"
                }.Where(message => !string.IsNullOrWhiteSpace(message)).ToList()
            };
        }

        if (step.Kind == AutomationStepKind.OcrBranchSwitch
            && step.RecognitionMode == TextRecognitionMode.PpOcrV6Small
            && hasScreenshot)
        {
            var stopwatch = Stopwatch.StartNew();
            var candidates = _runtime.PreviewOcrCandidatesInImage(plan.ScreenshotImagePath!, step.Region, step.UseOcrDetection);
            var selection = OcrBranchSwitchEvaluator.Evaluate(step, candidates);
            stopwatch.Stop();
            return new
            {
                succeeded = selection.Matched,
                messages = new[]
                {
                    selection.Matched
                        ? $"流程截图 OCR：命中分支“{selection.MatchedBranch!.Name}”，文本“{selection.MatchedCandidate!.Text}”，坐标 ({selection.MatchedCandidate.CenterX},{selection.MatchedCandidate.CenterY})。"
                        : "流程截图 OCR：未命中任何分支，转默认分支。",
                    $"候选文本={selection.CandidateSummary}。",
                    $"重叠阈值={selection.OverlapThresholdPercent}%。",
                    $"耗时={stopwatch.Elapsed.TotalMilliseconds:0.##} ms。",
                    string.IsNullOrWhiteSpace(_runtime.LastTextRecognitionBackend) ? string.Empty : $"执行后端={_runtime.LastTextRecognitionBackend}。"
                }.Where(message => !string.IsNullOrWhiteSpace(message)).ToList()
            };
        }

        var result = await _runner.TestStepAsync(step, _runtime, cancellationToken);
        return new { succeeded = result.Succeeded, messages = result.Messages };
    }

    private static bool IsTextMatch(string actualText, string expectedText, TextMatchMode mode)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        return mode switch
        {
            TextMatchMode.Equals => string.Equals(actualText, expectedText, comparison),
            TextMatchMode.StartsWith => actualText.StartsWith(expectedText, comparison),
            TextMatchMode.EndsWith => actualText.EndsWith(expectedText, comparison),
            _ => actualText.Contains(expectedText, comparison)
        };
    }

    private static T ReadJson<T>(string body)
    {
        var value = JsonSerializer.Deserialize<T>(body, JsonOptions);
        return value ?? throw new InvalidOperationException("请求内容解析失败。");
    }

    private static ErrorResponse CreateErrorResponse(Exception ex)
    {
        return ex is FlowDslDiagnosticException diagnostic
            ? new ErrorResponse(diagnostic.Message, diagnostic.Line, diagnostic.Column)
            : new ErrorResponse(ex.Message);
    }

    private static async Task WriteJsonAsync(Stream stream, int statusCode, object body, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(body, JsonOptions);
        await WriteTextAsync(stream, statusCode, json, "application/json; charset=utf-8", cancellationToken);
    }

    private static Task WriteTextAsync(Stream stream, int statusCode, string text, string contentType, CancellationToken cancellationToken)
    {
        return WriteBytesAsync(stream, statusCode, Encoding.UTF8.GetBytes(text), contentType, cancellationToken);
    }

    private static Task WriteEmptyAsync(Stream stream, int statusCode, CancellationToken cancellationToken)
    {
        return WriteBytesAsync(stream, statusCode, [], "text/plain; charset=utf-8", cancellationToken);
    }

    private static async Task WriteBytesAsync(Stream stream, int statusCode, byte[] bytes, string contentType, CancellationToken cancellationToken)
    {
        var header = "HTTP/1.1 " + statusCode + " " + GetReasonPhrase(statusCode) + "\r\n"
            + "Content-Type: " + contentType + "\r\n"
            + "Content-Length: " + bytes.Length + "\r\n"
            + "Cache-Control: no-store, no-cache, must-revalidate\r\n"
            + "Pragma: no-cache\r\n"
            + "Access-Control-Allow-Origin: *\r\n"
            + "Access-Control-Allow-Methods: GET,POST,PUT,OPTIONS\r\n"
            + "Access-Control-Allow-Headers: Content-Type\r\n"
            + "Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header), cancellationToken);
        if (bytes.Length > 0)
        {
            await stream.WriteAsync(bytes, cancellationToken);
        }
    }

    private static string GetReasonPhrase(int statusCode) => statusCode switch
    {
        200 => "OK",
        204 => "No Content",
        400 => "Bad Request",
        404 => "Not Found",
        500 => "Internal Server Error",
        _ => "OK"
    };

    private static void DeleteScreenshotFile(string? imagePath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(imagePath) && File.Exists(imagePath))
            {
                File.Delete(imagePath);
            }
        }
        catch
        {
        }
    }

    private static void RefreshNotification()
    {
        try
        {
            FlowBotForegroundService.Start(Android.App.Application.Context, FlowBotForegroundService.ActionRefreshNotification);
        }
        catch
        {
        }
    }

    private static async Task<string> ReadEditorHtmlAsync()
    {
        return await ReadPackagedTextAsync("remote-editor/index.html");
    }

    private static bool TryResolvePackagedEditorAsset(string requestPath, out string assetPath)
    {
        assetPath = string.Empty;
        if (string.IsNullOrWhiteSpace(requestPath))
        {
            return false;
        }

        var path = requestPath.Split('?', 2)[0];
        if (!path.StartsWith("/", StringComparison.Ordinal) || path is "/" or "/index.html")
        {
            return false;
        }

        if (path == "/api" || path.StartsWith("/api/", StringComparison.Ordinal))
        {
            return false;
        }

        var trimmed = path.TrimStart('/');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return false;
        }

        var segments = trimmed.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (segments.Length == 0 || segments.Any(segment => segment == "." || segment == ".."))
        {
            return false;
        }

        assetPath = $"remote-editor/{string.Join("/", segments)}";
        return true;
    }

    private static async Task WritePackagedAssetAsync(Stream stream, string assetPath, CancellationToken cancellationToken)
    {
        try
        {
            var bytes = await ReadPackagedBytesAsync(assetPath);
            await WriteBytesAsync(stream, 200, bytes, GuessContentType(assetPath), cancellationToken);
        }
        catch (FileNotFoundException)
        {
            await WriteJsonAsync(stream, 404, new ErrorResponse("静态资源不存在。"), cancellationToken);
        }
    }

    private static string GuessContentType(string assetPath)
    {
        return Path.GetExtension(assetPath).ToLower(CultureInfo.InvariantCulture) switch
        {
            ".css" => "text/css; charset=utf-8",
            ".htm" or ".html" => "text/html; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".json" => "application/json; charset=utf-8",
            ".svg" => "image/svg+xml",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }

    private static async Task<string> ReadPackagedTextAsync(string fileName)
    {
        await using var stream = await OpenPackagedFileAsync(fileName);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static async Task<byte[]> ReadPackagedBytesAsync(string fileName)
    {
        await using var stream = await OpenPackagedFileAsync(fileName);
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory);
        return memory.ToArray();
    }

    private static async Task<Stream> OpenPackagedFileAsync(string fileName)
    {
        try
        {
            return await FileSystem.OpenAppPackageFileAsync(fileName);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            throw new FileNotFoundException($"打包资源不存在: {fileName}", fileName, ex);
        }
    }

    public void Dispose()
    {
        Stop();
        _stopSource?.Dispose();
    }

    private sealed record ErrorResponse(string Message, int? Line = null, int? Column = null);

    private sealed record EasySubsetResponse(bool IsSupported, IReadOnlyList<string> Reasons);

    private sealed record ParseExchangeResponse(AutomationPlan Plan, string FormattedSource, EasySubsetResponse EasySubset);

    private sealed record HttpRequest(string Method, string Target, string Body);

    private sealed record EnumOption(int Value, string Name, string Display);

    private sealed record PlanSummary(string Id, string Name, string Description, int StepCount, bool IsEnabled, bool HasScreenshot);

    private sealed record PlanListResponse(string? CurrentPlanId, IReadOnlyList<PlanSummary> Plans);

    private sealed record CreatePlanRequest(string? Name, string? Description);

    private sealed record UploadScreenshotRequest(string? FileName, string? ContentBase64);
}