#if UNITY_EDITOR
using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Runs only in the marked, isolated reference copy in edit mode.
public static class LuoQualitySettingsProbe
{
    [Serializable] public class Feature { public string name; public bool active; }
    [Serializable] public class Level
    {
        public int index, shadowResolution, msaa, additionalShadowResolution;
        public string name, serializedGuid, guidPath, qualityPipeline, effectivePipeline;
        public float renderScale, pipelineShadowDistance, qualityShadowDistance, lodBias;
        public bool hasPipeline;
        public Feature[] features;
    }
    [Serializable] public class Result
    {
        public string unityVersion, defaultPipeline;
        public int initialQuality;
        public Level[] levels;
    }
    public static void Run()
    {
        string root=Directory.GetParent(Application.dataPath).FullName;
        if(Application.isPlaying || !File.Exists(Path.Combine(root,".luo-reference-sandbox")) ||
           File.ReadAllText(Path.Combine(root,".luo-reference-sandbox")).Trim()!="LUO_REFERENCE_SANDBOX_V1")
            throw new InvalidOperationException("A marked edit-mode reference sandbox is required.");
        string output=Path.Combine(root,"LuoQualitySettings-r01.json");
        if(File.Exists(output)) throw new IOException("Output already exists.");
        string yaml=File.ReadAllText(Path.Combine(root,"ProjectSettings/QualitySettings.asset"));
        var guids=Regex.Matches(yaml,@"customRenderPipeline:.*?guid:\s*([a-f0-9]{32})");
        int initial=QualitySettings.GetQualityLevel();
        var levels=new List<Level>();
        var result=new Result { unityVersion=Application.unityVersion, initialQuality=initial,
            defaultPipeline=AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline) };
        try
        {
            string[] names=QualitySettings.names;
            for(int i=0;i<names.Length;i++)
            {
                QualitySettings.SetQualityLevel(i,true);
                var quality=QualitySettings.renderPipeline;
                var effective=quality!=null?quality:GraphicsSettings.defaultRenderPipeline;
                var urp=effective as UniversalRenderPipelineAsset;
                string guid=i<guids.Count?guids[i].Groups[1].Value:"";
                var features=new List<Feature>();
                if(urp!=null)
                    foreach(var renderer in urp.rendererDataList)
                        if(renderer!=null)
                            foreach(var feature in renderer.rendererFeatures)
                                if(feature!=null) features.Add(new Feature { name=feature.GetType().Name, active=feature.isActive });
                levels.Add(new Level { index=i, name=names[i], serializedGuid=guid,
                    guidPath=string.IsNullOrEmpty(guid)?"":AssetDatabase.GUIDToAssetPath(guid),
                    qualityPipeline=AssetDatabase.GetAssetPath(quality),
                    effectivePipeline=AssetDatabase.GetAssetPath(effective), hasPipeline=urp!=null,
                    shadowResolution=urp!=null?urp.mainLightShadowmapResolution:0,
                    additionalShadowResolution=urp!=null?urp.additionalLightsShadowmapResolution:0,
                    msaa=urp!=null?urp.msaaSampleCount:0, renderScale=urp!=null?urp.renderScale:0,
                    pipelineShadowDistance=urp!=null?urp.shadowDistance:0,
                    qualityShadowDistance=QualitySettings.shadowDistance, lodBias=QualitySettings.lodBias,
                    features=features.ToArray() });
            }
        }
        finally { QualitySettings.SetQualityLevel(initial,true); }
        result.levels=levels.ToArray();
        File.WriteAllText(output,JsonUtility.ToJson(result,true));
        Debug.Log("LUO quality reference written to "+output);
    }
}
#endif