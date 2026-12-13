Shader "Hidden/AlphaMergeNode"
{
	Properties
	{
		_A ("_RGB", 2DArray) = "white" {}
		_B ("_Alpha", 2DArray) = "white" {}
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
				return float4( ASE_SAMPLE_PORT( _A, i.uv ).rgb, ASE_SAMPLE_PORT( _B, i.uv ).r );
			}
			ENDCG
		}
	}
}
