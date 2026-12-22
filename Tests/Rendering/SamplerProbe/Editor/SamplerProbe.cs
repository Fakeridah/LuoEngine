#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class SamplerProbe
{
    [Serializable] public class Sample
    {
        public string qualityFiltering, textureFiltering, sampleMethod;
        public int anisotropy;
        public float lod;
        public int r, g, b, a;
    }

    [Serializable] public class Result
    {
        public string unityVersion, graphicsApi, device, shader;
        public Sample[] samples;
    }

    public static void Run()
    {
        try
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            if (!Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode ||
                SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11 ||
                File.ReadAllText(Path.Combine(root, ".luo-sampler-probe")).Trim() != "LUO_SAMPLER_PROBE_V1")
                throw new InvalidOperationException("An isolated D3D11 batch project is required.");

            Shader shader = Shader.Find("Hidden/Luo/SamplerProbe");
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Probe shader unavailable.");
            var material = new Material(shader);
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, true, true);
            var target = new RenderTexture(1, 1, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var readback = new Texture2D(1, 1, TextureFormat.RGBA32, false, true);
            var oldTarget = RenderTexture.active;
            bool oldSrgb = GL.sRGBWrite;
            var oldFiltering = QualitySettings.anisotropicFiltering;
            var samples = new List<Sample>();
            try
            {
                Color32[] colors = { new Color32(255, 0, 0, 255), new Color32(0, 255, 0, 255), new Color32(0, 0, 255, 255) };
                for (int mip = 0; mip < 3; mip++)
                {
                    int size = 4 >> mip;
                    var pixels = new Color32[size * size];
                    for (int i = 0; i < pixels.Length; i++) pixels[i] = colors[mip];
                    texture.SetPixels32(pixels, mip);
                }
                texture.Apply(false, false);
                texture.wrapMode = TextureWrapMode.Repeat;
                texture.mipMapBias = 0;
                target.Create();
                GL.sRGBWrite = false;
                material.SetTexture("_Tex", texture);
                material.SetVector("_UV", new Vector4(0.5f, 0.5f, 0, 0));
                foreach (var quality in new[] { AnisotropicFiltering.Disable, AnisotropicFiltering.Enable, AnisotropicFiltering.ForceEnable })
                foreach (var filtering in new[] { FilterMode.Point, FilterMode.Bilinear, FilterMode.Trilinear })
                foreach (int aniso in new[] { 1, 4 })
                {
                    QualitySettings.anisotropicFiltering = quality;
                    texture.filterMode = filtering;
                    texture.anisoLevel = aniso;
                    foreach (int method in new[] { 0, 1, 2 })
                    foreach (float lod in new[] { 0f, 0.25f, 0.75f, 1f, 1.25f, 1.75f, 2f })
                    {
                        material.SetFloat("_Lod", lod);
                        material.SetInt("_Method", method);
                        Graphics.Blit(null, target, material, 0);
                        RenderTexture.active = target;
                        readback.ReadPixels(new Rect(0, 0, 1, 1), 0, 0, false);
                        Color32 pixel = readback.GetPixels32()[0];
                        samples.Add(new Sample { qualityFiltering = QualitySettings.anisotropicFiltering.ToString(),
                            textureFiltering = texture.filterMode.ToString(), anisotropy = texture.anisoLevel,
                            sampleMethod = new[] { "level", "grad-isotropic", "grad-4-to-1" }[method],
                            lod = lod, r = pixel.r, g = pixel.g, b = pixel.b, a = pixel.a });
                    }
                }
                var result = new Result { unityVersion = Application.unityVersion,
                    graphicsApi = SystemInfo.graphicsDeviceType.ToString(), device = SystemInfo.graphicsDeviceName,
                    shader = shader.name, samples = samples.ToArray() };
                using (var stream = new FileStream(Path.Combine(root, "probe.json"), FileMode.CreateNew))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(JsonUtility.ToJson(result, true));
            }
            finally
            {
                QualitySettings.anisotropicFiltering = oldFiltering;
                GL.sRGBWrite = oldSrgb;
                RenderTexture.active = oldTarget;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(readback);
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(material);
            }
            EditorApplication.Exit(0);
        }
        catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
    }
}
#endif
