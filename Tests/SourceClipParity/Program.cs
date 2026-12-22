using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using LUO.Game.Movement;

[StructLayout(LayoutKind.Sequential)]
struct NativeVector
{
    public float X, Y, Z;
    public NativeVector(Vector3 v) { X = v.X; Y = v.Y; Z = v.Z; }
    public readonly Vector3 ToVector() => new(X, Y, Z);
}

[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
delegate int NativeClip(NativeVector velocity, NativeVector normal, float overbounce, out NativeVector output);

static class Program
{
    static int Main(string[] args)
    {
        var method = typeof(SourcePlayer).GetMethod("ClipVelocity", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingMethodException("SourcePlayer.ClipVelocity");
        nint library = NativeLibrary.Load(Path.GetFullPath(args[0]));
        try
        {
            var reference = Marshal.GetDelegateForFunctionPointer<NativeClip>(
                NativeLibrary.GetExport(library, "RunClip"));
            var random = new Random(6042);
            float component() => (float)(random.NextDouble() * 2 - 1);
            Vector3 randomVector() => new(component(), component(), component());
            var axes = new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY,
                Vector3.UnitZ, -Vector3.UnitZ };
            const int count = 12000;
            const float toleranceHu = 0.001f;
            const float unit = SourcePlayer.UnitPerHu;
            int failures = 0, flagErrors = 0;
            float maximum = 0;
            var examples = new List<object>();
            for (int i = 0; i < count; i++)
            {
                Vector3 raw = randomVector();
                Vector3 normal = i < 60 ? axes[i % axes.Length] :
                    raw.LengthSquared() > 1e-6f ? Vector3.Normalize(raw) : Vector3.UnitY;
                Vector3 velocityHu = randomVector() * 1000;
                if (i % 4 == 0) velocityHu -= normal * Vector3.Dot(velocityHu, normal);
                if (i % 4 == 1) velocityHu = normal * ((i % 3 - 1) * 700f);
                if (i % 4 == 2) velocityHu += normal * 0.0001f;
                Vector3 velocity = velocityHu * unit;
                Vector3 inputHu = velocity / unit;
                int flags = reference(new(inputHu), new(normal), 1f, out NativeVector result);
                int expectedFlags = normal.Z > 0 ? 1 : normal.Z == 0 ? 2 : 0;
                if (flags != expectedFlags) flagErrors++;
                Vector3 actual = (Vector3)method.Invoke(null, new object[] { velocity, normal })! / unit;
                Vector3 expected = result.ToVector();
                Vector3 difference = Vector3.Abs(actual - expected);
                float error = MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z));
                maximum = MathF.Max(maximum, error);
                if (!float.IsFinite(error) || error > toleranceHu)
                {
                    failures++;
                    if (examples.Count < 8)
                        examples.Add(new { index = i, inputHu = new[] { inputHu.X, inputHu.Y, inputHu.Z },
                            normal = new[] { normal.X, normal.Y, normal.Z },
                            expected = new[] { expected.X, expected.Y, expected.Z },
                            actual = new[] { actual.X, actual.Y, actual.Z }, errorHu = error });
                }
            }
            Console.WriteLine(JsonSerializer.Serialize(new { cases = count, overbounce = 1,
                toleranceHu, maximumErrorHu = maximum, failures, flagErrors, examples }));
            return failures == 0 && flagErrors == 0 ? 0 : 1;
        }
        finally { NativeLibrary.Free(library); }
    }
}
