using Luo.Engine;
using LUO.Game.Gameplay;
using LUO.Game.Movement;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private ReplayData? manualReplay;
    private SourcePlayer? liveBeforeReplay;
    private bool manualRecording, pausedBeforeReplay;

    private string ManualReplayKey => "luo.replay.manual.v1." + current?.Id;

    private void ResetManualReplay()
    {
        manualReplay = null;
        manualRecording = false;
        pausedBeforeReplay = false;
        liveBeforeReplay = null;
    }

    private void StartManualRecording(GameContext context, bool notify = true)
    {
        if (current == null || player == null || playback != null || finished) return;
        manualReplay = new ReplayData { LevelId = current.Id };
        manualRecording = true;
        if (notify) Notify(context, "回放录制已开始。");
    }

    private void StopManualRecording(GameContext context)
    {
        if (!manualRecording) return;
        manualRecording = false;
        Notify(context, "回放录制已停止。");
    }

    private void SaveManualRecording(GameContext context)
    {
        if (current == null || !ReplayValidation.IsValid(manualReplay, current.Id, MaxReplayFrames))
        { Notify(context, "没有可保存的录制。"); return; }
        var snapshot = new ReplayData { LevelId = current.Id, Frames = new(manualReplay!.Frames) };
        if (Save(context, ManualReplayKey, snapshot)) Notify(context, "回放录制已保存。");
    }

    private void LoadManualRecording(GameContext context)
    {
        if (current == null) return;
        var clip = Read<ReplayData>(context, ManualReplayKey, null!);
        StartReplay(context, clip);
    }

    private void HandleManualReplay(GameContext context, string argument)
    {
        switch (argument.Trim().ToLowerInvariant())
        {
            case "start": StartManualRecording(context); break;
            case "stop": StopManualRecording(context); break;
            case "save": SaveManualRecording(context); break;
            case "play": StartReplay(context, manualReplay); break;
            case "load": LoadManualRecording(context); break;
            default: Notify(context, "回放命令使用 start、stop、save、play 或 load。"); break;
        }
    }

    private void ShowReplayTools(GameContext context)
    {
        screen = Screen.Replay; BeginOverlay(context, "回放");
        Line(context, manualRecording ? "正在录制" : "录制已停止");
        Line(context, $"录制帧数 {manualReplay?.Frames.Count ?? 0}");
        if (playback == null)
        {
            if (!finished) Button(context, "开始录制并继续", () => { StartManualRecording(context); Resume(context); });
            if (manualRecording) Button(context, "停止录制", () => { StopManualRecording(context); ShowReplayTools(context); });
            if (manualReplay?.Frames.Count > 0)
            {
                Button(context, "保存录制", () => { SaveManualRecording(context); ShowReplayTools(context); });
                Button(context, "播放录制", () => StartReplay(context, manualReplay));
            }
            Button(context, "导入 Unity 回放", () => BeginUnityReplayImport(context, null));
            Button(context, "载入已保存录制", () => LoadManualRecording(context));
            Button(context, "播放最佳回放", () => StartReplay(context));
        }
        else Button(context, "结束回放", () => StopReplay(context));
        Button(context, "返回", () => ReturnFromReplayTools(context));
    }

    private void ReturnFromReplayTools(GameContext context)
    {
        if (finished && current != null) ShowResults(context, CurrentProgress());
        else ShowPause(context);
    }
}
