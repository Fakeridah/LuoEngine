#if UNITY_EDITOR
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using LUO.GameFramework;

public static class LuoSecondaryMenuCapture
{
    const string Prefab = "Assets/Ridah/GameFramework/UI/Menu/Prefabs/LuoApprovedMenuView.prefab";
    [Serializable] public class Item
    {
        public string label, value, key;
        public bool enabled, accent, slider, adjustable;
        public float fraction;
    }
    [Serializable] public class Case
    {
        public string name, title, code, previewTitle, previewBody, placeholderText, search, searchPlaceholder;
        public bool catalog, placeholder, hasSearch;
        public string[] tabs;
        public int selectedTab;
        public Item[] rows, footer;
    }
    [Serializable] public class Input { public Case[] cases; }
    static string Argument(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (int i=0; i+1<args.Length; ++i) if (args[i]==name) return args[i+1];
        throw new ArgumentException("Missing argument " + name);
    }
    static string Sha(string file)
    {
        using (var hash=SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-","").ToLowerInvariant();
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO secondary menu reference completed."); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)
            throw new InvalidOperationException("Graphics-enabled edit-mode batch editor required.");
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        string marker=Path.Combine(root,".luo-reference-sandbox");
        if (!File.Exists(marker) || File.ReadAllText(marker).Trim()!="LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("Marked isolated project required.");
        string run=Argument("-luoSecondaryRun"), input=Path.GetFullPath(Argument("-luoSecondaryInput"));
        if (!Regex.IsMatch(run,"^[A-Za-z0-9_-]+$")) throw new ArgumentException("Invalid run name.");
        string output=Path.Combine(root,"LuoSecondaryMenuOutput-"+run);
        if (Directory.Exists(output)) throw new IOException("Output already exists.");
        var data=JsonUtility.FromJson<Input>(File.ReadAllText(input));
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
        if (prefab==null || data?.cases==null) throw new InvalidOperationException("Missing prefab or input.");
        Directory.CreateDirectory(output);
        foreach (var item in data.cases) Draw(output,prefab,item);
        File.WriteAllText(Path.Combine(output,"provenance.json"),JsonUtility.ToJson(new Provenance {
            unityVersion=Application.unityVersion, graphicsDevice=SystemInfo.graphicsDeviceName,
            colorSpace=QualitySettings.activeColorSpace.ToString(), prefabSha256=Sha(Prefab),
            inputSha256=Sha(input), method="Original approved prefab, ShowSecondary, production-derived input, edit-mode URP camera"
        },true));
    }
    [Serializable] public class Provenance
    {
        public string unityVersion,graphicsDevice,colorSpace,prefabSha256,inputSha256,method;
    }
    static LuoMenuItemData Convert(Item i)
    {
        var data=new LuoMenuItemData { label=i.label,value=i.value,enabled=i.enabled,muted=!i.enabled,
            accent=i.accent,keyHint=string.IsNullOrEmpty(i.key) ? null : i.key };
        if (i.slider) { data.slider=_=>{}; data.fraction=i.fraction; data.format=_=>i.value; }
        else if (i.adjustable) { data.previous=()=>{}; data.next=()=>{}; }
        return data;
    }
    static void Draw(string output,GameObject prefab,Case item)
    {
        if (item.name!="chapters" && item.name!="settings") throw new ArgumentException("Unexpected case.");
        const int width=1280,height=720;
        GameObject cameraObject=null,canvasObject=null;
        RenderTexture target=null,previous=RenderTexture.active;
        Texture2D pixels=null;
        try
        {
            cameraObject=new GameObject("LUO Reference Camera");
            var camera=cameraObject.AddComponent<Camera>();
            var cameraData=cameraObject.AddComponent<UniversalAdditionalCameraData>();
            camera.enabled=false; camera.orthographic=true; camera.orthographicSize=1;
            camera.nearClipPlane=.01f; camera.farClipPlane=100; camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.black; camera.allowHDR=false; camera.allowMSAA=false;
            camera.aspect=(float)width/height; cameraData.renderType=CameraRenderType.Base;
            cameraData.renderPostProcessing=false;
            target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            if (!target.Create()) throw new InvalidOperationException("Cannot create target.");
            camera.targetTexture=target;
            canvasObject=new GameObject("LUO Reference Canvas",typeof(RectTransform),typeof(Canvas));
            var canvas=canvasObject.GetComponent<Canvas>();
            canvas.renderMode=RenderMode.ScreenSpaceCamera; canvas.worldCamera=camera;
            canvas.planeDistance=1; canvas.pixelPerfect=false;
            var instance=UnityEngine.Object.Instantiate(prefab,canvasObject.transform,false);
            var view=instance.GetComponent<LuoApprovedMenuView>();
            Canvas.ForceUpdateCanvases();
            var rows=Array.ConvertAll(item.rows,Convert);
            var footer=Array.ConvertAll(item.footer,Convert);
            var detail=new LuoMenuItemData { title=item.previewTitle,description=item.previewBody,
                usePlaceholder=item.placeholder,placeholderLabel=item.placeholderText };
            view.ShowSecondary(item.name,item.title,item.code,item.tabs,item.selectedTab,_=>{},rows,footer,detail,true,
                item.search,item.hasSearch ? (Action<string>)(_=>{}) : null,detail,item.searchPlaceholder,
                item.catalog ? new[]{"分类","关卡","详情"} : null);
            Canvas.ForceUpdateCanvases();
            var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
            if (!RenderPipeline.SupportsRenderRequest(camera,request))
                throw new NotSupportedException("URP single camera request unavailable.");
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=target;
            pixels=new Texture2D(width,height,TextureFormat.RGBA32,false,false);
            pixels.ReadPixels(new Rect(0,0,width,height),0,0); pixels.Apply();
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
