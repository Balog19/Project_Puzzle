// Flat isometric vector-illustration look for world geometry (terrain tiles, trees, props), URP 17.
//
// - Colour = _BaseMap x _BaseColor (the same source URP Lit uses, so the terrain's per-cell texture and the
//   trees' palette texture keep working unchanged).
// - Three hard tones by face direction: faces pointing up get the Top tone (lighter), side faces pointing
//   toward _LitSideDirection get the Lit Side tone, the other side faces get the Shaded Side tone (darker).
//   No smooth lighting, no gradients.
// - Hard real-time shadows from the main directional light, blended toward _ShadowColor (not black).
// - No specular, ambient/GI or fog: the output is exactly the palette.
// - Passes: UniversalForward, ShadowCaster, DepthOnly, DepthNormals (for a screen-space outline effect).
// - All material properties live in one UnityPerMaterial CBUFFER shared by every pass (SRP Batcher compatible).
Shader "Puzzle/FlatIsometric"
{
    Properties
    {
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)

        [Header(Tones)]
        _TopLighten ("Top Tone: Lighten (toward white)", Range(0, 1)) = 0.12
        _LitSideDarken ("Lit Side Tone: Darken", Range(0, 1)) = 0.15
        _ShadedSideDarken ("Shaded Side Tone: Darken", Range(0, 1)) = 0.4
        _TopThreshold ("Top Threshold (normal Y above this = Top)", Range(0, 1)) = 0.5
        _LitSideDirection ("Lit Side Direction (world XZ)", Vector) = (-1, 0, 1, 0)
        [Toggle] _FlatShading ("Flat Faces (ignore smooth normals)", Float) = 1

        [Header(Shadows)]
        _ShadowColor ("Shadow Tint", Color) = (0.35, 0.18, 0.25, 1)
        _ShadowStrength ("Shadow Strength", Range(0, 1)) = 0.6
        _ShadowMultiply ("Shadow Mode (0 = blend to tint, 1 = multiply by tint)", Range(0, 1)) = 1
        [Toggle] _ShadeAwayFromLight ("Faces Away From Light Count As Shadowed", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        // Every pass sees the same per-material data (required for the SRP Batcher).
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _TopLighten;
            half _LitSideDarken;
            half _ShadedSideDarken;
            half _TopThreshold;
            float4 _LitSideDirection;
            half _FlatShading;
            half4 _ShadowColor;
            half _ShadowStrength;
            half _ShadowMultiply;
            half _ShadeAwayFromLight;
        CBUFFER_END

        // The normal used for shading and outlines: the mesh normal, or (Flat Faces) the true face normal
        // from screen-space derivatives, turned to face the camera.
        float3 FaceNormalWS(float3 positionWS, float3 meshNormalWS)
        {
            float3 n = normalize(meshNormalWS);
            if (_FlatShading > 0.5)
            {
                float3 flat = normalize(cross(ddy(positionWS), ddx(positionWS)));
                n = dot(flat, GetWorldSpaceNormalizeViewDir(positionWS)) < 0.0 ? -flat : flat;
            }
            return n;
        }
        ENDHLSL

        // ---------- Colour ----------
        Pass
        {
            Name "ForwardFlat"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            // Main light shadows only, sampled hard (no _SHADOWS_SOFT variants on purpose).
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                half3 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb * _BaseColor.rgb;
                float3 n = FaceNormalWS(input.positionWS, input.normalWS);

                // Three hard tones by face direction.
                half3 topTone = lerp(baseColor, half3(1, 1, 1), _TopLighten);
                half3 litSideTone = baseColor * (1.0 - _LitSideDarken);
                half3 shadedSideTone = baseColor * (1.0 - _ShadedSideDarken);

                float2 sideDir = normalize(_LitSideDirection.xz + 1e-5);
                bool isTop = n.y > _TopThreshold;
                bool isLitSide = dot(n.xz, sideDir) > 0.0;
                half3 tone = isTop ? topTone : (isLitSide ? litSideTone : shadedSideTone);

                // Hard shadow from the main light: in or out, no soft edge.
                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                half inShadow = step(mainLight.shadowAttenuation, 0.5);
                if (_ShadeAwayFromLight > 0.5 && dot(n, mainLight.direction) <= 0.0) inShadow = 1.0;

                half3 tinted = lerp(_ShadowColor.rgb, tone * _ShadowColor.rgb, _ShadowMultiply);
                half3 color = lerp(tone, tinted, inShadow * _ShadowStrength);

                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // ---------- Shadow casting ----------
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            // Set by URP while rendering each shadow map.
            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);

                #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif

                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif

                output.positionCS = positionCS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // ---------- Depth texture ----------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return output;
            }

            half frag(Varyings input) : SV_Target
            {
                return input.positionCS.z;
            }
            ENDHLSL
        }

        // ---------- Depth + normals texture (for the screen-space outline) ----------
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _WRITE_RENDERING_LAYERS
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            void frag(Varyings input, out half4 outNormalWS : SV_Target0
            #if defined(_WRITE_RENDERING_LAYERS)
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);

                // Same normal as the colour pass, so outlines follow the flat faces you see.
                float3 normalWS = FaceNormalWS(input.positionWS, input.normalWS);

                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remapped = saturate(octNormalWS * 0.5 + 0.5);
                    outNormalWS = half4(PackFloat2To888(remapped), 0.0);
                #else
                    outNormalWS = half4(normalWS, 0.0);
                #endif

                #if defined(_WRITE_RENDERING_LAYERS)
                    outRenderingLayers = EncodeMeshRenderingLayer(); // URP 17.3 signature
                #endif
            }
            ENDHLSL
        }
    }

    FallBack Off
}
