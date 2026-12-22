namespace LUO.Game;

using Luo.Engine;

public sealed partial class LuoGameModule
{
    private string? failedLoadLevel;
    private string levelLoadError = "";

    public bool LevelLoadFailed(GameContext context, string levelId, string error)
    {
        failedLoadLevel = string.IsNullOrWhiteSpace(levelId) ? null : levelId;
        string prefix = "Unable to load level " + levelId + ": ";
        string reason = error.StartsWith(prefix, StringComparison.Ordinal) ? error[prefix.Length..] : error;
        string unknown = "Unknown level: " + levelId;
        levelLoadError = English ? error : reason == unknown
            ? "未找到关卡：" + levelId : "关卡加载失败：" + reason;
        screen = Screen.Error;
        BeginOverlay(context, "加载失败");
        Line(context, levelLoadError);
        return true;
    }

    private void ReturnFromLoadError(GameContext context)
    {
        failedLoadLevel = null;
        levelLoadError = "";
        if (context.Level.Id == MenuLevel) ShowMain(context);
        else Request(context, MenuLevel);
    }
}
