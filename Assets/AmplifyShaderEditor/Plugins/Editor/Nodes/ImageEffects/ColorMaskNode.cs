// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Color Mask", "Image Effects", "Masks the input by its distance to Mask Color, with Range and Fuzziness.", tags: "color mask key chroma" )]
	public sealed class ColorMaskNode : ParentNode
	{
		private const string FunctionHeader = "ColorMask( {0}, {1}, {2}, {3} )";
		private string m_functionBody;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );

			IOUtils.AddFunctionHeader( ref m_functionBody, "float ColorMask( float3 In, float3 maskColor, float range, float fuzziness )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "return saturate( 1.0 - ( distance( maskColor, In ) - range ) / max( fuzziness, 1e-5 ) );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );

			AddInputPort( WirePortDataType.FLOAT3, false, "In" );
			AddInputPort( WirePortDataType.FLOAT3, false, "Mask Color" );
			AddInputPort( WirePortDataType.FLOAT, false, "Range" );
			AddInputPort( WirePortDataType.FLOAT, false, "Fuzziness" );
			AddOutputPort( WirePortDataType.FLOAT, Constants.EmptyPortValue );
			m_useInternalPortData = true;
			m_previewShaderGUID = "aa3df85ce5b946f18f0c9ddc4d01aed8";
		}

		// @diogo: old ids are the "Color Mask.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 1:
					return 0;
				case 3:
					return 1;
				case 4:
					return 2;
				case 5:
					return 3;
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

			string input = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string maskColor = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
			string range = m_inputPorts[ 2 ].GeneratePortInstructions( ref dataCollector );
			string fuzziness = m_inputPorts[ 3 ].GeneratePortInstructions( ref dataCollector );

			string result = dataCollector.AddFunctions( FunctionHeader, m_functionBody, input, maskColor, range, fuzziness );
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}
	}
}
