using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Luo.Rendering;

internal static class Program
{
    private sealed record Record(string Style,string Text,float Size,float Width);
    private sealed record Reference(string RegularAssetSha256,string BoldAssetSha256,Record[] Records);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern nint CreateWindowExW(uint ex,string cls,string title,uint style,int x,int y,
        int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32.dll",ExactSpelling=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint window);
    private static string Sha(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    [STAThread] private static int Main(string[] args)
    {
        if (args.Length!=4)
        { Console.Error.WriteLine("Usage: TextMeasure <LuoEngine root> <native DLL> <reference.json> <new candidate.json>"); return 2; }
        nint window=0;
        try
        {
            string root=Path.GetFullPath(args[0]), native=Path.GetFullPath(args[1]), reference=Path.GetFullPath(args[2]);
            var data=JsonSerializer.Deserialize<Reference>(File.ReadAllBytes(reference),
                new JsonSerializerOptions { PropertyNameCaseInsensitive=true }) ?? throw new InvalidDataException("Missing reference.");
            if (data.Records.Length!=136) throw new InvalidDataException("Unexpected reference matrix.");
            nint module=NativeLibrary.Load(native);
            NativeLibrary.SetDllImportResolver(typeof(Renderer).Assembly,(name,assembly,path)=>name=="LuoNative" ? module : 0);
            window=CreateWindowExW(0,"STATIC","Luo text measurement",0x00cf0000,0,0,32,32,0,0,0,0);
            if (window==0) throw new InvalidOperationException("Hidden window creation failed.");
            using var renderer=new Renderer(window,32,32,Path.Combine(root,"Engine","Shaders","Lit.hlsl")) { VSync=false };
            string fonts=Path.Combine(root,"Games","LUO","Content","UI");
            var fontHashes=new Dictionary<string,string>();
            foreach (string style in new[]{"regular","bold"})
            {
                string path=Path.Combine(fonts,style=="bold" ? "NotoSansCJKsc-Bold.otf" : "NotoSansCJKsc-Regular.otf");
                fontHashes[style]=Sha(path);
            }
            var records=new List<object>();
            foreach (var row in data.Records)
            {
                if (row.Style is not ("regular" or "bold")) throw new InvalidDataException("Unknown font style.");
                string file=Path.Combine(fonts,row.Style=="bold" ? "NotoSansCJKsc-Bold.otf" : "NotoSansCJKsc-Regular.otf");
                float width=renderer.MeasureTextWidth(row.Text,row.Size,file,bold:row.Style=="bold");
                records.Add(new { row.Style,row.Text,row.Size,MeasuredWidth=width });
            }
            string[] sourceFiles={"Engine/Managed/Luo.Rendering/Renderer.cs","Engine/Managed/Luo.Rendering/TextRasterizer.cs",
                "Tests/Rendering/TextMeasure/Program.cs"};
            var sourceHashes=sourceFiles.ToDictionary(p=>p,p=>Sha(Path.Combine(root,p)));
            var result=new { referenceSha256=Sha(reference),nativeSha256=Sha(native),fontHashes,sourceHashes,records };
            using var output=new FileStream(args[3],FileMode.CreateNew,FileAccess.Write,FileShare.None);
            JsonSerializer.Serialize(output,result,new JsonSerializerOptions { WriteIndented=true });
            Console.WriteLine("Text width candidate written."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { if (window!=0) DestroyWindow(window); }
    }
}
