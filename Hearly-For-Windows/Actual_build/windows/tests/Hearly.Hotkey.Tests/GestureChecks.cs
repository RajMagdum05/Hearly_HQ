using Hearly.Hotkey;
using A = Hearly.Hotkey.QuestionGestureController.Action;

internal static class GestureChecks
{
    internal static void Run()
    {
        void Check(bool pass, string name)
        {
            if (!pass) throw new InvalidOperationException("FAIL: " + name);
            Console.WriteLine("PASS: " + name);
        }
        var g = new QuestionGestureController();
        Check(g.Press() == A.None && g.Release() == A.WaitForTap && g.TapElapsed() == A.OpenText, "Single tap opens text only after double-tap window");
        Check(g.Press() == A.None && g.HoldElapsed() == A.StartHold && g.Release() == A.FinishVoice, "Hold captures until release");
        Check(g.Press() == A.None && g.Release() == A.WaitForTap && g.Press() == A.None &&
              g.TapElapsed() == A.None && g.Release() == A.StartContinuous && g.IsContinuous, "Two taps start continuous without opening text");
        Check(g.Press() == A.FinishVoice && !g.IsContinuous && g.HoldElapsed() == A.None && g.Release() == A.None,
            "Third press stops continuous; release does not open text");
        g.Press(); g.Release(); g.Press();
        Check(g.HoldElapsed() == A.StartHold && g.Release() == A.FinishVoice, "Long second press is hold, not continuous");
        g.Press(); g.HoldElapsed(); g.Reset();
        Check(g.Release() == A.None && g.TapElapsed() == A.None, "Cancel while held never submits");
        g.Press(); g.Release(); g.Reset();
        Check(g.TapElapsed() == A.None, "Cancel pending tap");
        g.Press(); g.Release(); g.Press(); g.Release(); g.Reset();
        Check(!g.IsContinuous, "Cancel hands-free mode");
    }
}
