#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public static class LuoArtworkCapture
{
    const string Folder="Assets/Ridah/GameFramework/UI/Menu/Art/Approved/";
    [Serializable] public class Layer { public Color color=Color.white; public string texture; }
    [Serializable] public class Case { public string name; public Layer[] layers; }
    [Serializable] public class Manifest
    {
        public string unityVersion, graphicsDevice, colorSpace, method, sourcePath, sourceSha256,
            graphicsFormat, filterMode, wrapMode;
        public int width, height, sourceWidth, sourceHeight, mipmapCount;
        public Case[] cases;
    }
    static string Sha(string file)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO artwork reference completed."); EditorApplication.Exit(0); }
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
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoArtworkRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoArtworkOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        foreach (var sample in new[] {
            ("art-960x540","ApprovedMenuArtwork.png",960,540),
            ("art-800x600","ApprovedMenuArtwork.png",800,600),
            ("icon-76x74","HomeStage00.png",76,74),
            ("icon-48x48","HomeStage00.png",48,48) })
        {
            string path=Folder+sample.Item2, dir=Path.Combine(output,sample.Item1);
            var image=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (image==null) throw new InvalidOperationException("Missing texture "+path);
            Directory.CreateDirectory(dir);
            Draw(dir,image,sample.Item3,sample.Item4);
            var manifest=new Manifest { unityVersion=Application.unityVersion,
                graphicsDevice=SystemInfo.graphicsDeviceName, colorSpace=QualitySettings.activeColorSpace.ToString(),
                method="Edit-mode URP camera request with full-canvas RawImage and imported Unity texture.",
                sourcePath=path,sourceSha256=Sha(path),sourceWidth=image.width,sourceHeight=image.height,
                graphicsFormat=image.graphicsFormat.ToString(),filterMode=image.filterMode.ToString(),
                wrapMode=image.wrapMode.ToString(),mipmapCount=image.mipmapCount,
                width=sample.Item3,height=sample.Item4,
                cases=new[]{new Case { name="image",layers=new[]{new Layer { color=Color.white,texture=sample.Item2 }} }} };
            File.WriteAllText(Path.Combine(dir,"reference.json"),JsonUtility.ToJson(manifest,true));
        }
    }
    static void Draw(string output,Texture2D image,int width,int height)
    {
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Artwork Camera");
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
            canvasObject=new GameObject("LUO Artwork Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            var obj=new GameObject("Artwork",typeof(RectTransform),typeof(CanvasRenderer),typeof(RawImage));
            obj.transform.SetParent(canvasObject.transform,false);
            var rect=obj.GetComponent<RectTransform>();
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
            var raw=obj.GetComponent<RawImage>();
            raw.texture=image; raw.color=Color.white; raw.raycastTarget=false;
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
