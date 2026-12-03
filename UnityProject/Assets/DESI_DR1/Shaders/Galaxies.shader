Shader "DESI/GalaxyPoints"
{
    Properties
    {
        _GalaxySize ("Galaxy Size", Float) = 0.025
        _Brightness ("Brightness", Float) = 1.5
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
            Name "GalaxyBillboards"

            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend One OneMinusSrcAlpha

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag

            #pragma target 4.5
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // xyz: position in dataset local space, w: redshift.
            StructuredBuffer<float4> _GalaxyPositions;

            // Set per frame by DESIGalaxyRenderer (RenderPrimitives does
            // not provide an object matrix).
            float4x4 _DatasetToWorld;

            float _GalaxySize;
            float _Brightness;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;

                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(
                uint vertexID : SV_VertexID,
                uint instanceID : SV_InstanceID
            )
            {
                Varyings output = (Varyings)0;

            #if defined(UNITY_STEREO_INSTANCING_ENABLED)
                // Single-pass instanced: Unity doubles the instance count
                // and alternates eyes, so two instances share one galaxy.
                unity_StereoEyeIndex = instanceID & 1;
                uint galaxyIndex = instanceID >> 1;
            #else
                // Multiview (Quest) and multi-pass: one instance per galaxy.
                uint galaxyIndex = instanceID;
            #endif

                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 centerWS = mul(
                    _DatasetToWorld,
                    float4(_GalaxyPositions[galaxyIndex].xyz, 1.0)
                ).xyz;

                static const float2 corners[6] =
                {
                    float2(-1, -1),
                    float2( 1, -1),
                    float2( 1,  1),

                    float2(-1, -1),
                    float2( 1,  1),
                    float2(-1,  1)
                };

                float2 corner = corners[vertexID];

                float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                float3 up = UNITY_MATRIX_I_V._m01_m11_m21;

                float3 positionWS =
                    centerWS +
                    (right * corner.x + up * corner.y) * _GalaxySize;

                output.positionCS = TransformWorldToHClip(positionWS);
                output.uv = corner;

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float radius = length(input.uv);

                float alpha = 1.0 - smoothstep(0.65, 1.0, radius);

                if (alpha < 0.01)
                    discard;

                float3 color = float3(0.45, 0.75, 1.0) * _Brightness;

                return half4(color * alpha, alpha);
            }

            ENDHLSL
        }
    }
}
