#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class FilterParityCapture
{
    [Serializable] public class Sample
    {
        public string quality, filter, method;
        public int aniso, uv, lod, r, g, b, a;
    }
    [Serializable] public class Result
    {
        public string unityVersion, device, graphicsApi;
        public Sample[] samples;
    }
    public static void Run()
    {
        try
        {
            string root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11 ||
                File.ReadAllText(Path.Combine(root,".filter-parity")).Trim()!="FILTER_PARITY_V1")
                throw new InvalidOperationException("An isolated D3D11 batch project is required.");
            var shader=Shader.Find("Hidden/Luo/SamplerProbe");
            if(shader==null || !shader.isSupported) throw new InvalidOperationException("Probe shader unavailable.");
            var material=new Material(shader);
            var texture=new Texture2D(4,4,TextureFormat.RGBA32,true,true);
            var target=new RenderTexture(1,1,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var readback=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
            var oldTarget=RenderTexture.active;
            bool oldSrgb=GL.sRGBWrite;
            var oldQuality=QualitySettings.anisotropicFiltering;
            var samples=new List<Sample>();
            try
            {
                for(int mip=0;mip<3;mip++)
                {
                    int size=4>>mip;
                    var pixels=new Color32[size*size];
                    for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                        pixels[y*size+x]=new Color32((byte)((x*61+y*17+mip*73)&255),
                            (byte)((x*13+y*71+mip*43)&255),(byte)((x*29+y*37+mip*97)&255),255);
                    texture.SetPixels32(pixels,mip);
                }
                texture.Apply(false,false);
                texture.wrapMode=TextureWrapMode.Repeat; texture.mipMapBias=0;
                target.Create(); GL.sRGBWrite=false;
                material.SetTexture("_Tex",texture);
                var uv=new[] { new Vector2(.125f,.125f),new Vector2(.30f,.41f),
                    new Vector2(.6f,.7f),new Vector2(1.15f,-.2f) };
                float[] lods={0,.25f,.75f,1,1.25f,2};
                string[] methods={"level","grad-isotropic","grad-4-to-1"};
                foreach(var quality in new[] {AnisotropicFiltering.Disable,AnisotropicFiltering.Enable})
                foreach(var filter in new[] {FilterMode.Point,FilterMode.Bilinear,FilterMode.Trilinear})
                foreach(int aniso in new[] {1,4})
                {
                    QualitySettings.anisotropicFiltering=quality;
                    texture.filterMode=filter; texture.anisoLevel=aniso;
                    for(int method=0;method<3;method++) for(int u=0;u<uv.Length;u++) for(int l=0;l<lods.Length;l++)
                    {
                        material.SetVector("_UV",new Vector4(uv[u].x,uv[u].y,0,0));
                        material.SetFloat("_Lod",lods[l]); material.SetInt("_Method",method);
                        Graphics.Blit(null,target,material,0);
                        RenderTexture.active=target;
                        readback.ReadPixels(new Rect(0,0,1,1),0,0,false);
                        var p=readback.GetPixels32()[0];
                        samples.Add(new Sample {quality=QualitySettings.anisotropicFiltering.ToString(),
                            filter=texture.filterMode.ToString(),aniso=texture.anisoLevel,method=methods[method],
                            uv=u,lod=l,r=p.r,g=p.g,b=p.b,a=p.a});
                    }
                }
                var result=new Result {unityVersion=Application.unityVersion,device=SystemInfo.graphicsDeviceName,
                    graphicsApi=SystemInfo.graphicsDeviceType.ToString(),samples=samples.ToArray()};
                using(var stream=new FileStream(Path.Combine(root,"unity.json"),FileMode.CreateNew))
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                    writer.Write(JsonUtility.ToJson(result,true));
            }
            finally
            {
                QualitySettings.anisotropicFiltering=oldQuality;
                GL.sRGBWrite=oldSrgb; RenderTexture.active=oldTarget;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(material);
            }
            EditorApplication.Exit(0);
        }
        catch(Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
#endif
