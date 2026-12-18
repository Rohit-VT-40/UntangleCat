Shader "UntangleCat/TwistedYarn"
{
    Properties
    {
        _YarnColor ("Yarn Mid Color", Color) = (0.95, 0.35, 0.62, 1)
        _ShadowColor ("Twist Groove Color", Color) = (0.58, 0.12, 0.34, 1)
        _HighlightColor ("Highlight Color", Color) = (1.0, 0.86, 0.94, 1)
        _OutlineColor ("Outline Color", Color) = (0.42, 0.08, 0.24, 1)
        _TwistFreq ("Twists Per Unit", Float) = 3.2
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
                half4 _ShadowColor;
                half4 _HighlightColor;
                half4 _OutlineColor;
                float _TwistFreq;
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
                float u = input.uv.x * _TwistFreq;
                float v = input.uv.y;

                // Symmetrical distance from centerline (0 = center, 1 = outer edge)
                float distFromCenter = abs(v - 0.5) * 2.0;

                // Helical 2-ply twist phase across the rope
                float twistCoord = u * 3.14159265 + (v - 0.5) * 2.45;
                float plyWave = abs(sin(twistCoord));

                // Subtle scalloped rope silhouette with white over/under separation halo
                float scallopedLimit = 0.97 - 0.065 * (1.0 - abs(sin(u * 3.14159265)));
                float aa = max(fwidth(distFromCenter), 0.015);
                float outerAlpha = 1.0 - smoothstep(scallopedLimit - aa, scallopedLimit + aa, distFromCenter);

                if (outerAlpha <= 0.001)
                {
                    discard;
                }

                // Crisp colored outline inside subtle white halo
                float haloInner = scallopedLimit - 0.095;
                float innerLimit = haloInner - 0.135;
                float bodyMask = 1.0 - smoothstep(innerLimit - aa, innerLimit + aa, distFromCenter);
                float haloMask = smoothstep(haloInner - aa, haloInner + aa, distFromCenter);

                // Sculpted 3D pillow shading per twisted ply
                float plyBump = pow(saturate(plyWave), 0.62);
                float cyl = sqrt(saturate(1.0 - pow((v - 0.44) * 2.05, 2.0)));

                // Fine wool fiber micro-detail along the twist direction
                float fiber = sin(twistCoord * 5.0 + v * 12.0) * 0.035;

                // Upper-side specular highlight on raised twist crests
                float specBand = exp(-pow((v - 0.64) * 3.2, 2.0));
                float specular = pow(saturate(plyWave), 2.3) * specBand * 0.78;

                // 3-tone rich color ramp (deep colored groove -> vibrant body -> creamy highlight)
                float shade = saturate(plyBump * (0.56 + 0.44 * cyl) + fiber);

                half3 col = lerp(_ShadowColor.rgb, _YarnColor.rgb, smoothstep(0.06, 0.56, shade));
                col = lerp(col, _HighlightColor.rgb, saturate(smoothstep(0.60, 0.95, shade) * 0.58 + specular));

                // Hover aura lift
                col = lerp(col, _HighlightColor.rgb, _HoverGlow * 0.28);
                half3 outCol = lerp(_OutlineColor.rgb, half3(1.0, 0.76, 0.18), _HoverGlow * 0.65);

                half3 finalRgb = lerp(outCol, col, bodyMask);
                finalRgb = lerp(finalRgb, half3(0.99, 0.985, 0.97), haloMask * 0.92);
                return half4(finalRgb, outerAlpha * _Alpha);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/2D/Sprite-Unlit-Default"
}
