#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class LuoMidlineCapture
{
    static string Sha(string path)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO menu alignment reference completed."); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
            throw new InvalidOperationException("A graphics-enabled batch editor in edit mode is required.");
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        if (!File.Exists(Path.Combine(root,".luo-reference-sandbox")) ||
            File.ReadAllText(Path.Combine(root,".luo-reference-sandbox")).Trim()!="LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated project copy is required.");
        string run="r01"; var args=Environment.GetCommandLineArgs();
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoMidlineRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoMidlineOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        var records=new List<LuoTextCapture.Record>();
        foreach (string style in new[]{"regular","bold"})
        {
            string path=style=="regular" ? "Assets/Ridah/GameFramework/Resources/Menu/LuoApprovedSans.asset" :
                "Assets/Ridah/GameFramework/UI/Menu/Art/Approved/LuoApprovedSansBold.asset";
            string inputAssetSha=Sha(path);
            var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (font==null || font.material==null) throw new InvalidOperationException("Missing font "+path);
            foreach (var align in new[]{("midleft",TextAlignmentOptions.MidlineLeft),
                ("midright",TextAlignmentOptions.MidlineRight),("topleft",TextAlignmentOptions.TopLeft)})
            foreach (var size in new[]{new Vector3Int(320,100,30),new Vector3Int(480,150,45)})
            foreach (var sample in new[]{("mixed","设置 LUO 123"),("cjk","开始游戏"),("latin","Agj 123")})
            {
                string name=style+"-"+align.Item1+"-"+size.x+"x"+size.y+"-"+sample.Item1;
                var record=LuoTextCapture.Draw(output,name,sample.Item2,path,font,size.x,size.y,size.z,align.Item2);
                record.fontSha256=inputAssetSha;
                records.Add(record);
            }
        }
        var manifest=new LuoTextCapture.Manifest { unityVersion=Application.unityVersion,
            graphicsDevice=SystemInfo.graphicsDeviceName,colorSpace=QualitySettings.activeColorSpace.ToString(),
            method="Edit-mode URP camera request, original menu TMP fonts, MidlineLeft, MidlineRight and TopLeft.",
            records=records.ToArray() };
        File.WriteAllText(Path.Combine(output,"reference.json"),JsonUtility.ToJson(manifest,true));
    }
}
#endif
