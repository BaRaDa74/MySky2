Shader "Hidden/ComputeMipLevelNode"
{
	Properties
	{
		_A ("_UV", 2DArray) = "white" {}
		_B ("_Size", 2DArray) = "white" {}
		_C ("_Bias", 2DArray) = "white" {}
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
			ASE_PORT( _C );

			float ComputeMipLevel( float2 uv, float2 size, float bias )
			{
				float2 texelUV = uv * size;
				float2 dx = ddx( texelUV );
				float2 dy = ddy( texelUV );
				float delta = max( dot( dx, dx ), dot( dy, dy ) );
				return max( 0.5 * log2( delta ) - bias, 0.0 );
			}

			// @diogo: the UV port is ignored, a sampled port has no useful screen derivatives
			float4 frag( v2f_img i ) : SV_Target
			{
				float2 size = ASE_SAMPLE_PORT( _B, i.uv ).rg;
				float bias = ASE_SAMPLE_PORT( _C, i.uv ).r;
				return ComputeMipLevel( i.uv, size, bias ).xxxx;
			}
			ENDCG
		}
	}
}
