using FastenerStudio.Core.Cad;
using FastenerStudio.Core.Pdm;

namespace FastenerStudio.Core.Batch;

public enum BatchState
{
    Running,
    Finished,
    Cancelled,

    /// <summary>Gave up: the CAD system went away, or part after part failed.</summary>
    Stopped,
}

public sealed record BatchCounts(int Created, int Replaced, int Skipped, int ReadOnly, int Invalid, int Failed, int InUse);

public sealed record BatchWarning(string Message, int Parts);

/// <param name="Current">The part being worked on, or "".</param>
/// <param name="Problems">Parts that were not created, with the reason (skipped existing files aren't listed).</param>
/// <param name="StopReason">Why it stopped early, or "".</param>
public sealed record BatchProgress(
    BatchState State,
    string Folder,
    int Total,
    int Done,
    string Current,
    BatchCounts Counts,
    IReadOnlyList<BatchItemResult> Problems,
    IReadOnlyList<BatchWarning> Warnings,
    string StopReason);

/// <summary>
/// Runs a batch one part at a time, so it can report progress and be cancelled between parts.
/// </summary>
public sealed class BatchJob
{
    /// <summary>This many failures in a row means something is wrong with every part (e.g. no template).</summary>
    public const int MaxConsecutiveFailures = 5;

    private readonly Lock _lock = new();
    private readonly IReadOnlyList<BatchItem> _items;
    private readonly bool _replaceExisting;
    private readonly PdmSession? _pdm;
    private readonly Dictionary<BatchOutcome, int> _counts = [];
    private readonly List<BatchItemResult> _problems = [];
    private readonly Dictionary<string, int> _warnings = [];
    private BatchState _state = BatchState.Running;
    private int _done;
    private string _current = "";
    private string _stopReason = "";
    private volatile bool _cancel;

    /// <param name="pdm">PDM mode: saved files are checked in to the vault (see <see cref="BatchRunner.Process"/>).</param>
    public BatchJob(IReadOnlyList<BatchItem> items, string folder, bool replaceExisting, PdmSession? pdm = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(folder);
        _items = items;
        Folder = folder;
        _replaceExisting = replaceExisting;
        _pdm = pdm;
    }

    public string Folder { get; }

    /// <summary>Its parts are checked in to a vault, which takes time too.</summary>
    public bool UsesVault => _pdm is not null;

    public BatchProgress Progress
    {
        get
        {
            lock (_lock)
            {
                int Count(BatchOutcome o) => _counts.GetValueOrDefault(o);
                return new BatchProgress(_state, Folder, _items.Count, _done, _current,
                    new BatchCounts(Count(BatchOutcome.Created), Count(BatchOutcome.Replaced), Count(BatchOutcome.SkippedExists),
                        Count(BatchOutcome.ReadOnly), Count(BatchOutcome.Invalid), Count(BatchOutcome.Failed),
                        Count(BatchOutcome.InUse)),
                    [.. _problems],
                    [.. _warnings.Select(w => new BatchWarning(w.Key, w.Value))],
                    _stopReason);
            }
        }
    }

    /// <summary>Stops after the part being built.</summary>
    public void Cancel() => _cancel = true;

    /// <param name="onCad">Runs work on the CAD thread.</param>
    public async Task RunAsync(Func<Func<ICadAdapter, BatchItemResult>, Task<BatchItemResult>> onCad)
    {
        ArgumentNullException.ThrowIfNull(onCad);
        var failuresInARow = 0;
        foreach (var item in _items)
        {
            if (_cancel)
            {
                Finish(BatchState.Cancelled, "");
                return;
            }

            lock (_lock)
            {
                _current = item.Label;
            }

            BatchItemResult result;
            try
            {
                result = await onCad(cad => BatchRunner.Process(cad, item, Folder, _replaceExisting, _pdm)).ConfigureAwait(false);
            }
            catch (CadException ex) when (ex.InnerException is TimeoutException)
            {
                // The CAD system is stuck (a message on screen?): every later part would wait behind it.
                result = new BatchItemResult(item.Label, BatchOutcome.Failed, ex.Message, ConnectionLost: true);
            }
            catch (Exception ex)
            {
                // Anything unexpected: record it rather than leaving the job "running" for ever.
                result = new BatchItemResult(item.Label, BatchOutcome.Failed, ex.Message);
            }

            Record(result);
            // Skipped and invalid parts never reach the CAD system, so they don't break or extend a run.
            failuresInARow = result.Outcome switch
            {
                BatchOutcome.Failed => failuresInARow + 1,
                BatchOutcome.Created or BatchOutcome.Replaced => 0,
                _ => failuresInARow,
            };

            if (result.ConnectionLost)
            {
                Finish(BatchState.Stopped, "The CAD system was closed or stopped responding.");
                return;
            }

            if (failuresInARow >= MaxConsecutiveFailures)
            {
                Finish(BatchState.Stopped, $"{MaxConsecutiveFailures} parts in a row failed.");
                return;
            }
        }

        Finish(BatchState.Finished, "");
    }

    private void Record(BatchItemResult result)
    {
        lock (_lock)
        {
            _done++;
            _counts[result.Outcome] = _counts.GetValueOrDefault(result.Outcome) + 1;
            if (result.Outcome is BatchOutcome.ReadOnly or BatchOutcome.Invalid or BatchOutcome.Failed or BatchOutcome.InUse)
            {
                _problems.Add(result);
            }

            foreach (var warning in result.Warnings ?? [])
            {
                _warnings[warning] = _warnings.GetValueOrDefault(warning) + 1;
            }
        }
    }

    private void Finish(BatchState state, string reason)
    {
        lock (_lock)
        {
            _state = state;
            _current = "";
            _stopReason = reason;
        }
    }
}
