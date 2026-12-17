using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hearly.Listen;

namespace Hearly.App;

// The history lock serializes access. Metadata and compressed pixels commit as one file.
internal sealed class ScreenFrameArchive
{
    private const int MaxMetadata = 64 * 1024, MaxPixels = 64 * 1024 * 1024;
    private const int ResizeThresholdBytes = 1_000_000;
    private const long FreeSpaceReserve = 512L * 1024 * 1024;
    private readonly string _directory;
    private readonly Func<long> _availableFreeBytes;
    private volatile bool _isLowOnSpace;
    private readonly long _limit;
    private readonly Dictionary<Guid, Entry> _entries = [];
    private long _bytes;

    internal ScreenFrameArchive(string directory, long limit, DateTimeOffset cutoff, Func<long>? availableFreeBytes = null)
    {
        _directory = directory;
        _availableFreeBytes = availableFreeBytes ?? (() =>
            new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory))!).AvailableFreeSpace);
        _limit = limit;
        if (!Directory.Exists(directory)) return;
        foreach (var path in Directory.EnumerateFiles(directory, "*.frame*"))
        {
            if (path.EndsWith(".frame.pending", StringComparison.Ordinal)) { Delete(path); continue; }
            if (!path.EndsWith(".frame", StringComparison.Ordinal)) continue;
            try
            {
                using var file = File.OpenRead(path);
                using var reader = new BinaryReader(file);
                var (info, size) = ReadHeader(reader);
                if (_entries.TryAdd(info.FrameId, new(path, info, size, file.Length))) _bytes += file.Length;
            }
            catch (Exception ex) when (StorageError(ex)) { Delete(path); }
        }
        Purge(cutoff);
        Reserve(0);
    }

    internal bool Contains(Guid id) => _entries.ContainsKey(id);
    internal int Count => _entries.Count;
    internal bool IsLowOnSpace => _isLowOnSpace;
    internal long? SizeOf(Guid id) => _entries.TryGetValue(id, out var entry) ? entry.Size : null;

    /// <summary>Removes one saved frame (History's delete). False if its file could not be deleted.</summary>
    internal bool Delete(Guid id)
    {
        if (!_entries.TryGetValue(id, out var entry)) return true;
        Remove(entry);
        return !_entries.ContainsKey(id);
    }

    /// <summary>Removes every saved frame. False if any file could not be deleted.</summary>
    internal bool DeleteAll()
    {
        foreach (var entry in _entries.Values.ToArray()) Remove(entry);
        return _entries.Count == 0;
    }

    internal AutomaticScreenObservation? Find(Guid id, DateTimeOffset cutoff) =>
        _entries.TryGetValue(id, out var entry) && entry.Info.CapturedAt > cutoff ? entry.Info : null;

    internal IReadOnlyList<AutomaticScreenObservation> Read(DateTimeOffset cutoff) =>
        _entries.Values.Where(item => item.Info.CapturedAt > cutoff).Select(item => item.Info)
            .OrderBy(info => info.CapturedAt).ToArray();

    internal void Purge(DateTimeOffset cutoff)
    {
        foreach (var entry in _entries.Values.Where(item => item.Info.CapturedAt <= cutoff).ToArray()) Remove(entry);
    }

    internal bool Save(AutomaticScreenObservation info, ReadOnlySpan<byte> pixels)
    {
        if (Contains(info.FrameId)) return true;
        if (pixels.Length != PixelCount(info)) return false;
        var size = (Width: info.Width, Height: info.Height);
        var file = Path.Combine(_directory, $"{info.CapturedAt.UtcTicks:D19}-{info.FrameId:N}.frame");
        var staging = file + ".pending";
        try
        {
            if (!CanWrite(0)) return false;
            using var original = Encode(Header.From(info), pixels);
            MemoryStream? smaller = null;
            try
            {
                if (original.Length > ResizeThresholdBytes && size.Width >= 2 && size.Height >= 2)
                    smaller = EncodeSmaller(info, pixels);
                var data = original;
                if (smaller is not null && smaller.Length < original.Length)
                {
                    size = ReducedSize(info);
                    data = smaller;
                }
                if (data.Length > _limit || !CanWrite(data.Length) || !Reserve(data.Length)) return false;
                Directory.CreateDirectory(_directory);
                using (var output = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    data.WriteTo(output);
                    output.Flush(flushToDisk: true);
                }
                File.Move(staging, file);
                _entries.Add(info.FrameId, new(file, info, size, data.Length));
                _bytes += data.Length;
                return true;
            }
            finally
            {
                Array.Clear(original.GetBuffer());
                if (smaller is not null)
                {
                    Array.Clear(smaller.GetBuffer());
                    smaller.Dispose();
                }
            }
        }
        catch (Exception ex) when (StorageError(ex))
        {
            Trace.WriteLine($"Hearly screenshot archive write failed ({ex.HResult:x8}).");
            return false;
        }
        finally { if (File.Exists(staging)) Delete(staging); }
    }

    private bool CanWrite(long bytes)
    {
        _isLowOnSpace = _availableFreeBytes() < FreeSpaceReserve + bytes;
        return !_isLowOnSpace;
    }

    private static (int Width, int Height) ReducedSize(AutomaticScreenObservation info) =>
        (Math.Max(1, info.Width * 85 / 100), Math.Max(1, info.Height * 85 / 100));

    private static MemoryStream EncodeSmaller(AutomaticScreenObservation info, ReadOnlySpan<byte> pixels)
    {
        var size = ReducedSize(info);
        var reduced = ScreenFrameResize.Reduce(pixels, info.Width, info.Height, size.Width, size.Height);
        try { return Encode(Header.From(info) with { StoredWidth = size.Width, StoredHeight = size.Height }, reduced); }
        finally { Array.Clear(reduced); }
    }

    private static MemoryStream Encode(Header info, ReadOnlySpan<byte> pixels)
    {
        var header = JsonSerializer.SerializeToUtf8Bytes(info);
        if (header.Length > MaxMetadata) throw new InvalidDataException("Frame metadata exceeds the archive limit.");
        var data = new MemoryStream();
        try
        {
            using (var writer = new BinaryWriter(data, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(header.Length);
                writer.Write(header);
            }
            using (var compressor = new BrotliStream(data, CompressionLevel.Fastest, leaveOpen: true))
                compressor.Write(pixels);
            return data;
        }
        catch
        {
            Array.Clear(data.GetBuffer());
            data.Dispose();
            throw;
        }
    }

    internal byte[]? Load(Guid id, DateTimeOffset cutoff, out (int Width, int Height) size)
    {
        size = default;
        if (!_entries.TryGetValue(id, out var entry) || entry.Info.CapturedAt <= cutoff) return null;
        byte[]? pixels = null;
        try
        {
            using var file = File.OpenRead(entry.Path);
            using var reader = new BinaryReader(file);
            if (ReadHeader(reader) != (entry.Info, entry.Dimensions))
                throw new InvalidDataException("Archived frame metadata mismatch.");
            using var compressed = new BrotliStream(file, CompressionMode.Decompress);
            pixels = new byte[entry.Dimensions.Width * entry.Dimensions.Height * 4];
            compressed.ReadExactly(pixels);
            if (compressed.ReadByte() != -1) throw new InvalidDataException("Archived frame length mismatch.");
            size = entry.Dimensions;
            var result = pixels;
            pixels = null;
            return result;
        }
        catch (Exception ex) when (StorageError(ex)) { Remove(entry); return null; }
        finally { if (pixels is not null) Array.Clear(pixels); }
    }

    private bool Reserve(long incoming)
    {
        if (_bytes <= _limit - incoming) return true;
        foreach (var entry in _entries.Values.OrderBy(item => item.Info.CapturedAt).ToArray())
        {
            Remove(entry);
            if (_bytes <= _limit - incoming) return true;
        }
        return false;
    }

    private void Remove(Entry entry)
    {
        if (!Delete(entry.Path)) return;
        _entries.Remove(entry.Info.FrameId);
        _bytes -= entry.Size;
    }

    private static bool Delete(string path)
    {
        try { File.Delete(path); return true; }
        catch (Exception ex) when (StorageError(ex))
        {
            Trace.WriteLine($"Hearly screenshot archive cleanup will retry ({ex.HResult:x8}).");
            return false;
        }
    }

    private static bool StorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException;

    private static int PixelCount(AutomaticScreenObservation info)
    {
        long area = (long)info.Width * info.Height;
        if (info.Width <= 0 || info.Height <= 0 || area > MaxPixels / 4)
            throw new InvalidDataException("Invalid archived frame dimensions.");
        return (int)area * 4;
    }

    private static (AutomaticScreenObservation Info, (int Width, int Height) Size) ReadHeader(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length is <= 0 or > MaxMetadata) throw new InvalidDataException("Invalid archived frame header.");
        var header = JsonSerializer.Deserialize<Header>(reader.ReadBytes(length));
        if (header is null || header.Id == Guid.Empty || header.Audio is null || header.Owner is null ||
            header.ClassName is null || string.IsNullOrEmpty(header.App?.Id))
            throw new InvalidDataException("Invalid archived frame identity.");
        var info = header.ToObservation();
        _ = PixelCount(info);
        var size = (Width: header.StoredWidth ?? info.Width, Height: header.StoredHeight ?? info.Height);
        if (size.Width <= 0 || size.Width > info.Width || size.Height <= 0 || size.Height > info.Height)
            throw new InvalidDataException("Invalid stored frame dimensions.");
        return (info, size);
    }

    private sealed record Entry(string Path, AutomaticScreenObservation Info, (int Width, int Height) Dimensions, long Size);

    private sealed record Header(Guid Id, Guid Session, AudioSource Audio, long Window, AudioSource Owner,
        uint Thread, string ClassName, CaptureApp App, int Width, int Height, DateTimeOffset CapturedAt,
        ScreenCaptureReason Reason, TimeSpan Duration)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? StoredWidth { get; init; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? StoredHeight { get; init; }

        internal static Header From(AutomaticScreenObservation value) => new(value.FrameId, value.CaptureSessionId,
            value.Source, value.Target.Handle.ToInt64(), value.Target.Owner, value.Target.ThreadId,
            value.Target.ClassName, value.Target.App, value.Width, value.Height, value.CapturedAt,
            value.Reason, value.CheckDuration);

        internal AutomaticScreenObservation ToObservation() => new(Id, Session, Audio,
            new((nint)Window, Owner, Thread, ClassName, App), Width, Height, CapturedAt, Reason, Duration);
    }
}
