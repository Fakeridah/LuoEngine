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

public static class LuoBleedCapture
{
    const string Artwork="Assets/Ridah/GameFramework/UI/Menu/Art/Approved/ApprovedMenuArtwork.png";
    const string ComponentSource="Assets/Ridah/GameFramework/UI/Menu/Scripts/LuoMenuArtworkBleed.cs";
    [Serializable] public class Manifest
    {
        public string unityVersion, graphicsDevice, colorSpace, method, artworkSha256, componentSha256;
        public int width,height,designWidth,designHeight;
    }
    static string Sha(string file)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO bleed reference completed."); EditorApplication.Exit(0); }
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
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoBleedRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoBleedOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(Artwork);
        if (texture==null) throw new InvalidOperationException("Missing original artwork.");
        foreach (var size in new[]{new Vector2Int(960,540),new Vector2Int(800,600),new Vector2Int(1200,540)})
        {
            string name=size.x+"x"+size.y, dir=Path.Combine(output,name);
            Directory.CreateDirectory(dir);
            Draw(dir,texture,size.x,size.y);
            var manifest=new Manifest { unityVersion=Application.unityVersion,graphicsDevice=SystemInfo.graphicsDeviceName,
                colorSpace=QualitySettings.activeColorSpace.ToString(),
                method="Original LuoMenuArtworkBleed component on a fitted screen-space camera Canvas.",
                artworkSha256=Sha(Artwork),componentSha256=Sha(ComponentSource),
                width=size.x,height=size.y,designWidth=1672,designHeight=941 };
            File.WriteAllText(Path.Combine(dir,"reference.json"),JsonUtility.ToJson(manifest,true));
        }
    }
    static void Draw(string output,Texture2D texture,int width,int height)
    {
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Bleed Camera");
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
            canvasObject=new GameObject("LUO Bleed Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            var stageObject=new GameObject("Stage",typeof(RectTransform));
            stageObject.transform.SetParent(canvasObject.transform,false);
            var stage=stageObject.GetComponent<RectTransform>();
            stage.anchorMin=stage.anchorMax=stage.pivot=new Vector2(.5f,.5f);
            stage.sizeDelta=new Vector2(1672,941); stage.anchoredPosition=Vector2.zero;
            Canvas.ForceUpdateCanvases();
            var parent=canvasObject.GetComponent<RectTransform>().rect;
            float scale=Mathf.Min(parent.width/1672,parent.height/941);
            if (scale<=0) throw new InvalidOperationException("Invalid canvas size.");
            stage.localScale=Vector3.one*scale;
            var obj=new GameObject("Artwork Bleed",typeof(RectTransform),typeof(CanvasRenderer),typeof(LuoMenuArtworkBleed));
            obj.transform.SetParent(canvasObject.transform,false);
            var rect=obj.GetComponent<RectTransform>();
            rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
            rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
            obj.GetComponent<LuoMenuArtworkBleed>().Configure(texture,stage);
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
