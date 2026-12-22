Shader "Hidden/Luo/ReadBaseColor"
{
    Properties { [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1) }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _BaseColor;
            float4 frag(v2f_img input) : SV_Target { return _BaseColor; }
            ENDHLSL
        }
    }
}
