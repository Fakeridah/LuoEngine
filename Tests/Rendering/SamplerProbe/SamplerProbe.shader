Shader "Hidden/Luo/SamplerProbe"
{
    Properties { _Tex ("Texture", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            Texture2D _Tex;
            SamplerState sampler_Tex;
            float4 _UV;
            float _Lod;
            int _Method;
            float4 frag(v2f_img input) : SV_Target
            {
                if (_Method == 0) return _Tex.SampleLevel(sampler_Tex, _UV.xy, _Lod);
                float scale = exp2(_Lod) * 0.25;
                float2 dx = float2(scale * (_Method == 2 ? 4.0 : 1.0), 0);
                float2 dy = float2(0, scale);
                return _Tex.SampleGrad(sampler_Tex, _UV.xy, dx, dy);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
