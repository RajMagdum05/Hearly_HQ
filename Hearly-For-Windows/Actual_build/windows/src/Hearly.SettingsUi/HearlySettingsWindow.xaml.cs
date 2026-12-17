using System.ComponentModel;
using System.Windows;

namespace Hearly.SettingsUi;

/// <summary>
/// A ready-made borderless, resizable window around <see cref="SettingsView"/>.
/// Closes after a successful save or a cancel. Closing any other way (Alt+F4, taskbar) counts as cancel.
/// Each event is raised at most once per window.
/// </summary>
public partial class HearlySettingsWindow : Window
{
    private bool _resolved;

    public HearlySettingsWindow(HearlyPreferences initialPreferences, SettingsEnvironment? environment = null, SettingsPage initialPage = SettingsPage.General)
    {
        InitializeComponent();
        View = new SettingsView(initialPreferences, environment, initialPage);
        ViewHost.Content = View;
        View.Saved += OnViewSaved;
        View.Canceled += OnViewCanceled;
    }

    public SettingsView View { get; }

    /// <summary>Forwarded from <see cref="SettingsView.Saved"/>. Reject to keep the window open with an error.</summary>
    public event EventHandler<PreferencesSavedEventArgs>? Saved;

    /// <summary>The window closed without saving.</summary>
    public event EventHandler? Canceled;

    private void OnViewSaved(object? sender, PreferencesSavedEventArgs e)
    {
        Saved?.Invoke(this, e);
        if (e.IsRejected) return;
        _resolved = true;
        // Close after the view finishes committing the draft.
        Dispatcher.BeginInvoke(Close);
    }

    private void OnViewCanceled(object? sender, EventArgs e)
    {
        if (_resolved) return;
        _resolved = true;
        Canceled?.Invoke(this, EventArgs.Empty);
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel || _resolved) return;
        _resolved = true;
        Canceled?.Invoke(this, EventArgs.Empty);
    }
}
