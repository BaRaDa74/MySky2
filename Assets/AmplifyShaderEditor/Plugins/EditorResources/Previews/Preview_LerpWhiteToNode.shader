Shader "Hidden/LerpWhiteToNode"
{
	Properties
	{
		_A ("_B", 2DArray) = "white" {}
		_B ("_T", 2DArray) = "white" {}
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

			float4 frag( v2f_img i ) : SV_Target
			{
				float4 a = ASE_SAMPLE_PORT( _A, i.uv );
				float4 b = ASE_SAMPLE_PORT( _B, i.uv );
				return float4( lerp( 1, a.rgb, b.r ), 1 );
			}
			ENDCG
		}
	}
}
