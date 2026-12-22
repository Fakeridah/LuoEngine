#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using LUO.GameFramework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class LuoHomeMenuCapture
{
    const string Prefab="Assets/Ridah/GameFramework/UI/Menu/Prefabs/LuoApprovedMenuView.prefab";
    [Serializable] public class Case
    {
        public string name;
        public int width,height,focus;
        public bool english;
        public string[] labels;
        public Vector4[] labelRects;
        public float[] fontSizes;
        public Vector4 trailRect;
    }
    [Serializable] public class Manifest
    {
        public string unityVersion,graphicsDevice,colorSpace,prefabPath,prefabSha256,method;
        public Case[] cases;
        public Vector4[] trailPixels;
    }
    static string Sha(string path)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO home menu reference completed."); EditorApplication.Exit(0); }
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
        for (int i=0;i+1<args.Length;i++) if (args[i]=="-luoHomeMenuRun") run=args[i+1];
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new InvalidOperationException("Invalid run name.");
        string output=Path.Combine(root,"LuoHomeMenuOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        Directory.CreateDirectory(output);
        string prefabSha=Sha(Prefab);
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (prefab==null) throw new InvalidOperationException("Missing menu prefab.");
        var cases=new List<Case>();
        foreach (bool english in new[]{false,true})
        foreach (var size in new[]{new Vector2Int(960,540),new Vector2Int(800,600),new Vector2Int(1200,540)})
        {
            var item=new Case { name=(english ? "en-" : "zh-")+size.x+"x"+size.y,
                width=size.x,height=size.y,focus=1,english=english,
                labels=english ? new[]{"Continue","Chapter Select","Render Atlas","Records","Game Settings","About","Quit"} :
                    new[]{"继续游戏","章节选择","渲染图鉴","游戏记录","游戏设置","关于游戏","退出游戏"} };
            Draw(output,prefab,item);
            cases.Add(item);
        }
        var manifest=new Manifest { unityVersion=Application.unityVersion,graphicsDevice=SystemInfo.graphicsDeviceName,
            colorSpace=QualitySettings.activeColorSpace.ToString(),prefabPath=Prefab,prefabSha256=prefabSha,
            method="Original approved menu prefab, ShowHome with reduced motion, screen-space camera, edit-mode URP render request.",
            cases=cases.ToArray(),trailPixels=TrailPixels() };
        File.WriteAllText(Path.Combine(output,"reference.json"),JsonUtility.ToJson(manifest,true));
    }
    static Vector4[] TrailPixels()
    {
        var pixels=new Vector4[LuoApprovedMenuItem.HomeTrailPixelCount];
        for (int i=0;i<pixels.Length;i++) pixels[i]=LuoApprovedMenuItem.HomeTrailPixel(i);
        return pixels;
    }
    static void Layout(LuoApprovedMenuView view,Case item)
    {
        var home=view.transform.Find("Stage/Home");
        if (home==null) throw new InvalidOperationException("Missing home layout.");
        var entries=new List<LuoApprovedMenuItem>();
        foreach (Transform child in home)
        {
            var entry=child.GetComponent<LuoApprovedMenuItem>();
            if (entry!=null) entries.Add(entry);
        }
        if (entries.Count!=item.labels.Length) throw new InvalidOperationException("Unexpected home item count.");
        item.labelRects=new Vector4[entries.Count]; item.fontSizes=new float[entries.Count];
        for (int i=0;i<entries.Count;i++)
        {
            var entry=entries[i];
            var root=(RectTransform)entry.transform;
            var label=entry.Label.rectTransform;
            Vector2 pos=root.anchoredPosition+label.anchoredPosition;
            item.labelRects[i]=new Vector4(pos.x,-pos.y,label.rect.width,label.rect.height);
            item.fontSizes[i]=entry.Label.fontSize;
            if (i==item.focus)
            {
                var trail=(RectTransform)entry.Trail.transform;
                Vector2 p=root.anchoredPosition+trail.anchoredPosition;
                item.trailRect=new Vector4(p.x,-p.y,trail.rect.width,trail.rect.height);
            }
        }
    }
    static void Draw(string output,GameObject prefab,Case item)
    {
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Home Camera");
            var camera=cameraObject.AddComponent<Camera>();
            var data=cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.enabled=false; camera.orthographic=true; camera.orthographicSize=1;
            camera.nearClipPlane=.01f; camera.farClipPlane=100;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.allowHDR=false; camera.allowMSAA=false; camera.aspect=(float)item.width/item.height;
            data.renderType=CameraRenderType.Base; data.renderPostProcessing=false;
            target=new RenderTexture(item.width,item.height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            if (!target.Create()) throw new InvalidOperationException("Cannot create render target.");
            camera.targetTexture=target;
            canvasObject=new GameObject("LUO Home Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            var instance=UnityEngine.Object.Instantiate(prefab,canvasObject.transform,false);
            var view=instance.GetComponent<LuoApprovedMenuView>();
            if (view==null) throw new InvalidOperationException("Missing approved menu view.");
            Canvas.ForceUpdateCanvases();
            view.ShowHome(item.labels,_=>{},true,true,item.english);
            Canvas.ForceUpdateCanvases();
            Layout(view,item);
            var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
            if (!RenderPipeline.SupportsRenderRequest(camera,request))
                throw new NotSupportedException("URP single camera request is unavailable.");
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=target;
            pixels=new Texture2D(item.width,item.height,TextureFormat.RGBA32,false,false);
            pixels.ReadPixels(new Rect(0,0,item.width,item.height),0,0); pixels.Apply();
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
