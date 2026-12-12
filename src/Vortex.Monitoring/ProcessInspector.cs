using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Vortex.Core;

namespace Vortex.Monitoring;

internal sealed class ProcessImage
{
    public int ProcessId { get; set; }
    public long StartTicks { get; set; }
    public string Name { get; set; } = "";
    public string? Path { get; set; }
    public string? Version { get; set; }
    public string? Publisher { get; set; }
    public PublisherStatus PublisherStatus { get; set; } = PublisherStatus.Unavailable;
}

internal sealed class ProcessInspector
{
    private readonly Dictionary<int, ProcessImage> _byPid = new();
    private readonly Dictionary<string, (string? Version, string? Publisher, PublisherStatus Status)> _metadataByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _metadataPending = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly Action _metadataReady;

    public ProcessInspector(Action metadataReady)
    {
        _metadataReady = metadataReady;
    }

    public ProcessImage Resolve(int processId)
    {
        lock (_gate)
        {
            if (_byPid.TryGetValue(processId, out var cached) && cached.StartTicks != 0)
                return cached;

            var image = cached ?? new ProcessImage { ProcessId = processId };
            FillFromOs(image);
            _byPid[processId] = image;
            RequestMetadata(image);
            return image;
        }
    }

    public ProcessImage ObserveStart(int processId, DateTime startedUtc, string? name, string? imagePath)
    {
        lock (_gate)
        {
            var path = NtPath.ToWin32(imagePath);
            var image = new ProcessImage
            {
                ProcessId = processId,
                StartTicks = startedUtc.Ticks,
                Name = CleanName(name, path),
                Path = path
            };
            _byPid[processId] = image;
            RequestMetadata(image);
            return image;
        }
    }

    public void ObserveStop(int processId, long startTicks)
    {
        lock (_gate)
        {
            if (_byPid.TryGetValue(processId, out var image) && (startTicks == 0 || image.StartTicks == startTicks))
                _byPid.Remove(processId);
        }
    }

    public bool TryGet(int processId, out ProcessImage image)
    {
        lock (_gate)
            return _byPid.TryGetValue(processId, out image!);
    }

    private void FillFromOs(ProcessImage image)
    {
        var handle = OpenProcess(0x1000, false, image.ProcessId);
        if (handle == IntPtr.Zero)
            return;

        try
        {
            if (GetProcessTimes(handle, out var created, out _, out _, out _) && created != 0)
                image.StartTicks = DateTime.FromFileTimeUtc(created).Ticks;

            var capacity = 1024;
            var buffer = new char[capacity];
            if (QueryFullProcessImageName(handle, 0, buffer, ref capacity) && capacity > 0)
                image.Path = NtPath.ToWin32(new string(buffer, 0, capacity));
        }
        finally
        {
            CloseHandle(handle);
        }

        if (string.IsNullOrWhiteSpace(image.Name))
        {
            try
            {
                using var process = Process.GetProcessById(image.ProcessId);
                image.Name = process.ProcessName;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }

        if (string.IsNullOrWhiteSpace(image.Name) && !string.IsNullOrWhiteSpace(image.Path))
            image.Name = Path.GetFileNameWithoutExtension(image.Path);
    }

    private void RequestMetadata(ProcessImage image)
    {
        if (string.IsNullOrWhiteSpace(image.Path))
            return;

        var path = image.Path;
        if (_metadataByPath.TryGetValue(path, out var ready))
        {
            image.Version = ready.Version;
            image.Publisher = ready.Publisher;
            image.PublisherStatus = ready.Status;
            return;
        }

        if (!_metadataPending.Add(path))
            return;

        _ = Task.Run(() =>
        {
            var version = ReadVersion(path);
            var (status, publisher) = ReadPublisher(path);
            lock (_gate)
            {
                _metadataByPath[path] = (version, publisher, status);
                _metadataPending.Remove(path);
                foreach (var known in _byPid.Values)
                {
                    if (!string.Equals(known.Path, path, StringComparison.OrdinalIgnoreCase))
                        continue;
                    known.Version = version;
                    known.Publisher = publisher;
                    known.PublisherStatus = status;
                }
            }

            _metadataReady();
        });
    }

    private static string? ReadVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return string.IsNullOrWhiteSpace(info.FileVersion) ? info.ProductVersion : info.FileVersion;
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    private static (PublisherStatus Status, string? Publisher) ReadPublisher(string path)
    {
        try
        {
            var certificate = X509Certificate.CreateFromSignedFile(path);
            var subject = certificate.Subject ?? "";
            return (PublisherStatus.Signed, DisplaySubject(subject));
        }
        catch (CryptographicException)
        {
            return (PublisherStatus.Unsigned, null);
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or UnauthorizedAccessException or IOException)
        {
            return (PublisherStatus.Unavailable, null);
        }
    }

    private static string DisplaySubject(string subject)
    {
        foreach (var part in subject.Split(','))
        {
            var trimmed = part.Trim();
            if (trimmed.StartsWith("CN=", StringComparison.OrdinalIgnoreCase))
                return trimmed[3..].Trim().Trim('"');
        }

        return subject;
    }

    private static string CleanName(string? name, string? path)
    {
        if (!string.IsNullOrWhiteSpace(name) && name.IndexOf('\\') < 0 && name.IndexOf('/') < 0)
            return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        return string.IsNullOrWhiteSpace(path) ? name ?? "" : Path.GetFileNameWithoutExtension(path);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, char[] name, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(
        IntPtr process, out long creation, out long exit, out long kernel, out long user);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}

internal static class NtPath
{
    public static string? ToWin32(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        if (!path.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase))
            return path;

        foreach (var drive in DriveInfo.GetDrives())
        {
            var letter = drive.Name.TrimEnd('\\');
            var target = Query(letter);
            if (target.Length > 0 && path.StartsWith(target, StringComparison.OrdinalIgnoreCase))
                return letter + path[target.Length..];
        }

        return path;
    }

    private static string Query(string driveLetter)
    {
        var buffer = new char[512];
        var length = QueryDosDevice(driveLetter, buffer, (uint)buffer.Length);
        if (length == 0)
            return "";
        var text = new string(buffer, 0, (int)length);
        var end = text.IndexOf('\0');
        return end >= 0 ? text[..end] : text;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint QueryDosDevice(string deviceName, char[] path, uint max);
}
