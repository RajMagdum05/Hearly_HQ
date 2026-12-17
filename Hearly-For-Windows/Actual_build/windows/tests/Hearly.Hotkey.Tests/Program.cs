using Hearly.Hotkey;

GestureChecks.Run();
var controller = new PushToTalkController();
var events = new List<bool>();
controller.HeldChanged += events.Add;

void Verify(bool condition, string name)
{
    if (!condition) throw new InvalidOperationException($"FAIL: {name}");
    Console.WriteLine($"PASS: {name}");
}

Verify(!controller.IsHeld, "Starts released");
Verify(!controller.Press(false), "Ignores stale hotkey after release");
Verify(controller.Press(true) && controller.IsHeld, "Press starts hold");
Verify(!controller.Press(true), "Ignores repeated hotkey");
Verify(!controller.UpdateChord(true), "Continues while chord is held");
Verify(controller.UpdateChord(false) && !controller.IsHeld, "Ends when chord is broken");
Verify(!controller.UpdateChord(false), "Duplicate release ignored");
Verify(controller.Press(true), "Can activate again");
controller.Cancel();
Verify(!controller.IsHeld, "Cancel ends hold");
controller.Cancel();
Verify(events.SequenceEqual(new[] { true, false, true, false }), "Each hold emits one start and one end");
Console.WriteLine("All push-to-talk state checks passed.");

// Explicit opt-out for testing the pure gestures while Hearly owns Alt+X.
if (args.Contains("--gestures-only"))
{
    Console.WriteLine("SKIP: Native registration (gestures-only mode).");
    return;
}

// Register against a hidden native window on a dedicated STA thread.
// No keystrokes are injected and registration is released immediately.
Exception? nativeFailure = null;
var nativeThread = new Thread(() =>
{
    try
    {
        var parameters = new System.Windows.Interop.HwndSourceParameters("Hearly hotkey test")
        {
            Width = 1,
            Height = 1,
            WindowStyle = unchecked((int)0x80000000)
        };
        using var source = new System.Windows.Interop.HwndSource(parameters);
        using (var first = new GlobalPushToTalk(source))
            Verify(first.Register(), $"Windows registration ({first.RegistrationError ?? "available"})");
        using var second = new GlobalPushToTalk(source);
        Verify(second.Register(), "Registration released and reusable");
    }
    catch (Exception ex) { nativeFailure = ex; }
});
nativeThread.SetApartmentState(ApartmentState.STA);
nativeThread.Start();
nativeThread.Join();
if (nativeFailure is not null) throw nativeFailure;

