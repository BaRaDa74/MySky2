// Simplified solid material for the planets and their moons (spec §6.3, §9). Two flat colours
// only: a lit side and an unlit side, split by which way the surface faces the main star. No
// texture, no shadow, no fog, no specular — the retro vector language stays flat colour plus
// silhouette, and the star is the only light in the system.
//
// Written against URP 17. The star position reaches the shader as the global _StarPosition, set
// each frame by SystemBodyView from the star's render position.
Shader "MySky2/BodySolid"
{
    Properties
    {
        [MainColor] _LitColor ("Lit Color", Color) = (0.7, 0.7, 0.7, 1)
        _UnlitColor ("Unlit Color", Color) = (0.15, 0.15, 0.18, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
        }

        Cull Back
        ZWrite On
        Blend Off

        Pass
        {
            Name "BodySolid"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            CBUFFER_START(UnityPerMaterial)
            float4 _LitColor;
            float4 _UnlitColor;
            CBUFFER_END

            // Global: the main star's render position, set each frame by SystemBodyView.
            float3 _StarPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS.xyz);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 lightDir = normalize(_StarPosition - input.positionWS);
                float lit = step(0.0, dot(normalize(input.normalWS), lightDir));
                float3 colour = lerp(_UnlitColor.rgb, _LitColor.rgb, lit);
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
