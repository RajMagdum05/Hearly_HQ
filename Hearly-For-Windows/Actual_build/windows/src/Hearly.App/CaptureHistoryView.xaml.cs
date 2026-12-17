using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Hearly.Listen;
using Wpf = System.Windows.Controls;

namespace Hearly.App;

internal sealed record HistoryRow(Guid Id, DateTimeOffset Time, string Source, string? Transcript = null, long? Size = null)
{
    public string Label => $"{Time.ToLocalTime():MMM d HH:mm:ss}  {Source}";

    /// <summary>First line of the row: what was said, or the app a screenshot came from.</summary>
    public string Title => Transcript is { } text ? Collapse(text) : Source;

    /// <summary>Second line of the row: when, and for a transcript where it was heard.</summary>
    public string Meta => string.Join(" · ", new[] { When(DateTimeOffset.UtcNow), Transcript is null ? null : Source, SizeText }
        .Where(part => !string.IsNullOrEmpty(part)));

    /// <summary>How much disk the saved file takes, e.g. "1.2 KB".</summary>
    public string? SizeText => Size is not { } bytes ? null : FormatSize(bytes);

    internal static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return unit == 0 ? $"{bytes} B" : value.ToString(value < 10 ? "0.0" : "0", CultureInfo.CurrentCulture) + " " + units[unit];
    }

    /// <summary>The time section the row is listed under. Read again whenever the list is regrouped.</summary>
    public string Group => GroupFor(Time, DateTimeOffset.UtcNow);

    public string FullTime => Time.ToLocalTime().ToString("ddd, MMM d · h:mm:ss tt", CultureInfo.CurrentCulture);
    public string Details => SizeText is { } size ? $"{FullTime} · {size}" : FullTime;

    internal static string GroupFor(DateTimeOffset time, DateTimeOffset now)
    {
        if (now - time < TimeSpan.FromHours(1)) return "Last hour";
        var day = time.ToLocalTime().Date;
        var today = now.ToLocalTime().Date;
        if (day == today) return "Today";
        return day == today.AddDays(-1) ? "Yesterday" : "Earlier";
    }

    internal string When(DateTimeOffset now)
    {
        var age = now - Time;
        var local = Time.ToLocalTime();
        if (age < TimeSpan.FromMinutes(1)) return "Just now";
        if (age < TimeSpan.FromHours(1)) return $"{(int)age.TotalMinutes} min ago";
        return local.Date == now.ToLocalTime().Date
            ? local.ToString("h:mm tt", CultureInfo.CurrentCulture)
            : local.ToString("MMM d, h:mm tt", CultureInfo.CurrentCulture);
    }

    private static string Collapse(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public partial class CaptureHistoryView : Wpf.UserControl
{
    private static readonly TimeSpan RegroupInterval = TimeSpan.FromSeconds(30);
    private readonly Func<HistoryRow[]> _readTranscripts, _readScreenshots;
    private readonly Func<Guid, WriteableBitmap?> _loadPreview;
    private readonly Func<Guid, bool> _stillSaved;
    private readonly Func<Guid, bool>? _deleteTranscript, _deleteScreenshot;
    private readonly Action? _deleteAll;
    private readonly Action _close;
    private readonly DispatcherTimer _previewTimer;
    private DateTimeOffset _previewDeadline, _lastRegroup;
    private int _loadVersion;
    private bool _regrouping;

    internal CaptureHistoryView(Func<HistoryRow[]> readTranscripts, Func<HistoryRow[]> readScreenshots,
        Func<Guid, WriteableBitmap?> loadPreview, Func<Guid, bool> stillSaved, Action close,
        Func<Guid, bool>? deleteTranscript = null, Func<Guid, bool>? deleteScreenshot = null, Action? deleteAll = null)
    {
        _readTranscripts = readTranscripts;
        _readScreenshots = readScreenshots;
        _loadPreview = loadPreview;
        _stillSaved = stillSaved;
        _close = close;
        _deleteTranscript = deleteTranscript;
        _deleteScreenshot = deleteScreenshot;
        _deleteAll = deleteAll;
        InitializeComponent();
        ClearAllButton.IsEnabled = deleteAll is not null;
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _previewTimer.Tick += (_, _) => ExpireDisplayedHistory();
        Loaded += (_, _) => UpdateVisibility();
        IsVisibleChanged += (_, _) =>
        {
            if (IsLoaded) UpdateVisibility();
        };
        Unloaded += (_, _) => ResetHistory();
        Tabs.SelectionChanged += (sender, e) =>
        {
            if (!ReferenceEquals(e.Source, Tabs)) return;
            // Tabs are not buttons, so they do not get the app-wide click on their own.
            if (IsLoaded && InputManager.Current.MostRecentInputDevice is MouseDevice or StylusDevice) ClickSounds.Play();
            if (Tabs.SelectedIndex == 0) ClearPreview();
            else ShowScreenshot();
        };
    }

    private void UpdateVisibility()
    {
        if (!IsVisible)
        {
            ResetHistory();
            return;
        }
        if (_previewTimer.IsEnabled) return;
        _previewTimer.Start();
        _ = RefreshAsync();
    }

    private void ResetHistory()
    {
        _loadVersion++;
        _previewTimer.Stop();
        ClearPreview();
        ShowTranscript(null);
        ConfirmClear.Visibility = Visibility.Collapsed;
        Transcripts.ItemsSource = null;
        Screenshots.ItemsSource = null;
    }

    private void ExpireDisplayedHistory()
    {
        var now = DateTimeOffset.UtcNow;
        var cutoff = now - LocalTranscriptStore.Retention;
        if (Transcripts.ItemsSource is HistoryRow[] rows && rows.Length > 0 && rows[^1].Time <= cutoff)
        {
            var selected = Transcripts.SelectedItem as HistoryRow;
            var current = rows.Where(row => row.Time > cutoff).ToArray();
            SetRows(Transcripts, current);
            Transcripts.SelectedItem = current.Contains(selected) ? selected : current.FirstOrDefault();
            UpdateCounts();
        }
        if (now - _lastRegroup >= RegroupInterval) Regroup(now);

        if (Screenshots.SelectedItem is not HistoryRow frame || Preview.Source is null) return;
        try
        {
            if (now < _previewDeadline && _stillSaved(frame.Id)) return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ClearPreview();
            Status.Text = "This frame could not be checked.";
            return;
        }
        ClearPreview();
        Status.Text = "This preview expired or the frame is no longer saved. Refresh to see available frames.";
    }

    /// <summary>"Last hour" and "12 min ago" move with the clock: rebuild the rows so they stay true while open.</summary>
    private void Regroup(DateTimeOffset now)
    {
        _lastRegroup = now;
        _regrouping = true;
        try
        {
            foreach (var list in new[] { Transcripts, Screenshots })
            {
                if (list.ItemsSource is null) continue;
                var selected = list.SelectedItem;
                CollectionViewSource.GetDefaultView(list.ItemsSource)?.Refresh();
                if (selected is not null && !Equals(list.SelectedItem, selected)) list.SelectedItem = selected;
            }
        }
        finally { _regrouping = false; }
    }

    private static void SetRows(Wpf.ListBox list, HistoryRow[]? rows)
    {
        list.ItemsSource = rows;
        if (rows is null) return;
        var view = CollectionViewSource.GetDefaultView(rows);
        if (view is not null && view.GroupDescriptions.Count == 0)
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(HistoryRow.Group)));
    }

    private void UpdateCounts()
    {
        int transcripts = Transcripts.Items.Count, screenshots = Screenshots.Items.Count;
        TranscriptsEmpty.Visibility = transcripts == 0 && Transcripts.ItemsSource is not null ? Visibility.Visible : Visibility.Collapsed;
        ScreenshotsEmpty.Visibility = screenshots == 0 && Screenshots.ItemsSource is not null ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = $"{Count(transcripts, "transcript")} · {Count(screenshots, "screenshot")} · images up to 24 hours · text up to 48 hours";
    }

    private static string Count(int n, string noun) =>
        $"{n.ToString("N0", CultureInfo.CurrentCulture)} {noun}{(n == 1 ? "" : "s")}";

    private async Task RefreshAsync()
    {
        int version = ++_loadVersion;
        Status.Text = "Loading local history…";
        try
        {
            var rows = await Task.Run(() => (_readTranscripts(), _readScreenshots()));
            if (!IsLoaded || !IsVisible || version != _loadVersion) return;
            var transcriptId = (Transcripts.SelectedItem as HistoryRow)?.Id;
            var screenshotId = (Screenshots.SelectedItem as HistoryRow)?.Id;
            _lastRegroup = DateTimeOffset.UtcNow;
            SetRows(Transcripts, rows.Item1);
            SetRows(Screenshots, rows.Item2);
            Transcripts.SelectedItem = rows.Item1.FirstOrDefault(row => row.Id == transcriptId) ?? rows.Item1.FirstOrDefault();
            Screenshots.SelectedItem = rows.Item2.FirstOrDefault(row => row.Id == screenshotId);
            if (Tabs.SelectedIndex == 0 || Screenshots.SelectedItem is null) UpdateCounts();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (IsLoaded && version == _loadVersion) Status.Text = "Local history could not be read.";
        }
    }

    private void RefreshClicked(object sender, RoutedEventArgs e) => _ = RefreshAsync();
    private void CloseClicked(object sender, RoutedEventArgs e) => _close();

    private void TranscriptSelected(object sender, Wpf.SelectionChangedEventArgs e)
    {
        if (!_regrouping) ShowTranscript(Transcripts.SelectedItem as HistoryRow);
    }

    private void ShowTranscript(HistoryRow? row)
    {
        TranscriptText.Text = row?.Transcript ?? "";
        TranscriptSource.Text = row?.Source ?? "";
        TranscriptTime.Text = row?.Details ?? "";
    }

    private void ScreenshotSelected(object sender, Wpf.SelectionChangedEventArgs e)
    {
        if (!_regrouping) ShowScreenshot();
    }

    private void ShowScreenshot()
    {
        ClearPreview();
        if (Tabs.SelectedIndex != 1 || Screenshots.SelectedItem is not HistoryRow row) return;
        try
        {
            Preview.Source = _loadPreview(row.Id);
            PreviewHint.Visibility = Preview.Source is null ? Visibility.Visible : Visibility.Collapsed;
            _previewDeadline = DateTimeOffset.UtcNow + AutomaticScreenHistory.Lifetime;
            Status.Text = Preview.Source is null ? "This frame is no longer available."
                : $"{row.Source} · {row.Details}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Status.Text = "This frame could not be read.";
        }
    }

    private unsafe void ClearPreview()
    {
        PreviewHint.Visibility = Visibility.Visible;
        if (Preview.Source is not WriteableBitmap bitmap) return;
        Preview.Source = null;
        bitmap.Lock();
        try
        {
            new Span<byte>((void*)bitmap.BackBuffer, checked(bitmap.BackBufferStride * bitmap.PixelHeight)).Clear();
            bitmap.AddDirtyRect(new Int32Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
        }
        finally { bitmap.Unlock(); }
    }

    // ---- Delete -------------------------------------------------------------------------------------------------

    private void DeleteRowClicked(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if ((sender as FrameworkElement)?.DataContext is HistoryRow row) _ = DeleteAsync(row);
    }

    private async Task DeleteAsync(HistoryRow row)
    {
        bool transcript = Transcripts.ItemsSource is HistoryRow[] spoken && spoken.Contains(row);
        var list = transcript ? Transcripts : Screenshots;
        var delete = transcript ? _deleteTranscript : _deleteScreenshot;
        if (delete is null || list.ItemsSource is not HistoryRow[] rows) return;
        int version = _loadVersion;
        try
        {
            if (!await Task.Run(() => delete(row.Id)) && !transcript)
            {
                // A screenshot that already expired is gone anyway; anything else failed to delete.
                if (_stillSaved(row.Id)) { Status.Text = "That item could not be deleted."; return; }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (version == _loadVersion) Status.Text = "That item could not be deleted.";
            return;
        }
        if (!IsLoaded || version != _loadVersion || list.ItemsSource is not HistoryRow[] current) return;

        bool wasSelected = Equals(list.SelectedItem, row);
        int index = Array.IndexOf(current, row);
        var remaining = current.Where(item => item != row).ToArray();
        if (!transcript && wasSelected) ClearPreview();
        var keep = wasSelected ? null : list.SelectedItem;
        SetRows(list, remaining);
        list.SelectedItem = keep ?? (wasSelected && transcript && remaining.Length > 0
            ? remaining[Math.Clamp(index, 0, remaining.Length - 1)] : null);
        if (list.SelectedItem is null && transcript) ShowTranscript(null);
        UpdateCounts();
        Status.Text = (transcript ? "Transcript deleted · " : "Screenshot deleted · ") + Status.Text;
    }

    private void ClearAllClicked(object sender, RoutedEventArgs e)
    {
        ConfirmClear.Visibility = Visibility.Visible;
        ConfirmClearButton.Focus();
    }

    private void CancelClearClicked(object sender, RoutedEventArgs e) => ConfirmClear.Visibility = Visibility.Collapsed;

    private async void ConfirmClearClicked(object sender, RoutedEventArgs e)
    {
        if (_deleteAll is not { } deleteAll) return;
        ConfirmClearButton.IsEnabled = false;
        int version = ++_loadVersion;
        try
        {
            await Task.Run(deleteAll);
            if (version != _loadVersion) return;
            ClearPreview();
            ShowTranscript(null);
            SetRows(Transcripts, []);
            SetRows(Screenshots, []);
            UpdateCounts();
            Status.Text = "History cleared · " + Status.Text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = "Some history could not be deleted. Try again.";
            _ = RefreshAsync();
        }
        finally
        {
            ConfirmClearButton.IsEnabled = true;
            ConfirmClear.Visibility = Visibility.Collapsed;
        }
    }
}

public partial class App
{
    private void OpenCaptureHistory()
    {
        if (_panel is null) return;
        if (_panel.SettingsPageContent is CaptureHistoryView) { _panel.Activate(); return; }
        DismissQuestion();
        _visibility?.Wake();
        var view = new CaptureHistoryView(
            () =>
            {
                var sizes = _transcriptStore.FileSizes();
                return _transcriptStore.ReadRecent().OrderByDescending(row => row.StartUtc)
                    .Select(row => new HistoryRow(row.Id, row.StartUtc, row.Source.Label, row.Text,
                        sizes.TryGetValue(row.Id, out var size) ? size : null)).ToArray();
            },
            () => _automaticScreenHistory.Read().OrderByDescending(frame => frame.CapturedAt)
                .Select(frame => new HistoryRow(frame.FrameId, frame.CapturedAt, frame.Target.App.DisplayName,
                    Size: _automaticScreenHistory.SizeOf(frame.FrameId))).ToArray(),
            LoadHistoryPreview, _automaticScreenHistory.ContainsSavedFrame, _panel.HideSettingsPage,
            id => _transcriptStore.Delete(id),
            id =>
            {
                bool removed = _automaticScreenHistory.Delete(id);
                _screenTextIndex?.Delete(id);
                return removed;
            },
            () =>
            {
                _transcriptStore.DeleteAll();
                _screenTextIndex?.DeleteAll();
                if (!_automaticScreenHistory.DeleteAll())
                    throw new IOException("Some saved screenshots could not be deleted.");
            });
        _panel.ShowSettingsPage(view);
    }

    private WriteableBitmap? LoadHistoryPreview(Guid id)
    {
        using var frame = _automaticScreenHistory.Copy(id);
        if (frame is null || !frame.HasPixels || !MemoryMarshal.TryGetArray(frame.Pixels, out var pixels)) return null;
        var bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgr32, null);
        bitmap.WritePixels(new Int32Rect(0, 0, frame.Width, frame.Height),
            pixels.Array!, checked(frame.Width * 4), pixels.Offset);
        return bitmap;
    }
}
