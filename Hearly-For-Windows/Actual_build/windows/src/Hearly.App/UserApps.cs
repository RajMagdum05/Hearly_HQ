using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearly.App;

/// <summary>One app the user can open: the same entries as the Start menu's "All apps" list.</summary>
/// <param name="Used">The person has opened it (Windows keeps a per-user record of app launches).</param>
internal sealed record UserApp(CaptureApp App, string ParsingName, bool Used);

/// <summary>
/// The apps a person actually opens, read from the Start menu's app list (shell:AppsFolder), which covers desktop
/// and Store apps with their real names and icons. Windows components, consoles, uninstallers, help files and other
/// non-apps are left out. IDs use the same form as <see cref="CaptureAppInventory"/>: "exe:&lt;path&gt;" for desktop
/// apps and "package:&lt;family&gt;" for Store apps, so the list lines up with Hearly's capture choices.
/// </summary>
internal static class UserApps
{
    private static readonly string WindowsDirectory = Path.TrimEndingDirectorySeparator(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows)) + Path.DirectorySeparatorChar;

    private static readonly Regex NotAnApp = new(
        @"\b(uninstall|uninstaller|setup|installer|update|updater|help|readme|read me|documentation|manual|release notes|license|website|web site|command prompt|prompt|shell|console|debug|diagnostic|crash|report|repair|reset|safe mode|developer|sdk|tools for|tools|command line|configuration|preferences|settings|diagnostics|utility|helper|promotion|fonts?|cert kit|control panel|command palette|stack builder|rescue|energy star|portal|msys2)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly string[] SystemPackagePrefixes =
    [
        "Microsoft.Windows", "MicrosoftWindows.", "windows.", "Microsoft.Win32WebViewHost", "Microsoft.SecHealthUI",
        "Microsoft.GetHelp", "Microsoft.Getstarted", "Microsoft.WindowsStore", "Microsoft.StorePurchaseApp",
        "Microsoft.DesktopAppInstaller", "Microsoft.Winget", "Microsoft.AAD.", "Microsoft.AccountsControl",
        "Microsoft.LockApp", "Microsoft.ECApp", "Microsoft.CredDialogHost", "Microsoft.XboxGameCallableUI",
        "Microsoft.XboxIdentityProvider", "Microsoft.Services.Store", "Microsoft.VCLibs", "Microsoft.UI.Xaml",
        "Microsoft.NET.", "Microsoft.WindowsAppRuntime", "Microsoft.LanguageExperiencePack", "Microsoft.OneDriveSync",
        "MicrosoftCorporationII.QuickAssist", "Microsoft.PowerAutomateDesktop", "Microsoft.MicrosoftEdge.Stable",
        "Microsoft.Paint", "Microsoft.ScreenSketch", "Microsoft.WindowsNotepad", "Microsoft.WindowsTerminal",
        "Microsoft.YourPhone", "MicrosoftWindows.CrossDevice", "Microsoft.ApplicationCompatibilityEnhancements",
        "Microsoft.BingWeather", "Microsoft.BingNews", "Microsoft.MicrosoftStickyNotes", "Microsoft.DevHome",
        "Microsoft.XboxGamingOverlay", "MicrosoftCorporationII.MicrosoftFamily", "Microsoft.MixedReality.Portal",
        "AppUp.IntelGraphicsExperience", "Microsoft.MSPaint", "Microsoft.People", "Microsoft.549981C3F5F10",
    ];

    private static readonly HashSet<string> HelperExecutables = new(StringComparer.OrdinalIgnoreCase)
    {
        "cmd.exe", "powershell.exe", "pwsh.exe", "msiexec.exe", "rundll32.exe", "mmc.exe", "regedit.exe",
        "control.exe", "explorer.exe", "notepad.exe", "python.exe", "pythonw.exe", "conda.exe", "jupyter.exe",
        "java.exe", "javaw.exe", "wsl.exe", "bash.exe", "git-bash.exe", "git-cmd.exe",
    };

    private static IReadOnlyList<UserApp>? _cached;
    private static readonly object Gate = new();

    internal static IReadOnlyList<UserApp> Cached { get { lock (Gate) return _cached ?? []; } }

    /// <summary>Reads the Start menu list on a background STA thread (the shell needs one) and caches it.</summary>
    internal static Task<IReadOnlyList<UserApp>> LoadAsync()
    {
        var done = new TaskCompletionSource<IReadOnlyList<UserApp>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var apps = Read();
                lock (Gate) _cached = apps;
                done.SetResult(apps);
            }
            catch (Exception) { done.SetResult(Cached); }
        }) { IsBackground = true, Name = "Hearly app list" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    /// <summary>
    /// False for anything that is part of Windows or not a real app (system packages, programs inside the Windows
    /// folder, consoles and helpers). Used for apps seen playing audio that are not in the Start menu list.
    /// </summary>
    internal static bool IsUserApp(CaptureApp app)
    {
        if (app.Id.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
            return !IsSystemPackage(app.Id["package:".Length..]);
        if (!app.Id.StartsWith("exe:", StringComparison.OrdinalIgnoreCase)) return false;
        var path = app.Id["exe:".Length..];
        return !path.StartsWith(WindowsDirectory, StringComparison.OrdinalIgnoreCase) &&
               !HelperExecutables.Contains(Path.GetFileName(path));
    }

    private static bool IsSystemPackage(string family) =>
        SystemPackagePrefixes.Any(prefix => family.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<UserApp> Read()
    {
        var found = new Dictionary<string, UserApp>(StringComparer.OrdinalIgnoreCase);
        var launched = LaunchHistory();
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null) return [];
        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic? folder = shell.NameSpace("shell:AppsFolder");
            if (folder is null) return [];
            foreach (dynamic item in folder.Items())
            {
                string name = (item.Name as string ?? "").Trim();
                string parsing = item.Path as string ?? "";
                if (name.Length == 0 || parsing.Length == 0 || NotAnApp.IsMatch(name)) continue;

                CaptureApp? app = null;
                string? exePath = null;
                int bang = parsing.IndexOf('!');
                if (bang > 0 && !parsing.Contains('\\'))
                {
                    var family = parsing[..bang];
                    if (!IsSystemPackage(family)) app = new("package:" + family, name);
                }
                else
                {
                    string? target = null;
                    try { target = item.ExtendedProperty("System.Link.TargetParsingPath") as string; } catch (Exception) { }
                    var exe = exePath = ExecutablePath(string.IsNullOrWhiteSpace(target) ? parsing : target);
                    if (exe is not null)
                    {
                        var candidate = CaptureAppInventory.FromPath(exe, name);
                        if (IsUserApp(candidate)) app = candidate;
                    }
                }
                if (app is null) continue;
                // Several shortcuts can open the same program; keep the shortest (usually the plain app name).
                bool used = launched.Contains(parsing) || (exePath is not null &&
                    (launched.Contains(exePath) || launched.Contains("*" + Path.GetFileName(exePath))));
                if (!found.TryGetValue(app.Id, out var existing))
                    found[app.Id] = new(app, parsing, used);
                else
                    found[app.Id] = name.Length < existing.App.DisplayName.Length
                        ? new(app, parsing, used || existing.Used) : existing with { Used = used || existing.Used };
            }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        return found.Values.OrderBy(a => a.App.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    /// <summary>
    /// What the person has launched, from Windows' own per-user launch record (Explorer "UserAssist": Start menu,
    /// taskbar and desktop launches, names ROT13-encoded). Holds app IDs, full program paths and "*name.exe".
    /// Empty when the person turned off "Let Windows track app launches".
    /// </summary>
    private static HashSet<string> LaunchHistory()
    {
        var launched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var since = DateTime.UtcNow.AddYears(-1);
        foreach (var guid in new[] { "{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}", "{F4E57C4B-2036-45F0-A9AB-443BCFE33D9F}" })
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    $@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{guid}\Count");
                if (key is null) continue;
                foreach (var encoded in key.GetValueNames())
                {
                    if (key.GetValue(encoded) is not byte[] { Length: >= 68 } data) continue;
                    long fileTime = BitConverter.ToInt64(data, 60);
                    if (fileTime <= 0 || DateTime.FromFileTimeUtc(fileTime) < since) continue;
                    var name = Rot13(encoded);
                    launched.Add(name);
                    var path = ExecutablePath(name);
                    if (path is not null) launched.Add(path);
                    if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) launched.Add("*" + Path.GetFileName(name));
                }
            }
            catch (Exception) { }
        }
        return launched;
    }

    private static string Rot13(string text) => string.Create(text.Length, text, (span, source) =>
    {
        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            span[i] = c is >= 'a' and <= 'z' ? (char)('a' + (c - 'a' + 13) % 26)
                : c is >= 'A' and <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c;
        }
    });

    private static string? ExecutablePath(string value)
    {
        var text = value.Trim().Trim('"');
        var known = Regex.Match(text, @"^(\{[0-9A-Fa-f\-]{36}\})\\(.+)$");
        if (known.Success && SHGetKnownFolderPath(new Guid(known.Groups[1].Value), 0, 0, out var root) == 0)
        {
            try { text = Path.Combine(Marshal.PtrToStringUni(root)!, known.Groups[2].Value); }
            finally { Marshal.FreeCoTaskMem(root); }
        }
        text = Environment.ExpandEnvironmentVariables(text);
        if (!text.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(text) ||
            text.StartsWith(@"\\") || !File.Exists(text)) return null;
        return Path.GetFullPath(text);
    }

    // ---- Icons -----------------------------------------------------------------------------------------------------
    // The same icons the Start menu and Windows Settings show, from the shell's image factory. Loaded one at a time on
    // a background STA thread, frozen, cached, and handed back to the UI thread.
    private static readonly ConcurrentDictionary<string, ImageSource?> Icons = new(StringComparer.OrdinalIgnoreCase);
    private static readonly BlockingCollection<(string Key, string Parsing, Action<ImageSource?> Done)> IconQueue = new();
    private static Thread? _iconThread;

    /// <summary>Calls <paramref name="done"/> on the UI thread with the app's icon (null when Windows has none).</summary>
    internal static void LoadIcon(CaptureApp app, Action<ImageSource?> done)
    {
        if (Icons.TryGetValue(app.Id, out var cached)) { done(cached); return; }
        var parsing = Cached.FirstOrDefault(a => a.App.Id.Equals(app.Id, StringComparison.OrdinalIgnoreCase))?.ParsingName;
        parsing = parsing is not null ? @"shell:AppsFolder\" + parsing
            : app.Id.StartsWith("exe:", StringComparison.OrdinalIgnoreCase) ? app.Id["exe:".Length..] : null;
        if (parsing is null) { done(null); return; }
        var dispatcher = System.Windows.Application.Current.Dispatcher;
        EnsureIconThread();
        IconQueue.Add((app.Id, parsing, icon => dispatcher.BeginInvoke(() => done(icon))));
    }

    private static void EnsureIconThread()
    {
        if (_iconThread is not null) return;
        _iconThread = new Thread(() =>
        {
            foreach (var (key, parsing, done) in IconQueue.GetConsumingEnumerable())
            {
                if (!Icons.TryGetValue(key, out var icon))
                {
                    icon = ReadIcon(parsing, 64);
                    Icons[key] = icon;
                }
                done(icon);
            }
        }) { IsBackground = true, Name = "Hearly app icons" };
        _iconThread.SetApartmentState(ApartmentState.STA);
        _iconThread.Start();
    }

    private static ImageSource? ReadIcon(string parsingName, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(parsingName, 0, ref iid, out var factory) != 0 || factory is null) return null;
        nint bitmap = 0;
        try
        {
            if (factory.GetImage(new NativeSize { Width = size, Height = size }, 0x1 /* SIIGBF_BIGGERSIZEOK */, out bitmap) != 0 || bitmap == 0)
                return null;
            var dib = new DibSection();
            if (GetObject(bitmap, Marshal.SizeOf<DibSection>(), ref dib) == 0 || dib.Bits == 0 || dib.BitsPixel != 32) return null;
            int width = dib.Width, height = Math.Abs(dib.Height), stride = dib.WidthBytes;
            var pixels = new byte[stride * height];
            Marshal.Copy(dib.Bits, pixels, 0, pixels.Length);
            if (dib.InfoHeight > 0)
            {
                // Bottom-up rows: flip so the icon is upright.
                var flipped = new byte[pixels.Length];
                for (int row = 0; row < height; row++)
                    Buffer.BlockCopy(pixels, row * stride, flipped, (height - 1 - row) * stride, stride);
                pixels = flipped;
            }
            var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            image.Freeze();
            return image;
        }
        catch (Exception) { return null; }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            Marshal.FinalReleaseComObject(factory);
        }
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(NativeSize size, int flags, out nint bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Width, Height; }

    // DIBSECTION: BITMAP followed by BITMAPINFOHEADER (only the fields needed here are named).
    [StructLayout(LayoutKind.Sequential)]
    private struct DibSection
    {
        public int Type, Width, Height, WidthBytes;
        public ushort Planes, BitsPixel;
        public nint Bits;
        public int InfoSize, InfoWidth, InfoHeight;
        public ushort InfoPlanes, InfoBitCount;
        public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant;
        public int Mask0, Mask1, Mask2;
        public nint Section;
        public int Offset;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(string path, nint bindContext, ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, nint token, out nint path);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(nint handle, int size, ref DibSection value);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint handle);
}
