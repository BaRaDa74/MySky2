Shader "Hidden/InverseLerpNode"
{
	Properties
	{
		_A ("_A", 2DArray) = "white" {}
		_B ("_B", 2DArray) = "white" {}
		_C ("_Alpha", 2DArray) = "white" {}
	}
	CGINCLUDE
		#include "UnityCG.cginc"
		#include "Preview.cginc"
		#pragma vertex vert_img
		#pragma fragment frag
		#pragma target 3.5

		ASE_PORT( _A );
		ASE_PORT( _B );
		ASE_PORT( _C );

		float4 InverseLerp( float2 uv )
		{
			float4 a = ASE_SAMPLE_PORT( _A, uv );
			float4 b = ASE_SAMPLE_PORT( _B, uv );
			float4 alpha = ASE_SAMPLE_PORT( _C, uv );
			return ( alpha - a ) / ( b - a );
		}
	ENDCG
	SubShader
	{
		Pass //Raw
		{
			CGPROGRAM
			float4 frag( v2f_img i ) : SV_Target
			{
				return InverseLerp( i.uv );
			}
			ENDCG
		}

		Pass //Saturated
		{
			CGPROGRAM
			float4 frag( v2f_img i ) : SV_Target
			{
				return saturate( InverseLerp( i.uv ) );
			}
			ENDCG
		}
	}
}
