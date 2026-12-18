using FastenerStudio.Core.Batch;

namespace FastenerStudio.App;

/// <summary>Holds the one batch that can run at a time. It runs on the server, so closing or reloading
/// the page doesn't stop it.</summary>
public sealed class BatchService
{
    private readonly Lock _lock = new();
    private BatchJob? _job;

    /// <summary>The running or last batch, or null if there hasn't been one.</summary>
    public BatchProgress? Progress
    {
        get
        {
            lock (_lock)
            {
                return _job?.Progress;
            }
        }
    }

    /// <returns>False when a batch is already running.</returns>
    public bool TryStart(BatchJob job, CadWorker cad)
    {
        lock (_lock)
        {
            if (_job?.Progress.State == BatchState.Running)
            {
                return false;
            }

            _job = job;
        }

        _ = Task.Run(async () =>
        {
            await job.RunAsync(work => cad.Invoke(work));
            await cad.RefreshLibraries(); // once, for the whole library
        });
        return true;
    }

    public void Cancel()
    {
        lock (_lock)
        {
            _job?.Cancel();
        }
    }
}
