using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;

namespace Hearly.App;

internal static class BrowserScreenTabs
{
    private const string AudioPlaying = " - Audio playing";
    private const string MemoryUsage = " - Memory usage - ";

    internal static ScreenWindowTarget? FindPlayingWindow(IReadOnlyList<ScreenWindowTarget> windows, out bool sawPlayback)
    {
        sawPlayback = false;
        ScreenWindowTarget? selected = null;
        foreach (var window in windows)
        {
            if (window.ClassName != "Chrome_WidgetWin_1") return null;
            try
            {
                var container = FindTabContainer(AutomationElement.FromHandle(window.Handle), 0);
                if (container is null) return null;
                foreach (AutomationElement tab in container.FindAll(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)))
                {
                    var label = tab.Current.Name;
                    int memory = label.LastIndexOf(MemoryUsage, StringComparison.Ordinal);
                    if (memory >= 0) label = label[..memory];
                    if (!label.EndsWith(AudioPlaying, StringComparison.Ordinal)) continue;
                    sawPlayback = true;
                    if (selected is not null ||
                        !tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var selection) ||
                        !((SelectionItemPattern)selection).Current.IsSelected ||
                        !HasNativePlaybackSuffix(window.Handle, label))
                        return null;
                    selected = window;
                }
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or COMException)
            {
                return null;
            }
        }
        return selected;
    }

    private static AutomationElement? FindTabContainer(AutomationElement node, int depth)
    {
        if (depth > 10 || node.Current.ControlType == ControlType.Document) return null;
        if (node.Current.ClassName == "TabContainer" && node.Current.ControlType == ControlType.Tab)
            return node;
        var walker = TreeWalker.ControlViewWalker;
        for (var child = walker.GetFirstChild(node); child is not null; child = walker.GetNextSibling(child))
        {
            if (FindTabContainer(child, depth + 1) is { } strip) return strip;
        }
        return null;
    }

    private static bool HasNativePlaybackSuffix(nint window, string decoratedLabel)
    {
        // Chromium adds the playback suffix to accessibility labels, not the actual window caption.
        var caption = new StringBuilder(1024);
        if (GetWindowText(window, caption, caption.Capacity) == 0) return false;
        string title = caption.ToString();
        string undecorated = decoratedLabel[..^AudioPlaying.Length];
        return title.StartsWith(undecorated + " - ", StringComparison.Ordinal) &&
            !title.Equals(decoratedLabel, StringComparison.Ordinal) &&
            !title.StartsWith(decoratedLabel + " - ", StringComparison.Ordinal);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(nint window, StringBuilder text, int maximum);
}
