using Luo.Engine;
using LUO.Game.Gameplay;

namespace LUO.Game;

public sealed partial class LuoGameModule
{
    public SelfDialogue Dialogue { get; } = new();
    private readonly Dictionary<uint, SelfDialogueDefinition> dialogueZones = [];
    private readonly HashSet<uint> completedDialogueZones = [];
    private uint dialogueVoice;

    private void StopDialogueVoice(GameContext context)
    {
        if (dialogueVoice == 0) return;
        context.Audio.Stop(dialogueVoice);
        UntrackAudioVoice(dialogueVoice);
        dialogueVoice = 0;
    }

    private void PlayDialogueLine(GameContext context)
    {
        StopDialogueVoice(context);
        string path = Dialogue.Current?.Audio ?? "";
        if (path.Length == 0 || failedSounds.Contains(path) || AudioLevels.Volume(settings, AudioBus.Effects) <= 0) return;
        try
        {
            if (!sounds.TryGetValue(path, out uint sound))
            {
                sound = context.Audio.Load(path);
                if (sound == 0) return;
                sounds[path] = sound;
            }
            dialogueVoice = context.Audio.Play(sound, bus: AudioBus.Effects);
            TrackAudioVoice(context, dialogueVoice, AudioBus.Effects);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or DllNotFoundException or EntryPointNotFoundException)
        {
            failedSounds.Add(path);
            context.Log("Dialogue audio unavailable: " + path + " " + e.Message);
        }
    }

    private bool StartDialogue(GameContext context, uint owner, SelfDialogueDefinition definition)
    {
        if (!Dialogue.Start(owner, definition)) return false;
        Emit("dialogue-start", owner.ToString());
        Emit("dialogue-line", owner + ":0");
        PlayDialogueLine(context);
        return true;
    }

    private void EndDialogue(GameContext context, string reason)
    {
        if (!Dialogue.Active) return;
        uint owner = Dialogue.Owner;
        StopDialogueVoice(context);
        Dialogue.Stop();
        Emit("dialogue-end", owner + ":" + reason);
    }

    private void ResetDialogue(GameContext context)
    {
        StopDialogueVoice(context);
        Dialogue.Stop();
        dialogueZones.Clear();
        completedDialogueZones.Clear();
    }

    private void UpdateDialogueZones(GameContext context, HashSet<uint> now, HashSet<uint> entered)
    {
        if (Dialogue.Active && !now.Contains(Dialogue.Owner)) EndDialogue(context, "exit");
        foreach (uint id in dialogueZones.Keys.Where(id => !now.Contains(id)).ToArray()) dialogueZones.Remove(id);
        completedDialogueZones.RemoveWhere(id => !now.Contains(id));
        foreach (var obj in context.Level.Objects)
        {
            if (obj.Role != "self-dialogue" || !entered.Contains(obj.Id) || obj.Collider?.Sensor != true) continue;
            if (!obj.Properties.TryGetValue("dialogue", out string? json) ||
                !SelfDialogue.TryParse(json, out var definition) || definition == null)
            {
                context.Log("Invalid self-dialogue on " + obj.Name);
                continue;
            }
            dialogueZones[obj.Id] = definition;
            if (definition.Trigger == SelfDialogueTrigger.Collision && !Dialogue.Active)
                StartDialogue(context, obj.Id, definition);
        }
    }

    private bool HandleDialogueInput(GameContext context, IReadOnlySet<string> pressed)
    {
        if (Dialogue.Active)
        {
            if (!pressed.Contains(Dialogue.Definition!.ActionKey)) return false;
            uint owner = Dialogue.Owner;
            switch (Dialogue.Advance())
            {
                case SelfDialogueAdvance.NextLine:
                    Emit("dialogue-next", owner.ToString());
                    Emit("dialogue-line", owner + ":" + Dialogue.LineIndex);
                    PlayDialogueLine(context);
                    break;
                case SelfDialogueAdvance.Ended:
                    StopDialogueVoice(context);
                    completedDialogueZones.Add(owner);
                    Emit("dialogue-next", owner.ToString());
                    Emit("dialogue-end", owner + ":complete");
                    break;
            }
            return true;
        }
        foreach (var obj in context.Level.Objects)
        {
            if (!inside.Contains(obj.Id) || completedDialogueZones.Contains(obj.Id) ||
                !dialogueZones.TryGetValue(obj.Id, out var definition) ||
                definition.Trigger != SelfDialogueTrigger.Input || !pressed.Contains(definition.ActionKey)) continue;
            return StartDialogue(context, obj.Id, definition);
        }
        return false;
    }
}
