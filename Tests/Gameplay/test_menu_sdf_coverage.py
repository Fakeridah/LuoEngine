"""Check the shipped menu SDF font, its license and every BMP font selection."""
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.sax.saxutils import escape
import hashlib
import subprocess

ROOT = Path(__file__).resolve().parents[2]
FONT = ROOT / "Games/LUO/Content/UI/LuoApprovedSans.luofont"
FIXTURES = ROOT / "Tests/Rendering/Fixtures"
PROJECT = ROOT / "Games/LUO/LUO.Game.csproj"

PROGRAM = r'''
using System.IO.Compression;
using System.Text.Json;
using System.Numerics;
using Luo.Engine;
using LUO.Game;
using LUO.Game.Gameplay;

using var archive = ZipFile.OpenRead(args[0]);
using var manifest = archive.GetEntry("manifest.json")!.Open();
using var document = JsonDocument.Parse(manifest);
var supported = document.RootElement.GetProperty("characters").EnumerateObject()
    .Select(p => int.Parse(p.Name)).ToHashSet();
if (supported.Count != 938) throw new Exception("Unexpected font coverage");
for (int c = 0; c <= char.MaxValue; c++)
{
    string value = ((char)c).ToString();
    string expected = supported.Contains(c) || c is 9 or 10 or 13
        ? MenuArtwork.SdfFont : MenuArtwork.RegularFont;
    if (MenuArtwork.FontFor(value) != expected)
        throw new Exception($"Incorrect regular selection U+{c:X4}");
    if (MenuArtwork.FontFor(value, true) != MenuArtwork.BoldFont)
        throw new Exception($"Incorrect bold selection U+{c:X4}");
}
if (MenuArtwork.FontFor("LUO\U0001F600") != MenuArtwork.RegularFont ||
    MenuArtwork.FontFor("") != MenuArtwork.SdfFont)
    throw new Exception("Incorrect mixed or empty text selection");
Console.WriteLine("65536 BMP selections, bold and mixed-text fallback passed");

var calls = new List<(string Text, float Size, string? Font)>();
var host = new ScreenPresentation { Width = 1280, Height = 720,
    MeasureText = (text, size, font, bold) =>
    {
        calls.Add((text, size, font));
        return text.Length * (size == 25 ? 100 : 12);
    },
    ReadClipboardText = () => "ABC\U0001F600"
};
using var world = new EmptyWorld();
var context = new GameContext
{
    Physics = world, Level = new LevelData { Id = LuoGameModule.MenuLevel },
    Bodies = new Dictionary<uint, uint>(), Saves = new MemorySaves(),
    Presentation = host, RequestLevel = _ => {}, RequestExit = () => {}, Log = _ => {}
};
var game = new LuoGameModule();
game.Initialize(context);
void Draw() { host.Reset(); game.Update(context, 0); }
void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
Vector2 Center(Vector4 rect) => new(rect.X + rect.Z / 2, rect.Y + rect.W / 2);
try
{
    Draw();
    Require(game.ActivateHomeMenu(context, 1), "Open catalog");
    Draw();
    Require(context.Rendering.Main.ScreenSprites.Any(s =>
        s.Rect == new Vector4(0, 0, 1, 1) && s.Color == new Vector4(0, 0, 0, 1) && s.Texture == null),
        "Secondary menu must use the opaque black background");
    var stage = MenuArtwork.FitStage(host.Width, host.Height);
    host.PointerClick!(Center(MenuArtwork.StageRect(stage, CatalogBrowserView.SearchRect)));
    Require(host.KeyDown!("Ctrl+V"), "Paste mixed search");
    Draw();
    Require(host.KeyDown!("End") && host.KeyDown!("Left"), "Move search caret");
    calls.Clear();
    Draw();
    Require(calls.Any(x => x.Size == 27 && x.Text == "ABC" && x.Font == MenuArtwork.RegularFont),
        "Search prefix must use the full text font");
    game.Command(context, "pause");
    Require(game.ActivateHomeMenu(context, 6), "Open confirmation");
    Draw();
    context.Overlay.Lines.Clear();
    context.Overlay.Lines.Add("ABC\U0001F600ZZZZZZZZZZ");
    calls.Clear();
    Draw();
    Require(calls.Any(x => x.Size == 25 && x.Text == "ABC" && x.Font == MenuArtwork.RegularFont),
        "Confirmation wrap must use the full text font");
    Require(context.Rendering.Main.ScreenTexts.Any(t => t.Text.Contains("ABC") && t.FontFile == MenuArtwork.RegularFont),
        "Confirmation must render with the measured font");
    Console.WriteLine("Mixed-text search caret and confirmation wrapping passed");
}
finally { game.Shutdown(context); }

sealed class MemorySaves : ISaveStore
{
    public T? Read<T>(string key) => default;
    public void Write<T>(string key, T value) {}
}
sealed class EmptyWorld : IPhysicsWorld
{
    public void Dispose() {}
    public void SetLayerCollisionMatrix(IReadOnlyList<uint> masks) {}
    public uint AddBody(ColliderSpec spec, Vector3 position, Quaternion rotation, Vector3 scale, uint entity) => throw new NotSupportedException();
    public void Remove(uint body) {}
    public void SetPose(uint body, Vector3 position, Quaternion rotation) {}
    public BodyPose GetPose(uint body) => throw new NotSupportedException();
    public void SetVelocity(uint body, Vector3 velocity) {}
    public Vector3 GetVelocity(uint body) => default;
    public void SetGravity(Vector3 gravity) {}
    public void Step(float dt) {}
    public PhysicsHit? Raycast(Vector3 origin, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => null;
    public PhysicsHit? SweepBox(Vector3 center, Vector3 half, Quaternion rotation, Vector3 displacement, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => null;
    public IReadOnlyList<PhysicsHit> OverlapBox(Vector3 center, Vector3 half, Quaternion rotation, uint mask = uint.MaxValue, uint ignore = 0, bool sensors = false) => Array.Empty<PhysicsHit>();
}
'''


def main():
    def digest(path):
        return hashlib.sha256(path.read_bytes()).digest()

    assert digest(FONT) == digest(FIXTURES / "LuoApprovedSans.luofont")
    assert digest(FONT.with_name("LuoApprovedSans-LICENSE.txt")) == digest(
        FIXTURES / "NotoSansCJK-LICENSE.txt"
    )
    with TemporaryDirectory(prefix="luo-menu-font-") as temp:
        folder = Path(temp)
        project = (
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>'
            '<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework>'
            '<ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable>'
            '</PropertyGroup><ItemGroup><ProjectReference Include="'
            + escape(str(PROJECT), {'"': '&quot;'})
            + '" /></ItemGroup></Project>'
        )
        (folder / "Probe.csproj").write_text(project, encoding="utf-8")
        (folder / "Program.cs").write_text(PROGRAM, encoding="utf-8")
        subprocess.run(
            ["dotnet", "run", "--project", str(folder / "Probe.csproj"),
             "-c", "Release", "--", str(FONT)], cwd=ROOT, check=True
        )


if __name__ == "__main__":
    main()
