using LibVLCSharp.Shared;

namespace OkulTorenStudio.Core.Audio;

public static class LibVlcHost
{
    private static readonly object Sync = new();
    private static volatile bool _initialized;

    public static bool IsAvailable { get; private set; }
    public static string UnavailableReason { get; private set; } = string.Empty;
    public static LibVLC? Instance { get; private set; }

    public static bool EnsureInitialized()
    {
        if (_initialized) return IsAvailable;

        lock (Sync)
        {
            if (_initialized) return IsAvailable;

            try
            {
                LibVLCSharp.Shared.Core.Initialize();
                Instance = new LibVLC("--no-video-title-show", "--quiet");
                IsAvailable = true;
                UnavailableReason = string.Empty;
            }
            catch (Exception ex)
            {
                Instance = null;
                IsAvailable = false;
                UnavailableReason = ex.Message;
            }

            _initialized = true;
            return IsAvailable;
        }
    }

    public static void Shutdown()
    {
        lock (Sync)
        {
            try { Instance?.Dispose(); } catch { }
            Instance = null;
            IsAvailable = false;
            _initialized = false;
        }
    }
}
