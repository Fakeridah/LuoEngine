#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using LUO.GameFramework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class LuoMarkCapture
{
    const string Source="Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuMark.cs";
    [Serializable] public class Manifest
    {
        public string unityVersion, graphicsDevice, colorSpace, sourceSha256, method;
        public int width,height;
    }
    static string Sha(string file)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO mark reference completed."); EditorApplication.Exit(0); }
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
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoMarkRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoMarkOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        foreach (LuoMenuMark.Mark mark in Enum.GetValues(typeof(LuoMenuMark.Mark)))
        {
            int width=mark==LuoMenuMark.Mark.Brand ? 320 : 80, height=mark==LuoMenuMark.Mark.Brand ? 108 : 64;
            string dir=Path.Combine(output,mark.ToString()); Directory.CreateDirectory(dir);
            Draw(dir,mark,width,height);
            var manifest=new Manifest { unityVersion=Application.unityVersion,graphicsDevice=SystemInfo.graphicsDeviceName,
                colorSpace=QualitySettings.activeColorSpace.ToString(),sourceSha256=Sha(Source),
                method="Original LuoMenuMark on a full-canvas screen-space camera Canvas.",width=width,height=height };
            File.WriteAllText(Path.Combine(dir,"reference.json"),JsonUtility.ToJson(manifest,true));
        }
        foreach (var sample in new[] {
            ("Brand-145x49",LuoMenuMark.Mark.Brand,145,49),
            ("Brand-83x28",LuoMenuMark.Mark.Brand,83,28),
            ("Check-20x16",LuoMenuMark.Mark.Check,20,16),
            ("Left-20x16",LuoMenuMark.Mark.Left,20,16) })
        {
            string dir=Path.Combine(output,sample.Item1); Directory.CreateDirectory(dir);
            Draw(dir,sample.Item2,sample.Item3,sample.Item4);
            var manifest=new Manifest { unityVersion=Application.unityVersion,graphicsDevice=SystemInfo.graphicsDeviceName,
                colorSpace=QualitySettings.activeColorSpace.ToString(),sourceSha256=Sha(Source),
                method="Original LuoMenuMark on a full-canvas screen-space camera Canvas.",width=sample.Item3,height=sample.Item4 };
            File.WriteAllText(Path.Combine(dir,"reference.json"),JsonUtility.ToJson(manifest,true));
        }
    }
    static void Draw(string output,LuoMenuMark.Mark mark,int width,int height)
    {
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Mark Camera");
            var camera=cameraObject.AddComponent<Camera>();
            var data=cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.enabled=false; camera.orthographic=true; camera.orthographicSize=1;
            camera.nearClipPlane=.01f; camera.farClipPlane=100;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.allowHDR=false; camera.allowMSAA=false; camera.aspect=(float)width/height;
            data.renderType=CameraRenderType.Base; data.renderPostProcessing=false;
            target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            if (!target.Create()) throw new InvalidOperationException("Cannot create target.");
            camera.targetTexture=target;
            canvasObject=new GameObject("LUO Mark Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            var obj=new GameObject("Mark",typeof(RectTransform),typeof(CanvasRenderer),typeof(LuoMenuMark));
            obj.transform.SetParent(canvasObject.transform,false);
            var rect=obj.GetComponent<RectTransform>();
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
            var graphic=obj.GetComponent<LuoMenuMark>();
            graphic.Shape=mark; graphic.color=Color.white; graphic.raycastTarget=false;
            Canvas.ForceUpdateCanvases();
            var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
            if (!RenderPipeline.SupportsRenderRequest(camera,request))
                throw new NotSupportedException("URP single camera request is unavailable.");
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=target;
            pixels=new Texture2D(width,height,TextureFormat.RGBA32,false,false);
            pixels.ReadPixels(new Rect(0,0,width,height),0,0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(output,"image.png"),pixels.EncodeToPNG());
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
