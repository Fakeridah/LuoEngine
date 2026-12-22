using LUO.Game.Movement;

namespace LUO.Game.Gameplay;

public static class ReplayValidation
{
    public static bool IsValid(ReplayData? clip, string levelId, int maxFrames)
    {
        if (clip == null || clip.Version != 1 || clip.LevelId != levelId ||
            clip.TickInterval != SourcePlayer.TickInterval || clip.Frames == null ||
            clip.Frames.Count == 0 || clip.Frames.Count > maxFrames) return false;
        foreach (var frame in clip.Frames)
        {
            if (frame == null || !float.IsFinite(frame.Feet.LengthSquared()) ||
                !float.IsFinite(frame.Velocity.LengthSquared()) ||
                !float.IsFinite(frame.Rotation.LengthSquared()) || frame.Rotation.LengthSquared() < .5f ||
                !float.IsFinite(frame.LadderNormal.LengthSquared()) ||
                frame.GravitySign is not (-1 or 1) || !float.IsFinite(frame.DuckAmount) ||
                frame.DuckAmount < 0 || frame.DuckAmount > 1) return false;
        }
        return true;
    }
}
