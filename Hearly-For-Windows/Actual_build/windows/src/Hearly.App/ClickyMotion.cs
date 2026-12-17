namespace Hearly.App;

// Adapted from emreyilmaz46/clicky_windows, OverlayWindow.xaml.cs:
// UpdateWaveformBars, MIT, copyright (c) 2026 EmreYZ; original Clicky by Farza.
// See THIRD_PARTY_NOTICES.md at repository root.
// Keep Hearly's seven-bar geometry and use actual PCM peak, not fake speech.
internal static class ClickyMotion
{
    private static readonly double[] BarProfiles = [0.4, 0.6, 0.8, 1.0, 0.8, 0.6, 0.4];
    internal static double SmoothHeight(double current, double target, bool animate)
    {
        if (!animate) return target;
        double next = current + (target - current) * (target > current ? .68 : .34);
        return Math.Abs(target - next) < .2 ? target : next;
    }

    internal static double WaveHeight(int index, int peak, double phase, bool animate)
    {
        double audioLevel = Math.Clamp(peak / 32768.0, 0, 1);
        double normalized = Math.Max(audioLevel - 0.008, 0);
        double eased = Math.Pow(Math.Min(normalized * 2.85, 1.0), 0.76);
        double reactive = eased * 21.0 * BarProfiles[index];
        // The source uses a sine idle pulse. Here it is scaled by real audio
        // so silence stays flat; reduced motion removes the pulse entirely.
        double idle = animate ? (Math.Sin(phase + index * 0.35) + 1.0) / 2.0 * 1.5 * eased : 0;
        return Math.Max(4, Math.Min(27, 4 + reactive + idle));
    }
}
