using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Hearly.App;

/// <summary>Signal H flat-mark tray states from docs/design/HEARLY_DESIGN_SPEC.md.
/// Icon handles are cloned and released; icons are cached until app shutdown.</summary>
internal sealed class HearlyTrayIcons : IDisposable
{
    private readonly Dictionary<(bool Light, bool Capture, bool Listening, bool Error, bool Paused, int Size), Icon> _cache = new();

    public Icon Get(bool capture, bool listening, bool error, bool paused)
    {
        bool light = false;
        try
        {
            light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "SystemUsesLightTheme", 0) is int value && value != 0;
        }
        catch (Exception) { }
        int size = Math.Clamp(Forms.SystemInformation.SmallIconSize.Width, 16, 32);
        var key = (light, capture, listening, error, paused, size);
        if (_cache.TryGetValue(key, out var icon)) return icon;
        using var bitmap = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.ScaleTransform(size / 24f, size / 24f);
        var ink = listening ? Color.FromArgb(197, 240, 74)
            : light ? Color.FromArgb(22, 25, 23) : Color.FromArgb(242, 244, 241);
        float[] positions = [3.2f, 7.6f, 12, 16.4f, 20.8f];
        float[] heights = [6.1f, 17.5f, 8f, 17.5f, 6.1f];
        for (int i = 0; i < positions.Length; i++)
        {
            var alpha = paused ? 128 : 255;
            if (i is 0 or 4) alpha = (int)(alpha * .6);
            using var pen = new Pen(Color.FromArgb(alpha, ink), i is 1 or 3 ? 2.6f : 2.4f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round };
            var h = heights[i] - pen.Width;
            g.DrawLine(pen, positions[i], 12 - h / 2, positions[i], 12 + h / 2);
        }
        if (capture || error)
        {
            using var marker = new SolidBrush(capture ? Color.FromArgb(255, 178, 62) : Color.FromArgb(255, 106, 92));
            g.FillEllipse(marker, 16, 16, 7, 7);
        }
        nint handle = bitmap.GetHicon();
        try
        {
            icon = (Icon)Icon.FromHandle(handle).Clone();
            _cache.Add(key, icon);
            return icon;
        }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint icon);

    public void Dispose()
    {
        foreach (var icon in _cache.Values) icon.Dispose();
        _cache.Clear();
    }
}
