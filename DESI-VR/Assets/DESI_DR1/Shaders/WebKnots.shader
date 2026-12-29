// Cosmic-web knots: glowing nodes. One camera-facing quad per knot
// (DESICosmicWeb.BuildKnotMesh): position = knot centre (dataset local),
// uv0 = corner (-1..1), uv1 = (radius, peak density contrast).
Shader "DESI/WebKnots"
{
    Properties
    {
        _CoreColor ("Core Color", Color) = (1, 0.95, 0.85, 1)
        _HaloColor ("Halo Color", Color) = (1, 0.55, 0.2, 1)
        _Intensity ("Intensity", Float) = 1
        _GlowScale ("Glow Size (x radius)", Float) = 2.5
        _MinAngle ("Minimum Size (radians)", Float) = 0.004
        _MaxAngle ("Maximum Size (radians)", Float) = 0.05
        _NearFade ("Fade Within (m)", Float) = 0.25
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
            Name "DESIWebKnots"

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
                half4 _CoreColor;
                half4 _HaloColor;
                float _Intensity;
                float _GlowScale;
                float _MinAngle;
                float _MaxAngle;
                float _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 corner : TEXCOORD0;
                float2 knot : TEXCOORD1;   // radius, peak delta
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 corner : TEXCOORD0;
                float brightness : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 centreWS = TransformObjectToWorld(input.positionOS.xyz);
                float scale = length(UNITY_MATRIX_M._m00_m10_m20);
                float distance = length(GetCameraPositionWS() - centreWS);

                // Glow size follows the knot's size, kept between a few pixels
                // (smaller knots dim instead of flickering) and a few degrees.
                float size = input.knot.x * scale * _GlowScale;
                float drawn = clamp(size, distance * _MinAngle, distance * _MaxAngle);
                float flux = saturate(size / max(drawn, 1e-6));
                float nearFade = saturate(distance / max(_NearFade, 1e-4) - 0.5);

                float3 right = UNITY_MATRIX_I_V._m00_m10_m20;
                float3 up = UNITY_MATRIX_I_V._m01_m11_m21;
                float3 positionWS = centreWS + (right * input.corner.x + up * input.corner.y) * drawn;

                output.positionCS = TransformWorldToHClip(positionWS);
                output.corner = input.corner;

                // Denser knots glow brighter (log scale, saturating near delta = 30).
                float density = saturate(log(1.0 + max(input.knot.y, 0.0)) / log(31.0));
                output.brightness = _Intensity * min(flux, 1.0) * nearFade * (0.45 + 0.55 * density);

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float d2 = dot(input.corner, input.corner);
                if (d2 >= 1.0)
                    discard;

                float core = exp(-d2 * 30.0);
                float halo = exp(-d2 * 5.0) * (1.0 - d2);

                half3 color = _CoreColor.rgb * core + _HaloColor.rgb * halo * 0.45;
                return half4(color * input.brightness, 0);
            }

            ENDHLSL
        }
    }
}
