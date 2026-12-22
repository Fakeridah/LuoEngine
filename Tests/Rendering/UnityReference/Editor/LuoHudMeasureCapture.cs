#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public static class LuoHudMeasureCapture
{
    [Serializable] public class Record
    {
        public string text;
        public int size;
        public float width,height,lineAdvance;
    }
    [Serializable] public class Manifest
    {
        public string unityVersion,method,fontName,requestedFont,sourceSha256,prefabSha256;
        public Record[] records;
    }
    static string Sha(string path)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO HUD font reference completed."); EditorApplication.Exit(0); }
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
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoHudMeasureRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoHudMeasureOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        const string source="Assets/Ridah/RidahPlayer/Movement/GokzHud.cs";
        const string prefab="Assets/Ridah/RidahPlayer/Prefabs/Player.prefab";
        Font font=null; string requested="Arial.ttf";
        try { font=Resources.GetBuiltinResource<Font>(requested); }
        catch (ArgumentException) { }
        if (font==null)
        {
            requested="LegacyRuntime.ttf";
            font=Resources.GetBuiltinResource<Font>(requested);
        }
        if (font==null) throw new InvalidOperationException("Builtin font unavailable.");
        var records=new List<Record>(); GameObject canvas=null;
        try
        {
            canvas=new GameObject("LUO HUD Measure",typeof(RectTransform),typeof(Canvas));
            var label=new GameObject("Label",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
            label.transform.SetParent(canvas.transform,false);
            var text=label.GetComponent<Text>();
            text.rectTransform.sizeDelta=new Vector2(10000,10000);
            text.font=font; text.fontStyle=FontStyle.Normal; text.alignment=TextAnchor.MiddleCenter;
            text.horizontalOverflow=HorizontalWrapMode.Overflow;
            text.verticalOverflow=VerticalWrapMode.Overflow;
            text.supportRichText=true; text.resizeTextForBestFit=false;
            foreach (int size in new[]{18,20,26,45,52})
            {
                text.fontSize=size;
                text.text="A"; float one=text.preferredHeight;
                text.text="A\nA"; float two=text.preferredHeight;
                float line=two-one;
                if (line<=0) throw new InvalidOperationException("Invalid line advance.");
                foreach (string sample in new[]{"Time: 01:23.45","Speed: ","276"," u/s","(250)",
                    "Keys: A W _ D _ J","PRO 01:23.45","1."," ","CP #3",
                    "LongJump | 245.0 HU | Perfect","准备完成","汉字","测试"})
                {
                    text.text=sample;
                    records.Add(new Record { text=sample,size=size,width=text.preferredWidth,
                        height=text.preferredHeight,lineAdvance=line });
                }
            }
        }
        finally { if (canvas!=null) UnityEngine.Object.DestroyImmediate(canvas); }
        var manifest=new Manifest { unityVersion=Application.unityVersion,
            method="Legacy Unity UI Text preferredWidth and preferredHeight; line advance is the height difference of two lines and one line.",
            fontName=font.name,requestedFont=requested,sourceSha256=Sha(source),prefabSha256=Sha(prefab),
            records=records.ToArray() };
        File.WriteAllText(Path.Combine(output,"reference.json"),JsonUtility.ToJson(manifest,true));
    }
}
#endif
