Shader "Hidden/SaturationNode"
{
	Properties
	{
		_A ("_RGB", 2DArray) = "white" {}
		_B ("_Saturation", 2DArray) = "white" {}
	}
	CGINCLUDE
		#include "UnityCG.cginc"
		#include "Preview.cginc"
		#pragma vertex vert_img
		#pragma fragment frag
		#pragma target 3.5

		ASE_PORT( _A );
		ASE_PORT( _B );
	ENDCG
	SubShader
	{
		Pass //RGB
		{
			CGPROGRAM
			float4 frag( v2f_img i ) : SV_Target
			{
				float3 rgb = ASE_SAMPLE_PORT( _A, i.uv ).rgb;
				float saturation = ASE_SAMPLE_PORT( _B, i.uv ).r;
				return float4( lerp( dot( float3( 0.2126729, 0.7151522, 0.072175 ), rgb ).xxx, rgb, saturation ), 1 );
			}
			ENDCG
		}

		Pass //HSV
		{
			CGPROGRAM
			float4 frag( v2f_img i ) : SV_Target
			{
				float3 hsv = RGBToHSV( ASE_SAMPLE_PORT( _A, i.uv ).rgb );
				float saturation = ASE_SAMPLE_PORT( _B, i.uv ).r;
				return float4( HSVToRGB( float3( hsv.x, hsv.y * saturation, hsv.z ) ), 1 );
			}
			ENDCG
		}
	}
}
