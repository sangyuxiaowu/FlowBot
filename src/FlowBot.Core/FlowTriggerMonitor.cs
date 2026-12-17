namespace FlowBot.Core;

public static class FlowTriggerMonitor
{
    public static async Task RunAsync(
        bool repeat,
        int intervalMilliseconds,
        Func<CancellationToken, Task<bool>> checkAsync,
        Func<CancellationToken, Task> executeAsync,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(intervalMilliseconds);
        var wasMatched = false;
        Task? execution = null;
        using var linkedSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = linkedSource.Token;

        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (execution is { IsCompleted: true })
                {
                    await execution;
                    execution = null;
                }

                var wasExecuting = execution is not null;
                var matched = await checkAsync(token);
                if (execution is { IsCompleted: true })
                {
                    await execution;
                    execution = null;
                }

                if (matched && !wasMatched && !wasExecuting && execution is null)
                {
                    execution = Task.Run(() => executeAsync(token), token);
                    if (!repeat)
                    {
                        await execution;
                        return;
                    }
                }

                wasMatched = matched;
                await Task.Delay(intervalMilliseconds, token);
            }
        }
        finally
        {
            linkedSource.Cancel();
            if (execution is not null)
            {
                try
                {
                    await execution;
                }
                catch (OperationCanceledException) when (linkedSource.IsCancellationRequested)
                {
                }
            }
        }
    }
}
