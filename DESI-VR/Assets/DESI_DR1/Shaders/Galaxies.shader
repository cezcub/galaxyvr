Shader "DESI/GalaxyPoints"
{
    Properties
    {
        _GalaxySize ("Galaxy Size", Float) = 0.025
        _Brightness ("Brightness", Float) = 1
        _ColorByRedshift ("Color By Redshift", Float) = 1
        _RedshiftMax ("Redshift Max", Float) = 1.7
        _RedshiftSplit ("Cosmic-Web Redshift Limit", Float) = 0.2
        _MinAngle ("Minimum Size (radians)", Float) = 0.0015
        _MaxAngle ("Maximum Size (radians)", Float) = 0.005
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
            float _ColorByRedshift;
            float _RedshiftMax;
            float _RedshiftSplit;
            float _MinAngle;
            float _MaxAngle;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 color : TEXCOORD1;
                half flux : TEXCOORD2;

                UNITY_VERTEX_OUTPUT_STEREO
            };

            // Redshift colour map. The cosmic-web volume (z <= _RedshiftSplit,
            // half the galaxies) gets the first half of the scale, linear in z:
            // violet-blue -> sky blue -> mint. Beyond it, log in z up to
            // _RedshiftMax: yellow -> orange -> red. Values stay below 1 so
            // the colours survive without HDR.
            half3 GalaxyColor(float redshift)
            {
                const half3 uniformColor = half3(0.75, 0.82, 0.95);

                float z = max(redshift, 0.0);
                float split = max(_RedshiftSplit, 1e-3);

                float t = z <= split
                    ? 0.5 * z / split
                    : 0.5 + 0.5 * saturate(log(z / split) / log(max(_RedshiftMax / split, 1.001)));

                static const half3 stops[6] =
                {
                    half3(0.42, 0.42, 1.00),   // z ~ 0       violet-blue
                    half3(0.25, 0.72, 1.00),   // z ~ 0.1     sky blue
                    half3(0.45, 1.00, 0.70),   // z = 0.2     mint (edge of the web volume)
                    half3(1.00, 0.92, 0.35),   //             yellow
                    half3(1.00, 0.55, 0.18),   //             orange
                    half3(1.00, 0.22, 0.30),   // z = max     red
                };
                static const float positions[6] = { 0.0, 0.25, 0.5, 0.68, 0.84, 1.0 };

                half3 mapped = stops[5];

                [unroll]
                for (int i = 0; i < 5; i++)
                {
                    if (t <= positions[i + 1])
                    {
                        mapped = lerp(stops[i], stops[i + 1], saturate((t - positions[i]) / (positions[i + 1] - positions[i])));
                        break;
                    }
                }

                return lerp(uniformColor, mapped, _ColorByRedshift);
            }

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

                float4 galaxy = _GalaxyPositions[galaxyIndex];

                float3 centerWS = mul(
                    _DatasetToWorld,
                    float4(galaxy.xyz, 1.0)
                ).xyz;

                output.color = GalaxyColor(galaxy.w);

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

                // Galaxies keep their size in the map, but on screen stay
                // between a pixel or two (smaller ones dim instead of
                // flickering) and about a third of a degree, so the ones
                // right next to you are points, not discs.
                float distance = length(GetCameraPositionWS() - centerWS);
                float drawn = clamp(_GalaxySize, distance * _MinAngle, distance * _MaxAngle);
                float shrink = _GalaxySize / max(drawn, 1e-6);
                output.flux = (half)saturate(shrink * shrink);

                float3 positionWS =
                    centerWS +
                    (right * corner.x + up * corner.y) * drawn;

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

                alpha *= input.flux;
                half3 color = input.color * _Brightness;

                return half4(color * alpha, alpha);
            }

            ENDHLSL
        }
    }
}
