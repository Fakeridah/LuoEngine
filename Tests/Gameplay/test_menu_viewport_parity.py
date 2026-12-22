"""Verify menu geometry and pointer hit targets across viewport sizes."""
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.sax.saxutils import escape
import argparse
import hashlib
import subprocess

ROOT = Path(__file__).resolve().parents[2]
parser = argparse.ArgumentParser()
parser.add_argument('--unity-root', type=Path, required=True)
args = parser.parse_args()
source = args.unity_root / 'Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoApprovedMenuView.cs'
text = source.read_text(encoding='utf-8-sig')
for fragment in (
    'Mathf.Min(parent.rect.width / DesignSize.x, parent.rect.height / DesignSize.y)',
    'stage.anchoredPosition = Vector2.zero',
    'stage.localScale = Vector3.one * scale',
    'new Vector2(1672, 941)',
):
    if fragment not in text:
        raise SystemExit('Unity stage contract changed: ' + fragment)
print('Unity source SHA256', hashlib.sha256(source.read_bytes()).hexdigest(), flush=True)

projects = [ROOT/'Games/LUO/LUO.Game.csproj', ROOT/'Engine/Managed/Luo.Rendering/Luo.Rendering.csproj']
references = ''.join('<ProjectReference Include="' + escape(str(p), {'"': '&quot;'}) + '" />' for p in projects)
program = r"""
using System.Numerics;
using LUO.Game.Gameplay;
using Luo.Rendering;

static class Probe
{
    static int checks, failures;
    static void Check(bool ok, string message)
    {
        checks++;
        if (!ok) { failures++; Console.WriteLine("FAIL " + message); }
    }
    static Vector4 Normalize(Vector4 r) => new(r.X/1672, r.Y/941, r.Z/1672, r.W/941);
    static Vector4 Fit(Vector4 r, int w, int h) =>
        ScreenSpriteLayout.FitRect(Normalize(r), new(1672, 941), w, h);
    static Vector2 Center(Vector4 r) => new(r.X+r.Z/2, r.Y+r.W/2);
    static Vector2 Point(float x, float y, int w, int h)
    {
        var r = Fit(new(x, y, 1, 1), w, h);
        return new(r.X, r.Y);
    }
    static bool Near(Vector4 a, Vector4 b) => Vector4.Abs(a-b).Length() < .000003f;
    static int Main()
    {
        var sizes = new (int,int)[] {
            (1672,941),(640,480),(1024,768),(1280,720),(1366,768),(1920,1080),
            (2560,1080),(3440,1440),(3840,2160),(5120,1440),(1080,1920),
            (800,1280),(2048,1536),(4096,2160)
        };
        var rows = Enumerable.Range(0, 9).Select(i => new SecondaryMenuItem(
            SecondaryMenuAction.SettingsMaster, "row " + i, i != 2,
            Value: i == 0 ? "50%" : null, Slider: i == 0 ? .5f : null)).ToArray();
        var secondary = SecondaryMenuView.Create(SecondaryMenuKind.Settings, "Settings", "SETTINGS",
            rows, [new(SecondaryMenuAction.Back, "Back")], "", "", default, (s, z) => s.Length*z/2);
        var search = SecondaryMenuView.Create(SecondaryMenuKind.Settings, "Settings", "SETTINGS",
            rows, [new(SecondaryMenuAction.Back, "Back")], "", "", default, (s, z) => s.Length*z/2,
            100, new SecondaryMenuSearch("", "Search", true));
        var catalog = new CatalogBrowserView(
            [new(CatalogFocusRegion.Categories, 0, new(75,244,355,48), new(75,244,355,48),
                new(87,244,335,46), null, "Category", null, true, true, true)],
            [new(CatalogFocusRegion.Levels, 0, new(463,306,550,48), new(463,306,550,48),
                new(475,306,425,46), null, "Level", null, true, true, true)],
            [new(CatalogFooterAction.Back,0,new(64,847,130,62),new(64,847,130,62),null,
                "Back",null,22,true,true)], "", "Search", "", "");
        foreach (var (w,h) in sizes)
        {
            string tag = $"{w}x{h}";
            var stage = MenuArtwork.FitStage(w,h);
            Check(Near(stage, Fit(new(0,0,1672,941),w,h)), tag+" stage matches renderer");
            foreach (var r in new Vector4[] { new(75,244,704,514), new(480,279,208,2),
                new(864,295,736,520), new(75,306,704,450), new(64,847,1548,62) })
                Check(Near(MenuArtwork.StageRect(stage,r),Fit(r,w,h)),tag+" rectangle "+r);
            var home = new HomeMenuPresentation();
            home.Tick(1,true);
            for (int i=0;i<MenuArtwork.HomeItemCount;i++)
            {
                var p=Center(Fit(home.Row(i),w,h));
                Check(home.Hit(p,w,h)==i,tag+" home "+i);
            }
            foreach (var row in secondary.Rows)
            {
                var p=Center(Fit(row.Clip,w,h));
                Check(secondary.HitTestFocus(p,w,h)==new SecondaryMenuFocus(SecondaryMenuRegion.Rows,row.Index),
                    tag+" secondary "+row.Index);
            }
            var sliderRow=secondary.Rows[0];
            var track=sliderRow.TrackBounds!.Value;
            foreach (float f in new[] { 0f,.25f,.5f,.75f,1f })
            {
                var p=Point(track.X+track.Z*f,track.Y+track.W/2,w,h);
                var hit=secondary.HitTestSlider(p,w,h);
                Check(hit.HasValue && hit.Value.Action==SecondaryMenuAction.SettingsMaster &&
                    MathF.Abs(hit.Value.Fraction-f)<.0001f,tag+" slider "+f);
            }
            Check(search.HitTestFocus(Center(Fit(SecondaryMenuSearch.Bounds,w,h)),w,h)
                ==new SecondaryMenuFocus(SecondaryMenuRegion.Search,0),tag+" search");
            Check(catalog.HitTest(Center(Fit(CatalogBrowserView.SearchRect,w,h)),w,h)?.Kind==CatalogHitKind.Search,
                tag+" catalog search");
            Check(catalog.HitTest(Center(Fit(catalog.Categories[0].Clip,w,h)),w,h)?.Kind==CatalogHitKind.Category,
                tag+" catalog category");
            Check(catalog.HitTest(Center(Fit(catalog.Levels[0].Clip,w,h)),w,h)?.Kind==CatalogHitKind.Level,
                tag+" catalog level");
            Check(catalog.HitTest(Center(Fit(CatalogBrowserView.PreviewRect,w,h)),w,h)?.Kind==CatalogHitKind.Preview,
                tag+" catalog preview");
            Check(catalog.HitTest(Center(Fit(catalog.Footer[0].Bounds,w,h)),w,h)?.Kind==CatalogHitKind.Footer,
                tag+" catalog footer");
            if (stage.X>.0001f || stage.Y>.0001f)
            {
                var bar=stage.X>.0001f ? new Vector2(stage.X/2,.5f) : new Vector2(.5f,stage.Y/2);
                Check(home.Hit(bar,w,h)==-1 && secondary.HitTestFocus(bar,w,h)==null &&
                    catalog.HitTest(bar,w,h)==null,tag+" outside stage");
            }
        }
        Console.WriteLine($"sizes={sizes.Length} checks={checks} failures={failures}");
        return failures==0 ? 0 : 1;
    }
}
"""
with TemporaryDirectory(prefix='luo-viewport-') as tmp:
    folder = Path(tmp)
    (folder/'Probe.csproj').write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        '<TargetFramework>net8.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings>'
        '<Nullable>enable</Nullable><PlatformTarget>x64</PlatformTarget></PropertyGroup><ItemGroup>'
        + references + '</ItemGroup></Project>', encoding='utf-8')
    (folder/'Program.cs').write_text(program, encoding='utf-8')
    raise SystemExit(subprocess.run(['dotnet','run','--project',str(folder/'Probe.csproj'),'-c','Release']).returncode)
