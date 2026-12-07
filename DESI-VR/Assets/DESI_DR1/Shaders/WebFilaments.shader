// Cosmic-web filaments: glowing threads along the filament spines.
// Ribbon strips (DESICosmicWeb.BuildFilamentMesh): two vertices per spine
// point, pushed apart sideways to face the camera around the local
// direction. position = spine point, uv0.x = side (-1/1),
// uv1 = (tangent.xyz, radius), uv2 = (density contrast, loose end).
Shader "DESI/WebFilaments"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.66, 0.26, 1)
        _CoreColor ("Core Color", Color) = (1, 0.92, 0.75, 1)
        _Intensity ("Intensity", Float) = 0.5
        _Width ("Width (x filament radius)", Float) = 0.35
        _MinAngle ("Minimum Width (radians)", Float) = 0.0012
        _MaxAngle ("Maximum Width (radians)", Float) = 0.012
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
            Name "DESIWebFilaments"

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
                half4 _CoreColor;
                float _Intensity;
                float _Width;
                float _MinAngle;
                float _MaxAngle;
                float _NearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 side : TEXCOORD0;
                float4 tangent : TEXCOORD1;   // tangent.xyz, radius
                float2 data : TEXCOORD2;      // density contrast, loose end
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float across : TEXCOORD0;
                float brightness : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 p = TransformObjectToWorld(input.positionOS.xyz);
                float3 axis = TransformObjectToWorldDir(input.tangent.xyz);
                float scale = length(UNITY_MATRIX_M._m00_m10_m20);

                float3 toCamera = GetCameraPositionWS() - p;
                float distance = max(length(toCamera), 1e-5);
                float3 side = cross(axis, toCamera / distance);
                side = dot(side, side) > 1e-8 ? normalize(side) : UNITY_MATRIX_I_V._m00_m10_m20;

                // Physical width, kept between a couple of pixels (thinner
                // threads dim instead of shimmering) and about half a degree
                // (so a thread right in front of you doesn't fill the view).
                float width = input.tangent.w * scale * _Width;
                float drawn = clamp(width, distance * _MinAngle, distance * _MaxAngle);
                float flux = saturate(width / max(drawn, 1e-6));

                float3 positionWS = p + side * input.side.x * drawn;

                output.positionCS = TransformWorldToHClip(positionWS);
                output.across = input.side.x;

                float density = saturate(log(1.0 + max(input.data.x, 0.0)) / log(11.0));
                float nearFade = saturate(distance / max(_NearFade, 1e-4) - 0.5);
                // Loose ends fade out along their last segment instead of
                // stopping square.
                float endFade = 1.0 - input.data.y;
                output.brightness = _Intensity * min(flux, 1.0) * nearFade * endFade * (0.35 + 0.65 * density);

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float x2 = input.across * input.across;
                float glow = exp(-x2 * 3.0) * (1.0 - x2);
                float core = exp(-x2 * 25.0);

                half3 color = _Color.rgb * glow + _CoreColor.rgb * core * 0.6;
                return half4(color * input.brightness, 0);
            }

            ENDHLSL
        }
    }
}
