#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class LuoTextCapture
{
    const string Regular = "Assets/Ridah/GameFramework/Resources/Menu/LuoApprovedSans.asset";
    const string Bold = "Assets/Ridah/GameFramework/UI/Menu/Art/Approved/LuoApprovedSansBold.asset";
    [Serializable] public class Record
    {
        public string name, text, fontPath, fontName, fontSha256;
        public int width, height, fontSize;
        public string[] glyphFonts;
    }
    [Serializable] public class Manifest
    {
        public string unityVersion, graphicsDevice, colorSpace, method;
        public Record[] records;
    }
    static string Sha(string file)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO text reference completed."); EditorApplication.Exit(0); }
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
        string run="r01";
        var args=Environment.GetCommandLineArgs();
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoTextRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoTextOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        var records=new System.Collections.Generic.List<Record>();
        foreach (string fontPath in new[]{Regular,Bold})
        foreach (var size in new[]{new Vector3Int(320,100,36),new Vector3Int(480,150,54)})
        foreach (string sample in new[]{"设置 LUO 123","开始游戏","Agj 123"})
        {
            var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(fontPath);
            if (font==null || font.material==null) throw new InvalidOperationException("Missing font "+fontPath);
            string style=fontPath==Regular ? "regular" : "bold";
            string sampleId=sample=="设置 LUO 123" ? "mixed" : sample=="开始游戏" ? "cjk" : "latin";
            string name=style+"-"+size.x+"x"+size.y+"-"+sampleId;
            var record=Draw(output,name,sample,fontPath,font,size.x,size.y,size.z);
            records.Add(record);
        }
        var manifest=new Manifest { unityVersion=Application.unityVersion,
            graphicsDevice=SystemInfo.graphicsDeviceName, colorSpace=QualitySettings.activeColorSpace.ToString(),
            method="Edit-mode URP camera request, screen-space camera Canvas and centered TextMeshProUGUI.",
            records=records.ToArray() };
        File.WriteAllText(Path.Combine(output,"reference.json"),JsonUtility.ToJson(manifest,true));
    }
    internal static Record Draw(string output,string name,string sample,string fontPath,TMP_FontAsset font,int width,int height,int size,
        TextAlignmentOptions alignment=TextAlignmentOptions.Center)
    {
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Text Camera");
            var camera=cameraObject.AddComponent<Camera>();
            var data=cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.enabled=false; camera.orthographic=true; camera.orthographicSize=1;
            camera.nearClipPlane=.01f; camera.farClipPlane=100;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.allowHDR=false; camera.allowMSAA=false; camera.aspect=(float)width/height;
            data.renderType=CameraRenderType.Base; data.renderPostProcessing=false;
            target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            if (!target.Create()) throw new InvalidOperationException("Cannot create render target.");
            camera.targetTexture=target;
            canvasObject=new GameObject("LUO Text Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            var label=new GameObject("Label",typeof(RectTransform),typeof(CanvasRenderer),typeof(TextMeshProUGUI));
            label.transform.SetParent(canvasObject.transform,false);
            var rect=label.GetComponent<RectTransform>();
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
            var text=label.GetComponent<TextMeshProUGUI>();
            text.font=font; text.fontSharedMaterial=font.material; text.fontSize=size;
            text.fontStyle=FontStyles.Normal; text.alignment=alignment;
            text.textWrappingMode=TextWrappingModes.NoWrap; text.color=Color.white; text.raycastTarget=false;
            text.text=sample;
            Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate(true,true);
            var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
            if (!RenderPipeline.SupportsRenderRequest(camera,request))
                throw new NotSupportedException("URP single camera request is unavailable.");
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=target;
            pixels=new Texture2D(width,height,TextureFormat.RGBA32,false,false);
            pixels.ReadPixels(new Rect(0,0,width,height),0,0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(output,name+".png"),pixels.EncodeToPNG());
            var glyphFonts=new System.Collections.Generic.List<string>();
            for (int i=0;i<text.textInfo.characterCount;i++)
            {
                var c=text.textInfo.characterInfo[i];
                if (c.isVisible) glyphFonts.Add(c.fontAsset!=null ? c.fontAsset.name : "missing");
            }
            if (glyphFonts.Count==0) throw new InvalidOperationException("No visible glyphs.");
            return new Record { name=name,text=sample,fontPath=fontPath,fontName=font.name,
                fontSha256=Sha(fontPath),width=width,height=height,fontSize=size,glyphFonts=glyphFonts.ToArray() };
        }
        finally
        {
            RenderTexture.active=previous;
            if (pixels!=null) UnityEngine.Object.DestroyImmediate(pixels);
            if (canvasObject!=null) UnityEngine.Object.DestroyImmediate(canvasObject);
            if (cameraObject!=null) UnityEngine.Object.DestroyImmediate(cameraObject);
            if (target!=null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
        }
    }
}
#endif
