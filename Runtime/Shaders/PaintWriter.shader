Shader "Hidden/RiseOn/Paint/Writer"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        #include "PaintColor.hlsl"
        sampler2D _Previous, _Shape, _Initial, _Tip, _Region, _Goal;
        float4 _PaintSize, _BrushColor, _BrushParams, _Qx, _Qy, _ProgressParams, _GoalColor;
        float4 _WorldCenter, _WorldNormal, _WorldX, _WorldY;
        float4x4 _PaintObject, _PaintNormal;
        float _UseTip, _Mode, _UseGoal, _Delta, _UvChannel;
        int _DabCount;
        float4 _DabQx[32], _DabQy[32], _DabParams[32], _DabColor[32], _DabBounds[32], _DabTip[32];

        struct Input
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv : TEXCOORD0;
            float2 uv1 : TEXCOORD1;
        };

        struct Raster
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 world : TEXCOORD1;
            float3 normal : TEXCOORD2;
        };

        Raster Quad(Input v)
        {
            Raster o;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.uv = mul(unity_ObjectToWorld, v.vertex).xy;
            o.world = 0;
            o.normal = 0;
            return o;
        }

        Raster MeshUV(Input v)
        {
            Raster o;
            o.uv = _UvChannel > .5 ? v.uv1 : v.uv;
            o.pos = UnityObjectToClipPos(float4(o.uv, 0, 1));
            o.world = mul(_PaintObject, v.vertex).xyz;
            o.normal = mul((float3x3)_PaintNormal, v.normal);
            return o;
        }

        float4 Read(sampler2D image, float2 uv)
        {
            return tex2Dlod(image, float4(uv, 0, 0));
        }

        float4 LinearPremul(float4 value)
        {
            if (_Mode < .5) return value.rrrr;
            #ifdef UNITY_COLORSPACE_GAMMA
            value.rgb = PaintSRGBToLinear(value.rgb);
            #endif
            value.rgb *= value.a;
            return value;
        }

        float4 Seed(Raster i) : SV_Target
        {
            return LinearPremul(Read(_Initial, i.uv)) * step(0.5 / 255, Read(_Shape, i.uv).r);
        }

        float4 Copy(Raster i) : SV_Target { return Read(_Previous, i.uv); }
        float4 Occupied(Raster i) : SV_Target { return 1; }

        float Coverage(float2 q)
        {
            float t = _UseTip > .5 ? max(abs(q.x), abs(q.y)) : length(q);
            float k = saturate((1 - t) / max(1 - _BrushParams.x, 1e-4));
            return _UseTip > .5 ? k * Read(_Tip, saturate(q * .5 + .5)).a : k;
        }

        float4 BlendPaint(float4 d, float m)
        {
            int op = (int)_BrushParams.z;
            float4 s = float4(_BrushColor.rgb * _BrushColor.a, _BrushColor.a);
            float a = m * s.a;
            if (_Mode < .5)
            {
                s = _BrushColor.rrrr;
                a = m;
            }
            if (op == 0) return _Mode < .5 ? lerp(d, s, m) : m * s + (1 - a) * d;
            if (op == 1) return saturate(d + m * s);
            if (op == 2) return _Mode < .5 ? lerp(d, d * s, m) : float4(lerp(d.rgb, d.rgb * _BrushColor.rgb, a), d.a);
            if (op == 3) return d * (1 - a);
            if (op == 4) return max(d, m * s);
            if (op == 5) return min(d, lerp(1, s, m));
            return lerp(d, s, m);
        }

        float4 Dab(Raster i) : SV_Target
        {
            if (Read(_Shape, i.uv).r == 0) discard;
            float3 uv = float3(i.uv, 1);
            float2 q = float2(dot(uv, _Qx.xyz), dot(uv, _Qy.xyz));
            return BlendPaint(Read(_Previous, i.uv), Coverage(q) * _BrushParams.y);
        }

        float4 DabBatch(Raster i) : SV_Target
        {
            if (Read(_Shape, i.uv).r == 0) discard;
            float4 d = Read(_Previous, i.uv);
            float3 uv = float3(i.uv, 1);
            float2 pixel = i.uv * _PaintSize.xy;
            [loop] for (int n = 0; n < 32; n++)
            {
                if (n >= _DabCount) break;
                float4 bounds = _DabBounds[n];
                if (pixel.x < bounds.x || pixel.y < bounds.y || pixel.x >= bounds.z || pixel.y >= bounds.w) continue;
                float2 q = float2(dot(uv, _DabQx[n].xyz), dot(uv, _DabQy[n].xyz));
                float t = _DabTip[n].x > .5 ? max(abs(q.x), abs(q.y)) : length(q);
                float k = saturate((1 - t) / max(1 - _DabParams[n].x, 1e-4));
                float m = _DabTip[n].x > .5 ? k * tex2D(_Tip, saturate(q * .5 + .5)).a : k;
                float4 color = _DabColor[n];
                float4 s = float4(color.rgb * color.a, color.a);
                float a = m * s.a;
                if (_Mode < .5) { s = color.rrrr; a = m; }
                int op = (int)_DabParams[n].z;
                if (op == 0) d = _Mode < .5 ? lerp(d, s, m * _DabParams[n].y) : (m * _DabParams[n].y) * s + (1 - a * _DabParams[n].y) * d;
                else if (op == 1) d = saturate(d + m * _DabParams[n].y * s);
                else if (op == 2) d = _Mode < .5 ? lerp(d, d * s, m * _DabParams[n].y) : float4(lerp(d.rgb, d.rgb * color.rgb, a * _DabParams[n].y), d.a);
                else if (op == 3) d *= 1 - a * _DabParams[n].y;
                else if (op == 4) d = max(d, m * _DabParams[n].y * s);
                else if (op == 5) d = min(d, lerp(1, s, m * _DabParams[n].y));
                else d = lerp(d, s, m * _DabParams[n].y);
            }
            return d;
        }

        float4 Project(Raster i) : SV_Target
        {
            float3 diff = i.world - _WorldCenter.xyz;
            if (abs(dot(diff, _WorldNormal.xyz)) > _BrushParams.w || dot(normalize(i.normal), _WorldNormal.xyz) < .5) discard;
            float2 q = float2(dot(diff, _WorldX.xyz), dot(diff, _WorldY.xyz));
            return BlendPaint(Read(_Previous, i.uv), Coverage(q) * _BrushParams.y);
        }

        float4 MakeDonor(Raster i) : SV_Target
        {
            float2 center = floor(i.uv * _PaintSize.xy);
            int best = 5;
            float2 donor = -1;
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                int d = x*x + y*y;
                if (d >= best) continue;
                float2 p = center + float2(x, y);
                if (any(p < 0) || any(p >= _PaintSize.xy)) continue;
                if (Read(_Shape, (p + .5) * _PaintSize.zw).r == 0) continue;
                best = d;
                donor = p;
            }
            if (best == 5) return 0;
            donor += 1;
            return float4(fmod(donor.x, 256), floor(donor.x / 256), fmod(donor.y, 256), floor(donor.y / 256)) / 255;
        }

        float4 Dilate(Raster i) : SV_Target
        {
            float4 packed = round(Read(_Shape, i.uv) * 255);
            float2 donor = float2(dot(packed.xy, float2(1, 256)), dot(packed.zw, float2(1, 256)));
            if (donor.x == 0) return 0;
            return Read(_Previous, (donor - .5) * _PaintSize.zw);
        }

        float4 Goal(float2 uv)
        {
            return _UseGoal > .5 ? LinearPremul(Read(_Goal, uv)) : _GoalColor;
        }

        float Weight(float2 uv)
        {
            float2 pointUV = (floor(uv * _PaintSize.xy) + .5) * _PaintSize.zw;
            return round(Read(_Shape, pointUV).r * Read(_Region, pointUV).r * 255);
        }

        float4 Finish(Raster i) : SV_Target
        {
            float4 d = Read(_Previous, i.uv);
            return Weight(i.uv) > 0 ? lerp(d, Goal(i.uv), _Delta) : d;
        }

        Texture2D<float4> _PreviousInt, _ShapeInt, _RegionInt, _GoalInt;
        float4 _ReduceSize;
        float _UseRegion;

        float4 Pack(uint value)
        {
            return float4(value & 255u, (value >> 8) & 255u, (value >> 16) & 255u, value >> 24) / 255.0;
        }

        uint Unpack(float4 packed)
        {
            uint4 bytes = (uint4)round(packed * 255);
            return bytes.x | (bytes.y << 8) | (bytes.z << 16) | (bytes.w << 24);
        }

        uint Classify(int2 p, bool denominator)
        {
            float weight = _ShapeInt.Load(int3(p, 0)).r;
            if (_UseRegion > .5) weight *= _RegionInt.Load(int3(p, 0)).r;
            uint w = (uint)round(weight * 255);
            if (denominator || w == 0) return w;
            float4 d = _PreviousInt.Load(int3(p, 0));
            bool matches;
            if (_ProgressParams.x < 1.5)
                matches = _ProgressParams.y > .5 ? d.r <= _ProgressParams.z : d.r >= _ProgressParams.z;
            else
            {
                float4 goal = _UseGoal > .5 ? LinearPremul(_GoalInt.Load(int3(p, 0))) : _GoalColor;
                float4 error = abs(d - goal);
                matches = max(max(error.x, error.y), max(error.z, error.w)) <= _ProgressParams.w;
            }
            return matches ? w : 0u;
        }

        float4 Sum(Raster i, bool first)
        {
            int2 output = int2(i.pos.xy);
            int width = ((int)_ReduceSize.x + 1) / 2;
            bool denominator = output.x >= width;
            int2 from = int2(output.x % width, output.y) * 2;
            uint sum = 0;
            for (int y = 0; y < 2; y++)
            for (int x = 0; x < 2; x++)
            {
                int2 p = from + int2(x, y);
                if (any(p >= (int2)_ReduceSize.xy)) continue;
                if (first) sum += Classify(p, denominator);
                else
                {
                    if (denominator) p.x += (int)_ReduceSize.x;
                    sum += Unpack(_PreviousInt.Load(int3(p, 0)));
                }
            }
            return Pack(sum);
        }

        float4 ReduceFirst(Raster i) : SV_Target { return Sum(i, true); }
        float4 ReduceNext(Raster i) : SV_Target { return Sum(i, false); }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment Seed
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment Copy
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment Dab
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex MeshUV
            #pragma fragment Project
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex MeshUV
            #pragma fragment Occupied
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment MakeDonor
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment Dilate
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment Finish
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment ReduceFirst
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment ReduceNext
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex Quad
            #pragma fragment DabBatch
            ENDCG
        }
    }
}