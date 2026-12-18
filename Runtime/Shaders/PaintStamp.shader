Shader "Hidden/RiseOn/Paint/Stamp"
{
    Properties
    {
        _SpriteTex ("Sprite", 2D) = "white" {}
        _TexSize ("Mask Size (texels)", Vector) = (1, 1, 0, 0)
        _Segment ("Stroke Segment A.xy B.zw (texels)", Vector) = (0, 0, 0, 0)
        _Radius ("Radius (texels)", Float) = 1
        _Hardness ("Hardness", Range(0, 1)) = 0.8
        _Fade ("Fade To.x Delta.y", Vector) = (0, 0, 0, 0)
        _ClipTex ("Clip", 2D) = "white" {}
        _ClipParams ("Clip Cutoff.x Inside.y", Vector) = (0, 1, 0, 0)
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    sampler2D _SpriteTex, _ExternalAlpha, _Snapshot, _Previous;
    int _CapsuleCount, _CapsuleMode;
    float4 _CapsuleSegments[32], _CapsuleParams[32];
    float _UseExternalAlpha;
    float4 _TexSize;
    float4 _Segment;
    float _Radius;
    float _Hardness;
    float4 _Fade;
    sampler2D _ClipTex;
    float4 _ClipParams;
    float4x4 _ClipMatrix;

    struct appdata
    {
        float4 vertex : POSITION;
        float2 uv : TEXCOORD0;
    };

    struct v2f
    {
        float4 pos : SV_POSITION;
        float2 maskUV : TEXCOORD0;
        float2 spriteUV : TEXCOORD1;
    };

    // The quad is placed in mask UV space by the object matrix; view is identity, projection is ortho 0..1,
    // so object-to-world directly yields the mask UV of each vertex.
    v2f vertStamp (appdata v)
    {
        v2f o;
        o.pos = UnityObjectToClipPos(v.vertex);
        o.spriteUV = v.uv;
        o.maskUV = mul(unity_ObjectToWorld, v.vertex).xy;
        return o;
    }

    // Capsule coverage: 1 inside the flat core, linear falloff to 0 at the rim; hardness widens the core.
    // A point stamp is a zero-length segment.
    float Coverage (float2 maskUV)
    {
        float2 p  = maskUV * _TexSize.xy;
        float2 a  = _Segment.xy;
        float2 ab = _Segment.zw - a;
        float  h  = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-6));
        float  t  = length(p - a - ab * h) / _Radius;
        return saturate((1 - t) / max(1 - _Hardness, 1e-4));
    }

    // Sprite alpha, further limited by the clip. Being off the clip sprite is its own answer, kept apart
    // from the cutoff: a cutoff of 0 passes every texel of the mask, which is what SpriteMask does, but it
    // must not turn the whole plane into mask. Outside the rect is always out, whatever the cutoff.
    float SpriteAlpha (float2 maskUV)
    {
        float alpha = tex2D(_SpriteTex, maskUV).r;

        float2 clipUV = mul(_ClipMatrix, float4(maskUV, 0, 1)).xy;
        float  inRect = (all(clipUV >= 0) && all(clipUV <= 1)) ? 1 : 0;
        float  clipA  = tex2D(_ClipTex, saturate(clipUV)).r;
        float  inside = inRect * step(_ClipParams.x, clipA);

        return alpha * lerp(1 - inside, inside, _ClipParams.y);
    }

    float CapsuleCoverage(float2 maskUV, int n)
    {
        float2 p = maskUV * _TexSize.xy;
        float2 a = _CapsuleSegments[n].xy;
        float2 ab = _CapsuleSegments[n].zw - a;
        float h = saturate(dot(p - a, ab) / max(dot(ab, ab), 1e-6));
        float t = length(p - a - ab * h) / max(_CapsuleParams[n].x, 1e-4);
        return saturate((1 - t) / max(1 - _CapsuleParams[n].y, 1e-4));
    }

    float CapsuleMaximum(float2 maskUV, bool reveal)
    {
        float value = 0;
        [loop] for (int n = 0; n < 32; n++)
        {
            if (n >= _CapsuleCount) break;
            float c = CapsuleCoverage(maskUV, n);
            value = max(value, reveal ? c * SpriteAlpha(maskUV) : c);
        }
        return value;
    }

    float4 CapsuleEraseBatch(v2f i) : SV_Target { return (1 - CapsuleMaximum(i.maskUV, false)).xxxx; }
    float4 CapsuleRevealBatch(v2f i) : SV_Target { return CapsuleMaximum(i.maskUV, true).xxxx; }
    ENDCG

    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        // 0: Erase. mask = min(mask, 1 - coverage)
        Pass
        {
            BlendOp Min
            Blend One One

            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment frag

            fixed4 frag (v2f i) : SV_Target
            {
                return 1 - Coverage(i.maskUV);
            }
            ENDCG
        }

        // 1: Reveal. mask = max(mask, coverage * spriteAlpha), so the mask never exceeds the sprite's own alpha
        // and the visible ratio stays comparable to the baseline.
        Pass
        {
            BlendOp Max
            Blend One One

            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment frag

            fixed4 frag (v2f i) : SV_Target
            {
                return Coverage(i.maskUV) * SpriteAlpha(i.maskUV);
            }
            ENDCG
        }

        // 2: Init, drawn as a quad covering the whole mask. mask = sprite alpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment frag

            fixed4 frag (v2f i) : SV_Target
            {
                return SpriteAlpha(i.maskUV);
            }
            ENDCG
        }

        // 3: Fade, drawn as a quad covering the whole mask. mask = lerp(mask, to * spriteAlpha, delta)
        // through plain alpha blending, so nothing reads the mask back and the alpha ceiling still holds.
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment frag

            fixed4 frag (v2f i) : SV_Target
            {
                float to = _Fade.x * SpriteAlpha(i.maskUV);
                return fixed4(to, to, to, _Fade.y);
            }
            ENDCG
        }
        // 4: Bake the actual sprite mesh into its logical rect; untouched texels stay clear.
        Pass
        {
            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment frag

            fixed4 frag (v2f i) : SV_Target
            {
                return lerp(tex2D(_SpriteTex, i.spriteUV).a, tex2D(_ExternalAlpha, i.spriteUV).r, _UseExternalAlpha);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment frag
            fixed4 frag (v2f i) : SV_Target { return tex2D(_Snapshot, i.maskUV); }
            ENDCG
        }
        Pass
        {
            BlendOp Min
            Blend One One
            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment CapsuleEraseBatch
            ENDCG
        }
        Pass
        {
            BlendOp Max
            Blend One One
            CGPROGRAM
            #pragma vertex vertStamp
            #pragma fragment CapsuleRevealBatch
            ENDCG
        }
    }
}