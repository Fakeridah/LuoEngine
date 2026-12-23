using System.Numerics;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private float jumpHudRemaining;
    private float hudCommandFeedbackRemaining;
    private string hudCommandFeedback = "";
    private float fpsElapsed;
    private int fpsFrames;
    private float fpsDisplay;

    private void TrackFrameRate(float dt)
    {
        if (!float.IsFinite(dt) || dt <= 0) return;
        fpsElapsed += dt; fpsFrames++;
        if (fpsElapsed >= .25f)
        {
            fpsDisplay = fpsFrames / fpsElapsed;
            fpsElapsed = 0; fpsFrames = 0;
        }
    }
    private void SetHudCommandFeedback(string text)
    {
        hudCommandFeedback = text; hudCommandFeedbackRemaining = 4;
    }
    private readonly List<string> supplementalHud = [];

    private void SupplementalHudLine(GameContext context, string text, bool localize = true)
    {
        string line = localize ? Text(text) : text;
        context.HudLines.Add(line);
        supplementalHud.Add(line);
    }

    // The host maps these physical-pixel rectangles to its screen overlay.
    // The existing HudLines remain available as a text-only fallback.
    public HudScreenView BuildHudScreen(GameContext context, int width, int height,
        Func<string, float, Vector2> measure, Func<string, float, Vector2>? dialogueMeasure = null)
    {
        if (screen != Screen.Play || context.Paused || player == null || current == null)
            return HudScreenView.Empty;
        bool timer = LevelSessionPolicy.Timer(current, activeSession, settings);
        bool speed = LevelSessionPolicy.Speed(current, activeSession, settings);
        var indicator = PlayerHud.SpeedStyle(player.Grounded, player.Water, player.Velocity,
            player.Up, player.LastJumpWasPerfect, settings.ShowDeadStrafe);
        var data = new GokzHudData(settings.ShowCenterPanel, timer, speed, settings.ShowKeys,
            Run.State, (float)Run.Seconds, player.HorizontalSpeedHu, player.LastTakeoffSpeedHu,
            player.Grounded, player.LastJumpWasPerfect, player.JumpCount > 0 && player.LastJumpWasDuck,
            indicator, hudKeys, settings.SpeedFontSize, hudCommandFeedbackRemaining > 0 ? hudCommandFeedback : null,
            CheckpointPanel,
            ShowMovementData && playback == null && jumpHudRemaining > 0 ? JumpStats.Last : null, ShowStrafeData,
            HudTimerSettings.FirstLevel.PreciseTimer, HudTimerSettings.FirstLevel.ShowStoppedTimer);
        var hud = HudScreenPresentation.Build(data, width, height, measure);
        var dialogue = SelfDialogueLayout.Build(Dialogue, width, height, dialogueMeasure ?? measure);
        return hud with
        {
            Backgrounds = [.. hud.Backgrounds, .. dialogue.Backgrounds],
            Texts = [.. hud.Texts, .. dialogue.Texts],
            SupplementalLines = supplementalHud.ToArray()
        };
    }
}
