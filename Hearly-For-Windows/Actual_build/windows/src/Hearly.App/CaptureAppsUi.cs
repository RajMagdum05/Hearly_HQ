using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Wpf = System.Windows.Controls;
using UserControl = System.Windows.Controls.UserControl;
using Image = System.Windows.Controls.Image;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;

namespace Hearly.App;

/// <summary>Shared look for Hearly's app list and notice: the settings theme, app icons and letter tiles.</summary>
internal static class CaptureAppsLook
{
    internal static ResourceDictionary Theme() => new()
    {
        MergedDictionaries =
        {
            new ResourceDictionary { Source = new Uri("/Hearly.SettingsUi;component/Themes/HearlyTheme.xaml", UriKind.Relative) }
        }
    };

    /// <summary>The app's real icon, faded in when it arrives; a letter tile until then (or when it has none).</summary>
    internal static FrameworkElement Icon(CaptureApp app, double size)
    {
        var letter = new TextBlock
        {
            Text = app.DisplayName.Length > 0 ? app.DisplayName[..1].ToUpperInvariant() : "?",
            FontSize = size * 0.45, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = System.Windows.HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        letter.SetResourceReference(TextBlock.ForegroundProperty, "Hearly.TextSecondary");
        var tile = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.24), Child = letter };
        tile.SetResourceReference(Border.BackgroundProperty, "Hearly.SurfaceHover");
        var image = new Image { Width = size, Height = size, Opacity = 0, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var host = new Grid { Width = size, Height = size, Children = { tile, image } };
        UserApps.LoadIcon(app, icon =>
        {
            if (icon is null) return;
            image.Source = icon;
            tile.Visibility = Visibility.Collapsed;
            image.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        });
        return host;
    }

    internal static TextBlock Text(string text, string style)
    {
        var block = new TextBlock { Text = text };
        block.SetResourceReference(FrameworkElement.StyleProperty, style);
        return block;
    }
}

/// <summary>
/// Settings, "Apps": the apps Hearly can listen to, as listed in the Start menu, with their icons, a search box and a
/// switch each. Apps playing audio right now are at the top. Switching one on lets Hearly capture it (the existing
/// capture choices, <see cref="CapturePermissions"/>, store it); off stops it.
/// </summary>
internal sealed class CaptureAppsPage : UserControl
{
    /// <param name="Featured">Shown without searching: apps the person opens, plays audio from or captures.</param>
    internal sealed record Row(CaptureAppEntry Entry, bool Playing, bool Featured);

    private readonly Func<(IReadOnlyList<Row> Rows, bool SetupPending, bool Loading)> _read;
    private readonly Func<CaptureApp, bool, string?> _set;
    private readonly Func<string?> _finishSetup;
    private readonly StackPanel _list = new();
    private readonly Wpf.TextBox _search = new();
    private readonly TextBlock _error = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(4, 8, 0, 0) };
    private readonly Border _setupCard = new() { Margin = new Thickness(0, 4, 0, 4) };
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private string _shown = "";

    internal CaptureAppsPage(Func<(IReadOnlyList<Row>, bool, bool)> read, Func<CaptureApp, bool, string?> set, Func<string?> finishSetup)
    {
        _read = read;
        _set = set;
        _finishSetup = finishSetup;
        Resources = CaptureAppsLook.Theme();
        Focusable = false;

        _error.SetResourceReference(TextBlock.StyleProperty, "Hearly.RowText");
        _error.SetResourceReference(TextBlock.ForegroundProperty, "Hearly.Danger");

        var root = new StackPanel { Margin = new Thickness(0, 4, 0, 16) };
        root.Children.Add(_setupCard);
        root.Children.Add(SearchBox());
        root.Children.Add(_error);
        root.Children.Add(_list);
        Content = root;

        _refresh.Tick += (_, _) => Render();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { Render(force: true); _refresh.Start(); }
            else _refresh.Stop();
        };
        Unloaded += (_, _) => _refresh.Stop();
        Render(force: true);
    }

    private FrameworkElement SearchBox()
    {
        var glyph = new TextBlock { Text = "", FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) };
        glyph.SetResourceReference(TextBlock.FontFamilyProperty, "Hearly.FontIcons");
        glyph.SetResourceReference(TextBlock.ForegroundProperty, "Hearly.TextTertiary");
        var hint = CaptureAppsLook.Text("Search apps", "Hearly.RowText");
        hint.Margin = new Thickness(2, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.IsHitTestVisible = false;
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Hearly.TextTertiary");

        _search.Background = Brushes.Transparent;
        _search.BorderThickness = new Thickness(0);
        _search.VerticalContentAlignment = VerticalAlignment.Center;
        _search.FontSize = 13;
        _search.Padding = new Thickness(0);
        _search.SetResourceReference(Wpf.Control.ForegroundProperty, "Hearly.TextPrimary");
        _search.SetResourceReference(Wpf.TextBox.CaretBrushProperty, "Hearly.Accent");
        _search.SetResourceReference(Wpf.Control.FontFamilyProperty, "Hearly.FontText");
        AutomationProperties.SetName(_search, "Search apps");
        _search.TextChanged += (_, _) =>
        {
            hint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Render(force: true);
        };

        var field = new Grid { Height = 36 };
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        field.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(hint, 1);
        Grid.SetColumn(_search, 1);
        field.Children.Add(glyph);
        field.Children.Add(hint);
        field.Children.Add(_search);
        var box = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), Child = field, Margin = new Thickness(0, 8, 0, 0) };
        box.SetResourceReference(Border.BackgroundProperty, "Hearly.SurfaceRaised");
        box.SetResourceReference(Border.BorderBrushProperty, "Hearly.Hairline");
        _search.GotKeyboardFocus += (_, _) => box.SetResourceReference(Border.BorderBrushProperty, "Hearly.Accent");
        _search.LostKeyboardFocus += (_, _) => box.SetResourceReference(Border.BorderBrushProperty, "Hearly.Hairline");
        return box;
    }

    /// <summary>Rebuilds the list when what it shows has changed (new app, audio started or stopped, a choice).</summary>
    internal void Render(bool force = false)
    {
        var (rows, setupPending, loading) = _read();
        var query = _search.Text.Trim();
        var visible = rows.Where(r => query.Length == 0 ? r.Featured :
            r.Entry.App.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        var signature = $"{setupPending}|{loading}|{query}|" + string.Join(";", visible.Select(r => $"{r.Entry.App.Id}:{r.Entry.Permission}:{r.Playing}"));
        if (!force && signature == _shown) return;
        _shown = signature;

        RenderSetup(setupPending);
        _list.Children.Clear();
        var playing = visible.Where(r => r.Playing).ToArray();
        var rest = visible.Where(r => !r.Playing).ToArray();
        if (playing.Length > 0)
        {
            _list.Children.Add(CaptureAppsLook.Text("PLAYING NOW", "Hearly.SectionLabel"));
            _list.Children.Add(Card(playing));
        }
        _list.Children.Add(CaptureAppsLook.Text(playing.Length > 0 ? "OTHER APPS" : "YOUR APPS", "Hearly.SectionLabel"));
        if (rest.Length > 0) _list.Children.Add(Card(rest));
        else
        {
            var empty = CaptureAppsLook.Text(loading ? "Finding your apps…" : query.Length > 0 ? $"No apps match \"{query}\"." : "No apps found.", "Hearly.RowText");
            empty.Margin = new Thickness(4, 0, 0, 0);
            _list.Children.Add(empty);
        }
        if (query.Length == 0 && rows.Count > visible.Length)
        {
            var more = CaptureAppsLook.Text($"Showing the apps you use. Search to find any of your other {rows.Count - visible.Length} apps.", "Hearly.RowText");
            more.Margin = new Thickness(4, 10, 0, 0);
            more.SetResourceReference(TextBlock.ForegroundProperty, "Hearly.TextTertiary");
            _list.Children.Add(more);
        }
    }

    private void RenderSetup(bool pending)
    {
        if (!pending) { _setupCard.Visibility = Visibility.Collapsed; return; }
        _setupCard.Visibility = Visibility.Visible;
        _setupCard.SetResourceReference(Border.StyleProperty, "Hearly.Card");
        var text = new StackPanel { Margin = new Thickness(0, 0, 16, 0) };
        text.Children.Add(CaptureAppsLook.Text("Automatic capture is off", "Hearly.RowTitle"));
        text.Children.Add(CaptureAppsLook.Text("Review the browsers and meeting apps that start enabled. Your app choices control automatic audio and screenshots. A browser choice covers all its tabs. Automatic screenshots stay on this device for up to 24 hours. Audio transcripts and detected screen text stay for 48 hours.", "Hearly.RowText"));
        var button = new Wpf.Button { Content = "Turn on" };
        button.SetResourceReference(StyleProperty, "Hearly.PrimaryButton");
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Click += (_, _) => ShowError(_finishSetup());
        var grid = new Grid { Margin = new Thickness(16, 14, 16, 14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(button, 1);
        grid.Children.Add(text);
        grid.Children.Add(button);
        _setupCard.Child = grid;
    }

    private Border Card(IEnumerable<Row> rows)
    {
        var stack = new StackPanel();
        bool first = true;
        foreach (var row in rows)
        {
            if (!first)
            {
                var divider = new Border();
                divider.SetResourceReference(StyleProperty, "Hearly.RowDivider");
                divider.Margin = new Thickness(60, 0, 16, 0);
                stack.Children.Add(divider);
            }
            first = false;
            stack.Children.Add(AppRow(row));
        }
        var card = new Border { Child = stack };
        card.SetResourceReference(StyleProperty, "Hearly.Card");
        return card;
    }

    private FrameworkElement AppRow(Row row)
    {
        var app = row.Entry.App;
        var on = row.Entry.Permission == CapturePermission.Allowed;
        var grid = new Grid { Margin = new Thickness(14, 10, 16, 10), Background = Brushes.Transparent };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = CaptureAppsLook.Icon(app, 32);
        icon.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(icon);

        var text = new StackPanel { Margin = new Thickness(14, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = CaptureAppsLook.Text(app.DisplayName, "Hearly.RowTitle");
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        text.Children.Add(name);
        var status = new StackPanel { Orientation = Wpf.Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 0) };
        if (row.Playing)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 1, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, on ? "Hearly.Accent" : "Hearly.Capture");
            status.Children.Add(dot);
        }
        var statusText = CaptureAppsLook.Text(StatusText(row.Entry, row.Playing), "Hearly.RowText");
        statusText.Margin = new Thickness(0);
        status.Children.Add(statusText);
        text.Children.Add(status);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        var toggle = new Wpf.CheckBox { IsChecked = on, VerticalAlignment = VerticalAlignment.Center };
        toggle.SetResourceReference(StyleProperty, "Hearly.Switch");
        AutomationProperties.SetName(toggle, $"Capture {app.DisplayName}");
        toggle.Click += (_, _) =>
        {
            var error = _set(app, toggle.IsChecked == true);
            ShowError(error);
            if (error is not null) toggle.IsChecked = on;
            // Rebuilt by the refresh timer; a short delay lets the switch finish its own animation first.
            _shown = "";
        };
        Grid.SetColumn(toggle, 2);
        grid.Children.Add(toggle);
        grid.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && IsInside(source, toggle)) return;
            toggle.IsChecked = toggle.IsChecked != true;
            toggle.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        };
        grid.Cursor = Cursors.Hand;
        return grid;
    }

    private static bool IsInside(DependencyObject node, DependencyObject ancestor)
    {
        for (var current = node; current is not null; current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current))
            if (current == ancestor) return true;
        return false;
    }

    private static string StatusText(CaptureAppEntry entry, bool playing) => entry.Permission switch
    {
        CapturePermission.Allowed => playing ? "Playing now · Hearly is listening" : "Hearly listens when it plays",
        CapturePermission.Snoozed => $"Off until {entry.SnoozedUntil?.LocalDateTime:t}",
        _ => playing ? "Playing now · not captured" : "Not captured",
    };

    private void ShowError(string? error)
    {
        _error.Text = error ?? "";
        _error.Visibility = error is null ? Visibility.Collapsed : Visibility.Visible;
    }
}

/// <summary>
/// The notice that grows out of the capsule when an app Hearly is not capturing starts playing audio: the app's icon
/// and name, "Capture" and "Ignore". It leaves by itself after a few seconds (the thin bar shows the time left, and
/// pointing at it pauses the countdown).
/// </summary>
internal sealed class CaptureNotice : UserControl
{
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(6);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private TimeSpan _left = Lifetime;
    private bool _closed;

    internal event Action? TimedOut;

    internal CaptureNotice(CaptureApp app, Func<CapturePermission, string?> choose)
    {
        Resources = CaptureAppsLook.Theme();
        Width = 380;
        Focusable = false;

        var icon = CaptureAppsLook.Icon(app, 40);
        icon.VerticalAlignment = VerticalAlignment.Top;
        var title = CaptureAppsLook.Text($"{app.DisplayName} is playing audio", "Hearly.RowTitle");
        title.FontSize = 14;
        var body = CaptureAppsLook.Text("Allow Hearly to listen to this app and capture its window while listening.", "Hearly.RowText");
        var error = CaptureAppsLook.Text("", "Hearly.RowText");
        error.SetResourceReference(TextBlock.ForegroundProperty, "Hearly.Danger");
        error.Visibility = Visibility.Collapsed;

        var buttons = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0) };
        foreach (var (label, choice) in new[]
        {
            ("Allow", CapturePermission.Allowed), ("Not now", CapturePermission.Snoozed),
            ("Never for this app", CapturePermission.Blocked)
        })
        {
            var button = new Wpf.Button { Content = label, Margin = new Thickness(0, 0, 6, 4) };
            button.SetResourceReference(StyleProperty, choice == CapturePermission.Allowed
                ? "Hearly.PrimaryButton" : "Hearly.SecondaryButton");
            button.Click += (_, _) =>
            {
                var failure = choose(choice);
                if (failure is null) Stop();
                else
                {
                    error.Text = failure;
                    error.Visibility = Visibility.Visible;
                }
            };
            buttons.Children.Add(button);
        }

        var text = new StackPanel { Margin = new Thickness(14, 0, 0, 0) };
        text.Children.Add(title);
        text.Children.Add(body);
        text.Children.Add(error);
        text.Children.Add(buttons);

        var grid = new Grid { Margin = new Thickness(18, 16, 18, 14) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(text, 1);
        grid.Children.Add(icon);
        grid.Children.Add(text);

        var bar = new Border { Height = 2, CornerRadius = new CornerRadius(1), HorizontalAlignment = System.Windows.HorizontalAlignment.Left, Width = 0, Margin = new Thickness(18, 0, 18, 10), Opacity = 0.7 };
        bar.SetResourceReference(Border.BackgroundProperty, "Hearly.Accent");
        var root = new StackPanel { Children = { grid, bar } };
        Content = root;

        _timer.Tick += (_, _) =>
        {
            if (IsMouseOver) return;
            _left -= _timer.Interval;
            bar.Width = Math.Max(0, (ActualWidth - 36) * _left.TotalMilliseconds / Lifetime.TotalMilliseconds);
            if (_left <= TimeSpan.Zero) { Stop(); TimedOut?.Invoke(); }
        };
        Loaded += (_, _) => { if (!_closed) _timer.Start(); };
    }

    internal void Stop()
    {
        _closed = true;
        _timer.Stop();
    }
}
