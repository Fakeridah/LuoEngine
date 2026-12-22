using System.Runtime.InteropServices;
using Luo.Engine;

namespace Fixture.Custom;

public sealed class Module : IGameModule
{
    [DllImport("FixtureMathNative", CallingConvention = CallingConvention.Cdecl)]
    private static extern int FixtureAdd(int a, int b);

    public int Add(int a, int b) => FixtureAdd(a, b);
    public void Initialize(GameContext context) { }
    public void FixedUpdate(GameContext context, InputState input, float dt) { }
    public void Update(GameContext context, float dt) { }
    public void Command(GameContext context, string command) { }
    public void Shutdown(GameContext context) { }
}
