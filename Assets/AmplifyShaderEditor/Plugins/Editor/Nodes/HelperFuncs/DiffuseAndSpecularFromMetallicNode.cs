// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;
using UnityEditor;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Diffuse And Specular From Metallic", "Miscellaneous", "Computes Diffuse and Specular color values from Base Color and Metallic." )]
	public class DiffuseAndSpecularFromMetallicNode : ParentNode
	{
		private const string FuncHeader = "ASEComputeDiffuseAndFresnel0( {0}, {1}, {2}, {3} )";
		private readonly string[] FuncBody =
		{
			"float3 ASEComputeDiffuseAndFresnel0( float3 baseColor, float metallic, out float3 specularColor, out float oneMinusReflectivity )\n",
			"{\n",
			"\t#ifdef UNITY_COLORSPACE_GAMMA\n",
			"\t\tconst float dielectricF0 = 0.220916301;\n",
			"\t#else\n",
			"\t\tconst float dielectricF0 = 0.04;\n",
			"\t#endif\n",
			"\tspecularColor = lerp( dielectricF0.xxx, baseColor, metallic );\n",
			"\toneMinusReflectivity = 1.0 - metallic;\n",
			"\treturn baseColor * oneMinusReflectivity;\n",
			"}\n"
		};

		// @diogo: Unity's DiffuseAndSpecularFromMetallic, URP's InitializeBRDFData and glTF all fold the dielectric
		// 1 - F0 into oneMinusReflectivity and the diffuse; the legacy body above never did. URP and HDRP keep F0 at
		// 0.04 in gamma color space, so only the built-in body carries the gamma value.
		private const string FixedFuncHeader = "ASEDiffuseAndSpecularFromMetallic( {0}, {1}, {2}, {3} )";
		private readonly string[] FixedFuncBodyBuiltIn =
		{
			"float3 ASEDiffuseAndSpecularFromMetallic( float3 baseColor, float metallic, out float3 specularColor, out float oneMinusReflectivity )\n",
			"{\n",
			"\t#ifdef UNITY_COLORSPACE_GAMMA\n",
			"\t\tconst float dielectricF0 = 0.220916301;\n",
			"\t#else\n",
			"\t\tconst float dielectricF0 = 0.04;\n",
			"\t#endif\n",
			"\tspecularColor = lerp( dielectricF0.xxx, baseColor, metallic );\n",
			"\toneMinusReflectivity = ( 1.0 - dielectricF0 ) * ( 1.0 - metallic );\n",
			"\treturn baseColor * oneMinusReflectivity;\n",
			"}\n"
		};
		private readonly string[] FixedFuncBodySRP =
		{
			"float3 ASEDiffuseAndSpecularFromMetallic( float3 baseColor, float metallic, out float3 specularColor, out float oneMinusReflectivity )\n",
			"{\n",
			"\tconst float dielectricF0 = 0.04;\n",
			"\tspecularColor = lerp( dielectricF0.xxx, baseColor, metallic );\n",
			"\toneMinusReflectivity = ( 1.0 - dielectricF0 ) * ( 1.0 - metallic );\n",
			"\treturn baseColor * oneMinusReflectivity;\n",
			"}\n"
		};

		private const string LegacyOutputsLabel = "Legacy Outputs";
		private const string LegacyOutputsInfo = "Off: Diffuse Color and One Minus Reflectivity include the dielectric (1 - F0) factor, as in Unity's " +
			"DiffuseAndSpecularFromMetallic, URP and glTF, and F0 stays 0.04 in gamma color space on URP and HDRP. HDRP's own ComputeDiffuseColor omits " +
			"the factor.\n\nOn: results of versions before 1.9.9.15, Diffuse Color = Base Color * (1 - Metallic) and One Minus Reflectivity = 1 - Metallic.";

		[SerializeField]
		private bool m_legacyOutputs = false;

		private int m_cachedLegacyId = -1;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT3, false, "Base Color" );
			AddInputPort( WirePortDataType.FLOAT, false, "Metallic" );
			AddOutputPort( WirePortDataType.FLOAT3, "Diffuse Color" );
			AddOutputPort( WirePortDataType.FLOAT3, "Specular Color" );
			AddOutputPort( WirePortDataType.FLOAT, "One Minus Reflectivity" );
			m_autoWrapProperties = true;
			m_previewShaderGUID = "c7c4485750948a045b5dab0985896e17";
		}

		public override void SetPreviewInputs()
		{
			base.SetPreviewInputs();

			if ( m_cachedLegacyId == -1 )
			{
				m_cachedLegacyId = Shader.PropertyToID( "_Legacy" );
			}

			PreviewMaterial.SetFloat( m_cachedLegacyId, m_legacyOutputs ? 1 : 0 );
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			EditorGUI.BeginChangeCheck();
			m_legacyOutputs = EditorGUILayoutToggle( LegacyOutputsLabel, m_legacyOutputs );
			if ( EditorGUI.EndChangeCheck() )
			{
				PreviewIsDirty = true;
			}
			EditorGUILayout.HelpBox( LegacyOutputsInfo, MessageType.None );
		}
		
		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{			
			if ( m_outputPorts[ outputId ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
			}

			string baseColor = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string metallic = m_inputPorts[ 1 ].GeneratePortInstructions( ref dataCollector );

			string specularColorVar = "specularColor" + OutputId;
			string oneMinusReflectivityVar = "oneMinusReflectivity" + OutputId;
			string diffuseColorVar = "diffuseColor" + OutputId;

			dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT3, specularColorVar, "(0).xxx" );
			dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, oneMinusReflectivityVar, "0" );

			string funcHeader;
			if ( m_legacyOutputs )
			{
				funcHeader = FuncHeader;
				dataCollector.AddFunction( FuncBody[ 0 ], FuncBody, false );
			}
			else
			{
				funcHeader = FixedFuncHeader;
				string[] funcBody = dataCollector.IsSRP ? FixedFuncBodySRP : FixedFuncBodyBuiltIn;
				dataCollector.AddFunction( funcBody[ 0 ], funcBody, false );
			}
			RegisterLocalVariable( 0, string.Format( funcHeader, baseColor, metallic, specularColorVar, oneMinusReflectivityVar ), ref dataCollector, diffuseColorVar );

			m_outputPorts[ 0 ].SetLocalValue( diffuseColorVar, dataCollector.PortCategory );
			m_outputPorts[ 1 ].SetLocalValue( specularColorVar, dataCollector.PortCategory );
			m_outputPorts[ 2 ].SetLocalValue( oneMinusReflectivityVar, dataCollector.PortCategory );

			return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_legacyOutputs );
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			// @diogo: nodes saved before the toggle existed keep the results they were authored with; earlier
			// 1.9.9.15 previews carry the version but not the param, and since the port data follows on this
			// array the slot then holds the integer input count, which only the bool parse can tell apart
			if ( UIUtils.CurrentShaderVersion() >= 19915 && m_currentReadParamIdx < nodeParams.Length && bool.TryParse( nodeParams[ m_currentReadParamIdx ], out bool legacyOutputs ) )
			{
				m_currentReadParamIdx++;
				m_legacyOutputs = legacyOutputs;
			}
			else
			{
				m_legacyOutputs = true;
			}
		}
	}
}
