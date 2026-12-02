// MySky2 - the quad that carries the starfield RenderTexture (spec §7.7).
//
// Background queue + ZWrite Off + ZTest Always: the sky draws first, later opaques cover it, and it can
// never occlude anything. Cull Off because the built-in Quad's normal is -Z, so a child placed at +Z of
// the camera shows its back face and would otherwise be invisible.
Shader "MySky2/StarFieldQuad"
{
    Properties
    {
        _MainTex ("Starfield", 2D) = "black" {}
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Background"
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "StarField"

            Cull Off
            ZWrite Off
            ZTest Always

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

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

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // The RenderTexture's own Point filter mode governs the upscale; hinge on one texel.
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
