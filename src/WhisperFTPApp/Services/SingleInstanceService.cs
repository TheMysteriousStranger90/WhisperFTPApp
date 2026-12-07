using System.Runtime.InteropServices;

namespace WhisperFTPApp.Services;

public sealed partial class SingleInstanceService : IDisposable
{
    private const string MutexName = "Global\\AzioWhisperFTP_SingleInstance_Mutex";
    private Mutex? _mutex;
    private bool _hasHandle;

    public bool TryAcquire()
    {
        _mutex = new Mutex(false, MutexName, out _);

        try
        {
            _hasHandle = _mutex.WaitOne(0, false);
        }
        catch (AbandonedMutexException)
        {
            _hasHandle = true;
        }

        return _hasHandle;
    }

    public static void BringExistingInstanceToFront()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return;

        var handle = NativeMethods.FindWindow(null, "AzioWhisper FTP");
        if (handle != IntPtr.Zero)
        {
            NativeMethods.SetForegroundWindow(handle);
            if (NativeMethods.IsIconic(handle))
            {
                NativeMethods.ShowWindow(handle, NativeMethods.SW_RESTORE);
            }
        }
    }

    public void Dispose()
    {
        if (_mutex == null) return;

        if (_hasHandle)
        {
            _mutex.ReleaseMutex();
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
