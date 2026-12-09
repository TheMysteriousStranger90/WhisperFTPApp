using System.Runtime.InteropServices;
using System.Security.Principal;
using WhisperFTPApp.Logger;

namespace WhisperFTPApp.Services;

/// <summary>
/// Allows one running instance per Windows user. All instances of a user share the same database and
/// settings in %LOCALAPPDATA%, so a second instance (also from another RDP session) must not start;
/// other users on the same machine are not affected.
/// </summary>
public sealed partial class SingleInstanceService : IDisposable
{
    private const string MainWindowTitle = "AzioWhisper FTP";

    private readonly string _mutexName;
    private Mutex? _mutex;
    private bool _hasHandle;

    public SingleInstanceService()
        : this(GetMutexName(WindowsIdentity.GetCurrent().User?.Value))
    {
    }

    internal SingleInstanceService(string mutexName)
    {
        _mutexName = mutexName;
    }

    /// <summary>
    /// "Global\" so that the user's sessions see each other; the user's SID so that different users
    /// (fast user switching, Remote Desktop) never block each other.
    /// </summary>
    internal static string GetMutexName(string? userSid) =>
        $"Global\\AzioWhisperFTP_SingleInstance_{userSid ?? Environment.UserName}";

    /// <summary>
    /// <see langword="true"/> if this process may run. If the single-instance check itself cannot be done,
    /// starting is allowed: a missing guard is better than an app that never opens.
    /// </summary>
    public bool TryAcquire()
    {
        try
        {
            _mutex = new Mutex(false, _mutexName, out _);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException
                                       or WaitHandleCannotBeOpenedException)
        {
            StaticFileLogger.LogWarning($"Single-instance check unavailable, starting anyway: {ex.Message}");
            return true;
        }

        try
        {
            _hasHandle = _mutex.WaitOne(0, false);
        }
        catch (AbandonedMutexException)
        {
            // The previous instance crashed without releasing it; we own it now.
            _hasHandle = true;
        }

        return _hasHandle;
    }

    public static void BringExistingInstanceToFront()
    {
        var handle = NativeMethods.FindWindow(null, MainWindowTitle);
        if (handle == IntPtr.Zero)
        {
            return;
        }

        // Restore first: a minimized window cannot become the foreground window.
        if (NativeMethods.IsIconic(handle))
        {
            NativeMethods.ShowWindow(handle, NativeMethods.SW_RESTORE);
        }

        NativeMethods.SetForegroundWindow(handle);
    }

    public void Dispose()
    {
        if (_mutex == null) return;

        if (_hasHandle)
        {
            _mutex.ReleaseMutex();
            _hasHandle = false;
        }

        _mutex.Dispose();
        _mutex = null;
    }

    private static partial class NativeMethods
    {
        public const int SW_RESTORE = 9;

        [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
        public static partial IntPtr FindWindow(string? lpClassName, string lpWindowName);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool SetForegroundWindow(IntPtr hWnd);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool IsIconic(IntPtr hWnd);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static partial bool ShowWindow(IntPtr hWnd, int nCmdShow);
    }
}
