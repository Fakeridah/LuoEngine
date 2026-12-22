#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class LuoMenuMeasureCapture
{
    [Serializable] public class Record
    {
        public string style,text;
        public float size,width;
    }
    [Serializable] public class Manifest
    {
        public string unityVersion,method,regularAssetSha256,boldAssetSha256;
        public Record[] records;
    }
    static string Sha(string path)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO menu width reference completed."); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("An edit-mode batch editor is required.");
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        if (!File.Exists(Path.Combine(root,".luo-reference-sandbox")) ||
            File.ReadAllText(Path.Combine(root,".luo-reference-sandbox")).Trim()!="LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated project copy is required.");
        string run="r01"; var args=Environment.GetCommandLineArgs();
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoMeasureRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoMenuMeasureOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        const string regular="Assets/Ridah/GameFramework/Resources/Menu/LuoApprovedSans.asset";
        const string bold="Assets/Ridah/GameFramework/UI/Menu/Art/Approved/LuoApprovedSansBold.asset";
        string regularSha=Sha(regular),boldSha=Sha(bold);
        var records=new List<Record>();
        GameObject canvasObject=null;
        try
        {
            canvasObject=new GameObject("LUO Measure Canvas",typeof(RectTransform),typeof(Canvas));
            var label=new GameObject("Label",typeof(RectTransform),typeof(CanvasRenderer),typeof(TextMeshProUGUI));
            label.transform.SetParent(canvasObject.transform,false);
            var text=label.GetComponent<TextMeshProUGUI>();
            text.fontStyle=FontStyles.Normal; text.characterSpacing=0; text.enableAutoSizing=false;
            text.textWrappingMode=TextWrappingModes.NoWrap; text.overflowMode=TextOverflowModes.Overflow;
            text.alignment=TextAlignmentOptions.MidlineLeft;
            foreach (var style in new[]{("regular",regular),("bold",bold)})
            {
                var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(style.Item2);
                if (font==null || font.material==null) throw new InvalidOperationException("Missing font.");
                text.font=font; text.fontSharedMaterial=font.material;
                foreach (float size in new[]{20f,32f,41.4065895f,67f})
                foreach (string sample in new[]{"继续游戏","章节选择","渲染图鉴","游戏记录","游戏设置","关于游戏","退出游戏",
                    "Continue","Chapter Select","Render Atlas","Records","Game Settings","About","Quit",
                    "Agj 123","AV To Wa","设置 LUO 123"})
                {
                    text.fontSize=size; text.text=sample;
                    float width=text.GetPreferredValues(sample).x;
                    if (float.IsNaN(width) || float.IsInfinity(width) || width<=0)
                        throw new InvalidOperationException("Invalid preferred width.");
                    records.Add(new Record { style=style.Item1,text=sample,size=size,width=width });
                }
            }
        }
        finally { if (canvasObject!=null) UnityEngine.Object.DestroyImmediate(canvasObject); }
        var manifest=new Manifest { unityVersion=Application.unityVersion,
            method="Original approved TMP font assets, MidlineLeft, no wrap, normal style, zero character spacing, GetPreferredValues.",
            regularAssetSha256=regularSha,boldAssetSha256=boldSha,records=records.ToArray() };
        File.WriteAllText(Path.Combine(output,"reference.json"),JsonUtility.ToJson(manifest,true));
    }
}
#endif
