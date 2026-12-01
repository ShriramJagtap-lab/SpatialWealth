Shader "SpatialWealth/SpatialGridFloor"
{
    Properties
    {
        _FloorColor ("Floor Base", Color) = (0.04, 0.07, 0.13, 1)
        _GridColor ("Grid Line", Color) = (0.13, 0.83, 0.93, 0.35)
        _RingRadius ("Max Radius", Float) = 6.5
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
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _FloorColor;
                half4 _GridColor;
                float _RingRadius;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(OUT.positionWS);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float2 xz = IN.positionWS.xz;
                float dist = length(xz);
                float edgeFade = 1.0 - smoothstep(_RingRadius * 0.45, _RingRadius, dist);

                // Concentric rings every 0.75m
                float ringPhase = abs(frac(dist / 0.75) - 0.5);
                float ringLine = 1.0 - smoothstep(0.015, 0.045, ringPhase);

                // Cartesian grid lines every 0.75m
                float2 gridUv = abs(frac(xz / 0.75) - 0.5);
                float gridLine = 1.0 - smoothstep(0.012, 0.032, min(gridUv.x, gridUv.y));

                float lineIntensity = max(ringLine * 0.9, gridLine * 0.45);
                half3 col = lerp(_FloorColor.rgb, _GridColor.rgb, lineIntensity * _GridColor.a);
                half alpha = saturate((0.82 * edgeFade) + lineIntensity * edgeFade * 0.35);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
