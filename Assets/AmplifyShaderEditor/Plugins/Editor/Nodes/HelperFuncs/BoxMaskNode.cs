// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Box Mask", "Miscellaneous", "Distance from a position to an axis-aligned box, divided by Falloff.", tags: "box mask bounds" )]
	public sealed class BoxMaskNode : ParentNode
	{
		private const string FunctionHeader = "BoxMask( {0}, {1}, {2}, {3} )";
		private string m_functionBody;
		private int m_cachedPositionConnectedId = -1;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );

			IOUtils.AddFunctionHeader( ref m_functionBody, "float BoxMask( float3 positionWS, float3 center, float3 size, float falloff )" );
			// @diogo: a negative falloff inverts the mask on purpose, so only the magnitude is kept away from zero
			IOUtils.AddFunctionLine( ref m_functionBody, "float safeFalloff = ( falloff < 0.0 ) ? min( falloff, -1e-5 ) : max( falloff, 1e-5 );" );
			IOUtils.AddFunctionLine( ref m_functionBody, "return length( max( abs( positionWS - center ) - size * 0.5, 0.0 ) ) / safeFalloff;" );
			IOUtils.CloseFunctionBody( ref m_functionBody );

			AddInputPort( WirePortDataType.FLOAT3, false, "World Position" );
			AddInputPort( WirePortDataType.FLOAT3, false, "Center" );
			m_inputPorts[ 1 ].AutoDrawInternalData = true;
			AddInputPort( WirePortDataType.FLOAT3, false, "Size" );
			m_inputPorts[ 2 ].AutoDrawInternalData = true;
			AddInputPort( WirePortDataType.FLOAT, false, "Falloff" );
			m_inputPorts[ 3 ].AutoDrawInternalData = true;
			AddOutputPort( WirePortDataType.FLOAT, Constants.EmptyPortValue );
			m_previewShaderGUID = "d64337a2443947939f7f28679c990646";
			m_drawPreviewAsSphere = true;
		}

		public override void SetPreviewInputs()
		{
			base.SetPreviewInputs();

			if ( m_cachedPositionConnectedId == -1 )
			{
				m_cachedPositionConnectedId = Shader.PropertyToID( "_PositionConnected" );
			}

			PreviewMaterial.SetFloat( m_cachedPositionConnectedId, m_inputPorts[ 0 ].IsConnected ? 1 : 0 );
		}

		// @diogo: drawn per port like Voronoi so the World Position value, which an unconnected port never uses, stays hidden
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

		// @diogo: old ids are the "BoxMask.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 1:
					return 0;
				case 4:
					return 1;
				case 10:
					return 2;
				case 17:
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

			string positionWS;
			if ( m_inputPorts[ 0 ].IsConnected )
			{
				positionWS = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			}
			else
			{
				positionWS = GeneratorUtils.GenerateWorldPosition( ref dataCollector, UniqueId );
			}
			string center = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
			string size = m_inputPorts[ 2 ].GeneratePortInstructions( ref dataCollector );
			string falloff = m_inputPorts[ 3 ].GeneratePortInstructions( ref dataCollector );

			string result = dataCollector.AddFunctions( FunctionHeader, m_functionBody, positionWS, center, size, falloff );
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}
	}
}
