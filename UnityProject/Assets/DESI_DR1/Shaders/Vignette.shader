Shader "DESI/ComfortVignette"
{
    // Darkens peripheral vision during artificial locomotion.
    // Drawn on a small sphere parented to the head camera.
    Properties
    {
        _Intensity ("Intensity", Range(0, 1)) = 0
        _OpenAngle ("Open Angle (deg)", Float) = 80
        _ClosedAngle ("Closed Angle (deg)", Float) = 30
        _Feather ("Feather (deg)", Float) = 15
        _Color ("Color", Color) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Overlay"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Name "Vignette"

            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _OpenAngle;
                float _ClosedAngle;
                float _Feather;
                half4 _Color;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 toFragment = normalize(input.positionWS - GetCameraPositionWS());
                float3 forward = -UNITY_MATRIX_V[2].xyz;

                float angle = degrees(acos(clamp(dot(toFragment, forward), -1.0, 1.0)));
                float aperture = lerp(_OpenAngle, _ClosedAngle, _Intensity);

                float alpha = smoothstep(aperture, aperture + _Feather, angle);

                return half4(_Color.rgb, alpha * _Color.a * step(0.001, _Intensity));
            }

            ENDHLSL
        }
    }
}
