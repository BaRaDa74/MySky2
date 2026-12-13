// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Lerp White To", "Image Effects", "Interpolates from white to B by T.", tags: "lerp white fade" )]
	public sealed class LerpWhiteToNode : ParentNode
	{
		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT3, false, "B" );
			AddInputPort( WirePortDataType.FLOAT, false, "T" );
			AddOutputPort( WirePortDataType.FLOAT3, Constants.EmptyPortValue );
			m_useInternalPortData = true;
			m_previewShaderGUID = "2e81a92c2ad94595aa57b5306008c6a5";
		}

		// @diogo: old ids are the "Lerp White To.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 1:
					return 0;
				case 2:
					return 1;
				default:
					return oldInputId;
			}
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory );
			}

			string b = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string t = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
			string float3TypeStr = UIUtils.PrecisionWirePortToCgType( CurrentPrecisionType, WirePortDataType.FLOAT3 );

			string result = string.Format( "lerp( {0}( 1.0 , 1.0 , 1.0 ) , {1} , {2} )", float3TypeStr, b, t );
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}
	}
}
