// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Compute Mip Level", "Math Operators", "Computes the mip map level a texture of Size would be sampled at for the given UV.", tags: "mip lod level texture derivative" )]
	public sealed class ComputeMipLevelNode : ParentNode
	{
		private const string FunctionHeader = "ComputeMipLevel( {0}, {1}, {2} )";
		private string m_functionBody;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );

			IOUtils.AddFunctionHeader( ref m_functionBody, "float ComputeMipLevel( float2 uv, float2 size, float bias )" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 texelUV = uv * size;" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 dx = ddx( texelUV );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float2 dy = ddy( texelUV );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "float delta = max( dot( dx, dx ), dot( dy, dy ) );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "return max( 0.5 * log2( delta ) - bias, 0.0 );" );
			IOUtils.CloseFunctionBody( ref m_functionBody );

			AddInputPort( WirePortDataType.FLOAT2, false, "UV" );
			AddInputPort( WirePortDataType.FLOAT2, false, "Size" );
			m_inputPorts[ 1 ].Vector2InternalData = new Vector2( 1024, 1024 );
			m_inputPorts[ 1 ].AutoDrawInternalData = true;
			AddInputPort( WirePortDataType.FLOAT, false, "Bias" );
			m_inputPorts[ 2 ].AutoDrawInternalData = true;
			AddOutputPort( WirePortDataType.FLOAT, Constants.EmptyPortValue );
			m_previewShaderGUID = "dfc0f6cde2c94c82a8f5b8c978924a9e";
		}

		// @diogo: drawn per port like Voronoi so the UV value, which an unconnected port never uses, stays hidden
		public override void DrawProperties()
		{
			base.DrawProperties();
			NodeUtils.DrawPropertyGroup( ref m_internalDataFoldout, Constants.InternalDataLabelStr, () =>
			{
				for ( int i = 0; i < m_inputPorts.Count; i++ )
				{
					if ( m_inputPorts[ i ].ValidInternalData && !m_inputPorts[ i ].IsConnected && m_inputPorts[ i ].Visible && m_inputPorts[ i ].AutoDrawInternalData )
					{
						m_inputPorts[ i ].ShowInternalData( this );
					}
				}
			} );
		}

		// @diogo: old ids are the "Compute Mip Level.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 16:
					return 0;
				case 18:
					return 1;
				case 20:
					return 2;
				default:
					return oldInputId;
			}
		}

		// @diogo: old id is the "Compute Mip Level.asset" SF's Function Output node id
		public override int OutputIdFromDeprecated( int oldOutputId )
		{
			switch ( oldOutputId )
			{
				case 17:
					return 0;
				default:
					return oldOutputId;
			}
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory );
			}

			string uv;
			if ( m_inputPorts[ 0 ].IsConnected )
			{
				uv = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			}
			else if ( dataCollector.IsTemplate )
			{
				uv = dataCollector.TemplateDataCollectorInstance.GenerateAutoUVs( 0 );
			}
			else
			{
				uv = GeneratorUtils.GenerateAutoUVs( ref dataCollector, UniqueId, 0 );
			}
			string size = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
			string bias = m_inputPorts[ 2 ].GeneratePortInstructions( ref dataCollector );

			string result = dataCollector.AddFunctions( FunctionHeader, m_functionBody, uv, size, bias );
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}
	}
}
