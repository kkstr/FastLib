using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FastenerStudio.App;

/// <summary>
/// Windows' folder picker and Explorer, in front of the browser. Windows gives the front to the program the user is
/// in, which is the browser, so it has to be taken: only ever just after a click that asked for the window.
/// The page never says which path to start at or open.
/// </summary>
internal static class FolderPicker
{
    private static readonly SemaphoreSlim One = new(1, 1);

    static FolderPicker()
    {
        Application.EnableVisualStyles();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); // or the dialog is blurred on a scaled screen
    }

    public static bool IsOpen => One.CurrentCount == 0;

    /// <summary>The folder chosen; null if cancelled, or if a picker is already open.</summary>
    public static async Task<string?> Choose(string title, string? start)
    {
        if (!await One.WaitAsync(0))
        {
            return null;
        }

        try
        {
            return await OnDialogThread(() => Show(title, start));
        }
        finally
        {
            One.Release();
        }
    }

    /// <summary>Shows a folder that exists in Explorer.</summary>
    public static Task Open(string folder) => OnDialogThread(() =>
    {
        using var owner = Front();
        // The trailing separator: a folder is opened, never a file of the same name run
        Process.Start(new ProcessStartInfo(Path.GetFullPath(folder) + Path.DirectorySeparatorChar) { UseShellExecute = true })?.Dispose();

        // Hold the front until Explorer takes it from us, or it goes back to the browser
        var waited = Stopwatch.StartNew();
        while (GetForegroundWindow() == owner.Handle && waited.ElapsedMilliseconds < 1500)
        {
            Application.DoEvents();
            Thread.Sleep(30);
        }

        return true;
    });

    // Windows' dialogs need a single threaded apartment, which no request thread is
    private static Task<T> OnDialogThread<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        })
        { IsBackground = true, Name = "Folder picker" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private static string? Show(string title, string? start)
    {
        using var owner = Front();
        using var dialog = new FolderBrowserDialog
        {
            Description = title,
            UseDescriptionForTitle = true,
            InitialDirectory = start ?? "",
            ShowNewFolderButton = true,
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    /// <summary>An unseen window above everything else, holding the front for what it opens.</summary>
    private static Form Front()
    {
        var window = new Form
        {
            TopMost = true,
            ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.None,
            Opacity = 0,
            StartPosition = FormStartPosition.CenterScreen,
            Size = new(1, 1),
        };
        window.Show();
        Bring(window.Handle);
        return window;
    }

    /// <summary>Puts a window in front, out of the taskbar if it is there.</summary>
    public static void Bring(nint window)
    {
        if (IsIconic(window))
        {
            ShowWindow(window, Restore);
        }

        // Sharing input with the thread in front for a moment is what lets another come forward
        var ahead = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
        var mine = GetCurrentThreadId();
        var shared = ahead != 0 && ahead != mine && AttachThreadInput(mine, ahead, true);
        SetForegroundWindow(window);
        if (shared)
        {
            AttachThreadInput(mine, ahead, false);
        }
    }

    private const int Restore = 9; // SW_RESTORE

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, IntPtr process);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint from, uint to, [MarshalAs(UnmanagedType.Bool)] bool attach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
