using System.Collections.Concurrent;
using FastenerStudio.Core.Cad;

namespace FastenerStudio.App;

/// <summary>
/// Runs every CAD call on one dedicated STA thread, one at a time. COM servers like SOLIDWORKS
/// expect a single apartment, and builds must not overlap.
/// </summary>
public sealed class CadWorker : IDisposable
{
    /// <summary>Longest wait for one call, queue included. Starting SOLIDWORKS alone may take 3 minutes.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private readonly ICadAdapter _adapter;
    private int _pending;
    private CadConnectionInfo? _lastStatus;

    public CadWorker(ICadAdapter adapter)
    {
        _adapter = adapter;
        _thread = new Thread(Run) { IsBackground = true, Name = "CAD" };
        if (OperatingSystem.IsWindows()) // elsewhere only in tests
        {
            _thread.SetApartmentState(ApartmentState.STA);
        }

        _thread.Start();
    }

    /// <summary>Minimal API parameters of this type are the CAD system the request names.</summary>
    public static ValueTask<CadWorker?> BindAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult<CadWorker?>(context.RequestServices.GetRequiredService<CadRouter>().For(context));
    }

    // These are fixed facts about the adapter, safe to read from any thread.
    public string AdapterName => _adapter.Name;

    public string Id => _adapter.Id;

    public string PartExtension => _adapter.PartExtension;

    public bool SupportsProfiles => _adapter.SupportsProfiles;

    public bool SupportsModelledThreads => _adapter.SupportsModelledThreads;

    public bool SupportsAssemblyScan => _adapter.SupportsAssemblyScan;

    public bool SupportsBearingInternals => _adapter.SupportsBearingInternals;

    public bool SupportsGearTeeth => _adapter.SupportsGearTeeth;

    public bool SupportsMacros => _adapter.SupportsMacros;

    /// <summary>Tells the CAD system its libraries have new files. Best effort.</summary>
    public async Task RefreshLibraries()
    {
        try
        {
            await Invoke(a =>
            {
                a.RefreshLibraries();
                return 0;
            });
        }
        catch (CadException)
        {
            // nothing to refresh
        }
    }

    public IReadOnlyList<Core.Macros.NativeMacro> NativeMacros => _adapter.NativeMacros;

    public byte[]? Logo() => _adapter.Logo();

    /// <summary>A call is running or waiting.</summary>
    public bool IsBusy => Volatile.Read(ref _pending) > 0;

    /// <summary>
    /// The CAD system's status. While another call runs this answers with the last status instead of waiting
    /// behind it: the page asks every few seconds, and queued questions would use up the browser's connections.
    /// </summary>
    public async Task<CadConnectionInfo> Status()
    {
        if (IsBusy && Volatile.Read(ref _lastStatus) is { } known)
        {
            return known;
        }

        var status = await Invoke(a => a.GetStatus()).ConfigureAwait(false);
        Volatile.Write(ref _lastStatus, status);
        return status;
    }

    /// <exception cref="CadException">The call failed, or got no answer within <see cref="Timeout"/> (for example
    /// while the CAD system shows a message). A call that timed out keeps the CAD thread until it returns.</exception>
    public Task<T> Invoke<T>(Func<ICadAdapter, T> call) => Invoke(call, Timeout);

    /// <summary>With another limit than <see cref="Timeout"/>, for a call that does more than talk to the CAD system.</summary>
    public async Task<T> Invoke<T>(Func<ICadAdapter, T> call, TimeSpan timeout)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Increment(ref _pending);
        _queue.Add(() =>
        {
            try
            {
                done.SetResult(call(_adapter));
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
            finally
            {
                Interlocked.Decrement(ref _pending);
            }
        });

        try
        {
            return await done.Task.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch (TimeoutException ex)
        {
            throw new CadException("wait", $"{_adapter.Name} has not answered for {timeout.TotalMinutes:0} minutes. " +
                "It may be showing a message: check it.", ex);
        }
    }

    private void Run()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            work();
        }
    }

    public void Dispose()
    {
        _queue.CompleteAdding();
        if (_thread.Join(TimeSpan.FromSeconds(5)))
        {
            _queue.Dispose(); // not under a call that still runs
        }
    }
}
