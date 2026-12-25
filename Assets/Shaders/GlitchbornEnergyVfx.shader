Shader "Glitchborn/EnergyVfx"
{
    Properties
    {
        [HDR] _CoreColor("Core Color", Color) = (2.5, 2.5, 2.5, 1)
        [HDR] _EdgeColor("Edge Color", Color) = (0.2, 1.8, 2.8, 1)
        _Alpha("Alpha", Range(0, 1)) = 1.0
        _Dissolve("Dissolve", Range(0, 1)) = 0.0
        _NoiseScale("Noise Scale", Float) = 6.0
        _ScrollSpeed("Scroll Speed", Vector) = (2.5, -1.2, 0, 0)
        _FresnelPower("Fresnel Power", Range(0, 6)) = 0.0
        _EdgeSoftness("Edge Softness", Range(0.01, 0.5)) = 0.16
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "EnergyAdditive"
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _EdgeColor;
                half _Alpha;
                half _Dissolve;
                float _NoiseScale;
                float4 _ScrollSpeed;
                half _FresnelPower;
                half _EdgeSoftness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4  color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half4  color      : COLOR;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1, 0));
                float c = Hash21(i + float2(0, 1));
                float d = Hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float FBM(float2 p)
            {
                float v = 0.0;
                float amp = 0.55;
                v += ValueNoise(p) * amp; p *= 2.13; amp *= 0.5;
                v += ValueNoise(p) * amp; p *= 2.07; amp *= 0.5;
                v += ValueNoise(p) * amp;
                return v;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float2 uvNoise = IN.uv * float2(_NoiseScale, _NoiseScale * 0.65) + _ScrollSpeed.xy * t;
                float plasma = FBM(uvNoise);
                float streaks = ValueNoise(IN.uv * float2(_NoiseScale * 2.8, _NoiseScale * 0.45) + _ScrollSpeed.xy * (t * 1.9));
                float energy = saturate(plasma * 0.68 + streaks * 0.48);

                // Smooth dissolve erosion along plasma pattern
                float dissolveMask = smoothstep(_Dissolve - _EdgeSoftness, _Dissolve + _EdgeSoftness, energy);

                // Soft UV edge falloff along V (0..1)
                float vEdge = smoothstep(0.0, 0.14, IN.uv.y) * smoothstep(1.0, 0.86, IN.uv.y);
                float uEdge = smoothstep(0.0, 0.08, IN.uv.x) * smoothstep(1.0, 0.92, IN.uv.x);
                float mask = dissolveMask * lerp(1.0, vEdge * uEdge, 0.65);

                // Optional Fresnel rim boost (used on domes/spheres)
                half fresnelBoost = 1.0h;
                if (_FresnelPower > 0.01h)
                {
                    float3 viewDir = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                    float ndotv = abs(dot(normalize(IN.normalWS), viewDir));
                    fresnelBoost = (half)pow(saturate(1.0 - ndotv), _FresnelPower) * 1.85h + 0.35h;
                }

                // Hot core blend where energy peaks
                float coreWeight = smoothstep(0.45, 0.88, energy * (1.0 - _Dissolve * 0.55));
                half3 col = lerp(_EdgeColor.rgb, _CoreColor.rgb, (half)coreWeight) * fresnelBoost * IN.color.rgb;
                half alpha = saturate((half)mask * _Alpha * IN.color.a);

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
