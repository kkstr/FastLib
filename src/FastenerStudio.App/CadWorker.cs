using System.Collections.Concurrent;
using FastenerStudio.Core.Cad;

namespace FastenerStudio.App;

/// <summary>
/// Runs every CAD call on one dedicated STA thread, one at a time. COM servers like SOLIDWORKS
/// expect a single apartment, and builds must not overlap.
/// </summary>
public sealed class CadWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private readonly ICadAdapter _adapter;

    public CadWorker(ICadAdapter adapter)
    {
        _adapter = adapter;
        _thread = new Thread(Run) { IsBackground = true, Name = "CAD" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public string AdapterName => _adapter.Name;

    public Task<T> Invoke<T>(Func<ICadAdapter, T> call)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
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
        });
        return done.Task;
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
        _thread.Join(TimeSpan.FromSeconds(5));
        _queue.Dispose();
    }
}
