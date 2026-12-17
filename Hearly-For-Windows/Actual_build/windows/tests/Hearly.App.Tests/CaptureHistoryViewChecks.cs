using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Hearly.App;
using Hearly.Listen;

internal static class CaptureHistoryViewChecks
{
    public static void Run()
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // Clicks arrive on the dispatcher in the app; give awaited work the same context here.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var now = DateTimeOffset.UtcNow;
        var frame = new HistoryRow(Guid.NewGuid(), now, "Brave", Size: 348_160);
        var current = new HistoryRow(Guid.NewGuid(), now, "Brave", "Live transcript marker");
        var expired = new HistoryRow(Guid.NewGuid(), now - LocalTranscriptStore.Retention, "Brave", "Expired marker");
        var older = new HistoryRow(Guid.NewGuid(), now - TimeSpan.FromMinutes(90), "Spotify", "Older marker");
        bool saved = true;
        int previewLoads = 0;
        var deleted = new List<Guid>();
        bool clearedAll = false;
        var window = new Window { Width = 520, Height = 360, ShowInTaskbar = false, ShowActivated = false };
        var view = new CaptureHistoryView(
            () => clearedAll ? [] : [.. new[] { current, older, expired }.Where(row => !deleted.Contains(row.Id))],
            () => [frame],
            id =>
            {
                Require(id == frame.Id, "Preview loaded the selected frame");
                previewLoads++;
                return new WriteableBitmap(2, 2, 96, 96, PixelFormats.Bgr32, null);
            },
            id => saved && id == frame.Id,
            window.Close,
            id => { deleted.Add(id); return true; },
            id => { deleted.Add(id); return true; },
            () => clearedAll = true);
        window.Content = view;
        try
        {
            window.Show();
            var transcripts = (ListBox)view.FindName("Transcripts");
            var text = (TextBox)view.FindName("TranscriptText");
            var tabs = (TabControl)view.FindName("Tabs");
            var screenshots = (ListBox)view.FindName("Screenshots");
            var preview = (Image)view.FindName("Preview");
            WaitUntil(() => text.Text == current.Transcript, "Newest transcript is displayed");
            Require(previewLoads == 0, "Opening history does not load screenshot pixels");
            WaitUntil(() => transcripts.Items.Count == 2, "Expired transcript disappears while the view is open");
            var groups = System.Windows.Data.CollectionViewSource.GetDefaultView(transcripts.ItemsSource).Groups;
            Require(groups is { Count: >= 1 } && ((CollectionViewGroup)groups[0]).Name as string == "Last hour",
                "Newest transcript is listed under Last hour");
            Require(HistoryRow.GroupFor(now - TimeSpan.FromMinutes(59), now) == "Last hour" &&
                HistoryRow.GroupFor(now - TimeSpan.FromHours(30), now) is "Yesterday" or "Earlier",
                "Time groups follow the age of each entry");
            transcripts.SelectedItem = current;
            transcripts.UpdateLayout();
            var row = (ListBoxItem)transcripts.ItemContainerGenerator.ContainerFromItem(current);
            var delete = FindChild<Button>(row, "DeleteRow");
            Require(delete is not null, "Each row has a delete button");
            delete!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            WaitUntil(() => transcripts.Items.Count == 1 && deleted.Contains(current.Id) && text.Text == older.Transcript,
                $"Deleting a transcript removes it and shows the next one (count {transcripts.Items.Count}, deleted {deleted.Count}, text {text.Text})");
            tabs.SelectedIndex = 1;
            screenshots.SelectedItem = frame;
            Require(preview.Source is WriteableBitmap && previewLoads == 1, "Selecting a saved frame displays its preview");
            tabs.SelectedIndex = 0;
            Require(preview.Source is null, "Leaving screenshots clears the preview");
            tabs.SelectedIndex = 1;
            Require(preview.Source is WriteableBitmap && previewLoads == 2, "Returning to screenshots restores the selected frame");
            saved = false;
            WaitUntil(() => preview.Source is null, "An evicted frame is cleared while the view is open");
            saved = true;
            screenshots.SelectedItem = null;
            screenshots.SelectedItem = frame;
            Require(preview.Source is WriteableBitmap, "Preview can be opened before closing history");
            ((Button)view.FindName("ClearAllButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Require(((FrameworkElement)view.FindName("ConfirmClear")).Visibility == Visibility.Visible && !clearedAll,
                "Clear all asks before deleting");
            ((Button)view.FindName("ConfirmClearButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            WaitUntil(() => clearedAll && transcripts.Items.Count == 0 && screenshots.Items.Count == 0 && preview.Source is null,
                "Confirming clear all empties both lists");
            screenshots.ItemsSource = new[] { frame };
            screenshots.SelectedItem = frame;
            view.Visibility = Visibility.Collapsed;
            Require(preview.Source is null && text.Text.Length == 0, "Hiding history clears the preview and transcript");
        }
        finally
        {
            window.Close();
            application.Shutdown();
        }
        var store = new LocalTranscriptStore(Path.Combine(Path.GetTempPath(), "Hearly-History-Delete-" + Guid.NewGuid().ToString("N")));
        var chunk = new TranscriptChunk(Guid.NewGuid(), new AudioSource(501, now.UtcDateTime, "Fixture playback"), now - TimeSpan.FromMinutes(5), now - TimeSpan.FromMinutes(4), "Delete me");
        Require(store.Save(chunk) && store.ReadRecent().Count == 1, "A transcript saved in the last hour can be read back");
        Require(store.FileSizes().TryGetValue(chunk.Id, out var bytes) && bytes > 0, "History knows each saved transcript's file size");
        Require(frame.Meta.EndsWith("340 KB") && HistoryRow.FormatSize(1536) == "1.5 KB", "Rows show the file size");
        Require(store.Delete(chunk.Id) && store.ReadRecent().Count == 0, "Deleting a transcript removes it from disk");
        Console.WriteLine("PASS: History transcript display, time groups, delete, clear all, expiry, screenshot selection, tab cleanup, eviction, and close cleanup.");
    }

    private static T? FindChild<T>(DependencyObject parent, string name) where T : FrameworkElement
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match && match.Name == name) return match;
            if (FindChild<T>(child, name) is { } found) return found;
        }
        return null;
    }

    private static void WaitUntil(Func<bool> condition, string description)
    {
        var elapsed = Stopwatch.StartNew();
        while (!condition() && elapsed.Elapsed < TimeSpan.FromSeconds(5))
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(20);
        }
        Require(condition(), description);
    }

    private static void Require(bool passed, string description)
    {
        if (!passed) throw new InvalidOperationException(description);
    }
}
