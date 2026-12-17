using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Wpf = System.Windows.Controls;

namespace Hearly.App;

internal sealed class CaptureAppSettingsWindow : Window
{
    private readonly StackPanel _rows = new();
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Func<IReadOnlyList<CaptureAppEntry>> _read;
    private readonly Func<CaptureApp, CapturePermission, string?> _set;

    internal CaptureAppSettingsWindow(bool setup, Func<IReadOnlyList<CaptureAppEntry>> read,
        Func<CaptureApp, CapturePermission, string?> set, Func<string?> complete)
    {
        _read = read;
        _set = set;
        Title = "Which apps Hearly should hear";
        Width = 540;
        Height = 535;
        MinHeight = 320;
        MinWidth = 355;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var content = new DockPanel { Margin = new Thickness(20) };
        var header = new TextBlock
        {
            Text = setup
                ? "Review which apps Hearly can capture. Detected browsers and meeting apps start enabled. You can turn any of them off before continuing."
                : "Enable apps for automatic capture. You can change these choices at any time.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        DockPanel.SetDock(header, Dock.Top);
        content.Children.Add(header);
        var details = new TextBlock
        {
            Text = "Browser choices cover all tabs. The same choice applies to automatic window screenshots while listening. Automatic screenshots stay on this device for up to 24 hours. Audio transcripts and detected screen text stay for 48 hours.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        };
        DockPanel.SetDock(details, Dock.Top);
        content.Children.Add(details);
        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        footer.Children.Add(_error);
        var done = new Wpf.Button { Content = setup ? "Finish setup" : "Done", Padding = new Thickness(15, 6, 15, 6),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        done.Click += (_, _) =>
        {
            var error = complete();
            if (error is null) Close();
            else _error.Text = error;
        };
        footer.Children.Add(done);
        content.Children.Add(footer);
        content.Children.Add(new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = content;
        Refresh();
    }

    internal void Refresh() => Render();

    private void Render(string? focusId = null)
    {
        _rows.Children.Clear();
        var entries = _read();
        if (entries.Count == 0)
            _rows.Children.Add(new TextBlock { Text = "No identifiable apps found yet." });
        foreach (var entry in entries)
        {
            string status = entry.Permission switch
            {
                CapturePermission.Allowed => "On",
                CapturePermission.Blocked => "Off until enabled",
                CapturePermission.Snoozed => $"Off until {entry.SnoozedUntil?.LocalDateTime:g}",
                _ => "Off"
            };
            var toggle = new Wpf.CheckBox
            {
                Content = $"{entry.App.DisplayName}   ·   {status}",
                IsChecked = entry.Permission == CapturePermission.Allowed,
                Margin = new Thickness(0, 0, 0, 12)
            };
            AutomationProperties.SetName(toggle, $"{entry.App.DisplayName}, {status}");
            AutomationProperties.SetHelpText(toggle, entry.App.Id);
            toggle.Click += (_, _) =>
            {
                _error.Text = _set(entry.App, toggle.IsChecked == true ? CapturePermission.Allowed : CapturePermission.Blocked) ?? "";
                Render(entry.App.Id);
            };
            _rows.Children.Add(toggle);
            if (entry.App.Id == focusId) toggle.Focus();
        }
    }
}

internal sealed class CaptureOfferWindow : Window
{
    internal CaptureOfferWindow(CaptureApp app, Func<CapturePermission, string?> choose)
    {
        Title = "Hearly capture permission";
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        WindowStyle = WindowStyle.ToolWindow;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 365;
        SizeToContent = System.Windows.SizeToContent.Height;
        Left = SystemParameters.WorkArea.Right - Width - 16;
        Top = SystemParameters.WorkArea.Top + 16;
        var content = new StackPanel { Margin = new Thickness(15) };
        content.Children.Add(new TextBlock
        {
            Text = $"Let Hearly listen to {app.DisplayName} and capture its window while listening?",
            TextWrapping = TextWrapping.Wrap
        });
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var error = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.DarkRed };
        foreach (var (label, decision) in new[]
        {
            ("Allow", CapturePermission.Allowed),
            ("Not now", CapturePermission.Snoozed),
            ("Never for this app", CapturePermission.Blocked)
        })
        {
            var button = new Wpf.Button { Content = label, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 6, 5) };
            button.Click += (_, _) =>
            {
                var failure = choose(decision);
                if (failure is null) Close();
                else error.Text = failure;
            };
            buttons.Children.Add(button);
        }
        content.Children.Add(buttons);
        content.Children.Add(error);
        Content = content;
    }
}

