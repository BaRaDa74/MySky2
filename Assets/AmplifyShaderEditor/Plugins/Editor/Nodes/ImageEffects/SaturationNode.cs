// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using UnityEngine;
using UnityEditor;
using System;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Saturation", "Image Effects", "Adjusts the saturation of RGB, 0 being grayscale and 1 the original color.", tags: "saturation desaturate hsv" )]
	public sealed class SaturationNode : ParentNode
	{
		private const string ModeStr = "Mode";
		private const string SubTitleModeFormatStr = "Mode( {0} )";
		private const int OldModeSwitchId = 51;
		private readonly string[] m_modeValues = { "RGB", "HSV" };

		[SerializeField]
		private int m_mode = 0;

		private UpperLeftWidgetHelper m_upperLeftWidget = new UpperLeftWidgetHelper();

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT3, false, "RGB" );
			AddInputPort( WirePortDataType.FLOAT, false, "Saturation" );
			m_inputPorts[ 1 ].FloatInternalData = 0.5f;
			AddOutputPort( WirePortDataType.FLOAT3, Constants.EmptyPortValue );
			m_textLabelWidth = 60;
			m_useInternalPortData = true;
			m_hasLeftDropdown = true;
			m_autoWrapProperties = true;
			m_previewShaderGUID = "c642d402941643ffbf299a606e792976";
			UpdateFromSelected();
		}

		public override void AfterCommonInit()
		{
			base.AfterCommonInit();
			if ( PaddingTitleLeft == 0 )
			{
				PaddingTitleLeft = Constants.PropertyPickerWidth + Constants.IconsLeftRightMargin;
				if ( PaddingTitleRight == 0 )
				{
					PaddingTitleRight = Constants.PropertyPickerWidth + Constants.IconsLeftRightMargin;
				}
			}
		}

		public override void Destroy()
		{
			base.Destroy();
			m_upperLeftWidget = null;
		}

		private void UpdateFromSelected()
		{
			m_previewMaterialPassId = m_mode;
			SetAdditonalTitleText( string.Format( SubTitleModeFormatStr, m_modeValues[ m_mode ] ) );
		}

		public override void Draw( DrawInfo drawInfo )
		{
			base.Draw( drawInfo );
			EditorGUI.BeginChangeCheck();
			m_mode = m_upperLeftWidget.DrawWidget( this, m_mode, m_modeValues );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateFromSelected();
			}
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			EditorGUI.BeginChangeCheck();
			m_mode = EditorGUILayoutPopup( ModeStr, m_mode, m_modeValues );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateFromSelected();
			}
		}

		// @diogo: old ids are the "Saturation.asset" SF's Function Input node ids
		public override int InputIdFromDeprecated( int oldInputId )
		{
			switch ( oldInputId )
			{
				case 12:
					return 0;
				case 21:
					return 1;
				default:
					return oldInputId;
			}
		}

		// Carries the old "Saturation.asset" SF's Mode switch selection over from its Function node options.
		public void ReadModeFromFunctionOptions( string[] options )
		{
			for ( int i = 1; ( i + 1 ) < options.Length; i += 2 )
			{
				if ( int.TryParse( options[ i ], out int switchId ) && switchId == OldModeSwitchId && int.TryParse( options[ i + 1 ], out int selected ) )
				{
					m_mode = Mathf.Clamp( selected, 0, m_modeValues.Length - 1 );
					UpdateFromSelected();
				}
			}
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory );
			}

			string float3Type = UIUtils.PrecisionWirePortToCgType( CurrentPrecisionType, WirePortDataType.FLOAT3 );
			string rgb = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string saturation = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );

			string result;
			if ( m_mode == 0 )
			{
				result = string.Format( "lerp( dot( {0}( 0.2126729 , 0.7151522 , 0.072175 ) , {1} ).xxx , {1} , {2} )", float3Type, rgb, saturation );
			}
			else
			{
				string precisionString = UIUtils.PrecisionWirePortToCgType( CurrentPrecisionType, WirePortDataType.FLOAT );
				RGBToHSVNode.AddRGBToHSVFunction( ref dataCollector, precisionString );
				HSVToRGBNode.AddHSVToRGBFunction( ref dataCollector, precisionString );

				string hsvVarName = "saturationHSV" + OutputId;
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, hsvVarName, string.Format( RGBToHSVNode.RGBToHSVHeader, rgb ) );
				result = string.Format( "HSVToRGB( {0}( {1}.x , {1}.y * {2} , {1}.z ) )", float3Type, hsvVarName, saturation );
			}
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_mode );
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_mode = Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			UpdateFromSelected();
		}
	}
}
