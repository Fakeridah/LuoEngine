using System.Numerics;
using Luo.Engine;

// The synthetic level never enters the first-level environment branch.
namespace LUO.Game
{
    public static class LuoGameModule { public const string FirstLevel="unused-first-level"; }
}
namespace LUO.Game.Gameplay
{
    public static class UnityTestEnvironment
    {
        public const string SkyTexture="unused.png";
        public static void Apply(LevelData level,SceneRenderPlan plan) { }
        public static Vector3[] CreateProbe() => [];
    }
}
