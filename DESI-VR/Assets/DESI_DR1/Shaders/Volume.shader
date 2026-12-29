Shader "DESI/CosmicWebVolume"
{
    Properties
    {
        _TwebTex ("T-Web Classification", 3D) = "" {}
        _DensityTex ("Density Volume", 3D) = "" {}

        _VisualizationMode ("Visualization Mode", Integer) = 0
        _RaySteps ("Ray Steps", Integer) = 64

        _Opacity ("Opacity", Float) = 0.35
        _DensityMin ("Density Minimum", Float) = 0
        _DensityMax ("Density Maximum", Float) = 3
        _DensityLogMax ("Density Encoding Log Max", Float) = 1
        _DensityThreshold ("Density Threshold", Float) = 0.02
        _Brightness ("Brightness", Float) = 1.5

        _ShowVoids ("Show Voids", Float) = 0
        _ShowSheets ("Show Sheets", Float) = 1
        _ShowFilaments ("Show Filaments", Float) = 1
        _ShowKnots ("Show Knots", Float) = 1

        _VoidOpacity ("Void Opacity", Range(0,1)) = 0.002
        _SheetOpacity ("Sheet Opacity", Range(0,1)) = 0.025
        _FilamentOpacity ("Filament Opacity", Range(0,1)) = 0.055
        _KnotOpacity ("Knot Opacity", Range(0,1)) = 0.14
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
            Name "DESIVolumeRayMarch"

            Cull Front
            ZWrite Off
            ZTest LEqual

            Blend One OneMinusSrcAlpha

            HLSLPROGRAM

            #pragma vertex Vert
            #pragma fragment Frag

            #pragma target 3.5

            #pragma multi_compile_instancing
            #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE3D(_TwebTex);
            SAMPLER(sampler_TwebTex);

            TEXTURE3D(_DensityTex);
            SAMPLER(sampler_DensityTex);

            CBUFFER_START(UnityPerMaterial)

                int _VisualizationMode;
                int _RaySteps;

                float _Opacity;
                float _DensityMin;
                float _DensityMax;
                float _DensityLogMax;
                float _DensityThreshold;
                float _Brightness;

                float _ShowVoids;
                float _ShowSheets;
                float _ShowFilaments;
                float _ShowKnots;

                float _VoidOpacity;
                float _SheetOpacity;
                float _FilamentOpacity;
                float _KnotOpacity;

            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionOS : TEXCOORD0;

                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;

                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                output.positionOS = input.positionOS.xyz;

                output.positionCS =
                    TransformObjectToHClip(input.positionOS.xyz);

                return output;
            }

            bool IntersectBox(
                float3 origin,
                float3 direction,
                out float tNear,
                out float tFar
            )
            {
                float3 boxMin = float3(-0.5, -0.5, -0.5);
                float3 boxMax = float3(0.5, 0.5, 0.5);

                float3 invDir = 1.0 / direction;

                float3 t0 = (boxMin - origin) * invDir;
                float3 t1 = (boxMax - origin) * invDir;

                float3 tSmall = min(t0, t1);
                float3 tLarge = max(t0, t1);

                tNear = max(
                    max(tSmall.x, tSmall.y),
                    tSmall.z
                );

                tFar = min(
                    min(tLarge.x, tLarge.y),
                    tLarge.z
                );

                return tFar >= max(tNear, 0.0);
            }

            float3 GetTwebColor(float id)
            {
                if (id < 0.5)
                    return float3(0.015, 0.025, 0.10);

                if (id < 1.5)
                    return float3(0.08, 0.30, 0.95);

                if (id < 2.5)
                    return float3(0.05, 0.85, 1.0);

                return float3(1.0, 0.55, 0.12);
            }

            float GetTwebOpacity(float id)
            {
                if (id < 0.5)
                    return _VoidOpacity * _ShowVoids;

                if (id < 1.5)
                    return _SheetOpacity * _ShowSheets;

                if (id < 2.5)
                    return _FilamentOpacity * _ShowFilaments;

                return _KnotOpacity * _ShowKnots;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 rayOrigin =
                    TransformWorldToObject(GetCameraPositionWS());

                float3 rayDirection = normalize(
                    input.positionOS - rayOrigin
                );

                float tNear;
                float tFar;

                if (!IntersectBox(
                    rayOrigin,
                    rayDirection,
                    tNear,
                    tFar
                ))
                {
                    discard;
                }

                float tStart = max(tNear, 0.0);

                if (tFar <= tStart)
                    discard;

                int steps = clamp(_RaySteps, 16, 128);

                float stepSize =
                    (tFar - tStart) / (float)steps;

                float4 accumulated = float4(0, 0, 0, 0);

                [loop]
                for (int i = 0; i < steps; i++)
                {
                    float t =
                        tStart + (i + 0.5) * stepSize;

                    float3 positionOS =
                        rayOrigin + rayDirection * t;

                    float3 uv = positionOS + 0.5;

                    // Explicit LOD 0: no mipmaps, and derivatives are
                    // undefined inside this divergent loop.
                    float rawTweb = SAMPLE_TEXTURE3D_LOD(
                        _TwebTex,
                        sampler_TwebTex,
                        uv,
                        0
                    ).r;

                    float twebID = floor(
                        rawTweb * 255.0 + 0.5
                    );

                    // Class 4: outside the DESI survey. No data, so
                    // nothing is drawn there in any mode.
                    if (twebID > 3.5)
                        continue;

                    // density.bin stores ln(1 + rho) / _DensityLogMax.
                    float density = exp(SAMPLE_TEXTURE3D_LOD(
                        _DensityTex,
                        sampler_DensityTex,
                        uv,
                        0
                    ).r * _DensityLogMax) - 1.0;

                    float densityNormalized = saturate(
                        (density - _DensityMin) /
                        max(_DensityMax - _DensityMin, 0.0001)
                    );

                    float3 twebColor = GetTwebColor(twebID);
                    float twebAlpha = GetTwebOpacity(twebID);

                    float3 color;
                    float alpha;

                    if (_VisualizationMode == 0)
                    {
                        color = twebColor;
                        alpha = twebAlpha;
                    }
                    else if (_VisualizationMode == 1)
                    {
                        color = lerp(
                            float3(0.02, 0.03, 0.25),
                            float3(0.0, 0.85, 1.0),
                            densityNormalized
                        );

                        color = lerp(
                            color,
                            float3(1.0, 0.48, 0.08),
                            smoothstep(0.65, 1.0, densityNormalized)
                        );

                        alpha = smoothstep(
                            _DensityThreshold,
                            0.8,
                            densityNormalized
                        ) * 0.10;
                    }
                    else
                    {
                        float densityMultiplier = lerp(
                            0.25,
                            2.0,
                            densityNormalized
                        );

                        color = twebColor * densityMultiplier;
                        alpha = twebAlpha * densityMultiplier;
                    }

                    color *= _Brightness;
                    alpha *= _Opacity;

                    if (densityNormalized < _DensityThreshold)
                    {
                        if (_VisualizationMode != 0)
                            alpha = 0;
                    }

                    alpha = 1.0 - pow(
                        max(1.0 - saturate(alpha), 0.00001),
                        stepSize * 256.0
                    );

                    alpha = saturate(alpha);

                    float contribution =
                        (1.0 - accumulated.a) * alpha;

                    accumulated.rgb +=
                        contribution * color;

                    accumulated.a += contribution;

                    if (accumulated.a > 0.97)
                        break;
                }

                return half4(
                    accumulated.rgb,
                    accumulated.a
                );
            }

            ENDHLSL
        }
    }
}
