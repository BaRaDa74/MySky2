// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Square", "Math Operators", "Returns the square of the input (A * A).", tags: "sqr pow2" )]
	public sealed class SquareNode : ParentNode
	{
		private InputPort m_mainInputPort;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			m_mainInputPort = AddInputPort( WirePortDataType.FLOAT, false, Constants.EmptyPortValue );
			AddOutputPort( WirePortDataType.FLOAT, Constants.EmptyPortValue );

			m_useInternalPortData = true;
			m_previewShaderGUID = "5fb3507be6db4164a8dbb52901596a7c";
		}

		// @diogo: old id is the "Square.asset" SF's Function Input node id
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 2:
					return 0;
				default:
					return oldInputId;
			}
		}

		public override void OnInputPortConnected( int portId, int otherNodeId, int otherPortId, bool activateNode = true )
		{
			base.OnInputPortConnected( portId, otherNodeId, otherPortId, activateNode );
			m_mainInputPort.MatchPortToConnection();
			m_outputPorts[ 0 ].ChangeType( m_mainInputPort.DataType, false );
		}

		public override void OnConnectedOutputNodeChanges( int outputPortId, int otherNodeId, int otherPortId, string name, WirePortDataType type )
		{
			base.OnConnectedOutputNodeChanges( outputPortId, otherNodeId, otherPortId, name, type );
			m_mainInputPort.MatchPortToConnection();
			m_outputPorts[ 0 ].ChangeType( m_mainInputPort.DataType, false );
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory );
			}

			string input = m_mainInputPort.GeneratePortInstructions( ref dataCollector );
			string result = string.Format( "( {0} * {0} )", input );
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}
	}
}
