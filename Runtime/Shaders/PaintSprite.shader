Shader "RiseOn/Paint/Sprite"
{
    Properties
    {
        _MainTex ("Sprite Texture", 2D) = "white" {}
        [HideInInspector] _PaintMode ("Paint Mode", Float) = 0
        [NoScaleOffset] _PaintTex ("Wipe Mask", 2D) = "white" {}
        [HideInInspector] _MaskUVX ("Mask UV X", Vector) = (1, 0, 0, 0)
        [HideInInspector] _MaskUVY ("Mask UV Y", Vector) = (0, 1, 0, 0)
        [MaterialToggle] _ZWrite ("ZWrite", Float) = 0

        // Legacy properties, kept so the material can fall back to the legacy sprite shader.
        [HideInInspector] _Color ("Tint", Color) = (1, 1, 1, 1)
        [HideInInspector] PixelSnap ("Pixel snap", Float) = 0
        [HideInInspector] _RendererColor ("RendererColor", Color) = (1, 1, 1, 1)
        [HideInInspector] _AlphaTex ("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #include "PaintDisplay.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            TEXTURE2D(_PaintTex);
            SAMPLER(sampler_PaintTex);

            // NOTE: Do not ifdef the properties here as SRP batcher can not handle different layouts.
            CBUFFER_START(UnityPerMaterial)
                float _PaintMode;
                half4 _Color;
                float4 _MaskUVX;
                float4 _MaskUVY;
            CBUFFER_END

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                // URP 17.3 uses a setup function, 17.7 exposes read-only sprite properties.
                #if defined(UNITY_INSTANCING_ENABLED) && !defined(HAVE_VFX_MODIFICATION)
                    input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteFlip);
                #else
                    input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);
                #endif

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                half4 col = CommonUnlitFragment(input, input.color);
                float2 uv = float2(dot(_MaskUVX, float4(input.uv, 0, 1)), dot(_MaskUVY, float4(input.uv, 0, 1)));
                float4 paint = SAMPLE_TEXTURE2D_LOD(_PaintTex, sampler_PaintTex, uv, 0);
                if (_PaintMode > 1.5)
                {
                    half4 baseColor = CommonUnlitFragment(input, half4(1, 1, 1, 1));
                    col.rgb = PaintComposite(baseColor.rgb, paint, input.color.rgb);
                }
                col.a = PaintAlpha(col.a, paint.r, _PaintMode);
                return col;
            }
            ENDHLSL
        }
    }
}