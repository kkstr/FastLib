using FastenerStudio.Core.Batch;
using FastenerStudio.Core.Pdm;

namespace FastenerStudio.App;

/// <summary>Holds the one batch that can run at a time. It runs on the server, so closing or reloading
/// the page doesn't stop it.</summary>
public sealed class BatchService : IHostedLifecycleService
{
    private readonly Lock _lock = new();
    private BatchJob? _job;
    private Task _running = Task.CompletedTask;
    private bool _stopping;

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
            if (_stopping || _job?.Progress.State == BatchState.Running)
            {
                return false;
            }

            _job = job;
            _running = Task.Run(async () =>
            {
                await job.RunAsync(work => cad.Invoke(work, LimitFor(job)));
                await cad.RefreshLibraries(); // once, for the whole library
            });
        }

        return true;
    }

    /// <summary>With a vault, checking in is part of each call and has a limit of its own.</summary>
    internal static TimeSpan LimitFor(BatchJob job) => job.UsesVault ? CadWorker.Timeout + PdmLiteVault.Timeout : CadWorker.Timeout;

    public void Cancel()
    {
        lock (_lock)
        {
            _job?.Cancel();
        }
    }

    /// <summary>The program is asked to stop: no more parts after this one.</summary>
    public Task StoppingAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            _stopping = true;
            _job?.Cancel();
        }

        return Task.CompletedTask;
    }

    /// <summary>Waits for the part being made, so that it isn't left half saved or checked out.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _running.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // It takes too long: the CAD system may be showing a message
        }
    }

    public Task StartingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
