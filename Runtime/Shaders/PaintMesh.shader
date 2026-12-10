Shader "RiseOn/Paint/Mesh"
{
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1,1,1,1)
        [NoScaleOffset] _PaintTex ("Paint", 2D) = "black" {}
        [HideInInspector] _PaintMode ("Paint Mode", Float) = 1
        [HideInInspector] _PaintUV ("Paint UV", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "PaintDisplay.hlsl"

            sampler2D _BaseMap, _PaintTex;
            float4 _BaseMap_ST, _BaseColor;
            float _PaintMode, _PaintUV;

            struct Geometry { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; };
            struct Raster { float4 pos : SV_POSITION; float2 baseUV : TEXCOORD0; float2 paintUV : TEXCOORD1; };

            Raster vert(Geometry v)
            {
                Raster o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.baseUV = TRANSFORM_TEX(v.uv, _BaseMap);
                o.paintUV = _PaintUV > .5 ? v.uv1 : v.uv;
                return o;
            }

            float4 frag(Raster i) : SV_Target
            {
                float4 baseColor = tex2D(_BaseMap, i.baseUV);
                float4 paint = tex2Dlod(_PaintTex, float4(i.paintUV, 0, 0));
                float3 rgb = _PaintMode > 1.5 ? PaintComposite(baseColor.rgb, paint, _BaseColor.rgb) : baseColor.rgb * _BaseColor.rgb;
                return float4(rgb, min(baseColor.a * _BaseColor.a, _PaintMode > 1.5 ? 1 : paint.r));
            }
            ENDCG
        }
    }
}
