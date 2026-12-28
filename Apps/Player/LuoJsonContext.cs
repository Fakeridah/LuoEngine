using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Luo.Engine;
using LUO.Game;
using LUO.Game.Gameplay;

namespace LuoPlayer;

// NativeAOT cannot generate reflection-based JSON serializers at runtime.
// All JSON DTOs used by the player, runtime and LUO game are statically
// registered here so serialization is fully source-generated and AOT-safe.
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    IncludeFields = true,
    WriteIndented = true,
    Converters = new[] { typeof(JsonStringEnumConverter) },
    GenerationMode = JsonSourceGenerationMode.Default)]
[JsonSerializable(typeof(ProjectData))]
[JsonSerializable(typeof(LevelData))]
[JsonSerializable(typeof(SceneObject))]
[JsonSerializable(typeof(ColliderSpec))]
[JsonSerializable(typeof(LayerTagSettings))]
[JsonSerializable(typeof(InputState))]
[JsonSerializable(typeof(Vector2))]
[JsonSerializable(typeof(Vector3))]
[JsonSerializable(typeof(Vector4))]
[JsonSerializable(typeof(Quaternion))]
[JsonSerializable(typeof(SceneRenderPlan))]
[JsonSerializable(typeof(GameSettings))]
[JsonSerializable(typeof(GameProgress))]
[JsonSerializable(typeof(CatalogEntry))]
[JsonSerializable(typeof(CatalogEntry[]))]
[JsonSerializable(typeof(RunRecord))]
[JsonSerializable(typeof(ReplayData))]
[JsonSerializable(typeof(RunRecordData))]
[JsonSerializable(typeof(RunRecordBook))]
[JsonSerializable(typeof(ScenePlayerProfile))]
[JsonSerializable(typeof(SceneMovementPreference))]
[JsonSerializable(typeof(AtlasDocument))]
[JsonSerializable(typeof(AtlasStateData))]
[JsonSerializable(typeof(AtlasEntryState))]
[JsonSerializable(typeof(FirstLevelPlayerSpawn))]
[JsonSerializable(typeof(HudTimerSettings))]
[JsonSerializable(typeof(PlayerCameraSettings))]
[JsonSerializable(typeof(PlayerFeatureSettings))]
[JsonSerializable(typeof(PlayerTipsSettings))]
[JsonSerializable(typeof(ParticleEffectAsset))]
[JsonSerializable(typeof(SelfDialogueDefinition))]
[JsonSerializable(typeof(SelfDialogueLine))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(Dictionary<string, int>))]
[JsonSerializable(typeof(HashSet<string>))]
[JsonSerializable(typeof(string[]))]
internal partial class LuoJsonContext : JsonSerializerContext
{
}
