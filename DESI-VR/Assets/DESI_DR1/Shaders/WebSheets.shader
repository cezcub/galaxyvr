// Cosmic-web walls (sheets): the surfaces around voids, drawn like soap
// films. Faces turned toward you are nearly invisible and edge-on parts
// glow, so you see the outlines of the void bubbles without the walls
// hiding what is behind them.
Shader "DESI/WebSheets"
{
    Properties
    {
        _Color ("Color", Color) = (0.5, 0.45, 1, 1)
        _Intensity ("Intensity", Float) = 0.08
        _EdgePower ("Edge Sharpness", Float) = 3
        _FaceGlow ("Face-on Glow", Float) = 0.08
        _NearFade ("Fade Within (m)", Float) = 0.3
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Name "DESIWebSheets"

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One One

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Intensity;
                float _EdgePower;
                float _FaceGlow;
                float _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 toCamera = GetCameraPositionWS() - input.positionWS;
                float distance = length(toCamera);
                float facing = abs(dot(normalize(input.normalWS), toCamera / max(distance, 1e-5)));
                float edge = pow(saturate(1.0 - facing), _EdgePower);

                // Walls you are about to fly through fade out.
                float nearFade = saturate(distance / max(_NearFade, 1e-4) - 0.5);

                return half4(_Color.rgb * _Intensity * nearFade * (edge + _FaceGlow), 0);
            }

            ENDHLSL
        }
    }
}
