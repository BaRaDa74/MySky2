Shader "Hidden/BoxMaskNode"
{
	Properties
	{
		_A ("_WorldPosition", 2DArray) = "white" {}
		_B ("_Center", 2DArray) = "white" {}
		_C ("_Size", 2DArray) = "white" {}
		_D ("_Falloff", 2DArray) = "white" {}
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

			float _PositionConnected;

			float4 frag( v2f_img i ) : SV_Target
			{
				float3 positionWS = mul( unity_ObjectToWorld, float4( PreviewFragmentPositionOS( i.uv ), 1 ) ).xyz;
				if ( _PositionConnected == 1 )
				{
					positionWS = ASE_SAMPLE_PORT( _A, i.uv ).rgb;
				}
				float3 center = ASE_SAMPLE_PORT( _B, i.uv ).rgb;
				float3 size = ASE_SAMPLE_PORT( _C, i.uv ).rgb;
				float falloff = ASE_SAMPLE_PORT( _D, i.uv ).r;
				float safeFalloff = ( falloff < 0.0 ) ? min( falloff, -1e-5 ) : max( falloff, 1e-5 );
				return ( length( max( abs( positionWS - center ) - size * 0.5, 0.0 ) ) / safeFalloff ).xxxx;
			}
			ENDCG
		}
	}
}
