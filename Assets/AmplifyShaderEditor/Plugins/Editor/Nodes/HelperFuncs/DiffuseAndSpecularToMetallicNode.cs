// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;
using UnityEditor;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Diffuse And Specular To Metallic", "Miscellaneous", "Converts authored Specular/Glossiness textures (Diffuse Color, Specular Color) to Metallic workflow values (Base Color, Metallic)." )]
	public class DiffuseAndSpecularToMetallicNode : ParentNode
	{
		private enum GlossTerm
		{
			Smoothness,
			Roughness
		}

		private const string HelpBoxText = "Converts an authored Specular/Glossiness texture set to Metallic workflow values. Diffuse Color is the " +
			"spec/gloss color map as authored (glTF diffuse, the Base Color of URP/HDRP Specular workflows), before energy conservation; it is " +
			"not the Diffuse Color output of Diffuse And Specular From Metallic, which is already scaled down by Metallic.\n\nThe conversion is " +
			"approximate: Metallic is solved from brightness only, colored specular on dielectrics is dropped and specular below F0 (0.04) " +
			"clamps to Metallic 0.\n\nThe gloss term is passed through, or flipped with 1 - x when the input and output terms differ; both " +
			"sides must use the same perceptual remap.";

		// @diogo: based on the KHR_materials_specular spec/gloss to metal/rough guidance and Don McCurdy's write-up:
		// https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_materials_specular
		// https://www.donmccurdy.com/2022/11/28/converting-gltf-pbr-materials-from-specgloss-to-metalrough/
		// the conversion is lossy: metallic comes from a quadratic on brightness only, so hue in the specular of a
		// dielectric is dropped, specular under F0 clamps to metallic 0, and the 1e-3 margin above F0 stops the
		// quadratic from going unstable right at the dielectric boundary.
		private const string FuncHeader = "ASEComputeBaseColorAndMetallic( {0}, {1}, {2} )";
		private readonly string[] FuncBody =
		{
			"float3 ASEComputeBaseColorAndMetallic( float3 diffuseColor, float3 specularColor, out float metallic )\n",
			"{\n",
			"\t#ifdef UNITY_COLORSPACE_GAMMA\n",
			"\t\tconst float dielectricF0 = 0.220916301;\n",
			"\t#else\n",
			"\t\tconst float dielectricF0 = 0.04;\n",
			"\t#endif\n",
			"\tconst float3 lumaWeights = float3( 0.299, 0.587, 0.114 );\n",
			"\tfloat oneMinusSpecStrength = 1.0 - max( specularColor.r, max( specularColor.g, specularColor.b ) );\n",
			"\tfloat d = sqrt( dot( diffuseColor * diffuseColor, lumaWeights ) );\n",
			"\tfloat s = sqrt( dot( specularColor * specularColor, lumaWeights ) );\n",
			"\tfloat b = d * oneMinusSpecStrength / ( 1.0 - dielectricF0 ) + s - 2.0 * dielectricF0;\n",
			"\tfloat c = dielectricF0 - s;\n",
			"\tmetallic = ( s < dielectricF0 + 1e-3 ) ? 0.0 : saturate( ( -b + sqrt( max( b * b - 4.0 * dielectricF0 * c, 0.0 ) ) ) / ( 2.0 * dielectricF0 ) );\n",
			"\tfloat3 fromDiffuse = diffuseColor * oneMinusSpecStrength / ( ( 1.0 - dielectricF0 ) * max( 1.0 - metallic, 1e-4 ) );\n",
			"\tfloat3 fromSpecular = ( specularColor - dielectricF0 * ( 1.0 - metallic ) ) / max( metallic, 1e-4 );\n",
			"\treturn saturate( lerp( fromDiffuse, fromSpecular, metallic * metallic ) );\n",
			"}\n"
		};

		private readonly string[] m_glossTermStr = { "Smoothness", "Roughness" };

		[SerializeField]
		private GlossTerm m_glossTermIn = GlossTerm.Smoothness;

		[SerializeField]
		private GlossTerm m_glossTermOut = GlossTerm.Smoothness;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT3, false, "Diffuse Color" );
			AddInputPort( WirePortDataType.FLOAT3, false, "Specular Color" );
			AddInputPort( WirePortDataType.FLOAT, false, m_glossTermStr[ 0 ] );
			AddOutputPort( WirePortDataType.FLOAT3, "Base Color" );
			AddOutputPort( WirePortDataType.FLOAT, "Metallic" );
			AddOutputPort( WirePortDataType.FLOAT, m_glossTermStr[ 0 ] );
			m_autoWrapProperties = true;
			m_textLabelWidth = 110;
			m_previewShaderGUID = "0628ec0e17884924b46b9c060e3c7674";
		}

		private void UpdateGlossPorts()
		{
			m_inputPorts[ 2 ].Name = m_glossTermStr[ ( int )m_glossTermIn ];
			m_outputPorts[ 2 ].Name = m_glossTermStr[ ( int )m_glossTermOut ];
			m_sizeIsDirty = true;
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			EditorGUI.BeginChangeCheck();
			m_glossTermIn = ( GlossTerm )EditorGUILayoutPopup( "Gloss Term In", ( int )m_glossTermIn, m_glossTermStr );
			m_glossTermOut = ( GlossTerm )EditorGUILayoutPopup( "Gloss Term Out", ( int )m_glossTermOut, m_glossTermStr );
			if ( EditorGUI.EndChangeCheck() )
			{
				UpdateGlossPorts();
			}
			EditorGUILayout.HelpBox( HelpBoxText, MessageType.None );
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ outputId ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
			}

			if ( outputId == 2 )
			{
				string gloss = m_inputPorts[ 2 ].GeneratePortInstructions( ref dataCollector );
				if ( m_glossTermIn == m_glossTermOut )
				{
					return gloss;
				}

				RegisterLocalVariable( 2, "1.0 - " + gloss, ref dataCollector, m_glossTermStr[ ( int )m_glossTermOut ].ToLower() + OutputId );
				return m_outputPorts[ 2 ].LocalValue( dataCollector.PortCategory );
			}

			string diffuseColor = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string specularColor = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );

			string baseColorVar = "baseColor" + OutputId;
			string metallicVar = "metallic" + OutputId;

			dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, metallicVar, "0" );

			dataCollector.AddFunction( FuncBody[ 0 ], FuncBody, false );
			RegisterLocalVariable( 0, string.Format( FuncHeader, diffuseColor, specularColor, metallicVar ), ref dataCollector, baseColorVar );

			m_outputPorts[ 0 ].SetLocalValue( baseColorVar, dataCollector.PortCategory );
			m_outputPorts[ 1 ].SetLocalValue( metallicVar, dataCollector.PortCategory );

			return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, ( int )m_glossTermIn );
			IOUtils.AddFieldValueToString( ref nodeInfo, ( int )m_glossTermOut );
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			m_glossTermIn = ( GlossTerm )Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			m_glossTermOut = ( GlossTerm )Convert.ToInt32( GetCurrentParam( ref nodeParams ) );
			UpdateGlossPorts();
		}
	}
}
