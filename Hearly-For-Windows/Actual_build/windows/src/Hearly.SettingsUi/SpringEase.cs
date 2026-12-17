using System.Windows;
using System.Windows.Media.Animation;

namespace Hearly.SettingsUi;

/// <summary>
/// Analytic spring easing from HEARLY_DESIGN_SPEC.md §7.5. Use with EasingMode.EaseIn
/// and set the animation Duration to the token's settle time.
/// </summary>
public sealed class SpringEase : EasingFunctionBase
{
    public double Stiffness { get; set; } = 300;
    public double Damping { get; set; } = 30;
    public double Mass { get; set; } = 1;
    public double DurationSeconds { get; set; } = 0.46;

    /// <summary>spring.smooth: 300 / 30, settles in 0.46 s.</summary>
    public static SpringEase Smooth() => new() { Stiffness = 300, Damping = 30, DurationSeconds = 0.46, EasingMode = EasingMode.EaseIn };

    protected override double EaseInCore(double t)
    {
        if (t >= 1) return 1;
        double w0 = Math.Sqrt(Stiffness / Mass);
        double zeta = Damping / (2 * Math.Sqrt(Stiffness * Mass));
        double tau = t * DurationSeconds;
        if (zeta < 1)
        {
            double wd = w0 * Math.Sqrt(1 - zeta * zeta);
            return 1 - Math.Exp(-zeta * w0 * tau) * (Math.Cos(wd * tau) + zeta * w0 / wd * Math.Sin(wd * tau));
        }
        return 1 - Math.Exp(-w0 * tau) * (1 + w0 * tau);
    }

    protected override Freezable CreateInstanceCore() => new SpringEase();
}
