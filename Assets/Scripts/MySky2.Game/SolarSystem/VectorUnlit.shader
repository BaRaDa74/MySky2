// One unlit, vertex-coloured shader for every system body (spec §9): the star now and, later, the
// planets' wireframes. It deliberately has no light, no shadows, no fog and no texture: the retro
// vector language in artStyle.txt §3 is flat colour plus silhouette.
//
// Written against URP 17: the project is Universal Render Pipeline only, so the built-in pipeline's
// Unlit/Color would be forwarded through a compatibility pass rather than used directly.
Shader "MySky2/VectorUnlit"
{
    Properties
    {
        // The body's colour. Unity's built-in sphere has no per-face vertex colours, so the star's
        // spectral colour lives here; a mesh that does carry them (the wire globes later) multiplies
        // with this and leaves it white.
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        // Transparent queue with depth write, so the star still occludes what is behind it while a
        // later wire material can be given a sub-1 alpha without a second shader.
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        Cull Back

        Pass
        {
            Name "VectorUnlit"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // SRP Batcher compatibility: every per-material property lives in this one buffer.
            CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 colour : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 colour : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.colour = input.colour * _BaseColor;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return input.colour;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
