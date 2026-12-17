using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Hearly.SettingsUi;

internal static class Program
{
    private static int _passed;

    [STAThread]
    private static int Main(string[] args)
    {
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "test";
        return mode switch
        {
            "preview" => Preview.Run(args.Length > 1 && Enum.TryParse<SettingsPage>(args[1], true, out var p) ? p : SettingsPage.General),
            "screenshots" => Screenshots(args.Length > 1 ? args[1] : Path.Combine(AppContext.BaseDirectory, "screenshots")),
            _ => RunTests(),
        };
    }

    private static int RunTests()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            ContractTests();
            DraftSaveCancelTests();
            NavigationTests();
            KeyboardTests();
            TruthfulnessTests();
            WindowAndResizeTests();
            MotionAndAboutTests();
            Console.WriteLine($"\nAll {_passed} checks passed.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message.StartsWith("FAIL") ? ex.Message : "FAIL: unexpected " + ex);
            return 1;
        }
        finally
        {
            app.Shutdown();
        }
    }

    // ---------- helpers ----------

    private static void Test(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException($"FAIL: {name}");
        _passed++;
        Console.WriteLine($"PASS: {name}");
    }

    private static T Find<T>(FrameworkElement root, string name) where T : class =>
        root.FindName(name) as T ?? throw new InvalidOperationException($"FAIL: element {name} missing");

    private static readonly SettingsEnvironment QuietEnvironment = new()
    {
        SystemAnimationsEnabled = true,
        OpenSystemSettings = _ => { },
    };

    private static SettingsView Make(HearlyPreferences prefs, SettingsEnvironment? env = null, SettingsPage page = SettingsPage.General)
    {
        var view = new SettingsView(prefs, env, page);
        Pump();
        return view;
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }

    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var nested in LogicalDescendants(child)) yield return nested;
        }
    }

    private static string AllText(DependencyObject root) =>
        string.Join(" | ", LogicalDescendants(root).OfType<TextBlock>().Select(t => t.Text));

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static HearlySettingsWindow ShowOffscreen(HearlyPreferences prefs, SettingsEnvironment? env = null, bool activate = false)
    {
        var window = new HearlySettingsWindow(prefs, env ?? QuietEnvironment)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -30000,
            Top = -30000,
            ShowActivated = activate,
            ShowInTaskbar = false,
        };
        window.Show();
        window.UpdateLayout();
        Pump();
        return window;
    }

    // ---------- tests ----------

    private static void ContractTests()
    {
        Test(HearlyPreferences.Defaults == new HearlyPreferences(true, true, true), "Defaults match Hearly.App (hover, launch, animations all on)");
        var custom = new HearlyPreferences(ExpandOnHover: false, OpenPanelOnLaunch: true, EnableAnimations: false);
        var view = Make(custom, QuietEnvironment);
        Test(Find<CheckBox>(view, "ExpandOnHoverToggle").IsChecked == false
             && Find<CheckBox>(view, "OpenPanelOnLaunchToggle").IsChecked == true
             && Find<CheckBox>(view, "EnableAnimationsToggle").IsChecked == false,
            "Initial preference values appear in the General toggles");
        Test(view.SavedPreferences == custom && view.DraftPreferences == custom && !view.HasUnsavedChanges, "Initial values are the saved baseline, nothing dirty");
        Test(!Find<Button>(view, "SaveButton").IsEnabled && Find<TextBlock>(view, "StatusText").Text == "No changes", "Save is disabled until something changes");
        Test(!view.Save(), "Save with no changes is a no-op");
    }

    private static void DraftSaveCancelTests()
    {
        var view = Make(HearlyPreferences.Defaults, QuietEnvironment);
        var saved = new List<HearlyPreferences>();
        int canceled = 0;
        view.Saved += (_, e) => saved.Add(e.Preferences);
        view.Canceled += (_, _) => canceled++;

        Find<CheckBox>(view, "ExpandOnHoverToggle").IsChecked = false;
        Test(view.HasUnsavedChanges && Find<Button>(view, "SaveButton").IsEnabled && Find<TextBlock>(view, "StatusText").Text == "Unsaved changes",
            "Toggling a preference marks the draft dirty and enables Save");
        Find<CheckBox>(view, "ExpandOnHoverToggle").IsChecked = true;
        Test(!view.HasUnsavedChanges, "Toggling back to the saved value clears the dirty state");

        Find<CheckBox>(view, "ExpandOnHoverToggle").IsChecked = false;
        Find<CheckBox>(view, "EnableAnimationsToggle").IsChecked = false;
        Click(Find<Button>(view, "SaveButton"));
        Test(saved.Count == 1 && saved[0] == new HearlyPreferences(false, true, false), "Save button raises Saved with the full edited preference set");
        Test(!view.HasUnsavedChanges && view.SavedPreferences == saved[0] && Find<TextBlock>(view, "StatusText").Text == "Saved",
            "After a save the edited values become the new baseline");

        Find<CheckBox>(view, "OpenPanelOnLaunchToggle").IsChecked = false;
        Click(Find<Button>(view, "CancelButton"));
        Test(canceled == 1 && saved.Count == 1, "Cancel raises Canceled and never Saved");
        Test(view.DraftPreferences == saved[0] && Find<CheckBox>(view, "OpenPanelOnLaunchToggle").IsChecked == true, "Cancel discards the draft back to the last saved values");

        var rejecting = Make(HearlyPreferences.Defaults, QuietEnvironment);
        rejecting.Saved += (_, e) => e.Reject("Settings could not be saved. Try again.");
        Find<CheckBox>(rejecting, "OpenPanelOnLaunchToggle").IsChecked = false;
        Test(!rejecting.Save() && rejecting.HasUnsavedChanges && rejecting.Model.HasErrorNotice
             && Find<TextBlock>(rejecting, "StatusText").Text == "Settings could not be saved. Try again.",
            "Host rejection keeps the edits and shows the error truthfully");
        Find<CheckBox>(rejecting, "OpenPanelOnLaunchToggle").IsChecked = true;
        Test(!rejecting.Model.HasErrorNotice && Find<TextBlock>(rejecting, "StatusText").Text == "No changes", "A new edit clears a stale error");

        rejecting.ShowNotice("Settings could not be read. Defaults are in use.", isError: true);
        Test(Find<TextBlock>(rejecting, "StatusText").Text.StartsWith("Settings could not be read"), "Host can show a startup notice");
        rejecting.Reset(new HearlyPreferences(false, false, false));
        Test(rejecting.SavedPreferences == new HearlyPreferences(false, false, false) && Find<CheckBox>(rejecting, "ExpandOnHoverToggle").IsChecked == false,
            "Reset replaces the baseline for a reused view");
    }

    private static void NavigationTests()
    {
        var view = Make(HearlyPreferences.Defaults, QuietEnvironment);
        var pages = Enum.GetValues<SettingsPage>();
        Test(pages.Select(p => p.ToString()).SequenceEqual(["General", "Shortcuts", "Audio", "Privacy", "About", "Apps"]), "Pages are General, Shortcuts, Audio, Privacy, About, Apps");
        var nav = Find<ListBox>(view, "NavList");
        Test(nav.Items.Count == 6 && nav.SelectedValue is SettingsPage.General && view.CurrentPage == SettingsPage.General, "Sidebar lists six pages and starts on General");

        foreach (var page in pages)
        {
            view.Navigate(page);
            var visible = view.PageElements().Where(x => x.Element.Visibility == Visibility.Visible).Select(x => x.Page).ToList();
            Test(visible.SequenceEqual([page]) && Find<TextBlock>(view, "HeaderTitle").Text == page.ToString() && Equals(nav.SelectedValue, page),
                $"Navigate({page}) shows only that page, titles it and selects it in the sidebar");
        }

        nav.SelectedValue = SettingsPage.Privacy;
        Test(view.CurrentPage == SettingsPage.Privacy && Find<StackPanel>(view, "PrivacyPage").Visibility == Visibility.Visible, "Choosing a sidebar item switches page");

        var opened = Make(HearlyPreferences.Defaults, QuietEnvironment, SettingsPage.Shortcuts);
        Test(opened.CurrentPage == SettingsPage.Shortcuts && Find<StackPanel>(opened, "ShortcutsPage").Visibility == Visibility.Visible, "Host can open settings on a specific page");
    }

    private static void KeyboardTests()
    {
        var view = Make(HearlyPreferences.Defaults, QuietEnvironment);
        Test(view.HandleShortcut(Key.Tab, ModifierKeys.Control) && view.CurrentPage == SettingsPage.Shortcuts, "Ctrl+Tab moves to the next page");
        Test(view.HandleShortcut(Key.Tab, ModifierKeys.Control | ModifierKeys.Shift) && view.CurrentPage == SettingsPage.General, "Ctrl+Shift+Tab moves back");
        Test(view.HandleShortcut(Key.PageUp, ModifierKeys.Control) && view.CurrentPage == SettingsPage.About, "Ctrl+PageUp wraps from General to About");
        Test(view.HandleShortcut(Key.PageDown, ModifierKeys.Control) && view.CurrentPage == SettingsPage.General, "Ctrl+PageDown wraps from About to General");
        Test(view.HandleShortcut(Key.D3, ModifierKeys.Control) && view.CurrentPage == SettingsPage.Audio, "Ctrl+3 jumps to Audio");
        Test(!view.HandleShortcut(Key.X, ModifierKeys.Alt), "Alt+X is left to the host's global shortcut");

        int saves = 0, cancels = 0;
        view.Saved += (_, _) => saves++;
        view.Canceled += (_, _) => cancels++;
        Find<CheckBox>(view, "EnableAnimationsToggle").IsChecked = false;
        Test(view.HandleShortcut(Key.S, ModifierKeys.Control) && saves == 1 && !view.HasUnsavedChanges, "Ctrl+S saves");
        Find<CheckBox>(view, "EnableAnimationsToggle").IsChecked = true;
        Test(view.HandleShortcut(Key.Escape, ModifierKeys.None) && cancels == 1 && view.DraftPreferences.EnableAnimations == false, "Esc cancels and reverts");

        // Real routed input in a live (offscreen, activated) window.
        var window = ShowOffscreen(HearlyPreferences.Defaults, activate: true);
        window.Activate();
        Pump();
        var live = window.View;
        var nav = Find<ListBox>(live, "NavList");
        live.FocusSelectedNavItem();
        Pump();
        var focused = Keyboard.FocusedElement as ListBoxItem;
        Test(focused is not null && Equals(focused.Content is NavEntry e ? e.Page : (SettingsPage?)null, SettingsPage.General), "Sidebar item has keyboard focus on open");
        var source = PresentationSource.FromVisual(live)!;
        focused!.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Down) { RoutedEvent = Keyboard.KeyDownEvent });
        Pump();
        Test(live.CurrentPage == SettingsPage.Shortcuts && Equals(nav.SelectedValue, SettingsPage.Shortcuts), "Down arrow in the sidebar moves to the next page");
        (Keyboard.FocusedElement as UIElement)!.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.End) { RoutedEvent = Keyboard.KeyDownEvent });
        Pump();
        Test(live.CurrentPage == SettingsPage.About, "End jumps to the last page");

        live.Navigate(SettingsPage.General);
        var toggles = new[] { "ExpandOnHoverToggle", "OpenPanelOnLaunchToggle", "EnableAnimationsToggle" }.Select(n => Find<CheckBox>(live, n)).ToList();
        Test(toggles.All(t => t.Focusable && t.IsTabStop && t.IsEnabled && KeyboardNavigation.GetIsTabStop(t)), "General toggles are reachable with Tab");
        toggles[0].Focus();
        Pump();
        bool before = toggles[0].IsChecked == true;
        toggles[0].RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space) { RoutedEvent = Keyboard.KeyDownEvent });
        toggles[0].RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Space) { RoutedEvent = Keyboard.KeyUpEvent });
        Pump();
        Test(toggles[0].IsChecked == !before && live.HasUnsavedChanges, "Space toggles a focused switch");

        bool canceled = false;
        window.Canceled += (_, _) => canceled = true;
        live.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Pump();
        Test(canceled && !window.IsVisible, "Esc in the live window cancels and closes it");
    }

    private static void TruthfulnessTests()
    {
        var opened = new List<string>();
        var env = new SettingsEnvironment { SystemAnimationsEnabled = true, OpenSystemSettings = opened.Add };
        var view = Make(HearlyPreferences.Defaults, env);

        string shortcuts = AllText(Find<StackPanel>(view, "ShortcutsPage"));
        Test(new[] { "Tap", "Hold", "Double tap", "Alt", "X", "Esc" }.All(shortcuts.Contains), "Shortcuts page shows Alt+X tap, hold and double tap, plus Esc");

        var all = LogicalDescendants(view).OfType<FrameworkElement>().ToList();
        var unavailableControls = all.OfType<Control>().Where(c => Equals(c.Tag, "Unavailable")).ToList();
        var chips = all.OfType<Border>().Where(b => Equals(b.Tag, "Unavailable")).ToList();
        Test(unavailableControls.Count == 6 && unavailableControls.All(c => !c.IsEnabled), "All six unimplemented controls are disabled");
        Test(chips.Count == unavailableControls.Count && chips.All(c => AllText(c) == "Not available yet"), "Each unimplemented control is labeled 'Not available yet'");
        Test(unavailableControls.All(c => System.Windows.Automation.AutomationProperties.GetName(c).EndsWith("not available yet")), "Screen readers hear that unimplemented controls are unavailable");
        Test(unavailableControls.OfType<CheckBox>().All(c => c.IsChecked == false), "Unimplemented switches never show as on");

        string audio = AllText(Find<StackPanel>(view, "AudioPage"));
        string privacy = AllText(Find<StackPanel>(view, "PrivacyPage"));
        Test(audio.Contains("60 seconds") && audio.Contains("Windows default input device"), "Audio states the real 60 s limit and default-device behaviour");
        Test(privacy.Contains("processed locally by default") && privacy.Contains("Gnani or Groq") && privacy.Contains("window title") && privacy.Contains("256 MiB") && privacy.Contains("24 hours") && privacy.Contains("disk space is low") &&
            privacy.Contains("48 hours") && privacy.Contains("amber"), "Privacy states what is captured and kept");

        Click(Find<Button>(view, "OpenSoundSettingsButton"));
        Click(Find<Button>(view, "OpenMicPrivacyButton"));
        Test(opened.SequenceEqual(["ms-settings:sound", "ms-settings:privacy-microphone"]), "Audio and Privacy buttons open the matching Windows Settings pages");
        bool rejected = false;
        try { typeof(SettingsView).Assembly.GetType("Hearly.SettingsUi.SystemSettingsLauncher")!.GetMethod("Open")!.Invoke(null, ["https://example.com"]); }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException is ArgumentException) { rejected = true; }
        Test(rejected, "Launcher refuses anything but ms-settings: pages");

        var refs = typeof(SettingsView).Assembly.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();
        Test(!refs.Any(r => r.StartsWith("Hearly.", StringComparison.Ordinal) || r.Contains("NAudio") || r.Contains("Http") || r.Contains("Net.Sockets")),
            "Component references no Hearly audio projects, network or third-party packages");
    }

    private static void WindowAndResizeTests()
    {
        var window = ShowOffscreen(HearlyPreferences.Defaults);
        var view = window.View;
        Test(window.MinWidth == 560 && window.MinHeight == 460 && window.ResizeMode == ResizeMode.CanResize, "Window is resizable with a sensible minimum");

        window.Width = 900; window.UpdateLayout(); Pump();
        Test(!view.Model.IsSidebarCompact && Find<ColumnDefinition>(view, "SidebarColumn").Width.Value == 212 && Find<StackPanel>(view, "BrandText").Visibility == Visibility.Visible,
            "Wide window shows the full sidebar");
        window.Width = 620; window.UpdateLayout(); Pump();
        Test(view.Model.IsSidebarCompact && Find<ColumnDefinition>(view, "SidebarColumn").Width.Value == 64 && Find<StackPanel>(view, "BrandText").Visibility == Visibility.Collapsed,
            "Narrow window collapses the sidebar to icons");
        window.Width = 300; window.UpdateLayout(); Pump();
        Test(window.ActualWidth >= 560, "Window cannot shrink below its minimum width");

        window.Width = 800; window.Height = 460; view.Navigate(SettingsPage.Privacy); window.UpdateLayout(); Pump();
        var scroller = Find<ScrollViewer>(view, "ContentScroller");
        Test(scroller.ScrollableHeight > 0 && Find<Button>(view, "SaveButton").IsVisible, "Short window scrolls the page while the footer stays visible");
        window.Height = 1100; window.UpdateLayout(); Pump();
        Test(Find<Grid>(view, "PageHost").ActualWidth <= 640.5, "Content keeps a readable maximum width on large windows");

        int saves = 0;
        window.Saved += (_, _) => saves++;
        Find<CheckBox>(view, "OpenPanelOnLaunchToggle").IsChecked = false;
        Click(Find<Button>(view, "SaveButton"));
        Pump();
        Test(saves == 1 && !window.IsVisible, "Saving closes the window after raising Saved once");

        var rejecting = ShowOffscreen(HearlyPreferences.Defaults);
        rejecting.Saved += (_, e) => e.Reject("Disk is full.");
        Find<CheckBox>(rejecting.View, "OpenPanelOnLaunchToggle").IsChecked = false;
        rejecting.View.Save();
        Pump();
        Test(rejecting.IsVisible && rejecting.View.HasUnsavedChanges, "A rejected save keeps the window open with the edits");
        int cancels = 0;
        rejecting.Canceled += (_, _) => cancels++;
        rejecting.Close();
        Pump();
        Test(cancels == 1, "Closing the window any other way counts as Cancel");

        var closeButton = ShowOffscreen(HearlyPreferences.Defaults);
        int closeCancels = 0;
        closeButton.Canceled += (_, _) => closeCancels++;
        Click(Find<Button>(closeButton.View, "CloseButton"));
        Pump();
        Test(closeCancels == 1 && !closeButton.IsVisible, "Close button cancels exactly once");
    }

    private static void MotionAndAboutTests()
    {
        Test(Make(HearlyPreferences.Defaults, QuietEnvironment).MotionEnabled, "Page motion on when the preference and Windows effects are on");
        Test(!Make(HearlyPreferences.Defaults with { EnableAnimations = false }, QuietEnvironment).MotionEnabled, "Page motion off when the user turned animations off");
        var reduced = Make(HearlyPreferences.Defaults, new SettingsEnvironment { SystemAnimationsEnabled = false, OpenSystemSettings = _ => { } });
        Test(!reduced.MotionEnabled && Find<Border>(reduced, "SystemMotionNote").Visibility == Visibility.Visible, "Windows reduced motion is respected and explained");
        Test(Find<Border>(Make(HearlyPreferences.Defaults, QuietEnvironment), "SystemMotionNote").Visibility == Visibility.Collapsed, "No reduced-motion note when Windows effects are on");

        var dev = Make(HearlyPreferences.Defaults, QuietEnvironment);
        var versioned = Make(HearlyPreferences.Defaults, new SettingsEnvironment { AppVersion = "0.4.0", OpenSystemSettings = _ => { } });
        Test(Find<TextBlock>(dev, "VersionText").Text == "Development build" && Find<TextBlock>(versioned, "VersionText").Text == "Version 0.4.0", "About shows the host's version, or says it is a development build");
        Test(AllText(Find<StackPanel>(dev, "AboutPage")).Contains("MIT License"), "About credits the MIT-licensed Clicky code");
    }

    // ---------- screenshots ----------

    private static int Screenshots(string directory)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Directory.CreateDirectory(directory);
        void Shoot(HearlySettingsWindow w, string name)
        {
            w.UpdateLayout();
            var until = DateTime.UtcNow.AddMilliseconds(600); // let the page transition finish
            while (DateTime.UtcNow < until) { Pump(); Thread.Sleep(15); }
            var root = (FrameworkElement)w.Content;
            double width = w.ActualWidth, height = w.ActualHeight;
            var dpi = VisualTreeHelper.GetDpi(root);
            var bitmap = new RenderTargetBitmap((int)(width * dpi.DpiScaleX), (int)(height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            var composed = new DrawingVisual();
            using (var dc = composed.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x3A, 0x4A, 0x5A)), null, new Rect(0, 0, width, height));
                dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, width, height));
            }
            bitmap.Render(composed);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, name + ".png"));
            encoder.Save(file);
            Console.WriteLine(Path.Combine(directory, name + ".png"));
        }

        var window = ShowOffscreen(new HearlyPreferences(true, false, true), new SettingsEnvironment { AppVersion = null, SystemAnimationsEnabled = false, OpenSystemSettings = _ => { } });
        foreach (var page in Enum.GetValues<SettingsPage>())
        {
            window.View.Navigate(page);
            Shoot(window, $"{(int)page + 1}-{page.ToString().ToLowerInvariant()}");
        }
        window.View.Navigate(SettingsPage.General);
        Find<CheckBox>(window.View, "EnableAnimationsToggle").IsChecked = false;
        Shoot(window, "6-general-dirty");
        window.Width = 620; window.Height = 480;
        Shoot(window, "7-compact");
        window.Close();
        app.Shutdown();
        return 0;
    }
}

/// <summary>Interactive preview: a stand-in host that keeps preferences in memory only.</summary>
internal static class Preview
{
    public static int Run(SettingsPage page)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
        var stored = HearlyPreferences.Defaults;
        var log = new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Cascadia Code, Consolas"), FontSize = 12, Margin = new Thickness(0, 10, 0, 0),
        };
        var failNext = new CheckBox { Content = "Simulate a failed save (host calls Reject)", Margin = new Thickness(0, 10, 0, 0) };
        var open = new Button { Content = "Open settings", Padding = new Thickness(14, 6, 14, 6), HorizontalAlignment = HorizontalAlignment.Left };
        void Log(string line) { log.AppendText($"{DateTime.Now:HH:mm:ss}  {line}\n"); log.ScrollToEnd(); Console.WriteLine(line); }

        void OpenSettings()
        {
            var settings = new HearlySettingsWindow(stored, new SettingsEnvironment { AppVersion = "preview" }, page);
            settings.Saved += (_, e) =>
            {
                if (failNext.IsChecked == true) { e.Reject("Settings could not be saved. Try again."); Log("Saved -> host rejected (simulated)"); return; }
                stored = e.Preferences;
                Log($"Saved   {e.Preferences}");
            };
            settings.Canceled += (_, _) => Log("Canceled");
            settings.Show();
        }

        open.Click += (_, _) => OpenSettings();
        var host = new Window
        {
            Title = "Hearly.SettingsUi preview host", Width = 520, Height = 320,
            WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 40,
            Content = new DockPanel
            {
                Margin = new Thickness(14),
                Children = { open, failNext, log },
            },
        };
        DockPanel.SetDock(open, Dock.Top);
        DockPanel.SetDock(failNext, Dock.Top);
        Log($"Stored  {stored}  (memory only, nothing is written to disk)");
        host.Loaded += (_, _) => OpenSettings();
        app.Run(host);
        return 0;
    }
}
