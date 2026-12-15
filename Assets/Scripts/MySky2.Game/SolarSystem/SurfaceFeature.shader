// Flat two-colour material for the surface features (spec: landing-spec.md §5). The same hard
// split as BodySolid: the side that faces the star is lit, the other side is flat dark, and there
// is no texture, no shadow and no gradient. The star is the only light.
//
// Drawn only by the surface camera, which clears depth first, so the tiles never test against the
// planet's geometry: the two layers are linked by coordinates alone.
//
// Written against URP 17. _StarPosition reaches the shader as the global set each frame by
// SystemBodyView.
Shader "MySky2/SurfaceFeature"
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
        ZTest LEqual
        Blend Off

        Pass
        {
            Name "SurfaceFeature"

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
