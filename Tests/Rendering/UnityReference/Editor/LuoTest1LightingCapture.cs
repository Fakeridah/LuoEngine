#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

public static class LuoTest1LightingCapture
{
    [Serializable] public class Record
    {
        public string unityVersion, scene, shader;
        public Vector3 lightForward, worldNormal;
        public Color lightColor, baseColor;
        public float intensity, colorTemperature, reflectionIntensity, ambientIntensity;
        public bool useColorTemperature, premultiplyKeyword;
    }
    public static void Run()
    {
        try { Capture(); Debug.Log("LUO Test1 lighting capture completed."); EditorApplication.Exit(0); }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }
    static void Capture()
    {
        if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
            SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || QualitySettings.activeColorSpace != ColorSpace.Linear)
            throw new InvalidOperationException("Graphics-enabled linear edit-mode batch required.");
        string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
        string marker=Path.Combine(root,".luo-reference-sandbox");
        if (string.Equals(root.TrimEnd(Path.DirectorySeparatorChar),@"D:\Unity\LUO",StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(marker) || File.ReadAllText(marker).Trim()!="LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked isolated copy is required.");
        string output=Path.Combine(root,"LuoTest1LightingOutput-2026-12-20-r01");
        if (Directory.Exists(output)) throw new IOException("Preserve the existing capture.");
        const string scenePath="Assets/Ridah/RidahRendering/PostProcessing/Test/Test1.unity";
        Scene scene=EditorSceneManager.OpenScene(scenePath,OpenSceneMode.Single);
        Camera camera=null; Light light=null; MeshRenderer plane=null;
        foreach(GameObject rootObject in scene.GetRootGameObjects())
        {
            foreach(Camera c in rootObject.GetComponentsInChildren<Camera>(true))
                if(c.isActiveAndEnabled) { if(camera!=null) throw new InvalidDataException("Multiple cameras"); camera=c; }
            foreach(Light l in rootObject.GetComponentsInChildren<Light>(true))
                if(l.isActiveAndEnabled) { if(light!=null) throw new InvalidDataException("Multiple lights"); light=l; }
            foreach(MeshRenderer r in rootObject.GetComponentsInChildren<MeshRenderer>(true))
                if(r.gameObject.name=="Plane (1)" && r.gameObject.activeInHierarchy) plane=r;
        }
        if(camera==null || light==null || plane==null) throw new InvalidDataException("Missing scene objects.");
        Material mat=plane.sharedMaterial;
        Mesh mesh=plane.GetComponent<MeshFilter>().sharedMesh;
        var record=new Record { unityVersion=Application.unityVersion,scene=scenePath,shader=mat.shader.name,
            lightForward=light.transform.forward,worldNormal=plane.transform.TransformDirection(mesh.normals[0]),
            lightColor=light.color,baseColor=mat.GetColor("_BaseColor"),intensity=light.intensity,
            colorTemperature=light.colorTemperature,useColorTemperature=light.useColorTemperature,
            premultiplyKeyword=mat.IsKeywordEnabled("_ALPHAPREMULTIPLY_ON"),
            reflectionIntensity=RenderSettings.reflectionIntensity,ambientIntensity=RenderSettings.ambientIntensity };
        foreach(GameObject rootObject in scene.GetRootGameObjects())
        {
            foreach(Renderer r in rootObject.GetComponentsInChildren<Renderer>(true)) if(r!=plane) r.enabled=false;
            foreach(Canvas c in rootObject.GetComponentsInChildren<Canvas>(true)) c.enabled=false;
        }
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output,"lighting.json"),JsonUtility.ToJson(record,true),new UTF8Encoding(false));
        var data=camera.GetComponent<UniversalAdditionalCameraData>();
        camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
        camera.aspect=960f/540f; data.renderPostProcessing=false;
        var target=new RenderTexture(960,540,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var pixels=new Texture2D(960,540,TextureFormat.RGBA32,false,false);
        var request=new UniversalRenderPipeline.SingleCameraRequest { destination=target };
        RenderTexture previous=RenderTexture.active;
        try
        {
            foreach(string mode in new[]{"full","direct","environment","none"})
            {
                bool direct=mode=="full" || mode=="direct";
                bool environment=mode=="full" || mode=="environment";
                light.enabled=direct;
                RenderSettings.ambientMode=environment ? AmbientMode.Skybox : AmbientMode.Flat;
                RenderSettings.ambientLight=Color.black;
                RenderSettings.ambientIntensity=environment ? record.ambientIntensity : 0;
                RenderSettings.reflectionIntensity=environment ? record.reflectionIntensity : 0;
                RenderPipeline.SubmitRenderRequest(camera,request);
                RenderTexture.active=target; pixels.ReadPixels(new Rect(0,0,960,540),0,0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output,mode+".png"),pixels.EncodeToPNG());
            }
        }
        finally
        {
            RenderTexture.active=previous; target.Release();
            UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
        }
    }
}
#endif
