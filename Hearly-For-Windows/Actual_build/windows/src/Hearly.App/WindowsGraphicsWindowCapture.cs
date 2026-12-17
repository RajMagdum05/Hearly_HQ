using System.Runtime.InteropServices;
using Hearly.Listen;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using WinRT;

namespace Hearly.App;

internal static class WindowsGraphicsWindowCapture
{
    private const int MaximumFrameBytes = 64 * 1024 * 1024;
    private const string RuntimeClass = "Windows.Graphics.Capture.GraphicsCaptureItem";
    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromSeconds(3);
    private static readonly Guid ItemInterface = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid DxgiDevice = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");

    internal static async Task<WindowFrame?> CaptureAsync(ScreenWindowTarget target, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        // A resize during the first sample needs a pool created at the new size.
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using var session = Open(target);
            if (session is null) return null;
            var frame = await session.CaptureAsync(cancellation).ConfigureAwait(false);
            if (frame is not null || session.IsAvailable) return frame;
        }
        return null;
    }

    internal static Session? Open(ScreenWindowTarget target)
    {
        if (!GraphicsCaptureSession.IsSupported() || !target.IsValid()) return null;
        try
        {
            var item = CreateItem(target.Handle);
            return Fits(item.Size.Width, item.Size.Height) ? new Session(target, item) : null;
        }
        catch (COMException) { return null; }
    }

    internal sealed class Session : IDisposable
    {
        private readonly object _gate = new();
        private readonly ScreenWindowTarget _target;
        private readonly GraphicsCaptureItem _item;
        private readonly IDirect3DDevice _device;
        private readonly Direct3D11CaptureFramePool _pool;
        private readonly GraphicsCaptureSession _session;
        private readonly Windows.Graphics.SizeInt32 _size;
        private TaskCompletionSource<bool>? _request;
        private Direct3D11CaptureFrame? _latest, _reading;
        private DateTimeOffset _latestAt;
        private bool _started, _sampled, _closed;

        internal Session(ScreenWindowTarget target, GraphicsCaptureItem item)
        {
            _target = target;
            _item = item;
            _size = item.Size;
            _device = CreateDevice();
            try
            {
                _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_device,
                    DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
                try
                {
                    _session = _pool.CreateCaptureSession(item);
                    _session.IsCursorCaptureEnabled = false;
                }
                catch
                {
                    _session?.Dispose();
                    _pool.Dispose();
                    throw;
                }
            }
            catch
            {
                _device.Dispose();
                throw;
            }
            _item.Closed += OnClosed;
            _pool.FrameArrived += OnFrame;
        }

        internal bool IsAvailable
        {
            get { lock (_gate) return !_closed && _target.IsValid(); }
        }

        internal async Task<WindowFrame?> CaptureAsync(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!IsAvailable) return null;
            try { return await SampleAsync(cancellation).ConfigureAwait(false); }
            catch (COMException)
            {
                MarkClosed();
                return null;
            }
        }

        private async Task<WindowFrame?> SampleAsync(CancellationToken cancellation)
        {
            var request = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_gate)
            {
                if (_closed) return default;
                _request = request;
                // Keep the newest compositor frame briefly so a static edit can be checked for stability.
                if (_latest is not null && DateTimeOffset.UtcNow - _latestAt <= CaptureTimeout)
                    request.TrySetResult(true);
                else
                {
                    _latest?.Dispose();
                    _latest = null;
                }
            }

            try
            {
                if (!_started)
                {
                    _session.StartCapture();
                    _started = true;
                }
                // A quiet window can stop producing compositor frames until its content changes.
                var timeout = _sampled ? TimeSpan.FromSeconds(1) : CaptureTimeout;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                deadline.CancelAfter(timeout);
                if (!await request.Task.WaitAsync(deadline.Token).ConfigureAwait(false)) return default;
                Direct3D11CaptureFrame? frame;
                lock (_gate)
                {
                    if (_closed) return default;
                    frame = _reading = _latest;
                }
                if (frame is null || !_target.IsValid()) return default;
                _sampled = true;
                if (frame.ContentSize != _size)
                {
                    MarkClosed();
                    return null;
                }
                var timestamp = CaptureClock.FromQpcTicks(frame.SystemRelativeTime.Ticks);
                using var bitmap = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface, BitmapAlphaMode.Ignore)
                    .AsTask(deadline.Token).ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
                if (!IsAvailable || bitmap.PixelWidth != _size.Width || bitmap.PixelHeight != _size.Height ||
                    bitmap.BitmapPixelFormat != BitmapPixelFormat.Bgra8) return default;
                var pixels = ReadPixels(bitmap);
                return pixels is null ? null : new(_target, _size.Width, _size.Height, timestamp, pixels,
                    checkedAt: DateTimeOffset.UtcNow);
            }
            catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { return default; }
            finally
            {
                lock (_gate)
                {
                    _request = null;
                    if (!ReferenceEquals(_reading, _latest)) _reading?.Dispose();
                    _reading = null;
                }
            }
        }

        private void OnFrame(Direct3D11CaptureFramePool sender, object args)
        {
            lock (_gate)
            {
                if (_closed) return;
                try
                {
                    var frame = sender.TryGetNextFrame();
                    if (frame is null) return;
                    if (!ReferenceEquals(_latest, _reading)) _latest?.Dispose();
                    _latest = frame;
                    _latestAt = DateTimeOffset.UtcNow;
                    _request?.TrySetResult(true);
                }
                catch (COMException ex)
                {
                    _closed = true;
                    _request?.TrySetException(ex);
                }
            }
        }

        private void OnClosed(GraphicsCaptureItem sender, object args) => MarkClosed();

        private void MarkClosed()
        {
            lock (_gate)
            {
                _closed = true;
                _request?.TrySetResult(false);
            }
        }

        public void Dispose()
        {
            MarkClosed();
            _pool.FrameArrived -= OnFrame;
            _item.Closed -= OnClosed;
            _latest?.Dispose();
            _session.Dispose();
            _pool.Dispose();
            _device.Dispose();
        }
    }

    private static bool Fits(int width, int height) =>
        width > 0 && height > 0 && (long)width * height * 4 <= MaximumFrameBytes;

    private static unsafe byte[]? ReadPixels(SoftwareBitmap bitmap)
    {
        using var buffer = bitmap.LockBuffer(BitmapBufferAccessMode.ReadWrite);
        using var reference = buffer.CreateReference();
        reference.As<IMemoryBufferByteAccess>().GetBuffer(out var pointer, out var capacity);
        var plane = buffer.GetPlaneDescription(0);
        int rowBytes = bitmap.PixelWidth * 4;
        if (pointer == 0 || plane.StartIndex < 0 || plane.Stride < rowBytes ||
            plane.StartIndex + (long)plane.Stride * (bitmap.PixelHeight - 1) + rowBytes > capacity)
            return null;

        var pixels = new byte[rowBytes * bitmap.PixelHeight];
        bool visible = false;
        for (int y = 0; y < bitmap.PixelHeight; y++)
        {
            var source = new Span<byte>((void*)(pointer + plane.StartIndex + y * plane.Stride), rowBytes);
            source.CopyTo(pixels.AsSpan(y * rowBytes, rowBytes));
            for (int x = 0; !visible && x < source.Length; x += 4)
                visible = (source[x] | source[x + 1] | source[x + 2]) != 0;
            source.Clear();
        }
        if (visible) return pixels;
        Array.Clear(pixels);
        return null;
    }

    private static unsafe GraphicsCaptureItem CreateItem(nint target)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(RuntimeClass, RuntimeClass.Length, out var className));
        try
        {
            var factoryInterface = new Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(className, in factoryInterface, out var factory));
            try
            {
                // IGraphicsCaptureItemInterop::CreateForWindow follows the three IUnknown slots.
                var create = (delegate* unmanaged[Stdcall]<nint, nint, in Guid, out nint, int>)(*(nint**)factory)[3];
                Marshal.ThrowExceptionForHR(create(factory, target, in ItemInterface, out var item));
                try { return GraphicsCaptureItem.FromAbi(item); }
                finally { Marshal.Release(item); }
            }
            finally { Marshal.Release(factory); }
        }
        finally { WindowsDeleteString(className); }
    }

    private static IDirect3DDevice CreateDevice()
    {
        const int hardware = 1, softwareRasterizer = 5;
        const uint bgraSupport = 0x20, sdkVersion = 7;
        int status = D3D11CreateDevice(0, hardware, 0, bgraSupport, 0, 0, sdkVersion, out var native, 0, 0);
        if (status < 0)
            status = D3D11CreateDevice(0, softwareRasterizer, 0, bgraSupport, 0, 0, sdkVersion, out native, 0, 0);
        Marshal.ThrowExceptionForHR(status);
        try
        {
            var iid = DxgiDevice;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native, in iid, out var dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var inspectable));
                try { return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable); }
                finally { Marshal.Release(inspectable); }
            }
            finally { Marshal.Release(dxgi); }
        }
        finally { Marshal.Release(native); }
    }

    [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMemoryBufferByteAccess
    {
        void GetBuffer(out nint data, out uint capacity);
    }

    [DllImport("combase.dll", CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out nint result);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(nint value);
    [DllImport("combase.dll")]
    private static extern int RoGetActivationFactory(nint className, in Guid iid, out nint factory);
    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags,
        nint levels, uint levelCount, uint sdkVersion, out nint device, nint featureLevel, nint immediateContext);
    [DllImport("d3d11.dll")]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint inspectable);
}
