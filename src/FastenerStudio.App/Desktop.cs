using System.Diagnostics;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows.Forms;

namespace FastenerStudio.App;

// A released build has no window of its own. These stand in for one: an icon by the clock to open the page or
// stop the program, and a second start that opens the running one's page.

internal static class Browser
{
    /// <summary>The name the page is shown under. Browsers send any *.localhost name to this computer (RFC 6761), so
    /// it needs no hosts-file entry or administrator, and the address bar reads fastlib.localhost:5137.</summary>
    public const string Name = "fastlib.localhost";

    /// <summary>The page's address as the browser is given it, from the one Kestrel listens on.</summary>
    public static string Friendly(string listening) => listening.Replace("//127.0.0.1:", $"//{Name}:", StringComparison.Ordinal);

    public static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
}

/// <summary>Whether Windows starts the program when its user signs in: a value in the per-user Run key, with
/// <c>--background</c> so it comes up in the tray without opening the page. The setup writes the same value.</summary>
internal static class StartWithWindows
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "FastLib";

    public static bool IsOn
    {
        get
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Key);
            return key?.GetValue(ValueName) is string;
        }
    }

    /// <summary>Starting with Windows is the default: the first time a copy runs it is switched on, and that is
    /// remembered, so turning it off later (tray menu) stays off. The setup already does this for an installed copy.</summary>
    public static void EnsureDefault(UserSettingsStore store)
    {
        var settings = store.Load();
        if (settings.StartupDefaulted)
        {
            return;
        }

        if (!IsOn)
        {
            Set(true);
        }

        store.Save(settings with { StartupDefaulted = true });
    }

    public static void Set(bool on)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Key);
        if (on && Environment.ProcessPath is { } exe)
        {
            key.SetValue(ValueName, $"\"{exe}\" --background");
        }
        else
        {
            key.DeleteValue(ValueName, false);
        }
    }
}

internal static class LocalPort
{
    private const int Fixed = 5137;

    /// <summary>The program's own port, or 0 (any free one) when it can't be had.</summary>
    public static int Usual()
    {
        // A listener on every address wouldn't stop this one being opened beside it, so look for any first
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == Fixed))
        {
            return 0;
        }

        try
        {
            // Windows can reserve a port that nothing is listening on
            using var probe = new TcpListener(IPAddress.Loopback, Fixed);
            probe.Start();
            return Fixed;
        }
        catch (SocketException)
        {
            return 0;
        }
    }
}

internal sealed class SingleInstance : IDisposable
{
    private const string Name = @"Local\FastLib.Running";
    private const string AddressName = Name + ".Address";
    private readonly Mutex _mutex;
    private MemoryMappedFile? _address;

    public SingleInstance()
    {
        _mutex = new Mutex(false, Name, out var created);
        IsFirst = created;
    }

    public bool IsFirst { get; }

    /// <summary>Leaves the page's address where a later start can find it, for as long as this one runs.</summary>
    public void Publish(string url)
    {
        _address = MemoryMappedFile.CreateOrOpen(AddressName, 256);
        using var writer = new BinaryWriter(_address.CreateViewStream());
        writer.Write(url);
    }

    /// <summary>The running program's page, waiting a little for one that is still starting. Null if it gives none.</summary>
    public static string? RunningAddress()
    {
        for (var tries = 0; tries < 100; tries++)
        {
            try
            {
                using var map = MemoryMappedFile.OpenExisting(AddressName);
                using var reader = new BinaryReader(map.CreateViewStream());
                if (reader.ReadString() is var url && url.StartsWith($"http://{Browser.Name}:", StringComparison.Ordinal))
                {
                    return url;
                }
            }
            catch (FileNotFoundException)
            {
            }

            Thread.Sleep(100);
        }

        return null;
    }

    public void Dispose()
    {
        _address?.Dispose();
        _mutex.Dispose();
    }
}

internal static class TrayIcon
{
    /// <summary>Shows the icon on a thread of its own until the program stops.</summary>
    public static Thread Start(string url, IHostApplicationLifetime lifetime)
    {
        var thread = new Thread(() => Show(url, lifetime)) { IsBackground = true, Name = "Tray icon" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return thread;
    }

    private static void Show(string url, IHostApplicationLifetime lifetime)
    {
        using var stream = typeof(TrayIcon).Assembly.GetManifestResourceStream("app.ico")!;
        using var picture = new Icon(stream, SystemInformation.SmallIconSize);
        using var menu = new ContextMenuStrip();
        menu.Items.Add("Open FastLib", null, (_, _) => Browser.Open(url));
        var startup = new ToolStripMenuItem("Start with Windows") { Checked = StartWithWindows.IsOn, CheckOnClick = true };
        startup.CheckedChanged += (_, _) => StartWithWindows.Set(startup.Checked);
        menu.Items.Add(startup);
        menu.Items.Add("Exit", null, (_, _) => lifetime.StopApplication());
        using var icon = new NotifyIcon { Icon = picture, Text = "FastLib", ContextMenuStrip = menu, Visible = true };
        icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                Browser.Open(url);
            }
        };

        var session = new SessionEnd(lifetime.StopApplication);
        session.CreateHandle(new CreateParams());
        using var stopping = lifetime.ApplicationStopping.Register(Application.Exit);
        Application.Run();
        session.DestroyHandle();
        icon.Visible = false;
    }

    /// <summary>A window never shown, to hear Windows (shutting down) or a setup (replacing the program) ask it
    /// to close.</summary>
    private sealed class SessionEnd(Action stop) : NativeWindow
    {
        private const int Close = 0x10;
        private const int QueryEndSession = 0x11;
        private const int EndSession = 0x16;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == QueryEndSession)
            {
                m.Result = 1;
            }
            else if (m.Msg == Close || (m.Msg == EndSession && m.WParam != 0))
            {
                stop();
            }
            else
            {
                base.WndProc(ref m);
            }
        }
    }
}
