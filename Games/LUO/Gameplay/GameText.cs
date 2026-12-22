using System.Text.RegularExpressions;

namespace LUO.Game.Gameplay;

// Translates the game's own interface labels. Catalog and atlas content use
// their authored language fields.
public static class GameText
{
    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        ["GOKZ 命令需要子命令。"] = "A GOKZ subcommand is required.",
        ["计时已开始。"] = "Timer started.", ["计时已停止。"] = "Timer stopped.",
        ["计时已暂停。"] = "Timer paused.", ["计时已恢复。"] = "Timer resumed.",
        ["此处无法暂停计时。"] = "The timer cannot be paused here.", ["计时未暂停。"] = "The timer is not paused.",
        ["跑图已重新开始。"] = "Run restarted.", ["起点被占用。"] = "The start position is blocked.",
        ["已返回起点。"] = "Returned to start.", ["当前无法建立检查点。"] = "A checkpoint cannot be created now.",
        ["没有上一个检查点。"] = "No previous checkpoint.", ["没有下一个检查点。"] = "No next checkpoint.",
        ["检查点菜单已显示。"] = "Checkpoint menu opened.", ["检查点菜单已隐藏。"] = "Checkpoint menu closed.",
        ["模式可选 vanilla、simplekz 或 kztimer。"] = "Mode must be vanilla, simplekz or kztimer.",
        ["回放命令使用 start、stop 或 save。"] = "Replay commands are start, stop or save.",
        ["涂鸦已开始。"] = "Painting started.", ["涂鸦已停止。"] = "Painting stopped.",
        ["涂鸦已放置。"] = "Paint placed.", ["涂鸦支持 color、size、clear 和 options。"] = "Paint supports color, size, clear and options.",
        ["导入 Unity 图鉴"] = "Import Unity Atlas", ["Unity 图鉴预览"] = "Unity Atlas Preview",
        ["无法读取 Unity 图鉴。"] = "Could not read the Unity atlas.",
        ["图鉴已合并并保存。"] = "Atlas merged and saved.",
        ["已有阅读与收藏状态将保留。"] = "Existing read and favorite states will be kept.",
        ["导入进度文件时仅处理收藏。"] = "Progress files contribute favorites only.",
        ["导入 Unity 进度"] = "Import Unity Progress", ["Unity 进度预览"] = "Unity Progress Preview",
        ["合并并保存"] = "Merge and Save", ["进度已合并并保存。"] = "Progress merged and saved.",
        ["无法读取 Unity 进度。"] = "Could not read Unity progress.",
        ["已有进度保留较高的尝试次数和较快的最佳时间。"] = "Existing progress keeps the higher attempt count and faster best time.",
        ["收藏与最近列表不会导入。"] = "Favorites and recent lists are not imported.",
        ["未采用导入的继续位置。"] = "The imported resume location will not be used.",
        ["继续时使用已有检查点或关卡起点。"] = "Continuing will use an existing checkpoint or the level start.",
        ["继续位置从导入文件恢复。"] = "The resume location will be imported.",
        ["检查点时间与跳跃数从零开始。"] = "Checkpoint time and jumps start at zero.",
        ["导入 Unity 按键"] = "Import Unity Bindings", ["Unity 按键预览"] = "Unity Bindings Preview",
        ["无法读取 Unity 按键覆盖。"] = "Could not read Unity binding overrides.",
        ["返回快捷键"] = "Back to Shortcuts", ["快捷键冲突，未采用本次覆盖。"] = "Shortcut conflict. Overrides were not used.",
        ["快捷键冲突，已保留原绑定。"] = "Shortcut conflict. Existing bindings were kept.",
        ["运动、暂停、复合按键和其他设备需要宿主支持。"] = "Movement, pause, composite bindings and other devices require host support.",
        ["涂鸦键目前只支持按下触发。"] = "The paint key currently triggers on press only.",
        ["部分按键覆盖无法映射，已保留当前绑定。"] = "Some bindings could not be mapped. Their current values were kept.",
        ["导入 Unity 回放"] = "Import Unity Replay", ["Unity 回放预览"] = "Unity Replay Preview",
        ["无法读取 Unity 回放。"] = "Could not read the Unity replay.",
        ["原文件不包含关卡、重力或梯子状态，请确认关卡及整段重力方向。"] =
            "The file has no level, gravity or ladder state. Confirm the level and gravity for the whole clip.",
        ["旋转使用原文件记录的角色旋转。"] = "Rotation uses the recorded player rotation.",
        ["原时间戳有变化，播放按每固定步一帧进行。"] = "Timestamps vary. Playback advances one frame per fixed step.",
        ["采用会替换当前内存中的手动录制。"] = "Using this replaces the current in-memory manual recording.",
        ["普通重力并采用"] = "Use Normal Gravity", ["反向重力并采用"] = "Use Reverse Gravity",
        ["返回回放"] = "Back to Replay",
        ["导入 Unity 设置"] = "Import Unity Settings", ["Unity 设置预览"] = "Unity Settings Preview",
        ["采用到草稿"] = "Use in Draft",
        ["无法读取 Unity 设置。"] = "Could not read Unity settings.",
        ["以下设置将写入草稿，应用后保存。"] = "These settings will be added to the draft. Apply to save.",
        ["未支持的字段将保留当前值。"] = "Unsupported fields keep their current values.",
        ["高倍多重采样需要宿主设备能力。"] = "Higher MSAA levels require host device capabilities.",
        ["音频设置"] = "Audio Settings", ["主音量"] = "Master Volume", ["音乐音量"] = "Music Volume",
        ["进入设置"] = "Entry Settings", ["恢复全局默认"] = "Use Global Defaults",
        ["移动数据"] = "Movement Data", ["操作提示"] = "Control Tips", ["模式 标准"] = "Mode Standard",
        ["快捷键设置"] = "Shortcut Settings", ["选择按键"] = "Choose Key", ["返回设置"] = "Back to Settings",
        ["重置快捷键"] = "Reset Shortcuts", ["运动和暂停按键由宿主处理。"] = "Movement and pause keys are handled by the host.",
        ["切换自由视角"] = "Toggle Free View", ["切换重力"] = "Toggle Gravity", ["保存位置"] = "Save Position",
        ["读取位置"] = "Load Position", ["交互"] = "Interact", ["放置涂鸦"] = "Place Paint",
        ["继续游戏"] = "Continue", ["章节选择"] = "Chapter Select", ["渲染图鉴"] = "Render Atlas",
        ["游戏记录"] = "Game Records", ["游戏设置"] = "Game Settings", ["关于游戏"] = "About",
        ["退出游戏"] = "Quit", ["暂无进行中的关卡"] = "No level in progress.",
        ["空间、渲染与运动系统的测试框架。"] = "A test framework for spatial, rendering and movement systems.",
        ["当前内容包含测试场景 A / B / C。"] = "Current content includes test scenes A, B and C.",
        ["返回"] = "Back", ["确认"] = "Confirm", ["取消"] = "Cancel",
        ["退出游戏？未保存的设置将不会应用。"] = "Quit the game? Unapplied settings will be discarded.",
        ["关卡选择"] = "Level Select", ["原有目录"] = "Legacy Catalog", ["渲染目录"] = "Render Catalog",
        ["章节目录"] = "Chapter Catalog", ["主菜单"] = "Main Menu", ["返回主菜单"] = "Return to Main Menu",
        ["返回主菜单？"] = "Return to the main menu?", ["开始"] = "Start", ["开始关卡"] = "Start Level",
        ["前置条件未满足或尚未发布。"] = "Prerequisites are unmet or the level is unpublished.",
        ["此条目尚无独立场景。"] = "This entry has no standalone scene yet.",
        ["关卡完成"] = "Level Complete", ["重新开始"] = "Restart", ["重新开始当前关卡？"] = "Restart this level?",
        ["查看最佳回放"] = "View Best Replay", ["回放工具"] = "Replay Tools", ["已暂停"] = "Paused",
        ["继续"] = "Resume", ["退出"] = "Quit", ["读取检查点"] = "Load Checkpoint",
        ["章节信息"] = "Chapter information", ["关卡信息"] = "Level Information", ["关卡设置"] = "Level settings",
        ["返回章节"] = "Return to chapters", ["返回章节目录？"] = "Return to chapters?", ["跑图工具"] = "Run tools",
        ["跑图检查点"] = "Run Checkpoints", ["跳跃统计与测距"] = "Jump Statistics and Measure",
        ["跑图成绩"] = "Run Records", ["本地竞速"] = "Local Race", ["回放"] = "Replay",
        ["涂鸦"] = "Paint", ["图鉴"] = "Atlas", ["关卡记录"] = "Level Records",
        ["结束回放"] = "End Replay", ["建立检查点"] = "Create Checkpoint",
        ["读取当前检查点"] = "Load Current Checkpoint", ["上一个检查点"] = "Previous Checkpoint",
        ["下一个检查点"] = "Next Checkpoint", ["开始竞速并继续"] = "Start Race and Resume",
        ["结束本地参赛"] = "Finish Local Racer", ["结束竞速"] = "End Race",
        ["清空本关成绩"] = "Clear Level Records", ["确认清空"] = "Confirm Clear",
        ["清空后无法恢复本关的跑图成绩。"] = "Cleared level records cannot be restored.",
        ["当前位置设为起点并继续"] = "Set Measure Start and Resume",
        ["当前位置设为终点并继续"] = "Set Measure End and Resume", ["清除测距"] = "Clear Measurement",
        ["尚无已完成的跳跃。"] = "No completed jumps.", ["尚未记录测距起点。"] = "No measurement start set.",
        ["中心面板"] = "Center Panel", ["跑图类型标记"] = "Run Type Label",
        ["导入 GOKZ 配置"] = "Import GOKZ Profile", ["GOKZ 配置预览"] = "GOKZ Profile Preview",
        ["无法读取 GOKZ 配置。"] = "Could not read the GOKZ profile.",
        ["原文件不包含场景路径，请确认配置属于当前关卡。"] = "The file has no scene path. Confirm it belongs to the current level.",
        ["减少动态效果"] = "Reduce Motion", ["高对比度"] = "High Contrast",
        ["显示其他玩家"] = "Show Other Players",
        ["自动保存"] = "Auto Save", ["速度显示"] = "Speed Display",
        ["按键显示"] = "Key Display", ["死转向提示"] = "Deadstrafe Indicator",
        ["操作说明"] = "Control Hints", ["跑图检查点消息"] = "Checkpoint Messages",
        ["计时显示"] = "Timer Display", ["运动诊断"] = "Movement Diagnostics",
        ["异常成绩失效"] = "Invalidate Violations", ["跳跃统计"] = "Jump Statistics",
        ["转向统计"] = "Strafe Statistics", ["字幕"] = "Subtitles", ["定时提示"] = "Timed Tips",
        ["恢复默认"] = "Restore Defaults", ["应用更改"] = "Apply Changes", ["取消并返回"] = "Cancel and Back",
        ["修改保存在草稿中，应用后生效。"] = "Changes take effect when applied.",
        ["玩家设置作为新关卡的默认值。"] = "Player settings are the defaults for new levels.",
        ["玩家显示和涂鸦设置仅用于当前关卡。"] = "Player display and paint settings apply to this level.",
        ["设置保存失败，草稿已保留。"] = "Could not save settings. Your draft was kept.",
        ["设置已应用并保存。"] = "Settings applied and saved.",
        ["图鉴分类"] = "Atlas Categories", ["全部分类"] = "All Categories", ["查看关卡"] = "View Level", ["关联内容"] = "Related Content",
        ["全部"] = "All", ["清除搜索"] = "Clear Search", ["上一页"] = "Previous Page",
        ["下一页"] = "Next Page", ["收藏"] = "Favorite", ["取消收藏"] = "Remove Favorite",
        ["完成前置关卡后可查看。"] = "Complete the prerequisites to view this entry.",
        ["简介"] = "Summary", ["原理"] = "Principle", ["关键参数"] = "Key Parameters", ["参考"] = "References",
        ["尚无记录"] = "No records yet", ["已完成"] = "Completed", ["进行中"] = "In Progress",
        ["尚未开放"] = "Locked", ["正在录制"] = "Recording", ["录制已停止"] = "Recording Stopped",
        ["开始录制并继续"] = "Start Recording and Resume", ["停止录制"] = "Stop Recording",
        ["保存录制"] = "Save Recording", ["播放录制"] = "Play Recording",
        ["载入已保存录制"] = "Load Saved Recording", ["播放最佳回放"] = "Play Best Replay",
        ["清除标记"] = "Clear Marks", ["红"] = "Red", ["白"] = "White", ["黑"] = "Black",
        ["蓝"] = "Blue", ["棕"] = "Brown", ["绿"] = "Green", ["黄"] = "Yellow", ["紫"] = "Purple",
        ["小"] = "Small", ["中"] = "Medium", ["大"] = "Large",
        ["检查点已失效，已回到起点。"] = "Checkpoint expired. Returned to the start.",
        ["存档需要检查，详情见日志。"] = "Save data needs attention. See the log.",
        ["自由视角"] = "Free View", ["恢复碰撞"] = "Collision Restored",
        ["重力方向已切换。"] = "Gravity direction changed.", ["重力方向已切换"] = "Gravity direction changed.",
        ["已返回起点"] = "Returned to Start", ["没有可继续的关卡。"] = "No level to continue.",
        ["保存失败，请查看日志。"] = "Save failed. See the log.",
        ["检查点已保存。"] = "Checkpoint saved.", ["已读取检查点。"] = "Checkpoint loaded.",
        ["没有有效检查点，已回到关卡起点。"] = "No valid checkpoint. Returned to the level start.",
        ["没有可用的跑图检查点。"] = "No run checkpoints available.", ["检查点被占用。"] = "Checkpoint is blocked.",
        ["检查点已读取。"] = "Checkpoint loaded.", ["位置和速度已保存。"] = "Position and velocity saved.",
        ["位置和速度已恢复。"] = "Position and velocity restored.", ["没有可用的保存位置。"] = "No saved position.",
        ["测距起点已记录。"] = "Measurement start recorded.", ["尚未记录测距点。"] = "No measurement points recorded.",
        ["测距已清除。"] = "Measurement cleared.", ["尚无跳跃统计。"] = "No jump statistics yet.",
        ["没有可用的回放。"] = "No replay available.", ["回放录制已开始。"] = "Replay recording started.",
        ["回放录制已停止。"] = "Replay recording stopped.", ["没有可保存的录制。"] = "No recording to save.",
        ["回放录制已保存。"] = "Recording saved.", ["回放录制已达到五分钟上限。"] = "Recording reached the five-minute limit.",
        ["回放前的位置已被占用，请读取检查点或重新开始。"] = "The previous position is blocked. Load a checkpoint or restart.",
        ["视线内没有可用表面或标记距离过近。"] = "No usable surface in view or the mark is too close.",
        ["涂鸦标记已清除。"] = "Paint marks cleared.", ["计时开始"] = "Timer started",
        ["大小可选 small、medium、big。"] = "Size options are small, medium and big.",
        ["涂鸦支持 color、size、clear 和 options。"] = "Paint supports color, size, clear and options.",
        ["回放命令使用 start、stop、save、play 或 load。"] = "Replay commands are start, stop, save, play and load.",
        ["KZTimer 预加速在有效 A/D 转向时最高可达 276 HU/s。"] =
            "KZTimer prestrafe can reach 276 HU/s with valid A/D turns.",
        ["位置存档会保存位置、视角和速度。"] = "Position saves include position, view and velocity.",
        ["穿过墙面开口，转身可返回"] = "Pass through the opening and turn around to return.",
        ["Esc 暂停 · Q 重力 · N 自由视角 · K/L 检查点 · F5/F9 存读位置"] =
            "Esc Pause · Q Gravity · N Free View · K/L Checkpoints · F5/F9 Save/Load Position",
        ["左"] = "Left", ["右"] = "Right", ["已停止"] = "Stopped",
        ["开"] = "On", ["关"] = "Off", ["关闭"] = "Off", ["中文"] = "Chinese"
    };

    private static readonly (string From, string To)[] Prefixes =
    [
        ("切换重力 = ", "Toggle Gravity = "), ("交互 = ", "Interact = "), ("放置涂鸦 = ", "Place Paint = "),
        ("当前关卡 ", "Current Level "), ("出生位置 ", "Start Position "), ("模式 ", "Mode "),
        ("灵敏度 ", "Sensitivity "), ("视角灵敏度 ", "Look Sensitivity "),
        ("速度字号 ", "Speed Font Size "),
        ("主音量 ", "Master Volume "), ("音乐音量 ", "Music Volume "),
        ("多重采样 ", "MSAA "), ("界面音量 ", "UI Volume "), ("效果音量 ", "Effects Volume "),
        ("运动模式 ", "Movement Mode "), ("语言 ", "Language "), ("筛选 ", "Filter "),
        ("分类 ", "Category "), ("范围 ", "Scope "), ("状态 ", "Status "),
        ("下一关  ", "Next Level  "), ("关联  ", "Related  "), ("搜索  ", "Search  "),
        ("最佳  ", "Best  "), ("最佳 ", "Best "), ("上次  ", "Last  "), ("最近游玩  ", "Last Played  "),
        ("时间 ", "Time "), ("跑图 ", "Run "), ("竞速 ", "Race "), ("诊断 ", "Diagnostics "),
        ("测距 ", "Distance "), ("录制帧数 ", "Recorded Frames "),
        ("已建立 ", "Created "), ("当前 CP #", "Current CP #"),
        ("分类 ", "Category "), ("选择 ", "Select "),
        ("检查点 #", "Checkpoint #"), ("检查点 ", "Checkpoint "),
        ("涂鸦颜色 ", "Paint Color "), ("涂鸦大小 ", "Paint Size "), ("大小 ", "Size "),
        ("简介\n", "Summary\n"), ("原理\n", "Principle\n"), ("关键参数\n", "Key Parameters\n"), ("参考\n", "References\n")
    ];

    public static string Localize(string text, bool english)
    {
        if (!english || string.IsNullOrEmpty(text) || !text.Any(c => c >= '\u4e00' && c <= '\u9fff')) return text;
        if (Labels.TryGetValue(text, out var label)) return label;
        var modeChanged = Regex.Match(text, @"^运动模式已切换为 (\w+)。$");
        if (modeChanged.Success) return "Movement mode set to " + modeChanged.Groups[1] + ".";
        if (text.StartsWith("未知 GOKZ 命令 ", StringComparison.Ordinal)) return "Unknown GOKZ command " + text["未知 GOKZ 命令 ".Length..];
        var skippedBindings = Regex.Match(text, @"^跳过 (\d+) 项，保留现有绑定。$");
        if (skippedBindings.Success) return "Skipped " + skippedBindings.Groups[1] + " bindings. Existing values were kept.";
        var replayFrames = Regex.Match(text, @"^帧数 (\d+) · (.+) 秒$");
        if (replayFrames.Success) return "Frames " + replayFrames.Groups[1] + " · " + replayFrames.Groups[2] + " seconds";
        if (text.StartsWith("✓ ", StringComparison.Ordinal)) return "✓ " + Localize(text[2..], true);
        if (text.StartsWith("[GOKZ] ", StringComparison.Ordinal)) return "[GOKZ] " + Localize(text[7..], true);
        if (text.EndsWith(" 开", StringComparison.Ordinal) || text.EndsWith(" 关", StringComparison.Ordinal))
            return Localize(text[..^2], true) + (text.EndsWith(" 开", StringComparison.Ordinal) ? " On" : " Off");
        var fixedMsaa = Regex.Match(text, @"^多重采样 (.+)，本关固定。$");
        if (fixedMsaa.Success) return "MSAA " + Localize(fixedMsaa.Groups[1].Value, true) + " (fixed for this level)";
        var race = Regex.Match(text, @"^(进行中|已停止) · (.+)$");
        if (race.Success) return Localize(race.Groups[1].Value, true) + " · " + race.Groups[2];
        var record = Regex.Match(text, @"^课程 (\d+) · #(.+?) · (.+?) · (.+?) · (有效|无效) · 传送 (\d+)$");
        if (record.Success)
            return "Course " + record.Groups[1] + " · #" + record.Groups[2] + " · " + record.Groups[3] +
                " · " + record.Groups[4] + " · " + (record.Groups[5].Value == "有效" ? "Valid" : "Invalid") +
                " · Teleports " + record.Groups[6];
        var speeds = Regex.Match(text, @"^起跳 (.+?) · 最高 (.+?) · 落地 (.+?) HU/s$");
        if (speeds.Success) return "Takeoff " + speeds.Groups[1] + " · Peak " + speeds.Groups[2] +
            " · Landing " + speeds.Groups[3] + " HU/s";
        var direction = Regex.Match(text, @"^(左|右) (.+)$");
        if (direction.Success) return Localize(direction.Groups[1].Value, true) + " " + direction.Groups[2];
        var extra = Regex.Match(text, @"^另有 (\d+) 次转向$");
        if (extra.Success) return "Additional Strafes " + extra.Groups[1];
        var atlasImport = Regex.Match(text, @"^匹配 (\d+) 项 · 新阅读 (\d+) 项 · 新收藏 (\d+) 项 · 更新日期 (\d+) 项 · 未知 (\d+) 项$");
        if (atlasImport.Success) return "Matched " + atlasImport.Groups[1] + " · New reads " + atlasImport.Groups[2] +
            " · New favorites " + atlasImport.Groups[3] + " · Updated dates " + atlasImport.Groups[4] +
            " · Unknown " + atlasImport.Groups[5];
        var imported = Regex.Match(text, @"^匹配 (\d+) 项 · 新完成 (\d+) 项 · 未知 (\d+) 项$");
        if (imported.Success) return "Matched " + imported.Groups[1] + " · Newly completed " +
            imported.Groups[2] + " · Unknown " + imported.Groups[3];
        var page = Regex.Match(text, @"^第 (\d+)/(\d+) 页(?:\s*·\s*(\d+) 项)?$");
        if (page.Success)
            return "Page " + page.Groups[1] + "/" + page.Groups[2] +
                (page.Groups[3].Success ? " · " + page.Groups[3] + " items" : "");
        var jump = Regex.Match(text, @"^跳跃 (\d+)\s*·\s*检查点读取 (\d+)$");
        if (jump.Success) return "Jumps " + jump.Groups[1] + " · Checkpoint Loads " + jump.Groups[2];
        var strafe = Regex.Match(text, @"^转向 (\d+) · 同步 (.+)$");
        if (strafe.Success) return "Strafes " + strafe.Groups[1] + " · Sync " + strafe.Groups[2];
        var attempts = Regex.Match(text, @"^尝试 (\d+) · 检查点读取 (\d+)$");
        if (attempts.Success) return "Attempts " + attempts.Groups[1] + " · Checkpoint Loads " + attempts.Groups[2];
        var marks = Regex.Match(text, @"^已放置 (\d+) 个标记$");
        if (marks.Success) return "Marks Placed " + marks.Groups[1];
        var created = Regex.Match(text, @"^已建立 (\d+) 个$");
        if (created.Success) return "Created " + created.Groups[1];
        var checkpoint = Regex.Match(text, @"^检查点 #(\d+) 已建立。$");
        if (checkpoint.Success) return "Checkpoint #" + checkpoint.Groups[1] + " created.";
        if (text.EndsWith(" · 已收藏", StringComparison.Ordinal)) return text[..^6] + " · Favorite";
        if (text.EndsWith("  ·  未开放", StringComparison.Ordinal)) return text[..^8] + "  ·  Locked";
        if (text.StartsWith("颜色 ", StringComparison.Ordinal) && text.Contains(" · 大小 ", StringComparison.Ordinal))
        {
            var parts = text[3..].Split(" · 大小 ", 2);
            return "Color " + Localize(parts[0], true) + " · Size " + Localize(parts[1], true);
        }
        foreach (var (from, to) in Prefixes)
            if (text.StartsWith(from, StringComparison.Ordinal))
            {
                string tail = text[from.Length..];
                // Search text and authored content are preserved verbatim.
                return to + (from == "搜索  " || from.EndsWith('\n') ? tail : Localize(tail, true));
            }
        return text;
    }
}
