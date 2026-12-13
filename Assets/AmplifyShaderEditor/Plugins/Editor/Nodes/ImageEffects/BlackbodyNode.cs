// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Blackbody", "Image Effects", "Converts a black body radiation temperature in Kelvin to a linear RGB color.", tags: "blackbody temperature kelvin color" )]
	public sealed class BlackbodyNode : ParentNode
	{
		private const string SafePowLabel = "Safe Pow";
		private const string FunctionName = "Blackbody";
		private const string SafeFunctionName = "BlackbodySafe";

		[SerializeField]
		private bool m_safePow = true;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT, false, "Temperature" );
			m_inputPorts[ 0 ].FloatInternalData = 1000;
			AddOutputPort( WirePortDataType.FLOAT3, Constants.EmptyPortValue );
			m_useInternalPortData = true;
			m_autoWrapProperties = true;
			m_previewShaderGUID = "51eb28c4ff3f4c7aa2b8b3090df23135";
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			m_safePow = EditorGUILayoutToggle( SafePowLabel, m_safePow );
		}

		// @diogo: old id is the "Blackbody.asset" SF's Function Input node id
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

		private static string CreateFunctionBody( string functionName, string powBase )
		{
			string body = string.Empty;
			IOUtils.AddFunctionHeader( ref body, string.Format( "float3 {0}( float Temperature )", functionName ) );
			IOUtils.AddFunctionLine( ref body, "float3 color = float3( 255.0, 255.0, 255.0 );" );
			IOUtils.AddFunctionLine( ref body, string.Format( "color.x = 56100000.0 * pow( {0}, ( -3.0 / 2.0 ) ) + 148.0;", powBase ) );
			IOUtils.AddFunctionLine( ref body, "color.y = 100.04 * log( Temperature ) - 623.6;" );
			IOUtils.AddFunctionLine( ref body, string.Format( "if ( Temperature > 6500.0 ) color.y = 35200000.0 * pow( {0}, ( -3.0 / 2.0 ) ) + 184.0;", powBase ) );
			IOUtils.AddFunctionLine( ref body, "color.z = 194.18 * log( Temperature ) - 1448.6;" );
			IOUtils.AddFunctionLine( ref body, "color = clamp( color, 0.0, 255.0 ) / 255.0;" );
			IOUtils.AddFunctionLine( ref body, "if ( Temperature < 1000.0 ) color *= Temperature / 1000.0;" );
			IOUtils.AddFunctionLine( ref body, "return color;" );
			IOUtils.CloseFunctionBody( ref body );
			return body;
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ 0 ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ 0 ].LocalValue( dataCollector.PortCategory );
			}

			string temperature = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );

			string result;
			if ( m_safePow )
			{
				result = dataCollector.AddFunctions( SafeFunctionName + "( {0} )", CreateFunctionBody( SafeFunctionName, "abs( Temperature )" ), temperature );
			}
			else
			{
				result = dataCollector.AddFunctions( FunctionName + "( {0} )", CreateFunctionBody( FunctionName, "Temperature" ), temperature );
			}
			return CreateOutputLocalVariable( 0, result, ref dataCollector );
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_safePow );
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_safePow = Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
		}
	}
}
