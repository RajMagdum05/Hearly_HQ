using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using WinRT;

namespace Hearly.App;

internal sealed class ScreenOcrPipeline : IDisposable
{
    private readonly Channel<AutomaticScreenObservation> _queue = Channel.CreateBounded<AutomaticScreenObservation>(
        new BoundedChannelOptions(4) { SingleReader = true, SingleWriter = true });
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private readonly AutomaticScreenHistory _history;
    private readonly ScreenTextIndex _index;
    private readonly Func<DateTimeOffset> _clock;

    internal ScreenOcrPipeline(AutomaticScreenHistory history, ScreenTextIndex index, Func<DateTimeOffset> clock)
    {
        _history = history;
        _index = index;
        _clock = clock;
        _worker = Task.Run(ProcessAsync);
    }

    internal void Enqueue(AutomaticScreenObservation frame) => _queue.Writer.TryWrite(frame);

    private async Task ProcessAsync()
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine is null) return;
            await foreach (var frame in _queue.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
                var remaining = frame.CapturedAt + AutomaticScreenHistory.Lifetime - _clock();
                if (remaining <= TimeSpan.Zero) continue;
                deadline.CancelAfter(remaining);
                long started = Stopwatch.GetTimestamp();
                try
                {
                    using var bitmap = _history.WithPixels(frame.FrameId,
                        (pixels, width, height) => CreateBitmap(pixels.Span, width, height));
                    if (bitmap is null) continue;
                    try
                    {
                        var result = await engine.RecognizeAsync(bitmap).AsTask(deadline.Token).ConfigureAwait(false);
                        deadline.Token.ThrowIfCancellationRequested();
                        var lines = result.Lines.Select(line => new ScreenTextLine(line.Text,
                            line.Words.Select(word =>
                            {
                                var box = word.BoundingRect;
                                double scaleX = (double)frame.Width / bitmap.PixelWidth;
                                double scaleY = (double)frame.Height / bitmap.PixelHeight;
                                return new ScreenTextWord(word.Text, box.X * scaleX, box.Y * scaleY,
                                    box.Width * scaleX, box.Height * scaleY);
                            }).ToArray())).ToArray();
                        _index.Save(new(frame.FrameId, frame.CaptureSessionId, frame.Target.App.Id, frame.Source,
                            frame.Target.Handle.ToInt64(), frame.CapturedAt, result.Text,
                            engine.RecognizerLanguage.LanguageTag, lines));
                        Debug.WriteLine($"Hearly OCR {frame.FrameId:N}: {Stopwatch.GetElapsedTime(started).TotalMilliseconds:F1} ms");
                    }
                    finally { ClearBitmap(bitmap); }
                }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
                catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException)
                {
                    Debug.WriteLine($"Hearly OCR {frame.FrameId:N} unavailable: {ex.HResult:x8}");
                }
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (COMException ex) { Debug.WriteLine($"Hearly OCR unavailable: {ex.HResult:x8}"); }
    }

    private static unsafe SoftwareBitmap CreateBitmap(ReadOnlySpan<byte> image, int sourceWidth, int sourceHeight)
    {
        double scale = Math.Min(1d, OcrEngine.MaxImageDimension / (double)Math.Max(sourceWidth, sourceHeight));
        int width = Math.Max(1, (int)(sourceWidth * scale));
        int height = Math.Max(1, (int)(sourceHeight * scale));
        var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        try
        {
            using var buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Write);
            using var reference = buffer.CreateReference();
            reference.As<IMemoryBufferByteAccess>().GetBuffer(out var data, out var capacity);
            var plane = buffer.GetPlaneDescription(0);
            if (data == 0 || plane.StartIndex < 0 || plane.Stride < width * 4 ||
                plane.StartIndex + (height - 1L) * plane.Stride + width * 4 > capacity)
                throw new COMException("The OCR bitmap buffer was unavailable.");

            for (int y = 0; y < height; y++)
            {
                int sourceRow = y * sourceHeight / height * sourceWidth * 4;
                var row = new Span<byte>((void*)(data + plane.StartIndex + y * plane.Stride), width * 4);
                if (width == sourceWidth)
                    image.Slice(sourceRow, row.Length).CopyTo(row);
                else
                {
                    for (int x = 0; x < width; x++)
                        image.Slice(sourceRow + x * sourceWidth / width * 4, 4).CopyTo(row.Slice(x * 4, 4));
                }
            }
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    private static unsafe void ClearBitmap(SoftwareBitmap bitmap)
    {
        using var buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Write);
        using var reference = buffer.CreateReference();
        reference.As<IMemoryBufferByteAccess>().GetBuffer(out var data, out var capacity);
        if (data != 0 && capacity <= int.MaxValue) new Span<byte>((void*)data, (int)capacity).Clear();
    }

    public void Dispose()
    {
        _queue.Writer.TryComplete();
        _stop.Cancel();
        _worker.GetAwaiter().GetResult();
        _stop.Dispose();
    }

    [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMemoryBufferByteAccess
    {
        void GetBuffer(out nint data, out uint capacity);
    }
}
