using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Rendering;

// UV2 and atlas scale/offset follow Unity's bottom-left texture coordinates.
[StructLayout(LayoutKind.Sequential)]
public struct LightmapVertex
{
    public Vector3 Position, Normal;
    public Vector2 UV, LightmapUV;
}
public enum LightmapEncoding { Linear = 0, Rgbm = 1 }
// Multiplier also supports double-LDR by setting Linear and Multiplier = 2.
public sealed record BakedLightmap(string Color, string? Direction, Vector4 ScaleOffset,
    LightmapEncoding Encoding = LightmapEncoding.Linear, float Multiplier = 1, bool ColorSrgb = false);
