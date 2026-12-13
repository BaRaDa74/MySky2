Shader "Hidden/ColorMaskNode"
{
	Properties
	{
		_A ("_In", 2DArray) = "white" {}
		_B ("_MaskColor", 2DArray) = "white" {}
		_C ("_Range", 2DArray) = "white" {}
		_D ("_Fuzziness", 2DArray) = "white" {}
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
			ASE_PORT( _D );

			float4 frag( v2f_img i ) : SV_Target
			{
				float3 input = ASE_SAMPLE_PORT( _A, i.uv ).rgb;
				float3 maskColor = ASE_SAMPLE_PORT( _B, i.uv ).rgb;
				float range = ASE_SAMPLE_PORT( _C, i.uv ).r;
				float fuzziness = ASE_SAMPLE_PORT( _D, i.uv ).r;
				return saturate( 1.0 - ( distance( maskColor, input ) - range ) / max( fuzziness, 1e-5 ) ).xxxx;
			}
			ENDCG
		}
	}
}
