Shader "UntangleCat/StitchedYarn"
{
    Properties
    {
        _YarnColor ("Yarn Body Color", Color) = (0.95, 0.35, 0.62, 1)
        _OutlineColor ("Yarn Outline Color", Color) = (0.72, 0.16, 0.42, 1)
        _StitchColor ("Center Dash Color", Color) = (1.0, 0.85, 0.93, 1)
        _DashFreq ("Dashes Per Unit", Float) = 3.8
        _HoverGlow ("Hover Glow", Range(0, 1)) = 0
        _Alpha ("Alpha", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                half4 _YarnColor;
                half4 _OutlineColor;
                half4 _StitchColor;
                float _DashFreq;
                float _HoverGlow;
                float _Alpha;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float u = input.uv.x * _DashFreq;
                float v = input.uv.y;

                // Symmetrical distance from centerline (0 = center, 1 = outer edge)
                float distFromCenter = abs(v - 0.5) * 2.0;
                float aaV = max(fwidth(distFromCenter), 0.015);

                // Clean straight tube silhouette with subtle white over/under halo
                float outerLimit = 0.97;
                float outerAlpha = 1.0 - smoothstep(outerLimit - aaV, outerLimit + aaV, distFromCenter);
                if (outerAlpha <= 0.001)
                {
                    discard;
                }

                // Crisp darker colored outline inside subtle white halo
                float haloInner = 0.85;
                float innerLimit = 0.67;
                float bodyMask = 1.0 - smoothstep(innerLimit - aaV, innerLimit + aaV, distFromCenter);
                float haloMask = smoothstep(haloInner - aaV, haloInner + aaV, distFromCenter);

                // Subtle soft upper-edge highlight inside body
                float topLift = exp(-pow((v - 0.68) * 4.5, 2.0)) * 0.08;
                half3 bodyCol = saturate(_YarnColor.rgb + topLift);

                // Crisp centered dashed stitch (- - - - -)
                float dashCycle = frac(u);
                float aaU = max(fwidth(u), 0.02);
                float dashLengthMask = smoothstep(0.18 - aaU, 0.18 + aaU, dashCycle) *
                                       (1.0 - smoothstep(0.72 - aaU, 0.72 + aaU, dashCycle));
                float dashWidthMask = 1.0 - smoothstep(0.12 - aaV, 0.12 + aaV, distFromCenter);
                float stitchMask = dashLengthMask * dashWidthMask;

                bodyCol = lerp(bodyCol, _StitchColor.rgb, stitchMask * 0.92);

                // Hover lift
                bodyCol = lerp(bodyCol, half3(1.0, 0.95, 0.78), _HoverGlow * 0.25);
                half3 outCol = lerp(_OutlineColor.rgb, half3(1.0, 0.72, 0.14), _HoverGlow * 0.65);

                half3 finalRgb = lerp(outCol, bodyCol, bodyMask);
                finalRgb = lerp(finalRgb, half3(0.99, 0.985, 0.97), haloMask * 0.92);
                return half4(finalRgb, outerAlpha * _Alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/2D/Sprite-Unlit-Default"
}
