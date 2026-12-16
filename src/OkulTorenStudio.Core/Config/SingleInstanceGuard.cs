using System.Text;

namespace OkulTorenStudio.Core.Config;

public sealed class SingleInstanceGuard : IDisposable
{
    private FileStream? _lockStream;

    public bool IsPrimaryInstance { get; private set; }

    private SingleInstanceGuard()
    {
    }

    public static SingleInstanceGuard TryAcquire(string? lockDir = null)
    {
        var guard = new SingleInstanceGuard();
        try
        {
            var dir = string.IsNullOrWhiteSpace(lockDir)
                ? AppStoragePaths.GetDataDirectory()
                : Path.GetFullPath(lockDir);
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, ".instance.lock");

            var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            try
            {
                var info = Encoding.UTF8.GetBytes($"pid={Environment.ProcessId};started={DateTime.UtcNow:O}\n");
                stream.SetLength(0);
                stream.Write(info, 0, info.Length);
                stream.Flush();
            }
            catch
            {
                stream.Dispose();
                throw;
            }

            guard._lockStream = stream;
            guard.IsPrimaryInstance = true;
        }
        catch (IOException)
        {
            guard.IsPrimaryInstance = false;
        }
        catch
        {
            // Fallback: if filesystem locking is unavailable on an exotic mount, don't block startup
            guard.IsPrimaryInstance = true;
        }

        return guard;
    }

    public void Dispose()
    {
        var stream = _lockStream;
        _lockStream = null;
        if (stream is not null)
        {
            try { stream.Dispose(); } catch { }
        }
    }
}
