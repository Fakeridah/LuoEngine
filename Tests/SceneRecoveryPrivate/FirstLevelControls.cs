namespace WindowInputProbe;

internal static partial class Program
{
    private static object CheckFirstLevelControls(System.Diagnostics.Process process, nint window, nint viewport, string output)
    {
        var initial = WaitState(process, output, s => s.Grounded && !s.Crouched, "standing before controls");
        State jump;
        Key(window, Space, true);
        try { jump = WaitState(process, output, s => s.Jumps > initial.Jumps && !s.Grounded, "jump from ground"); }
        finally { Key(window, Space, false); }
        var landed = WaitState(process, output, s => s.Tick > jump.Tick && s.Grounded, "land after jump");

        const int crouchKey = 0x43;
        State crouched;
        Key(window, crouchKey, true);
        try
        {
            crouched = WaitState(process, output, s => s.Crouched && s.DuckAmount >= .99f, "full crouch");
            Capture(process, output, "crouched");
        }
        finally { Key(window, crouchKey, false); }
        var standing = WaitState(process, output, s => !s.Crouched && s.DuckAmount <= .01f, "stand after crouch");

        Move(viewport, 400, 250);
        System.Threading.Thread.Sleep(150);
        Move(viewport, 900, 250);
        var look = WaitState(process, output, s => Math.Abs(s.QY - standing.QY) > .02f, "mouse look");
        Capture(process, output, "look");
        return new { initial, jump, landed, crouched, standing, look };
    }
}
