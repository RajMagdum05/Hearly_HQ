using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Hearly.SettingsUi;

/// <summary>Draft state for one settings session. Nothing here touches disk.</summary>
internal sealed class SettingsViewModel : INotifyPropertyChanged
{
    private HearlyPreferences _baseline;
    private bool _expandOnHover;
    private bool _openPanelOnLaunch;
    private bool _enableAnimations;
    private bool _playSounds;
    private bool _playClickSounds;
    private bool _startWithWindows;
    private bool _allowVisualUploads;
    private SettingsPage _selectedPage;
    private bool _isSidebarCompact;
    private string? _notice;
    private bool _noticeIsError;

    public SettingsViewModel(HearlyPreferences initial, SettingsEnvironment environment)
    {
        Environment = environment;
        _baseline = initial;
        Load(initial);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public SettingsEnvironment Environment { get; }

    public IReadOnlyList<SettingsPage> Pages { get; } = Enum.GetValues<SettingsPage>();

    public bool ExpandOnHover { get => _expandOnHover; set => SetDraft(ref _expandOnHover, value); }
    public bool OpenPanelOnLaunch { get => _openPanelOnLaunch; set => SetDraft(ref _openPanelOnLaunch, value); }
    public bool EnableAnimations { get => _enableAnimations; set => SetDraft(ref _enableAnimations, value); }
    public bool PlaySounds { get => _playSounds; set => SetDraft(ref _playSounds, value); }
    public bool PlayClickSounds { get => _playClickSounds; set => SetDraft(ref _playClickSounds, value); }
    public bool StartWithWindows { get => _startWithWindows; set => SetDraft(ref _startWithWindows, value); }

    public bool AllowVisualUploads { get => _allowVisualUploads; set => SetDraft(ref _allowVisualUploads, value); }

    public SettingsPage SelectedPage
    {
        get => _selectedPage;
        set { if (_selectedPage != value) { _selectedPage = value; Raise(); } }
    }

    public bool IsSidebarCompact
    {
        get => _isSidebarCompact;
        set { if (_isSidebarCompact != value) { _isSidebarCompact = value; Raise(); Raise(nameof(ShowGroupHeaders)); } }
    }

    public bool ShowGroupHeaders => !IsSidebarCompact;

    /// <summary>Footer line: a host notice when one is set, otherwise the change summary.</summary>
    public string StatusLine => _notice ?? ChangeSummary;
    public bool HasErrorNotice => _notice is not null && _noticeIsError;

    public void SetNotice(string? message, bool isError)
    {
        _notice = string.IsNullOrWhiteSpace(message) ? null : message;
        _noticeIsError = isError && _notice is not null;
        Raise(nameof(StatusLine));
        Raise(nameof(HasErrorNotice));
    }

    public HearlyPreferences Baseline => _baseline;
    public HearlyPreferences Draft => new(ExpandOnHover, OpenPanelOnLaunch, EnableAnimations, PlaySounds, StartWithWindows, AllowVisualUploads, PlayClickSounds);
    public bool IsDirty => Draft != _baseline;
    public string ChangeSummary => IsDirty ? "Unsaved changes" : "No changes";

    public string VersionText => string.IsNullOrWhiteSpace(Environment.AppVersion) ? "Development build" : $"Version {Environment.AppVersion}";
    public bool ShowSystemMotionNote => !Environment.SystemAnimationsEnabled;

    /// <summary>Accept the draft as the new baseline (after the host received it).</summary>
    public HearlyPreferences Commit()
    {
        _baseline = Draft;
        RaiseDirty();
        return _baseline;
    }

    /// <summary>Discard the draft.</summary>
    public void Revert() => Load(_baseline);

    /// <summary>Replace the baseline, for a host that reopens the view with fresh values.</summary>
    public void Reset(HearlyPreferences preferences)
    {
        _baseline = preferences;
        Load(preferences);
    }

    private void Load(HearlyPreferences p)
    {
        _expandOnHover = p.ExpandOnHover;
        _openPanelOnLaunch = p.OpenPanelOnLaunch;
        _enableAnimations = p.EnableAnimations;
        _playSounds = p.PlaySounds;
        _playClickSounds = p.PlayClickSounds;
        _startWithWindows = p.StartWithWindows;
        _allowVisualUploads = p.AllowVisualUploads;
        Raise(nameof(AllowVisualUploads));
        Raise(nameof(ExpandOnHover));
        Raise(nameof(OpenPanelOnLaunch));
        Raise(nameof(EnableAnimations));
        Raise(nameof(PlaySounds));
        Raise(nameof(PlayClickSounds));
        Raise(nameof(StartWithWindows));
        RaiseDirty();
    }

    private void SetDraft(ref bool field, bool value, [CallerMemberName] string? name = null)
    {
        if (field == value) return;
        field = value;
        Raise(name);
        SetNotice(null, false); // an edit supersedes any earlier save message
        RaiseDirty();
    }

    private void RaiseDirty()
    {
        Raise(nameof(IsDirty));
        Raise(nameof(ChangeSummary));
        Raise(nameof(StatusLine));
    }

    private void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
