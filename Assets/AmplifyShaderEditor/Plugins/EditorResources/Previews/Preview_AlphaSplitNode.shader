Shader "Hidden/AlphaSplitNode"
{
	Properties
	{
		_A ("_RGBA", 2DArray) = "white" {}
	}
	CGINCLUDE
		#include "UnityCG.cginc"
		#include "Preview.cginc"
		#pragma vertex vert_img
		#pragma fragment frag
		#pragma target 3.5

		ASE_PORT( _A );
	ENDCG
	SubShader
	{
		Pass //RGB
		{
			CGPROGRAM
			float4 frag( v2f_img i ) : SV_Target
			{
				return float4( ASE_SAMPLE_PORT( _A, i.uv ).rgb, 0 );
			}
			ENDCG
		}

		Pass //Alpha
		{
			CGPROGRAM
			float4 frag( v2f_img i ) : SV_Target
			{
				return ASE_SAMPLE_PORT( _A, i.uv ).wwww;
			}
			ENDCG
		}
	}
}
