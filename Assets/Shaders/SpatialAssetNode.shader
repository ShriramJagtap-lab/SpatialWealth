Shader "SpatialWealth/SpatialAssetNode"
{
    Properties
    {
        _BaseColor ("Base Color", Color) = (0.13, 0.83, 0.93, 1)
        _GainColor ("Gain Color", Color) = (0.06, 0.73, 0.51, 1)
        _LossColor ("Loss Color", Color) = (0.96, 0.25, 0.37, 1)
        _ProfitLoss ("Profit/Loss (-1..1)", Range(-1, 1)) = 0.4
        _Volatility ("Volatility (0..1)", Range(0, 1)) = 0.3
        _HoverAmount ("Hover Amount", Range(0, 1)) = 0.0
        _SelectedAmount ("Selected Amount", Range(0, 1)) = 0.0
        _RimPower ("Fresnel Power", Range(0.5, 6.0)) = 2.6
        _EmissionStrength ("Emission Strength", Range(0.2, 4.0)) = 1.4
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _GainColor;
                half4 _LossColor;
                half _ProfitLoss;
                half _Volatility;
                half _HoverAmount;
                half _SelectedAmount;
                half _RimPower;
                half _EmissionStrength;
            CBUFFER_END

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                // Subtle vertex breathing scaled by volatility
                float wave = sin(_Time.y * (1.8 + _Volatility * 5.0) + IN.positionOS.y * 6.0) * (0.008 + _Volatility * 0.018);
                float3 posOS = IN.positionOS.xyz + IN.normalOS * wave;

                OUT.positionWS = TransformObjectToWorld(posOS);
                OUT.positionHCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.positionOS = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 normalWS = normalize(IN.normalWS);
                float3 viewDirWS = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(dot(normalWS, viewDirWS));
                float fresnel = pow(1.0 - ndotv, _RimPower);

                // Blend base asset color with gain/loss signal
                half3 perfColor = (_ProfitLoss >= 0.0)
                    ? lerp(_BaseColor.rgb, _GainColor.rgb, saturate(_ProfitLoss * 0.85))
                    : lerp(_BaseColor.rgb, _LossColor.rgb, saturate(-_ProfitLoss * 0.95));

                // Procedural latitude energy bands driven by volatility
                float bandSpeed = 1.2 + _Volatility * 4.5;
                float bands = sin(IN.positionOS.y * (10.0 + _Volatility * 14.0) - _Time.y * bandSpeed);
                float bandMask = smoothstep(0.45, 0.95, bands) * (0.20 + _Volatility * 0.55);

                // Simple studio key + rim shading so 3D volume reads clearly in VR
                float3 keyDir = normalize(float3(0.45, 0.82, -0.35));
                float halfLambert = saturate(dot(normalWS, keyDir)) * 0.65 + 0.35;

                half3 coreLit = perfColor * halfLambert * 0.62;
                half3 rimGlow = perfColor * fresnel * (_EmissionStrength + _HoverAmount * 0.9 + _SelectedAmount * 1.25);
                half3 bandGlow = lerp(perfColor, half3(1, 1, 1), 0.35) * bandMask;
                half3 selectPulse = half3(0.95, 0.98, 1.0) * (_HoverAmount * 0.16 + _SelectedAmount * 0.25 * (0.65 + 0.35 * sin(_Time.y * 4.0)));

                half3 finalColor = coreLit + rimGlow + bandGlow + selectPulse;
                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }
    }
}
