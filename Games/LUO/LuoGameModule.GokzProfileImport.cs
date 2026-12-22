using System.Text.Json;
using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    private void BeginGokzProfileImport(GameContext context, string? path)
    {
        if (current == null || player == null) return;
        if (screen == Screen.Play) ShowPause(context);
        if (screen == Screen.Pause) ShowSettings(context);
        if (screen != Screen.Settings || settingsDraft == null) return;

        string source = string.IsNullOrWhiteSpace(path) ? UnityGokzProfileImport.DefaultPath : path.Trim().Trim('"');
        screen = Screen.GokzProfileImport;
        BeginOverlay(context, "GOKZ 配置预览");
        GokzProfilePreview preview;
        try { preview = UnityGokzProfileImport.Read(source, settingsDraft); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            Line(context, "无法读取 GOKZ 配置。");
            Line(context, source);
            context.Log("GOKZ 配置导入失败：" + e.Message);
            Button(context, "返回设置", () => RenderSettings(context));
            return;
        }

        Line(context, "原文件不包含场景路径，请确认配置属于当前关卡。");
        Line(context, CatalogLabel(current));
        Line(context, "以下设置将写入草稿，应用后保存。");
        foreach (string field in preview.Imported)
            Line(context, field + " = " + GokzProfileValue(preview.Draft, field) +
                (UnityGokzProfileImport.IsPreservedOnly(field) ? " （仅保存）" : ""));
        if (preview.Imported.Any(UnityGokzProfileImport.IsPreservedOnly))
            Line(context, "仅保存的旧字段尚未验证运行效果。");
        if (preview.Skipped.Length > 0)
        {
            Line(context, "未支持的字段将保留当前值。");
            Line(context, string.Join(", ", preview.Skipped.Take(8).Select(s => s.Length <= 48 ? s : s[..48] + "…")));
        }
        Button(context, "采用到草稿", () => { settingsDraft = preview.Draft.Copy(); RenderSettings(context); });
        Button(context, "返回设置", () => RenderSettings(context));
    }

    private static string GokzProfileValue(GameSettings s, string field) => field switch
    {
        "virtualButtonIndicators" => s.VirtualButtonIndicators.ToString(),
        "buttonThroughPlayers" => s.ButtonThroughPlayers.ToString(),
        "safeguard" => s.Safeguard.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "tpAngleFix" => s.TpAngleFix.ToString(),
        "showPlayers" => s.ShowPlayers.ToString(),
        "centerPanel" => s.ShowCenterPanel.ToString(), "showTimeType" => s.ShowTimeType.ToString(),
        "timerText" => s.ShowTimer.ToString(), "speedText" => s.ShowSpeed.ToString(),
        "deadStrafe" => s.ShowDeadStrafe.ToString(), "showKeys" => s.ShowKeys.ToString(),
        "showStrafeStats" => s.ShowStrafeStats.ToString(), "showControls" => s.ShowControls.ToString(),
        "jumpstatsEnabled" => s.ShowJumpStats.ToString(), "checkpointMessages" => s.ShowCheckpointMessages.ToString(),
        "tips" => s.ShowTips.ToString(), "paintColor" => s.PaintColor,
        "paintSize" => PaintTool.DiameterHu(s.PaintSize, s.PaintDiameterHu).ToString(System.Globalization.CultureInfo.InvariantCulture),
        "slayOnEnd" => s.SlayOnEnd.ToString(),
        "checkpointVolume" => s.CheckpointVolume.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "teleportVolume" => s.TeleportVolume.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "timerVolume" => s.TimerVolume.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "errorVolume" => s.ErrorVolume.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "jumpstatsVolume" => s.JumpStatsVolume.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "jumpstatsMinimumBroadcastTier" => s.JumpStatsMinimumBroadcastTier.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "checkpointSounds" => s.CheckpointSounds.ToString(), 
        "teleportSounds" => s.TeleportSounds.ToString(), 
        "errorSounds" => s.ErrorSounds.ToString(), 
        "jumpstatsChatReport" => s.JumpStatsChatReport.ToString(), 
        "jumpstatsConsoleReport" => s.JumpStatsConsoleReport.ToString(), 
        "jumpstatsSounds" => s.JumpStatsSounds.ToString(), 
        "jumpstatsFailstatsChat" => s.JumpStatsFailstatsChat.ToString(), 
        "jumpstatsFailstatsConsole" => s.JumpStatsFailstatsConsole.ToString(), 
        "quietSoundscapes" => s.QuietSoundscapes.ToString(), 
        "quietFallDamageSound" => s.QuietFallDamageSound.ToString(), 
        "quietAmbientSounds" => s.QuietAmbientSounds.ToString(), 
        _ => ""
    };
}
