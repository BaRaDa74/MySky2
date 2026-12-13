Shader "Hidden/DiffuseAndSpecularToMetallicNode"
{
	Properties
	{
		_A ("_A", 2DArray) = "white" {}
		_B ("_B", 2DArray) = "white" {}
	}
	SubShader
	{
		Pass
		{
			CGPROGRAM
			#include "UnityCG.cginc"
			#include "Preview.cginc"
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.5

			ASE_PORT( _A );
			ASE_PORT( _B );

			float3 ComputeBaseColorAndMetallic( float3 diffuseColor, float3 specularColor, out float metallic )
			{
			#if defined( UNITY_COLORSPACE_GAMMA )
				const float dielectricF0 = 0.220916301;
			#else
				const float dielectricF0 = 0.04;
			#endif
				const float3 lumaWeights = float3( 0.299, 0.587, 0.114 );
				float oneMinusSpecStrength = 1.0 - max( specularColor.r, max( specularColor.g, specularColor.b ) );
				float d = sqrt( dot( diffuseColor * diffuseColor, lumaWeights ) );
				float s = sqrt( dot( specularColor * specularColor, lumaWeights ) );
				float b = d * oneMinusSpecStrength / ( 1.0 - dielectricF0 ) + s - 2.0 * dielectricF0;
				float c = dielectricF0 - s;
				metallic = ( s < dielectricF0 + 1e-3 ) ? 0.0 : saturate( ( -b + sqrt( max( b * b - 4.0 * dielectricF0 * c, 0.0 ) ) ) / ( 2.0 * dielectricF0 ) );
				float3 fromDiffuse = diffuseColor * oneMinusSpecStrength / ( ( 1.0 - dielectricF0 ) * max( 1.0 - metallic, 1e-4 ) );
				float3 fromSpecular = ( specularColor - dielectricF0 * ( 1.0 - metallic ) ) / max( metallic, 1e-4 );
				return saturate( lerp( fromDiffuse, fromSpecular, metallic * metallic ) );
			}

			float4 frag( v2f_img i ) : SV_Target
			{
				float3 diffuseColor = ASE_SAMPLE_PORT( _A, i.uv ).rgb;
				float3 specularColor = ASE_SAMPLE_PORT( _B, i.uv ).rgb;
				float metallic = 0;
				float3 baseColor = ComputeBaseColorAndMetallic( diffuseColor, specularColor, metallic );
				return float4( baseColor, 1 );
			}
			ENDCG
		}
	}
}
