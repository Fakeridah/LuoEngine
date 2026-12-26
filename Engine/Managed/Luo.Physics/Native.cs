using System.Numerics;
using System.Runtime.InteropServices;

namespace Luo.Physics;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeHit
{
    internal uint Body, Entity;
    internal float Fraction, Penetration;
    internal Vector3 Normal, Point;
    internal int Hit;
}
internal static class Native
{
    private const string Library = "LuoNative";
    static Native()
    {
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, (name, assembly, search) =>
        {
            if (name != Library) return IntPtr.Zero;
            string? directory = Environment.GetEnvironmentVariable("LUO_NATIVE_DIR");
            if (!string.IsNullOrWhiteSpace(directory) &&
                NativeLibrary.TryLoad(Path.Combine(directory, "LuoNative.dll"), out var handle)) return handle;
            return IntPtr.Zero;
        });
    }
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoApiVersion();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr LuoLastError();
    internal static string Error => Marshal.PtrToStringUTF8(LuoLastError()) ?? "Native physics error";
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr LuoPhysicsCreate();
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoPhysicsDestroy(IntPtr world);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsSetLayerCollisionMask(IntPtr world, uint layer, uint mask);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoPhysicsAddBox(IntPtr world, Vector3 p, Quaternion q, Vector3 half, int motion, uint layer, int sensor, float friction, float restitution, float mass, uint entity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoPhysicsAddSphere(IntPtr world, Vector3 p, Quaternion q, float radius, int motion, uint layer, int sensor, float friction, float restitution, float mass, uint entity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoPhysicsAddCapsule(IntPtr world, Vector3 p, Quaternion q, float radius, float halfCylinder, int motion, uint layer, int sensor, float friction, float restitution, float mass, uint entity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoPhysicsAddMesh(IntPtr world, [In] Vector3[] vertices, int vertexCount, [In] uint[] indices, int indexCount, Vector3 p, Quaternion q, uint layer, int sensor, uint entity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern uint LuoPhysicsAddMeshEx(IntPtr world, [In] Vector3[] vertices, int vertexCount, [In] uint[] indices, int indexCount, Vector3 p, Quaternion q, int motion, uint layer, int sensor, float friction, float restitution, float mass, uint entity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoPhysicsRemove(IntPtr world, uint body);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsSetPose(IntPtr world, uint body, Vector3 p, Quaternion q);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsGetPose(IntPtr world, uint body, out Vector3 p, out Quaternion q);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsSetVelocity(IntPtr world, uint body, Vector3 velocity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsGetVelocity(IntPtr world, uint body, out Vector3 velocity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsSetAngularVelocity(IntPtr world, uint body, Vector3 velocity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsGetAngularVelocity(IntPtr world, uint body, out Vector3 velocity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern void LuoPhysicsSetGravity(IntPtr world, Vector3 gravity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsStep(IntPtr world, float dt);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsRay(IntPtr world, Vector3 origin, Vector3 delta, uint mask, uint ignore, int sensors, out NativeHit hit);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsSweepBox(IntPtr world, Vector3 center, Vector3 half, Quaternion q, Vector3 delta, uint mask, uint ignore, int sensors, out NativeHit hit);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsSweepBoxAll(IntPtr world, Vector3 center, Vector3 half, Quaternion q, Vector3 delta, uint mask, uint ignore, int sensors, [Out] NativeHit[]? hits, int capacity);
    [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int LuoPhysicsOverlapBox(IntPtr world, Vector3 center, Vector3 half, Quaternion q, uint mask, uint ignore, int sensors, [Out] NativeHit[]? hits, int capacity);
}
