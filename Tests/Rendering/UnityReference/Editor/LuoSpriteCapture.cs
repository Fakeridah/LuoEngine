#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

public static class LuoSpriteCapture
{
    [Serializable] public class Layer { public Color color; public string texture; }
    [Serializable] public class Case { public string name; public Layer[] layers; }
    [Serializable] public class Manifest
    {
        public string unityVersion, graphicsDevice, colorSpace, method;
        public int width, height;
        public Case[] cases;
    }
    static Layer Fill(float r,float g,float b,float a=1)
    { return new Layer { color=new Color(r,g,b,a),texture="" }; }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO sprite reference completed."); EditorApplication.Exit(0); }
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
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoSpriteRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoSpriteOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,false);
        try
        {
            texture.filterMode=FilterMode.Bilinear; texture.wrapMode=TextureWrapMode.Clamp;
            texture.SetPixels32(new[] { new Color32(64,128,192,128),new Color32(220,60,90,255),
                new Color32(30,200,110,64),new Color32(170,100,210,192) });
            texture.Apply();
            File.WriteAllBytes(Path.Combine(output,"texture.png"),texture.EncodeToPNG());
            var cases=new[] {
                new Case { name="menu-white",layers=new[]{Fill(.97f,.97f,.96f)} },
                new Case { name="menu-orange",layers=new[]{Fill(1,.42f,0)} },
                new Case { name="menu-disabled",layers=new[]{Fill(.54f,.54f,.54f)} },
                new Case { name="alpha-over",layers=new[]{Fill(.2f,.35f,.55f),Fill(1,1,1,.5f)} },
                new Case { name="texture-tint",layers=new[]{Fill(.2f,.35f,.55f),
                    new Layer { color=new Color(.75f,.5f,1,.65f),texture="texture.png" }} }
            };
            foreach (var item in cases) Draw(output,item,texture);
            var manifest=new Manifest { unityVersion=Application.unityVersion,
                graphicsDevice=SystemInfo.graphicsDeviceName,colorSpace=QualitySettings.activeColorSpace.ToString(),
                method="Edit-mode URP camera request with screen-space camera Canvas and RawImage layers.",
                width=256,height=128,cases=cases };
            File.WriteAllText(Path.Combine(output,"reference.json"),JsonUtility.ToJson(manifest,true));
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
    }
    static void Draw(string output,Case item,Texture2D texture)
    {
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Sprite Camera");
            var camera=cameraObject.AddComponent<Camera>();
            var data=cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.enabled=false; camera.orthographic=true; camera.orthographicSize=1;
            camera.nearClipPlane=.01f; camera.farClipPlane=100;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.allowHDR=false; camera.allowMSAA=false; camera.aspect=2;
            data.renderType=CameraRenderType.Base; data.renderPostProcessing=false;
            target=new RenderTexture(256,128,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            if (!target.Create()) throw new InvalidOperationException("Cannot create target.");
            camera.targetTexture=target;
            canvasObject=new GameObject("LUO Sprite Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            foreach (var layer in item.layers)
            {
                var obj=new GameObject("Layer",typeof(RectTransform),typeof(CanvasRenderer),typeof(RawImage));
                obj.transform.SetParent(canvasObject.transform,false);
                var rect=obj.GetComponent<RectTransform>();
                rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
                rect.offsetMin=Vector2.zero; rect.offsetMax=Vector2.zero;
                var image=obj.GetComponent<RawImage>();
                image.texture=string.IsNullOrEmpty(layer.texture) ? Texture2D.whiteTexture : texture;
                image.color=layer.color; image.raycastTarget=false;
            }
            Canvas.ForceUpdateCanvases();
            var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
            if (!RenderPipeline.SupportsRenderRequest(camera,request))
                throw new NotSupportedException("URP single camera request is unavailable.");
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=target;
            pixels=new Texture2D(256,128,TextureFormat.RGBA32,false,false);
            pixels.ReadPixels(new Rect(0,0,256,128),0,0); pixels.Apply();
            File.WriteAllBytes(Path.Combine(output,item.name+".png"),pixels.EncodeToPNG());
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
