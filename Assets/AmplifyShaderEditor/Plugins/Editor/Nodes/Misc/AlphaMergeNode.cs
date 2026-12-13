// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Alpha Merge", "Vector Operators", "Merges RGB and Alpha components into a RGBA vector.", tags: "rgba append combine" )]
	public sealed class AlphaMergeNode : ParentNode
	{
		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT3, false, "RGB" );
			AddInputPort( WirePortDataType.FLOAT, false, "Alpha" );
			AddOutputPort( WirePortDataType.FLOAT4, "RGBA" );
			m_useInternalPortData = true;
			m_previewShaderGUID = "f6f5f2b6c9694bf48889d1eb083d942b";
		}

		// @diogo: old ids are the "Alpha Merge.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 2:
					return 0;
				case 3:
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

			string rgb = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string alpha = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
			string float4TypeStr = UIUtils.PrecisionWirePortToCgType( CurrentPrecisionType, WirePortDataType.FLOAT4 );

			string result = string.Format( "{0}( {1} , {2} )", float4TypeStr, rgb, alpha );
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}
	}
}
