Shader "Glitchborn/HoloGhost"
{
    Properties
    {
        [HDR] _Color("Holo Color", Color) = (0.3, 1.8, 2.8, 1)
        _Alpha("Alpha", Range(0, 1)) = 0.65
        _RimPower("Rim Power", Range(0.5, 6.0)) = 2.2
        _ScanlineDensity("Scanline Density", Float) = 65.0
        _GlitchJitter("Glitch Jitter", Range(0, 0.08)) = 0.015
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
            Name "HoloGhostPass"
            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Alpha;
                half _RimPower;
                float _ScanlineDensity;
                float _GlitchJitter;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                // Subtle horizontal cyber-slice glitch offset
                float slice = sin(posWS.y * 38.0 + _Time.y * 28.0);
                float spike = step(0.86, abs(slice));
                posWS.x += spike * slice * _GlitchJitter;
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 viewDir = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float ndotv = abs(dot(normalize(IN.normalWS), viewDir));
                float fresnel = pow(saturate(1.0 - ndotv), _RimPower);

                float scan = sin(IN.positionWS.y * _ScanlineDensity - _Time.y * 16.0) * 0.5 + 0.5;
                scan = lerp(0.55, 1.0, scan);

                half3 col = _Color.rgb * (half)(0.35 + fresnel * 1.95) * (half)scan;
                half alpha = saturate(_Alpha * (half)(0.22 + fresnel * 0.95) * (half)scan);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
