using FastenerStudio.Core.Batch;

namespace FastenerStudio.App;

/// <summary>Holds the one batch that can run at a time. It runs on the server, so closing or reloading
/// the page doesn't stop it.</summary>
public sealed class BatchService(CadWorker cad)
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
    public bool TryStart(BatchJob job)
    {
        lock (_lock)
        {
            if (_job?.Progress.State == BatchState.Running)
            {
                return false;
            }

            _job = job;
        }

        _ = Task.Run(() => job.RunAsync(work => cad.Invoke(work)));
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
