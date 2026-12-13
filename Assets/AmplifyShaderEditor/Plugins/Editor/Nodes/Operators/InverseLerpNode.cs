// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;
using UnityEditor;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Inverse Lerp", "Math Operators", "Returns the linear parameter that produces Alpha when interpolating from A to B.", tags: "inverse lerp invlerp unlerp remap" )]
	public sealed class InverseLerpNode : ParentNode
	{
		private const string SaturateLabel = "Saturate";

		[SerializeField]
		private bool m_saturate = false;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT, false, "A" );
			AddInputPort( WirePortDataType.FLOAT, false, "B" );
			AddInputPort( WirePortDataType.FLOAT, false, "Alpha" );
			AddOutputPort( WirePortDataType.FLOAT, Constants.EmptyPortValue );
			m_useInternalPortData = true;
			m_autoWrapProperties = true;
			m_previewShaderGUID = "36ef227463c24031850361ad2c9f3ea2";
			UpdatePreviewPass();
		}

		private void UpdatePreviewPass()
		{
			m_previewMaterialPassId = m_saturate ? 1 : 0;
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			EditorGUI.BeginChangeCheck();
			m_saturate = EditorGUILayoutToggle( SaturateLabel, m_saturate );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdatePreviewPass();
			}
		}

		// @diogo: old ids are the "Inverse Lerp.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 1:
					return 0;
				case 2:
					return 1;
				case 3:
					return 2;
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

			string a = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string b = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );
			string alpha = m_inputPorts[ 2 ].GeneratePortInstructions( ref dataCollector );

			string result = string.Format( "( ( {0} - {1} ) / ( {2} - {1} ) )", alpha, a, b );
			if ( m_saturate )
			{
				result = string.Format( "saturate( {0} )", result );
			}
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_saturate );
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_saturate = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
			UpdatePreviewPass();
		}
	}
}
