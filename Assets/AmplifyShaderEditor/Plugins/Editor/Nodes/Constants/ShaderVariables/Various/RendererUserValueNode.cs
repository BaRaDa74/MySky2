// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;
using UnityEditor;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Renderer User Value", "Miscellaneous", "Per-renderer 32-bit value set from script with MeshRenderer.SetShaderUserValue; URP/HDRP, reads 0 with a compile warning below Unity 6000.3", tags: "rsuv renderer shader user value" )]
	public sealed class RendererUserValueNode : ParentNode
	{
		private enum RendererUserValueMode
		{
			Raw,
			Bit,
			Int,
			Float,
			Color
		}

		// @diogo: one body ships across 17.x; below 6000.3 the value is undeclared, so the shader
		// falls back to 0 and warns at compile time instead of failing or erroring at generation
		private readonly string[] RendererUserValueMacro =
		{
			"#if ( UNITY_VERSION >= 60030000 )//ASE Renderer User Value",
			"#define ASE_RENDERER_USER_VALUE unity_RendererUserValue",
			"#else//ASE Renderer User Value",
			"#warning Renderer User Value needs URP/HDRP 17.3 (Unity 6000.3) or newer and reads 0 here",
			"#define ASE_RENDERER_USER_VALUE 0u",
			"#endif//ASE Renderer User Value"
		};

		[SerializeField]
		private RendererUserValueMode m_mode = RendererUserValueMode.Raw;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.INT, false, "Offset" );
			AddInputPort( WirePortDataType.INT, false, "Count" );
			m_inputPorts[ 1 ].IntInternalData = 1;
			m_inputPorts[ 0 ].AutoDrawInternalData = true;
			m_inputPorts[ 1 ].AutoDrawInternalData = true;
			AddOutputPort( WirePortDataType.UINT, "Out" );
			m_previewShaderGUID = "636b2a4f06a24a478d97f7cedf9e2f2a";
			m_autoWrapProperties = true;
			UpdatePorts();
		}

		private void UpdatePorts()
		{
			m_sizeIsDirty = true;
			switch ( m_mode )
			{
				case RendererUserValueMode.Raw:
					ChangeOutputType( WirePortDataType.UINT, false );
					m_inputPorts[ 0 ].Visible = false;
					m_inputPorts[ 1 ].Visible = false;
					break;
				case RendererUserValueMode.Bit:
					ChangeOutputType( WirePortDataType.INT, false );
					m_inputPorts[ 0 ].Visible = true;
					m_inputPorts[ 1 ].Visible = false;
					break;
				case RendererUserValueMode.Int:
					ChangeOutputType( WirePortDataType.INT, false );
					m_inputPorts[ 0 ].Visible = true;
					m_inputPorts[ 1 ].Visible = true;
					break;
				case RendererUserValueMode.Float:
					ChangeOutputType( WirePortDataType.FLOAT, false );
					m_inputPorts[ 0 ].Visible = false;
					m_inputPorts[ 1 ].Visible = false;
					break;
				case RendererUserValueMode.Color:
					ChangeOutputType( WirePortDataType.FLOAT4, false );
					m_inputPorts[ 0 ].Visible = false;
					m_inputPorts[ 1 ].Visible = false;
					break;
			}

			SetAdditonalTitleText( string.Format( Constants.SubTitleModeFormatStr, m_mode ) );
		}

		public override void DrawProperties()
		{
			base.DrawProperties();

			EditorGUI.BeginChangeCheck();
			m_mode = ( RendererUserValueMode )EditorGUILayoutEnumPopup( "Mode", m_mode );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdatePorts();
			}

			for ( int i = 0; i < 2; i++ )
			{
				if ( m_inputPorts[ i ].Visible && !m_inputPorts[ i ].IsConnected )
				{
					m_inputPorts[ i ].ShowInternalData( this );
				}
			}
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( !dataCollector.IsSRP )
			{
				UIUtils.ShowMessage( UniqueId, m_nodeAttribs.Name + " is only supported on URP and HDRP" );
				return m_outputPorts[ 0 ].ErrorValue;
			}

			for ( int i = 0; i < RendererUserValueMacro.Length; i++ )
			{
				dataCollector.AddToDirectives( RendererUserValueMacro[ i ], -1 );
			}

			if ( m_mode == RendererUserValueMode.Raw )
			{
				return "ASE_RENDERER_USER_VALUE";
			}

			if ( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory );
			}

			string value = string.Empty;
			switch ( m_mode )
			{
				case RendererUserValueMode.Bit:
					value = string.Format( "(int)( ( ASE_RENDERER_USER_VALUE >> {0} ) & 1u )", m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector ) );
					break;
				case RendererUserValueMode.Int:
					value = string.Format( "(int)( ( ASE_RENDERER_USER_VALUE >> {0} ) & ( ( 1u << {1} ) - 1u ) )", m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector ), m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector ) );
					break;
				case RendererUserValueMode.Float:
					value = "asfloat( ASE_RENDERER_USER_VALUE )";
					break;
				case RendererUserValueMode.Color:
					value = "float4( ( ( ASE_RENDERER_USER_VALUE >> 16 ) & 0xFF ) / 255.0, ( ( ASE_RENDERER_USER_VALUE >> 8 ) & 0xFF ) / 255.0, ( ASE_RENDERER_USER_VALUE & 0xFF ) / 255.0, ( ( ASE_RENDERER_USER_VALUE >> 24 ) & 0xFF ) / 255.0 )";
					break;
			}

			string varName = "rendererUserValue" + OutputId;
			dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, m_outputPorts[ 0 ].DataType, varName, value );
			m_outputPorts[ 0 ].SetLocalValue( varName, dataCollector.PortCategory );
			return varName;
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_mode = ( RendererUserValueMode )Enum.Parse( typeof( RendererUserValueMode ), GetCurrentParam( ref nodeParams ) );
			UpdatePorts();
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_mode );
		}
	}
}
