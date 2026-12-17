using System.Windows.Media.Animation;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Hearly.Companion;
using Hearly.Listen;
using Media = System.Windows.Media;

namespace Hearly.App;

public partial class MainWindow : Window
{
    private readonly SessionController _session;
    private readonly DispatcherTimer _collapseTimer;
    private readonly DispatcherTimer _hoverTimer;
    internal event Action? SessionActionRequested, StopSessionRequested;
    internal event Action? TypeQuestionRequested, QuestionCancelled, StopVoiceRequested, DismissRequested;
    internal event Action<string>? TypedQuestionSubmitted;
    internal AudioSource? SelectedSource { get; private set; }
    private bool _sessionBusy;
    private HearlySettings _preferences = new();
    private bool Animate => _preferences.EnableAnimations && SystemParameters.ClientAreaAnimation;
    private void Cue(HearlySounds.Cue cue) { if (_preferences.PlaySounds && IsVisible) HearlySounds.Play(cue); }
    private void Pop(HearlySounds.PopKind kind) { if (_preferences.PlaySounds) HearlySounds.Pop(kind); }
    // A pop asked for by a panel change plays when the morph actually starts (after the next page is measured), so the
    // sound and the shape begin together.
    private HearlySounds.PopKind? _pendingPop;
    private void PlayPendingPop() { if (_pendingPop is { } kind) { _pendingPop = null; Pop(kind); } }
    internal event Action? SettingsRequested;
    internal event Action? HistoryRequested;
    internal event Action<HearlySettings>? SettingsSaved;
    private double _wavePhase;
    internal QuestionUiState QuestionState { get; private set; } = QuestionUiState.Ready;
    private bool _allowClose, _voiceCaptureActive, _continuousVoice, _expanded;

    public MainWindow(SessionController session)
    {
        _session = session;
        InitializeComponent();
        DockBadge.Width = CapsuleSize.IdleWidth;
        DockBadge.Height = CapsuleSize.Height;
        DockBadge.CornerRadius = new CornerRadius(CapsuleSize.Radius);
        TabDot.Visibility = CapsuleStateText.Visibility = Visibility.Collapsed;   // starts at rest (Ready); the label is never shown
        BrandText.Margin = new Thickness(7, 0, 0, 0);
        TabDot.Width = TabDot.Height = 6;
        TabDot.Margin = CapsuleSpinner.Margin = new Thickness(6, 0, 0, 0);
        ListeningPill.Height = CapsuleSize.Height;
        ListeningPill.CornerRadius = new CornerRadius(CapsuleSize.Radius);
        ListeningPill.Width = CapsuleSize.ListenWidth;
        _hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) };
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (!IsMouseOver) return;
            // The pop starts with the morph: the hover intent delay has passed and the panel is about to grow.
            // No pop when the cursor comes back while the panel is still folding: the fold just turns around.
            if (!_expanded && !_voiceCaptureActive && !(_morphing && _foldPanel)) _pendingPop = HearlySounds.PopKind.Open;
            SetExpanded(true);
        };
        _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _collapseTimer.Tick += (_, _) =>
        {
            _collapseTimer.Stop();
            if (!_voiceCaptureActive && !PointerOver && QuestionComposer.Visibility != Visibility.Visible && SettingsPanel.Visibility != Visibility.Visible &&
                SettingsHost.Visibility != Visibility.Visible) FadeClosed();
        };
        _session.StateChanged += RefreshSession;
        RefreshSession(_session.State);
    }

    /// <summary>The floating capsule's sizes, in one place. Every state is a small, fully rounded oval of the same
    /// height. At rest: the mark and "Hearly". Busy and status states drop the words (the glow, a spinner or a coloured
    /// dot says what is happening; the words stay in the tooltip, for screen readers and in the open panel).
    /// Room for the amber capture dot is included in each width. Was 168 x 34 at rest, 200-208 busy, 250 x 48 listening.</summary>
    internal static class CapsuleSize
    {
        internal const double Height = 28, Radius = Height / 2;
        internal const double IdleWidth = 104;        // mark + "Hearly" (also follow-up)
        internal const double BusyWidth = 72;         // thinking, transcribing: mark + spinner
        internal const double StatusWidth = 64;       // answering, error and other states: mark + coloured dot
        internal const double ListenWidth = 64;       // hold to speak: the dancing mark
        internal const double ListenStopWidth = 84;   // hands-free: the dancing mark + a small stop button
    }

    internal bool IsExpanded => _expanded;

    internal void SetExpanded(bool expanded) => Transition(() => SetExpandedCore(expanded));

    private void SetExpandedCore(bool expanded)
    {
        if (!expanded && _voiceCaptureActive) return;
        if (!expanded) { _hoverTimer.Stop(); _collapseTimer.Stop(); }
        if (_expanded == expanded) return;
        if (expanded) SetHoverGlow(false);   // fades out while the shape grows: the panel takes over
        // Closing the panel back to the capsule pops (softer, lower) as the shape starts to fold.
        if (!expanded && IsVisible && !_disappearing) _pendingPop = HearlySounds.PopKind.Close;
        _expanded = expanded;
        ExpandedContent.Visibility = expanded && !_voiceCaptureActive ? Visibility.Visible : Visibility.Collapsed;
        if (!expanded) { SourceList.Visibility = Visibility.Collapsed; SettingsHost.Visibility = Visibility.Collapsed; CloseSettings(); CloseQuestionComposer(); }
    }

    /// <summary>Opens the full settings (sidebar and pages) on the capsule's surface: the shape morphs from whatever
    /// is showing to the settings size, and back when it closes.</summary>
    internal void ShowSettingsPage(FrameworkElement view, bool activate = true)
    {
        _hoverTimer.Stop(); _collapseTimer.Stop();
        Transition(() =>
        {
            SetExpandedCore(true);
            ExpandedContent.Visibility = Visibility.Collapsed;
            // Full settings use the large page size; a page that sets its own width (a notice) sizes to its content.
            bool compact = !double.IsNaN(view.Width);
            SettingsHost.Width = compact ? view.Width : 600;
            SettingsHost.Height = compact ? double.NaN : 440;
            SettingsHost.Content = view;
            SettingsHost.Visibility = Visibility.Visible;
        });
        if (!activate) return;
        Activate();
        view.Focus();
    }

    internal bool SettingsPageOpen => SettingsHost.Visibility == Visibility.Visible;

    internal object? SettingsPageContent => SettingsPageOpen ? SettingsHost.Content : null;

    /// <summary>Back from settings to the panel underneath it.</summary>
    internal void HideSettingsPage()
    {
        if (SettingsHost.Visibility != Visibility.Visible) return;
        Transition(() =>
        {
            SettingsHost.Visibility = Visibility.Collapsed;
            ExpandedContent.Visibility = _expanded && !_voiceCaptureActive ? Visibility.Visible : Visibility.Collapsed;
        });
    }

    // ---- One shape for every page ---------------------------------------------------------------------------------
    // Everything Hearly shows (the capsule, the listening pill, the hover panel, the ask box and its answers, the
    // thinking capsule) is drawn as one surface. Any change of page morphs that surface from the shape it has now to
    // the shape of the next page (width, height and corners) while the content cross-fades, so nothing pops up as a
    // separate box and nothing jumps. The window keeps the larger of the two sizes until the morph lands (it is
    // transparent, so that is invisible), and a change that arrives mid-morph continues from wherever the shape is.
    private static readonly DependencyProperty MorphProperty = DependencyProperty.Register(nameof(Morph), typeof(double),
        typeof(MainWindow), new PropertyMetadata(0.0, (d, _) => ((MainWindow)d).ApplyMorph()));
    private double Morph { get => (double)GetValue(MorphProperty); set => SetValue(MorphProperty, value); }
    private const int GrowMs = 340, ShrinkMs = 260;
    private int _changeDepth, _morphToken;
    private bool _morphing, _growPanel, _foldPanel;
    private (double W, double H, double R) _from, _to;
    private FrameworkElement? _incomingCapsule;
    private Media.Brush? _badgeBorder, _pillBorder;

    private FrameworkElement CapsuleShape => ListeningPill.Visibility == Visibility.Visible ? ListeningPill : DockBadge;
    private FrameworkElement[] Pages => [SessionCard, QuestionComposer, SettingsPanel, SettingsHost];
    private bool PanelVisible => ExpandedContent.Visibility == Visibility.Visible || SettingsHost.Visibility == Visibility.Visible;
    /// <summary>The page layer that sits on the surface right now (the hover panel / ask box, or full settings).</summary>
    private FrameworkElement PanelContent => SettingsHost.Visibility == Visibility.Visible ? SettingsHost : ExpandedContent;
    private FrameworkElement? _foldElement;
    private readonly Media.Effects.BlurEffect _dissolve = new() { Radius = 0, KernelType = Media.Effects.KernelType.Gaussian, RenderingBias = Media.Effects.RenderingBias.Performance };
    private static (double W, double H, double R) ShapeOf(System.Windows.Controls.Border b) => (b.Width, b.Height, b.CornerRadius.TopLeft);

    private (double W, double H, double R) CurrentShape()
    {
        if (MorphSurface.Visibility != Visibility.Visible) return ShapeOf((System.Windows.Controls.Border)CapsuleShape);
        return double.IsNaN(MorphSurface.Width)
            ? (MorphSurface.ActualWidth, MorphSurface.ActualHeight, MorphSurface.CornerRadius.TopLeft)
            : (MorphSurface.Width, MorphSurface.Height, MorphSurface.CornerRadius.TopLeft);
    }

    private string Layout(bool panel)
    {
        var cap = (System.Windows.Controls.Border)CapsuleShape;
        return $"{cap.Name}{cap.Width}x{cap.Height}|{panel}|" + string.Concat(Pages.Select(p => p.Visibility == Visibility.Visible ? "1" : "0"));
    }

    private void Transition(Action change)
    {
        if (_changeDepth > 0) { change(); return; }
        try { TransitionCore(change); }
        finally { PlayPendingPop(); }   // also when nothing animates (animations off), so the sound still plays
    }

    private void TransitionCore(Action change)
    {
        // While a panel is folding away it is still drawn, but it is already closed as far as the app is concerned.
        bool folding = _foldPanel;
        if (folding && _foldElement is not null) _foldElement.Visibility = Visibility.Collapsed;
        var from = CurrentShape();
        var capsuleBefore = CapsuleShape;
        bool panelBefore = PanelVisible;
        var pagesBefore = Pages.Select(p => p.Visibility).ToArray();
        var panelBeforeElement = PanelContent;
        string before = Layout(panelBefore);
        double heldW = CapsuleRoot.ActualWidth, heldH = CapsuleRoot.ActualHeight;
        _changeDepth++;
        try { change(); } finally { _changeDepth--; }
        bool panelAfter = PanelVisible;
        if (Layout(panelAfter) == before)
        {
            if (folding && !panelAfter && _foldElement is not null) _foldElement.Visibility = Visibility.Visible;   // keep folding
            return;
        }
        if (!Animate || !IsVisible) { Settle(); return; }

        // Measure the next page without the morph surface or the held size.
        BeginAnimation(MorphProperty, null);
        MorphSurface.Visibility = Visibility.Collapsed;
        CapsuleRoot.MinWidth = 0; CapsuleRoot.MinHeight = 0;
        CapsuleRoot.UpdateLayout();
        _to = panelAfter ? (CapsuleRoot.ActualWidth, CapsuleRoot.ActualHeight, 18.0) : ShapeOf((System.Windows.Controls.Border)CapsuleShape);
        _from = from;
        CapsuleRoot.MinWidth = Math.Max(heldW, CapsuleRoot.ActualWidth);
        CapsuleRoot.MinHeight = Math.Max(heldH, CapsuleRoot.ActualHeight);

        _growPanel = panelAfter && !panelBefore;
        _foldPanel = (panelBefore || folding) && !panelAfter;
        if (_foldPanel)
        {
            // Fold the page that was showing (or, mid-fold, the one already folding).
            _foldElement = folding && _foldElement is not null ? _foldElement : panelBeforeElement;
            _foldElement.Visibility = Visibility.Visible;
        }
        else _foldElement = null;
        if (_incomingCapsule is not null) _incomingCapsule.Opacity = 1;
        _incomingCapsule = capsuleBefore != CapsuleShape ? CapsuleShape : null;
        if (panelBefore && panelAfter)
            for (int i = 0; i < Pages.Length; i++)
                if (pagesBefore[i] != Visibility.Visible && Pages[i].Visibility == Visibility.Visible) FadePageIn(Pages[i]);
        if (panelBefore && panelAfter && panelBeforeElement != PanelContent) FadePageIn(PanelContent);

        MorphSurface.VerticalAlignment = VerticalAlignment.Top;
        MorphSurface.HorizontalAlignment = System.Windows.HorizontalAlignment.Center;
        MorphSurface.Visibility = Visibility.Visible;
        SetCapsuleSurfaces(false);
        _morphing = true;
        Morph = 0;
        ApplyMorph();
        bool grows = _to.W * _to.H >= _from.W * _from.H;
        var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(grows ? GrowMs : ShrinkMs))
        {
            EasingFunction = grows ? new CubicEase { EasingMode = EasingMode.EaseOut } : new SineEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        int token = ++_morphToken;
        anim.Completed += (_, _) => { if (token == _morphToken) Settle(); };
        PlayPendingPop();
        SoundTiming.Mark(grows ? "morph-start-grow" : "morph-start-shrink");
        BeginAnimation(MorphProperty, anim);
    }

    private static double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }

    private void ApplyMorph()
    {
        if (!_morphing) return;
        double p = Math.Clamp(Morph, 0, 1);
        MorphSurface.Width = _from.W + (_to.W - _from.W) * p;
        MorphSurface.Height = _from.H + (_to.H - _from.H) * p;
        MorphSurface.CornerRadius = new CornerRadius(_from.R + (_to.R - _from.R) * p);
        // New content appears ~120 ms after the shape starts moving; content that is leaving is gone early.
        double fadeIn = Smooth((p - .25) / .75);
        var content = _foldPanel && _foldElement is not null ? _foldElement : PanelContent;
        var scale = (Media.ScaleTransform)content.RenderTransform;
        // Open: the page arrives as a soft blur and sharpens into focus as the shape lands. Close: it blurs, shrinks
        // toward the capsule and dissolves. The blur exists only while the shape is moving.
        if (_growPanel)
        {
            content.Opacity = fadeIn;
            _dissolve.Radius = 14 * (1 - fadeIn);
            scale.ScaleX = scale.ScaleY = .96 + .04 * fadeIn;
            content.Effect = _dissolve;
        }
        else if (_foldPanel)
        {
            double gone = Smooth(p / .55);
            content.Opacity = 1 - gone;
            _dissolve.Radius = 16 * gone;
            scale.ScaleX = scale.ScaleY = 1 - .08 * Smooth(p);
            content.Effect = _dissolve;
        }
        if (_incomingCapsule is not null) _incomingCapsule.Opacity = fadeIn;
        if (content.Visibility == Visibility.Visible)
        {
            // Nothing of a page shows outside the shape.
            var offset = content.TranslatePoint(new System.Windows.Point(0, 0), CapsuleRoot);
            double r = MorphSurface.CornerRadius.TopLeft, sx = Math.Max(scale.ScaleX, .01);
            content.Clip = new Media.RectangleGeometry(new Rect(((CapsuleRoot.ActualWidth - MorphSurface.Width) / 2 - offset.X) / sx,
                -offset.Y / sx, MorphSurface.Width / sx, MorphSurface.Height / sx), r, r);
        }
    }

    /// <summary>The morph has landed (or animations are off): the shape hands its size back to layout, so a page that
    /// grows later (a longer answer, the settings list) still fits, and the window returns to its natural size.</summary>
    private void Settle()
    {
        _morphToken++;
        _morphing = false;
        BeginAnimation(MorphProperty, null);
        CapsuleRoot.MinWidth = 0; CapsuleRoot.MinHeight = 0;
        if (_foldPanel && _foldElement is not null) _foldElement.Visibility = Visibility.Collapsed;
        _foldPanel = _growPanel = false;
        _foldElement = null;
        if (_incomingCapsule is not null) { _incomingCapsule.Opacity = 1; _incomingCapsule = null; }
        foreach (var page in new FrameworkElement[] { ExpandedContent, SettingsHost })
        {
            page.Clip = null; page.Opacity = 1; page.Effect = null;
            var s = (Media.ScaleTransform)page.RenderTransform; s.ScaleX = s.ScaleY = 1;
        }
        if (SettingsHost.Visibility != Visibility.Visible) SettingsHost.Content = null;
        bool panel = PanelVisible;
        MorphSurface.Width = double.NaN; MorphSurface.Height = double.NaN;
        MorphSurface.VerticalAlignment = VerticalAlignment.Stretch;
        MorphSurface.HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch;
        MorphSurface.CornerRadius = new CornerRadius(18);
        MorphSurface.Visibility = panel ? Visibility.Visible : Visibility.Collapsed;
        SetCapsuleSurfaces(!panel);
        FitGlow();
    }

    /// <summary>The capsule and the listening pill draw their own dark shape only when nothing is morphing and no
    /// page is open; otherwise the shared surface draws it, so there is never a second box.</summary>
    private void SetCapsuleSurfaces(bool own)
    {
        _badgeBorder ??= DockBadge.BorderBrush; _pillBorder ??= ListeningPill.BorderBrush;
        var surface = own ? (Media.Brush)FindResource("DockSurface") : Media.Brushes.Transparent;
        DockBadge.Background = ListeningPill.Background = surface;
        DockBadge.BorderBrush = own ? _badgeBorder : Media.Brushes.Transparent;
        ListeningPill.BorderBrush = own ? _pillBorder : Media.Brushes.Transparent;
    }

    private static void FadePageIn(UIElement page)
    {
        var fade = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(320), FillBehavior = FillBehavior.Stop };
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320)), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
        page.BeginAnimation(OpacityProperty, fade);
    }

    private void OnMorphSurfaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (MorphSurface.Visibility != Visibility.Visible) return;
        GlowRing.Width = e.NewSize.Width; GlowRing.Height = e.NewSize.Height;
        foreach (var (ring, spill) in new[] { (GlowCore, 1.5), (GlowMid, 4.0), (GlowWide, 7.0), (GlowOuter, 11.0) })
            ring.CornerRadius = new CornerRadius(MorphSurface.CornerRadius.TopLeft + spill);
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetCursorPos(out NativePoint point);
    private struct NativePoint { public int X, Y; }

    /// <summary>Whether the cursor is on the visible shape. WPF can report a leave when the window grows under a
    /// still cursor, so this asks where the cursor really is instead of trusting IsMouseOver alone.</summary>
    private bool PointerOver
    {
        get
        {
            if (IsMouseOver) return true;
            if (!IsVisible || !GetCursorPos(out var p)) return false;
            FrameworkElement shape = MorphSurface.Visibility == Visibility.Visible ? MorphSurface
                : ListeningPill.Visibility == Visibility.Visible ? ListeningPill : DockBadge;
            if (shape.ActualWidth <= 0) return false;
            var local = PointFromScreen(new System.Windows.Point(p.X, p.Y));
            return shape.TransformToAncestor(this).TransformBounds(new Rect(shape.RenderSize)).Contains(local);
        }
    }

    private bool CanCollapse() => !PointerOver && !_voiceCaptureActive && QuestionComposer.Visibility != Visibility.Visible &&
                                  SettingsHost.Visibility != Visibility.Visible &&
                                  SettingsPanel.Visibility != Visibility.Visible;

    private void OnBadgeClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _collapseTimer.Stop();
        _hoverTimer.Stop();
        Transition(() =>
        {
            SetExpandedCore(true);
            if ((QuestionState is QuestionUiState.Thinking or QuestionUiState.Transcribing) && !_voiceCaptureActive) ExpandedContent.Visibility = Visibility.Visible;
        });
        e.Handled = true;
    }

    private static DoubleAnimation Ease(double from, double to, int ms) =>
        new(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    /// <summary>Folds the panel back into the capsule; a re-hover while it folds turns it around from where it is.</summary>
    private void FadeClosed()
    {
        if (_expanded) SetExpanded(false);
    }

    private void OnPanelMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _collapseTimer.Stop();
        if (!_expanded && !_foldPanel) SetHoverGlow(true);
        if (_foldPanel && _preferences.ExpandOnHover) { SetExpanded(true); return; }
        if (_preferences.ExpandOnHover && QuestionState is not (QuestionUiState.Thinking or QuestionUiState.Transcribing)) _hoverTimer.Start();
    }
    private void OnPanelMouseLeave(object sender, System.Windows.Input.MouseEventArgs e)
    {
        _hoverTimer.Stop();
        SetHoverGlow(false);
        if (!_voiceCaptureActive) ScheduleCollapse(250);
    }

    private void ScheduleCollapse(int milliseconds)
    {
        _collapseTimer.Stop();
        _collapseTimer.Interval = TimeSpan.FromMilliseconds(milliseconds);
        _collapseTimer.Start();
    }

    private void OnSessionActionClick(object sender, RoutedEventArgs e) => SessionActionRequested?.Invoke();
    private void OnStopSessionClick(object sender, RoutedEventArgs e) => StopSessionRequested?.Invoke();

    private void OnChooseSourceClick(object sender, RoutedEventArgs e)
    {
        if (_session.State != SessionState.Idle || _sessionBusy) return;
        if (SourceList.Visibility == Visibility.Visible)
        {
            SourceList.Visibility = Visibility.Collapsed;
            return;
        }
        SourceList.ItemsSource = _detectedSources.Select(s => s.Source).ToArray();
        SourceList.SelectedItem = null;
        SourceList.Visibility = Visibility.Visible;
        if (SourceList.Items.Count == 0)
            SessionDetail.Text = "No active playback streams. Start audio in an app and try again.";
    }

    private void OnSourceSelected(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (SourceList.SelectedItem is not AudioSource source) return;
        SelectedSource = source;
        ChooseSourceButton.Content = source.Label;
        SourceList.Visibility = Visibility.Collapsed;
        SessionDetail.Text = "Only this application and its child processes will be captured.";
    }

    internal void ClearSelectedSource()
    {
        SelectedSource = null;
        SourceList.SelectedItem = null;
        ChooseSourceButton.Content = "Choose application";
    }

    private IReadOnlyList<AudioSessionDiscovery.DetectedSource> _detectedSources = [];

    internal void ShowDetectedSources(IReadOnlyList<AudioSessionDiscovery.DetectedSource> sources, AudioSource? selected)
    {
        _detectedSources = sources;
        SelectedSource = selected;
        ChooseSourceButton.Content = selected?.Label ?? "Choose application";
        if (SourceList.Visibility == Visibility.Visible)
            SourceList.ItemsSource = sources.Select(s => s.Source).ToArray();
        if (_session.State != SessionState.Idle) return;

        SessionDetail.Text = selected is not null
            ? $"Selected {selected.Label} for local capture."
            : sources.Count(s => s.HasSignal) > 1
                ? "Multiple audio sources. Waiting for a clear source."
                : "Waiting for an app to produce sound.";
    }

    internal void SetAutomaticCapturePaused(bool paused)
    {
        SessionActionButton.Content = paused ? "Resume automatic capture" : "Pause automatic capture";
        StopSessionButton.Content = "Stop capture";
        ChooseSourceButton.Visibility = Visibility.Collapsed;
        SourceList.Visibility = Visibility.Collapsed;
        StopSessionButton.IsEnabled = !paused && !_sessionBusy;
    }

    internal void SetSessionBusy(bool busy)
    {
        _sessionBusy = busy;
        UpdateSessionControls();
    }

    private void UpdateSessionControls()
    {
        SessionActionButton.IsEnabled = !_sessionBusy;
        StopSessionButton.IsEnabled = !_sessionBusy;
        ChooseSourceButton.IsEnabled = false;
    }

    private void RefreshSession(SessionState state)
    {
        SessionActionButton.Content = "Pause automatic capture";
        UpdateSessionControls();
        SetSessionStatus(state switch
        {
            SessionState.Active => "Starting audio",
            SessionState.Paused => "Paused",
            _ => "Waiting for audio"
        }, state == SessionState.Paused ? "Automatic capture paused." :
            state == SessionState.Active ? "Opening selected audio source..." : "Capture starts when an app produces sound.");
    }

    internal void SetSessionStatus(string label, string detail, bool recording = false, bool error = false)
    {
        SessionLabel.Text = label;
        SessionDetail.Text = detail;
        SessionDot.Fill = new Media.SolidColorBrush(recording ? Media.Color.FromRgb(255, 178, 62)
            : error ? Media.Color.FromRgb(255, 106, 92) : Media.Color.FromRgb(110, 117, 111));
        CaptureDots.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
        ListeningCaptureDot.Visibility = CaptureDots.Visibility;
        // Capture indication stays within the horizontal capsule.
    }

    internal void SetVoiceCaptureActive(bool active, bool continuous = false) => Transition(() => SetVoiceCaptureActiveCore(active, continuous));

    private void SetVoiceCaptureActiveCore(bool active, bool continuous)
    {
        if (_voiceCaptureActive == active) return;
        _voiceCaptureActive = active;
        _continuousVoice = active && continuous;
        if (active)
        {
            _hoverTimer.Stop();
            _collapseTimer.Stop();
            _expanded = true;
            SourceList.Visibility = Visibility.Collapsed;
            ExpandedContent.Visibility = Visibility.Collapsed;
            DockBadge.Visibility = Visibility.Collapsed;
            ListeningText.Text = continuous ? "Hands-free" : "Listening";
            ListeningHint.Text = continuous ? "Alt + X to stop" : "Release to send";
            ListeningStopButton.Visibility = continuous ? Visibility.Visible : Visibility.Collapsed;
            ListeningPill.Width = continuous ? CapsuleSize.ListenStopWidth : CapsuleSize.ListenWidth;
            ListeningPill.Visibility = Visibility.Visible;
            SettingsHost.Visibility = Visibility.Collapsed;
            ResetMicMeter();
            ResetPillLogo();
            Cue(HearlySounds.Cue.ListenStart);
        }
        else
        {
            ListeningPill.Visibility = Visibility.Collapsed;
            ListeningStopButton.Visibility = Visibility.Collapsed;
            Cue(HearlySounds.Cue.ListenStop);
            DockBadge.Visibility = Visibility.Visible;
            ExpandedContent.Visibility = _expanded ? Visibility.Visible : Visibility.Collapsed;
            ResetMicMeter();
        }
        UpdateGlowFromState();
    }

    private void UpdateGlowFromState() => SetGlowMode(_voiceCaptureActive || QuestionState == QuestionUiState.Listening ? GlowMode.Listening
        : QuestionState is QuestionUiState.Thinking or QuestionUiState.Transcribing or QuestionUiState.Responding ? GlowMode.Thinking
        : GlowMode.None);

    internal void OpenQuestionComposer(QuestionContext? context, bool focus = true) => Transition(() => OpenQuestionComposerCore(context, focus));

    private void OpenQuestionComposerCore(QuestionContext? context, bool focus)
    {
        CloseSettings();
        _collapseTimer.Stop();
        _hoverTimer.Stop();
        SetExpanded(true);
        SourceList.Visibility = Visibility.Collapsed;
        SessionCard.Visibility = Visibility.Collapsed;
        TypeQuestionButton.Visibility = Visibility.Collapsed;
        SettingsButton.Visibility = Visibility.Collapsed;
        if (QuestionComposer.Visibility != Visibility.Visible)
            QuestionComposer.BeginAnimation(OpacityProperty, Animate ? Ease(0, 1, 160) : null);
        QuestionComposer.Visibility = Visibility.Visible;
        QuestionContextLabel.Text = context is null ? "Context: no external window detected" : $"Context: {context.ApplicationName}";
        if (focus)
        {
            Activate();
            QuestionInput.Focus();
        }
    }

    internal void CloseQuestionComposer() => Transition(CloseQuestionComposerCore);

    private void CloseQuestionComposerCore()
    {
        QuestionInput.Clear();
        SetVoiceMode(false);

        QuestionContextLabel.Text = string.Empty;
        QuestionComposer.Visibility = Visibility.Collapsed;
        SessionCard.Visibility = Visibility.Visible;
        TypeQuestionButton.Visibility = Visibility.Visible;
        SettingsButton.Visibility = Visibility.Visible;
    }

    internal void ApplyPreferences(HearlySettings settings) => _preferences = settings;

    internal void OpenSettings(string? message = null) => Transition(() => OpenSettingsCore(message));

    private void OpenSettingsCore(string? message)
    {
        CloseQuestionComposer();
        _collapseTimer.Stop();
        _hoverTimer.Stop();
        SetExpanded(true);
        SessionCard.Visibility = Visibility.Collapsed;
        TypeQuestionButton.Visibility = Visibility.Collapsed;
        SettingsButton.Visibility = Visibility.Collapsed;
        HoverPreference.IsChecked = _preferences.ExpandOnHover;
        LaunchPreference.IsChecked = _preferences.OpenPanelOnLaunch;
        MotionPreference.IsChecked = _preferences.EnableAnimations;
        SettingsFeedback.Text = message ?? "Only local preferences are saved.";
        SettingsPanel.Visibility = Visibility.Visible;
    }

    internal void SetSettingsFeedback(string message) => SettingsFeedback.Text = message;

    private void CloseSettings() => Transition(CloseSettingsCore);

    private void CloseSettingsCore()
    {
        SettingsPanel.Visibility = Visibility.Collapsed;
        SessionCard.Visibility = Visibility.Visible;
        TypeQuestionButton.Visibility = Visibility.Visible;
        SettingsButton.Visibility = Visibility.Visible;
    }

    private void OnHistoryClick(object sender, RoutedEventArgs e) => HistoryRequested?.Invoke();
    private void OnSettingsClick(object sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void OnBackSettingsClick(object sender, RoutedEventArgs e) => CloseSettings();
    private void OnSaveSettingsClick(object sender, RoutedEventArgs e) =>
        SettingsSaved?.Invoke(new HearlySettings
        {
            ExpandOnHover = HoverPreference.IsChecked == true,
            OpenPanelOnLaunch = LaunchPreference.IsChecked == true,
            EnableAnimations = MotionPreference.IsChecked == true,
            PlaySounds = _preferences.PlaySounds,
            PlayClickSounds = _preferences.PlayClickSounds,
            StartWithWindows = _preferences.StartWithWindows
        });

    private void OnTypeQuestionClick(object sender, RoutedEventArgs e) => TypeQuestionRequested?.Invoke();
    private void OnSubmitQuestionClick(object sender, RoutedEventArgs e) => SubmitTypedQuestion();
    private void OnCancelQuestionClick(object sender, RoutedEventArgs e) { QuestionCancelled?.Invoke(); CloseQuestionComposer(); }

    internal void SubmitTypedQuestion()
    {
        var text = QuestionInput.Text.Trim();
        if (text.Length == 0) return;
        TypedQuestionSubmitted?.Invoke(text);
        QuestionInput.Clear();
    }

    internal void SetVoiceMode(bool listening)
    {
        VoiceControls.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
        if (!listening) ResetMicMeter();
    }

    internal void ShowConversation(DemoQuestionFlow flow) => Conversation.ItemsSource = flow.History;

    internal void RevealLatestTurn()
    {
        ConversationScroll.ScrollToEnd();
        if (IsActive) QuestionInput.Focus();
    }

    private void OnStopVoiceClick(object sender, RoutedEventArgs e) => StopVoiceRequested?.Invoke();

    private void ResetMicMeter()
    {
        _wavePhase = 0;
        foreach (System.Windows.Shapes.Rectangle bar in MicBars.Children) bar.Height = 4;
        foreach (System.Windows.Shapes.Rectangle bar in VoiceMeter.Children) bar.Height = 4;
    }

    internal void SetMicLevel(int peak)
    {
        // Render the actual measured PCM level, not a prerecorded animation.
        _wavePhase = (_wavePhase + .04 * 3.6) % (2 * Math.PI);
        for (int i = 0; i < MicBars.Children.Count; i++)
        {
            var bar = (System.Windows.Shapes.Rectangle)MicBars.Children[i];
            var visible = (System.Windows.Shapes.Rectangle)VoiceMeter.Children[i];
            var target = ClickyMotion.WaveHeight(i, peak, _wavePhase, Animate);
            visible.Height = ClickyMotion.SmoothHeight(visible.Height, target, Animate);
            bar.Height = ClickyMotion.SmoothHeight(bar.Height, target, Animate);
        }
        PulseGlowWithLevel(peak);
        DancePillLogo(peak);
    }

    internal void SetQuestionStatus(QuestionUiState state, string detail) => Transition(() => SetQuestionStatusCore(state, detail));

    private void SetQuestionStatusCore(QuestionUiState state, string detail)
    {
        var previous = QuestionState;
        QuestionState = state;
        bool thinking = state is QuestionUiState.Thinking or QuestionUiState.Transcribing;
        bool listening = state == QuestionUiState.Listening;
        string label = state switch
        {
            QuestionUiState.Thinking => "Demo thinking",
            QuestionUiState.Transcribing => "Transcribing",
            QuestionUiState.Responding => "Demo response",
            QuestionUiState.FollowUp => "Follow-up",
            _ => state.ToString()
        };

        if (previous != state)
        {
            // Compact processing state keeps the question composer intact until a response arrives.
            if (thinking)
            {
                _hoverTimer.Stop();
                _collapseTimer.Stop();
                ExpandedContent.Visibility = Visibility.Collapsed;
            }
            else if ((previous is QuestionUiState.Thinking or QuestionUiState.Transcribing) && _expanded && !_voiceCaptureActive)
                ExpandedContent.Visibility = Visibility.Visible;
            if (state == QuestionUiState.Responding && previous is QuestionUiState.Thinking or QuestionUiState.Transcribing) Cue(HearlySounds.Cue.Answer);

            // Reuse the Clicky-derived spinner in both compact and expanded surfaces.
            ProcessingIndicator.Visibility = CapsuleSpinner.Visibility = thinking ? Visibility.Visible : Visibility.Collapsed;
            // Follow-up shows just the mark and "Hearly": no "• Follow-up" label (RAjj did not want it).
            // At rest (Ready) the capsule is just the mark and "Hearly" too.
            bool followUp = state == QuestionUiState.FollowUp, markOnly = followUp || state == QuestionUiState.Ready;
            // Busy and status states are just the mark with a spinner or a coloured dot; the word lives in the tooltip.
            TabDot.Visibility = thinking || markOnly ? Visibility.Collapsed : Visibility.Visible;
            BrandText.Visibility = markOnly ? Visibility.Visible : Visibility.Collapsed;
            DockBadge.Width = thinking ? CapsuleSize.BusyWidth : markOnly ? CapsuleSize.IdleWidth : CapsuleSize.StatusWidth;
            foreach (var rotate in new[] { ProcessingRotate, CapsuleRotate })
            {
                rotate.BeginAnimation(Media.RotateTransform.AngleProperty, null);
                rotate.Angle = 0;
                if (thinking && Animate)
                    rotate.BeginAnimation(Media.RotateTransform.AngleProperty,
                        new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(.8))
                        { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            }
        }

        TabState.Text = CapsuleStateText.Text = label;
        bool resting = state is QuestionUiState.Ready or QuestionUiState.FollowUp;
        DockBadge.ToolTip = resting ? null : string.IsNullOrWhiteSpace(detail) || detail == label ? label : $"{label}: {detail}";
        System.Windows.Automation.AutomationProperties.SetName(DockBadge, resting ? "Hearly assistant" : $"Hearly: {label}");
        ListeningText.Text = listening ? (_continuousVoice ? "Hands-free" : "Listening") : label;
        ListeningPill.ToolTip = detail;
        HotkeyLabel.Text = QuestionStatusDetail.Text = detail;
        var color = state switch
        {
            QuestionUiState.Error => Media.Color.FromRgb(255, 106, 92),
            QuestionUiState.Listening or QuestionUiState.Responding => Media.Color.FromRgb(197, 240, 74),
            QuestionUiState.Thinking or QuestionUiState.Transcribing => Media.Color.FromRgb(242, 244, 241),
            _ => Media.Color.FromRgb(166, 173, 168)
        };
        var brush = new Media.SolidColorBrush(color);
        brush.Freeze();
        TabDot.Fill = QuestionStatusDetail.Foreground = HotkeyLabel.Foreground = TabState.Foreground = CapsuleStateText.Foreground = ListeningText.Foreground = brush;
        UpdateGlowFromState();
    }

    internal void SetHotkeyUnavailable(string reason) =>
        SetQuestionStatus(QuestionUiState.Error, $"Alt + X unavailable: {reason}");

    private bool _disappearing;

    /// <summary>True while the capsule is on screen and not on its way out.</summary>
    internal bool IsShownOrShowing => IsVisible && !_disappearing;

    /// <summary>Siri-like entrance: fade in, grow from 0.85 with a slight overshoot, settle 8 px down. GPU-only transforms.</summary>
    internal void AppearAnimated()
    {
        _disappearing = false;
        bool arriving = !IsVisible;
        // While on screen the (transparent) window is always as wide as the widest page, so a page change never
        // resizes it sideways: resizing and re-centring a layered window lands one frame apart and looks like a jump.
        MinWidth = 640;
        if (!IsVisible) { Show(); PlaceAtTopCenter(); }
        if (arriving) { Pop(HearlySounds.PopKind.Open); SoundTiming.Mark("appear-start"); }
        StopCapsuleAnimations();
        BloomGlow();
        IntroLogo();
        if (!Animate) return;
        var settle = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .35 };
        var duration = TimeSpan.FromMilliseconds(260);
        CapsuleRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        CapsuleScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(.85, 1, duration) { EasingFunction = settle });
        CapsuleScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(.85, 1, duration) { EasingFunction = settle });
        CapsuleShift.BeginAnimation(Media.TranslateTransform.YProperty, new DoubleAnimation(-8, 0, duration)
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    /// <summary>Exit: quick ease-in to 0.92 scale and transparent, then the window hides.</summary>
    /// <param name="silent">True when a likely "Hearly" was not confirmed: the capsule goes away without a sound.</param>
    internal void DisappearAnimated(bool silent = false)
    {
        if (!IsVisible || _disappearing) return;
        _hoverGlow = false;
        if (!silent) { Pop(HearlySounds.PopKind.Close); SoundTiming.Mark("disappear-start"); }
        if (!Animate) { Hide(); ApplyGlow(); return; }
        _disappearing = true;
        var duration = TimeSpan.FromMilliseconds(170);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(CapsuleRoot.Opacity, 0, duration) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (!_disappearing) return; // Woken again mid-exit.
            _disappearing = false;
            Hide();
            StopCapsuleAnimations();
            ApplyGlow();
        };
        CapsuleScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, new DoubleAnimation(CapsuleScale.ScaleX, .92, duration) { EasingFunction = ease });
        CapsuleScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, new DoubleAnimation(CapsuleScale.ScaleY, .92, duration) { EasingFunction = ease });
        CapsuleRoot.BeginAnimation(OpacityProperty, fade);
    }

    // ---- State glow -------------------------------------------------------------------------------------------
    // All glow colours live here: close mid-tone neighbours (no neon, no rainbow). Mid-tones, not pale pastels, so the
    // glow reads on light wallpapers as well as dark ones. Appear is a soft green bloom (Hearly's accent), listening a
    // blue-indigo breath, thinking a violet-rose drift.
    private static class GlowPalette
    {
        internal static readonly Media.Color[] Wake = [Rgb(0x7F, 0xC0, 0x3A), Rgb(0xA8, 0xD8, 0x4E), Rgb(0x5F, 0xB8, 0x8A)];
        internal static readonly Media.Color[] Listening = [Rgb(0x4C, 0x7C, 0xF0), Rgb(0x75, 0x5C, 0xE8), Rgb(0x3A, 0xA0, 0xD8)];
        internal static readonly Media.Color[] Thinking = [Rgb(0x86, 0x58, 0xE8), Rgb(0xDC, 0x5E, 0x8C), Rgb(0xB8, 0x55, 0xD0)];
        private static Media.Color Rgb(byte r, byte g, byte b) => Media.Color.FromRgb(r, g, b);
    }

    private enum GlowMode { None, Listening, Thinking }
    private GlowMode _glow;
    private bool _blooming;
    private double _glowLevel = 1;
    // The window is layered (transparent), so WPF renders it in software: cap the glow's frame rate to keep CPU low.
    private const int GlowFrameRate = 30;

    private static T Capped<T>(T timeline) where T : Timeline
    {
        Timeline.SetDesiredFrameRate(timeline, GlowFrameRate);
        return timeline;
    }

    private void SetGlowColors(Media.Color[] colors)
    {
        GlowStopA.Color = colors[0];
        GlowStopB.Color = colors[1];
        GlowStopC.Color = colors[2];
    }

    /// <summary>Matches the glow to whichever capsule shape is showing (compact badge or listening pill).</summary>
    private void FitGlow()
    {
        var target = ListeningPill.Visibility == Visibility.Visible ? ListeningPill : DockBadge;
        bool morphing = MorphSurface.Visibility == Visibility.Visible && MorphSurface.ActualWidth > 0;
        GlowRing.Width = morphing ? MorphSurface.ActualWidth : target.Width;
        GlowRing.Height = morphing ? MorphSurface.ActualHeight : target.Height;
        foreach (var (ring, spill) in new[] { (GlowCore, 1.5), (GlowMid, 4.0), (GlowWide, 7.0), (GlowOuter, 11.0) })
        {
            ring.BorderBrush = GlowBrush;
            ring.CornerRadius = new CornerRadius((morphing ? MorphSurface.CornerRadius.TopLeft : target.CornerRadius.TopLeft) + spill);
        }
    }

    /// <summary>One soft pearl bloom as the capsule springs in (in 220 ms, out over 600 ms), then the state glow
    /// (if any) takes over.</summary>
    private void BloomGlow()
    {
        if (!Animate) { ApplyGlow(); return; }
        _blooming = true;
        FitGlow();
        SetGlowColors(GlowPalette.Wake);
        GlowSpin.BeginAnimation(Media.RotateTransform.AngleProperty, null);
        GlowRing.Visibility = Visibility.Visible;
        var duration = TimeSpan.FromMilliseconds(820);
        var bloom = new DoubleAnimationUsingKeyFrames { Duration = duration };
        bloom.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        bloom.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)),
            new SineEase { EasingMode = EasingMode.EaseOut }));
        bloom.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(duration), new SineEase { EasingMode = EasingMode.EaseInOut }));
        bloom.Completed += (_, _) => { if (!_blooming) return; _blooming = false; ApplyGlow(); };
        var spread = new CubicEase { EasingMode = EasingMode.EaseOut };
        GlowScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, Capped(new DoubleAnimation(.96, 1.03, duration) { EasingFunction = spread }));
        GlowScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, Capped(new DoubleAnimation(.96, 1.06, duration) { EasingFunction = spread }));
        GlowRing.BeginAnimation(OpacityProperty, Capped(bloom));
    }

    private void SetGlowMode(GlowMode mode)
    {
        if (_glow == mode) { FitGlow(); return; }
        _glow = mode;
        if (!_blooming) ApplyGlow();
    }

    // ---- Hover glow ---------------------------------------------------------------------------------------------
    // A soft, still glow in Hearly's green (the appear palette, mid-tones so it reads on light and dark wallpapers)
    // as soon as the cursor is on the capsule, before the panel opens. Weaker than the listening glow (.85).
    private const double HoverGlowOpacity = .5;
    private static readonly TimeSpan HoverGlowIn = TimeSpan.FromMilliseconds(180), HoverGlowOut = TimeSpan.FromMilliseconds(260);
    private bool _hoverGlow;

    /// <summary>Fades the hover glow in or out. A state glow (listening, thinking) or the appear bloom wins over it.
    /// When the panel opens the glow fades out while the shape grows, so it hands over to the panel.</summary>
    private void SetHoverGlow(bool on)
    {
        if (_hoverGlow == on) return;
        _hoverGlow = on;
        if (_glow != GlowMode.None || _blooming || !IsVisible) return;
        if (on) { ShowHoverGlow(fromZero: GlowRing.Visibility != Visibility.Visible); return; }
        if (!Animate) { HideGlowRing(); return; }
        var fade = new DoubleAnimation(0, HoverGlowOut) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        fade.Completed += (_, _) => { if (!_hoverGlow && _glow == GlowMode.None && !_blooming) HideGlowRing(); };
        GlowRing.BeginAnimation(OpacityProperty, Capped(fade));
    }

    private void ShowHoverGlow(bool fromZero)
    {
        FitGlow();
        SetGlowColors(GlowPalette.Wake);
        GlowSpin.BeginAnimation(Media.RotateTransform.AngleProperty, null);
        GlowScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, null);
        GlowScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, null);
        GlowScale.ScaleX = GlowScale.ScaleY = 1;
        GlowRing.Visibility = Visibility.Visible;
        if (!Animate) { GlowRing.BeginAnimation(OpacityProperty, null); GlowRing.Opacity = HoverGlowOpacity; return; }
        if (fromZero) { GlowRing.BeginAnimation(OpacityProperty, null); GlowRing.Opacity = 0; }
        GlowRing.BeginAnimation(OpacityProperty, Capped(new DoubleAnimation(HoverGlowOpacity, HoverGlowIn)
            { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }));
    }

    private void HideGlowRing()
    {
        GlowRing.BeginAnimation(OpacityProperty, null);
        GlowRing.Opacity = 0;
        GlowRing.Visibility = Visibility.Collapsed;
    }

    /// <summary>Starts the steady state glow: a slow cool breath while listening, a warm gradient drifting slowly
    /// around the edge while thinking or answering, nothing otherwise (animations stopped).</summary>
    private void ApplyGlow()
    {
        FitGlow();
        UpdateLogo();
        GlowRing.BeginAnimation(OpacityProperty, null);
        GlowSpin.BeginAnimation(Media.RotateTransform.AngleProperty, null);
        GlowScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, null);
        GlowScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, null);
        GlowScale.ScaleX = GlowScale.ScaleY = _glowLevel = 1;
        if (_glow == GlowMode.None && _hoverGlow && IsVisible && !_expanded)
        {
            // The cursor is still on the capsule after a bloom or a state glow ended: back to the hover glow.
            ShowHoverGlow(fromZero: true);
            return;
        }
        if (_glow == GlowMode.None || !IsVisible)
        {
            GlowRing.Opacity = 0;
            GlowRing.Visibility = Visibility.Collapsed;
            return;
        }
        SetGlowColors(_glow == GlowMode.Listening ? GlowPalette.Listening : GlowPalette.Thinking);
        GlowRing.Visibility = Visibility.Visible;
        if (!Animate) { GlowRing.Opacity = .85; return; }
        if (_glow == GlowMode.Listening)
        {
            // Breathing is driven from the microphone meter tick (PulseGlowWithLevel), so the glow redraws in the
            // same frames as the level bars instead of adding a second animation clock.
            GlowRing.Opacity = .85;
        }
        else
        {
            // A slow drift of the colours around the edge (5.5 s a loop), not a spin; 20 fps is plenty at this speed.
            GlowRing.Opacity = 1;
            var drift = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(5.5)) { RepeatBehavior = RepeatBehavior.Forever };
            Timeline.SetDesiredFrameRate(drift, 20);
            GlowSpin.BeginAnimation(Media.RotateTransform.AngleProperty, drift);
        }
    }

    /// <summary>While listening: a slow 2.2 s breath plus a gentle swell with the real microphone level (already
    /// measured for the bars).</summary>
    private void PulseGlowWithLevel(int peak)
    {
        if (_glow != GlowMode.Listening || _blooming || !Animate) return;
        GlowRing.Opacity = .8 + .2 * Math.Sin(Environment.TickCount64 % 2200 / 2200.0 * 2 * Math.PI);
        double target = 1 + Math.Clamp(peak / 32768.0 * 2.85, 0, 1) * .04;
        _glowLevel += (target - _glowLevel) * (target > _glowLevel ? .5 : .15);
        GlowScale.ScaleX = _glowLevel;
        GlowScale.ScaleY = 1 + (_glowLevel - 1) * 2;
    }

    // ---- Logo motion (the five-bar Signal H mark on the compact capsule) -------------------------------------
    private Media.ScaleTransform[]? _logoBars;
    private bool _logoThinking;
    private Media.ScaleTransform[] LogoBars => _logoBars ??=
        new[] { LogoBar0, LogoBar1, LogoBar2, LogoBar3, LogoBar4 }.Select(b => (Media.ScaleTransform)b.RenderTransform).ToArray();

    // Bar heights of the Signal H mark (24-unit canvas) and how tall each may grow while dancing (stays inside 24).
    private static readonly double[] LogoBase = [4.2, 12.6, 5.2, 12.6, 4.2];
    private static readonly double[] LogoPeak = [12, 21, 15, 21, 12];

    /// <summary>The dance envelope (0..1) of bar <paramref name="i"/> at <paramref name="t"/> seconds into the
    /// entrance: a lively equaliser bounce that fades out over 1.3 s.</summary>
    private static double IntroEnvelope(int i, double t) =>
        t >= 1.3 ? 0 : Math.Pow(1 - t / 1.3, 1.1) * Math.Abs(Math.Sin(2 * Math.PI * (t * 1.9) + i * 0.95));

    /// <summary>Entrance: the five bars dance like an equaliser for ~1.3 s, then settle on the mark, while the
    /// mark itself springs in with the capsule.</summary>
    private void IntroLogo()
    {
        StopLogo();
        if (!Animate) return;
        var bounce = TimeSpan.FromMilliseconds(1300);
        for (int i = 0; i < 5; i++)
        {
            var dance = new DoubleAnimationUsingKeyFrames { Duration = bounce, FillBehavior = FillBehavior.Stop };
            dance.KeyFrames.Add(new EasingDoubleKeyFrame(.25, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            for (int ms = 80; ms <= 1300; ms += 80)
            {
                double height = LogoBase[i] + IntroEnvelope(i, ms / 1000.0) * (LogoPeak[i] - LogoBase[i]);
                dance.KeyFrames.Add(new EasingDoubleKeyFrame(height / LogoBase[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),
                    new SineEase { EasingMode = EasingMode.EaseInOut }));
            }
            dance.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(bounce), new SineEase { EasingMode = EasingMode.EaseOut }));
            LogoBars[i].BeginAnimation(Media.ScaleTransform.ScaleYProperty, Capped(dance));
        }
        var spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .6 };
        var settle = new DoubleAnimation(.7, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = spring, FillBehavior = FillBehavior.Stop };
        LogoScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, Capped(settle));
        LogoScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, Capped(settle.Clone()));
        _logoThinking = _glow == GlowMode.Thinking;
        if (_logoThinking) StartLogoThinking(bounce);
    }

    // ---- Listening: the mark in the listening pill is the microphone meter -------------------------------------
    private Media.ScaleTransform[]? _pillBars;
    private readonly double[] _pillHeights = (double[])LogoBase.Clone();
    private long _listenStarted;
    private static readonly double[] BarWeight = [.75, 1, .9, 1, .75];
    private Media.ScaleTransform[] PillBars => _pillBars ??=
        new[] { PillBar0, PillBar1, PillBar2, PillBar3, PillBar4 }.Select(b => (Media.ScaleTransform)b.RenderTransform).ToArray();

    private void ResetPillLogo()
    {
        _listenStarted = Environment.TickCount64;
        for (int i = 0; i < 5; i++) { _pillHeights[i] = LogoBase[i]; PillBars[i].ScaleY = 1; }
    }

    /// <summary>
    /// One microphone tick (every 40 ms while capturing, so no extra timer): each bar follows the real level with
    /// its own weight and phase, so the mark moves like an equaliser rather than in lock-step; a soft idle sway
    /// keeps it alive when the room is quiet, and it opens with the same short bounce as the entrance.
    /// Attack is quick and release slow, so it never jitters.
    /// </summary>
    private void DancePillLogo(int peak)
    {
        if (!Animate || ListeningPill.Visibility != Visibility.Visible) return;
        double t = (Environment.TickCount64 - _listenStarted) / 1000.0;
        double level = Math.Sqrt(Math.Clamp(peak / 32768.0 * 2.85, 0, 1));
        for (int i = 0; i < 5; i++)
        {
            double sway = .14 * (.5 + .5 * Math.Sin(2 * Math.PI * t * .8 + i * 1.1));
            double voice = level * BarWeight[i] * (.65 + .35 * Math.Sin(2 * Math.PI * t * 2.6 + i * 1.7));
            double energy = Math.Clamp(Math.Max(Math.Max(sway, voice), IntroEnvelope(i, t)), 0, 1);
            double target = LogoBase[i] + energy * (LogoPeak[i] - LogoBase[i]);
            _pillHeights[i] += (target - _pillHeights[i]) * (target > _pillHeights[i] ? .55 : .2);
            PillBars[i].ScaleY = _pillHeights[i] / LogoBase[i];
        }
    }
    /// <summary>Thinking / answering: the bars ripple left to right like a soft signal wave, in time with the
    /// violet glow sweep. Idle: the mark is still. Hidden: nothing runs.</summary>
    private void UpdateLogo()
    {
        bool thinking = _glow == GlowMode.Thinking && IsVisible;
        if (_logoThinking == thinking) return;
        _logoThinking = thinking;
        if (thinking) StartLogoThinking(TimeSpan.Zero);
        else StopLogo();
    }

    private void StartLogoThinking(TimeSpan delay)
    {
        if (!Animate || !IsVisible) return;
        var period = TimeSpan.FromMilliseconds(1200);
        for (int i = 0; i < 5; i++)
        {
            var wave = new DoubleAnimationUsingKeyFrames { Duration = period, RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = delay + TimeSpan.FromMilliseconds(i * 110) };
            var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
            wave.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(0)));
            wave.KeyFrames.Add(new EasingDoubleKeyFrame(i is 1 or 3 ? .45 : 1.6, KeyTime.FromPercent(.4), ease));
            wave.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(.8), ease));
            wave.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromPercent(1)));
            Timeline.SetDesiredFrameRate(wave, 20); // Same 20 fps clock as the glow drift, so both redraw in the same frames.
            LogoBars[i].BeginAnimation(Media.ScaleTransform.ScaleYProperty, wave);
        }
    }

    private void StopLogo()
    {
        foreach (var bar in LogoBars) { bar.BeginAnimation(Media.ScaleTransform.ScaleYProperty, null); bar.ScaleY = 1; }
        LogoScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, null);
        LogoScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, null);
        LogoScale.ScaleX = LogoScale.ScaleY = 1;
    }

    private void StopCapsuleAnimations()
    {
        CapsuleRoot.BeginAnimation(OpacityProperty, null);
        CapsuleScale.BeginAnimation(Media.ScaleTransform.ScaleXProperty, null);
        CapsuleScale.BeginAnimation(Media.ScaleTransform.ScaleYProperty, null);
        CapsuleShift.BeginAnimation(Media.TranslateTransform.YProperty, null);
    }

    internal void PlaceAtTopCenter()
    {
        var workArea = SystemParameters.WorkArea;
        var width = ActualWidth > 0 ? ActualWidth : DockBadge.Width + CapsuleRoot.Margin.Left + CapsuleRoot.Margin.Right;
        Left = workArea.Left + Math.Max(0, (workArea.Width - width) / 2);
        Top = workArea.Top + 8 - CapsuleRoot.Margin.Top; // The capsule itself stays 8 px below the top; the glow margin sits above it.
    }

    private void OnPanelSizeChanged(object sender, SizeChangedEventArgs e) => PlaceAtTopCenter();

    internal void AllowClose() { _hoverTimer.Stop(); _collapseTimer.Stop(); ProcessingRotate.BeginAnimation(Media.RotateTransform.AngleProperty, null); CapsuleRotate.BeginAnimation(Media.RotateTransform.AngleProperty, null); _allowClose = true; }

    private void OnHideClick(object sender, RoutedEventArgs e) { DismissRequested?.Invoke(); SetExpanded(false); }

    private void OnPanelKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            QuestionCancelled?.Invoke();
            CloseQuestionComposer();
            SetExpanded(false);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && QuestionInput.IsKeyboardFocusWithin)
        {
            SubmitTypedQuestion();
            e.Handled = true;
        }
    }

    private void OnPanelClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        DismissRequested?.Invoke();
        SetExpanded(false);
    }
}












