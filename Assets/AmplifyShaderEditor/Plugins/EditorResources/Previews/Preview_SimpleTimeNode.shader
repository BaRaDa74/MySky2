Shader "Hidden/SimpleTimeNode"
{
	Properties
	{
		_A ("_A", 2DArray) = "white" {}
	}
	SubShader
	{
		Pass
		{
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.5
			#include "UnityCG.cginc"
			#include "Preview.cginc"

			ASE_PORT( _A );

			float4 frag( v2f_img i ) : SV_Target
			{
				float4 a = ASE_SAMPLE_PORT( _A, i.uv );
				return preview_EditorTime * a.x;
			}
			ENDCG
		}

		Pass
		{
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.5
			#include "UnityCG.cginc"
			#include "Preview.cginc"

			ASE_PORT( _A );
			float4 _ScaleExtraTime;

			float4 frag( v2f_img i ) : SV_Target
			{
				float scale = _ScaleExtraTime.x > 0.5 ? ASE_SAMPLE_PORT( _A, i.uv ).x : 1;
				return sin( preview_EditorTime * scale );
			}
			ENDCG
		}

		Pass
		{
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.5
			#include "UnityCG.cginc"
			#include "Preview.cginc"

			ASE_PORT( _A );
			float4 _ScaleExtraTime;

			float4 frag( v2f_img i ) : SV_Target
			{
				float scale = _ScaleExtraTime.y > 0.5 ? ASE_SAMPLE_PORT( _A, i.uv ).x : 1;
				return cos( preview_EditorTime * scale );
			}
			ENDCG
		}

		Pass
		{
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.5
			#include "UnityCG.cginc"
			#include "Preview.cginc"

			ASE_PORT( _A );
			float4 _ScaleExtraTime;

			float4 frag( v2f_img i ) : SV_Target
			{
				float scale = _ScaleExtraTime.z > 0.5 ? ASE_SAMPLE_PORT( _A, i.uv ).x : 1;
				return preview_EditorDeltaTime * scale;
			}
			ENDCG
		}

		Pass
		{
			CGPROGRAM
			#pragma vertex vert_img
			#pragma fragment frag
			#pragma target 3.5
			#include "UnityCG.cginc"
			#include "Preview.cginc"

			ASE_PORT( _A );
			float4 _ScaleExtraTime;

			float4 frag( v2f_img i ) : SV_Target
			{
				float scale = _ScaleExtraTime.w > 0.5 ? ASE_SAMPLE_PORT( _A, i.uv ).x : 1;
				return preview_EditorSmoothDeltaTime * scale;
			}
			ENDCG
		}
	}
}
