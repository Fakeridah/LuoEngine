using System.Runtime.InteropServices;
using Luo.Engine;

namespace Fixture.Native;

public sealed class Module : IGameModule
{
    [DllImport("LuoNative", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr LuoPhysicsCreate();
    [DllImport("LuoNative", CallingConvention = CallingConvention.Cdecl)]
    private static extern void LuoPhysicsDestroy(IntPtr world);

    public bool CheckNative()
    {
        IntPtr world = LuoPhysicsCreate();
        if (world == IntPtr.Zero) return false;
        LuoPhysicsDestroy(world);
        return true;
    }
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
