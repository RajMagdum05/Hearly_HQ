using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;

namespace Hearly.SettingsUi;

/// <summary>
/// Hearly's full settings surface: sidebar (General, Shortcuts, Audio, Privacy, About) and a
/// Save / Cancel footer. It edits a draft only. The host persists in its <see cref="Saved"/> handler.
/// Embed it anywhere, or use <see cref="HearlySettingsWindow"/> for a ready-made window.
/// </summary>
public partial class SettingsView : UserControl
{
    /// <summary>Below this width the sidebar shows icons only.</summary>
    public const double CompactWidthThreshold = 700;

    private const double SidebarWidth = 212;
    private const double CompactSidebarWidth = 64;

    private readonly SettingsViewModel _model;
    private readonly IReadOnlyList<NavEntry> _entries =
    [
        new(SettingsPage.General, "General", "", "Preferences", "How the Hearly capsule behaves."),
        new(SettingsPage.Shortcuts, "Shortcuts", "", "Preferences", "One key, three ways to ask."),
        new(SettingsPage.Audio, "Audio", "", "Input and privacy", "The microphone Hearly listens with."),
        new(SettingsPage.Privacy, "Privacy", "", "Input and privacy", "What Hearly captures, and what it keeps."),
        new(SettingsPage.About, "About", "", "Hearly", "Version and acknowledgements."),
        // Listed under "Input and privacy" in the sidebar; last in the enum so existing page numbers stay the same.
        new(SettingsPage.Apps, "Apps", "\uE71D", "Input and privacy", "Apps Hearly can listen to. Switch on the ones you want captured."),
    ];

    /// <summary>Designer and XAML use. Starts from <see cref="HearlyPreferences.Defaults"/>.</summary>
    public SettingsView() : this(HearlyPreferences.Defaults) { }

    public SettingsView(HearlyPreferences initialPreferences, SettingsEnvironment? environment = null, SettingsPage initialPage = SettingsPage.General)
    {
        ArgumentNullException.ThrowIfNull(initialPreferences);
        _model = new SettingsViewModel(initialPreferences, environment ?? new SettingsEnvironment());
        InitializeComponent();
        DataContext = _model;

        var view = new ListCollectionView(_entries.ToList());
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(NavEntry.Group)));
        NavList.ItemsSource = view;

        _model.PropertyChanged += OnModelChanged;
        PreviewKeyDown += OnPreviewKeyDown;
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
        Loaded += (_, _) => FocusSelectedNavItem();

        ShowPage(initialPage, animate: false);
    }

    /// <summary>The user saved. Call <see cref="PreferencesSavedEventArgs.Reject"/> if persisting fails.</summary>
    public event EventHandler<PreferencesSavedEventArgs>? Saved;

    /// <summary>The user cancelled (Cancel, close button or Esc). The draft has been discarded.</summary>
    public event EventHandler? Canceled;

    public event EventHandler? CaptureAppsRequested;

    /// <summary>The host supplies the Apps page content (its app list); the view only places it.</summary>
    public void SetAppsContent(object content) => AppsPageHost.Content = content;

    private void OnCaptureAppsRequested(object sender, RoutedEventArgs e) =>
        CaptureAppsRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The last saved (or initial) values.</summary>
    public HearlyPreferences SavedPreferences => _model.Baseline;

    /// <summary>The values currently shown, including unsaved edits.</summary>
    public HearlyPreferences DraftPreferences => _model.Draft;

    public bool HasUnsavedChanges => _model.IsDirty;

    public SettingsPage CurrentPage => _model.SelectedPage;

    /// <summary>True when page transitions animate: the user's animations preference and Windows animation effects are both on.</summary>
    public bool MotionEnabled => _model.Baseline.EnableAnimations && _model.Environment.SystemAnimationsEnabled;

    internal SettingsViewModel Model => _model;

    public void Navigate(SettingsPage page) => ShowPage(page, MotionEnabled);

    /// <summary>Raises <see cref="Saved"/> with the draft. Returns false when nothing changed or the host rejected it.</summary>
    public bool Save()
    {
        if (!_model.IsDirty) return false;
        var args = new PreferencesSavedEventArgs(_model.Draft);
        Saved?.Invoke(this, args);
        if (args.IsRejected)
        {
            _model.SetNotice(args.RejectionMessage, isError: true);
            return false;
        }
        _model.Commit();
        _model.SetNotice("Saved", isError: false);
        return true;
    }

    /// <summary>Discards the draft and raises <see cref="Canceled"/>.</summary>
    public void Cancel()
    {
        _model.Revert();
        _model.SetNotice(null, false);
        Canceled?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Shows a host message in the footer, for example "Settings could not be read. Defaults are in use."</summary>
    public void ShowNotice(string message, bool isError = false) => _model.SetNotice(message, isError);

    /// <summary>Replaces the saved values and discards any draft, for a host that reuses the view.</summary>
    public void Reset(HearlyPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        _model.Reset(preferences);
        _model.SetNotice(null, false);
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.SelectedPage) && !Equals(NavList.SelectedValue, _model.SelectedPage))
            NavList.SelectedValue = _model.SelectedPage;
    }

    private void OnNavSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NavList.SelectedValue is SettingsPage page && page != _model.SelectedPage)
            ShowPage(page, MotionEnabled);
    }

    private void ShowPage(SettingsPage page, bool animate)
    {
        _model.SelectedPage = page;
        NavList.SelectedValue = page;
        var entry = _entries.First(x => x.Page == page);
        HeaderGlyph.Text = entry.Glyph;
        HeaderTitle.Text = entry.Label;
        HeaderSubtitle.Text = entry.Subtitle;

        foreach (var (candidate, element) in PageElements())
            element.Visibility = candidate == page ? Visibility.Visible : Visibility.Collapsed;
        ContentScroller.ScrollToTop();
        AnimatePageIn(animate);
    }

    internal IEnumerable<(SettingsPage Page, FrameworkElement Element)> PageElements()
    {
        yield return (SettingsPage.General, GeneralPage);
        yield return (SettingsPage.Shortcuts, ShortcutsPage);
        yield return (SettingsPage.Audio, AudioPage);
        yield return (SettingsPage.Privacy, PrivacyPage);
        yield return (SettingsPage.About, AboutPage);
        yield return (SettingsPage.Apps, AppsPage);
    }

    // §7: content rises 6 px and fades in with spring.smooth. Reduced motion: no movement, 120 ms fade.
    private void AnimatePageIn(bool animate)
    {
        PageHost.BeginAnimation(OpacityProperty, null);
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, null);
        if (!animate)
        {
            bool systemMotionOff = !_model.Environment.SystemAnimationsEnabled || !_model.Baseline.EnableAnimations;
            if (systemMotionOff && IsLoaded)
                PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            else
                PageHost.Opacity = 1;
            PageShift.Y = 0;
            return;
        }
        var spring = SpringEase.Smooth();
        var duration = TimeSpan.FromSeconds(spring.DurationSeconds);
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(200))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
        PageShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty, new DoubleAnimation(6, 0, duration) { EasingFunction = spring });
    }

    private void ApplyLayout(double width)
    {
        bool compact = width < CompactWidthThreshold;
        _model.IsSidebarCompact = compact;
        SidebarColumn.Width = new GridLength(compact ? CompactSidebarWidth : SidebarWidth);
        BrandText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        SidebarHint.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (HandleShortcut(key, Keyboard.Modifiers)) e.Handled = true;
    }

    /// <summary>
    /// Settings keyboard shortcuts: Esc cancels, Ctrl+S saves, Ctrl+Tab / Ctrl+Shift+Tab and
    /// Ctrl+PageDown / Ctrl+PageUp cycle pages, Ctrl+1..5 jump to a page. Returns true when handled.
    /// </summary>
    internal bool HandleShortcut(Key key, ModifierKeys modifiers)
    {
        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            if (Keyboard.FocusedElement is ComboBox { IsDropDownOpen: true }) return false;
            Cancel();
            return true;
        }
        if (key == Key.S && modifiers == ModifierKeys.Control)
        {
            Save();
            return true;
        }
        bool ctrl = modifiers.HasFlag(ModifierKeys.Control) && !modifiers.HasFlag(ModifierKeys.Alt);
        if (ctrl && (key == Key.Tab || key is Key.PageDown or Key.PageUp))
        {
            bool back = modifiers.HasFlag(ModifierKeys.Shift) || key == Key.PageUp;
            var order = SidebarOrder();
            int count = order.Count;
            int index = (order.IndexOf(_model.SelectedPage) + (back ? count - 1 : 1)) % count;
            Navigate(order[index]);
            FocusSelectedNavItem();
            return true;
        }
        if (modifiers == ModifierKeys.Control && key >= Key.D1 && key < Key.D1 + _entries.Count)
        {
            Navigate(SidebarOrder()[key - Key.D1]);
            FocusSelectedNavItem();
            return true;
        }
        return false;
    }

    // Pages in the order the sidebar shows them (grouped), which keyboard shortcuts follow.
    private List<SettingsPage> SidebarOrder() =>
        _entries.GroupBy(e => e.Group).SelectMany(g => g).Select(e => e.Page).ToList();

    internal void FocusSelectedNavItem()
    {
        NavList.UpdateLayout();
        if (NavList.ItemContainerGenerator.ContainerFromItem(NavList.SelectedItem) is ListBoxItem item)
            item.Focus();
    }

    private void OnSaveClick(object sender, RoutedEventArgs e) => Save();

    private void OnCancelClick(object sender, RoutedEventArgs e) => Cancel();

    private void OnOpenSoundSettings(object sender, RoutedEventArgs e) => _model.Environment.OpenSystemSettings(SystemSettingsLauncher.Sound);

    private void OnOpenMicrophonePrivacy(object sender, RoutedEventArgs e) => _model.Environment.OpenSystemSettings(SystemSettingsLauncher.MicrophonePrivacy);

    private void OnDragAreaMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.ButtonState != MouseButtonState.Pressed) return;
        if (Window.GetWindow(this) is { } window && window.WindowStyle == WindowStyle.None)
        {
            try { window.DragMove(); }
            catch (InvalidOperationException) { }
        }
    }
}
