Shader "Hidden/BlackbodyNode"
{
	Properties
	{
		_A ("_Temperature", 2DArray) = "white" {}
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

			float3 Blackbody( float Temperature )
			{
				float3 color = float3( 255.0, 255.0, 255.0 );
				color.x = 56100000.0 * pow( abs( Temperature ), ( -3.0 / 2.0 ) ) + 148.0;
				color.y = 100.04 * log( Temperature ) - 623.6;
				if ( Temperature > 6500.0 ) color.y = 35200000.0 * pow( abs( Temperature ), ( -3.0 / 2.0 ) ) + 184.0;
				color.z = 194.18 * log( Temperature ) - 1448.6;
				color = clamp( color, 0.0, 255.0 ) / 255.0;
				if ( Temperature < 1000.0 ) color *= Temperature / 1000.0;
				return color;
			}

			float4 frag( v2f_img i ) : SV_Target
			{
				return float4( Blackbody( ASE_SAMPLE_PORT( _A, i.uv ).r ), 1 );
			}
			ENDCG
		}
	}
}
