// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;
using UnityEditor;
namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Time", "Time", "Time in seconds with a scale multiplier. Scale always affects t; sin(t), cos(t), dt and smoothDt are scaled only when their toggle is enabled" )]
	public sealed class SimpleTimeNode : ShaderVariablesNode
	{
		private const string TimeStandard = "_Time.y";
		private const string TimeSRP = "_TimeParameters.x";

		// Extra Shader Graph parity outputs: sin(t), cos(t), delta time, smooth delta time
		private readonly string[] StandardExtraTime =
		{
			"_SinTime.w",
			"_CosTime.w",
			"unity_DeltaTime.x",
			"unity_DeltaTime.z",
		};

		private readonly string[] SRPExtraTime =
		{
			"_TimeParameters.y",
			"_TimeParameters.z",
			"unity_DeltaTime.x",
			"unity_DeltaTime.z",
		};

		private readonly string[] ScaleExtraTimeLabels =
		{
			"Scale sin(t)",
			"Scale cos(t)",
			"Scale dt",
			"Scale smoothDt",
		};

		private const string NodeInfo =
			"Scale always multiplies t. sin(t), cos(t), dt and smoothDt use Unity's built-in values unless " +
			"their Scale toggle is enabled; sin(t) and cos(t) are then computed in the shader from the scaled t.";

		[SerializeField]
		private bool[] m_scaleExtraTime = { false, false, false, false };

		private int m_cachedScaleExtraTimeId = -1;

		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			ChangeOutputProperties( 0, "t", WirePortDataType.FLOAT );
			AddOutputPort( WirePortDataType.FLOAT, "sin(t)" );
			AddOutputPort( WirePortDataType.FLOAT, "cos(t)" );
			AddOutputPort( WirePortDataType.FLOAT, "dt" );
			AddOutputPort( WirePortDataType.FLOAT, "smoothDt" );
			AddInputPort( WirePortDataType.FLOAT, false, "Scale" );
			m_inputPorts[ 0 ].FloatInternalData = 1;
			m_useInternalPortData = true;
			m_previewShaderGUID = "45b7107d5d11f124fad92bcb1fa53661";
			ContinuousPreviewRefresh = true;
		}

		public override void DrawProperties()
		{
			base.DrawProperties();
			NodeUtils.DrawPropertyGroup( ref m_propertiesFoldout, Constants.ParameterLabelStr, DrawParameters );
			NodeUtils.DrawHelpBox( NodeInfo, MessageType.Info );
		}

		private void DrawParameters()
		{
			for ( int i = 0; i < m_scaleExtraTime.Length; i++ )
			{
				m_scaleExtraTime[ i ] = EditorGUILayoutToggle( ScaleExtraTimeLabels[ i ], m_scaleExtraTime[ i ] );
			}
		}

		public override void SetPreviewInputs()
		{
			base.SetPreviewInputs();

			if ( m_cachedScaleExtraTimeId == -1 )
			{
				m_cachedScaleExtraTimeId = Shader.PropertyToID( "_ScaleExtraTime" );
			}

			Vector4 scaleExtraTime = new Vector4( m_scaleExtraTime[ 0 ] ? 1 : 0, m_scaleExtraTime[ 1 ] ? 1 : 0, m_scaleExtraTime[ 2 ] ? 1 : 0, m_scaleExtraTime[ 3 ] ? 1 : 0 );
			PreviewMaterial.SetVector( m_cachedScaleExtraTimeId, scaleExtraTime );
		}

		public override void RenderNodePreview()
		{
			if ( !m_initialized )
			{
				PreviewIsDirty = false;
				return;
			}

			if ( !PreviewIsDirty && !ContinuousPreviewRefresh )
			{
				return;
			}

			SetPreviewInputs();

			if ( !Preferences.User.DisablePreviews )
			{
				PreparePooledPreview();

				RenderTexture temp = RenderTexture.active;
				int count = m_outputPorts.Count;
				for ( int i = 0; i < count; i++ )
				{
					m_outputPorts[ i ].BlitPreview( PreviewMaterial, i );
				}
				RenderTexture.active = temp;
			}

			PreviewIsDirty = ContinuousPreviewRefresh;
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			base.GenerateShaderForOutput( outputId, ref dataCollector, ignoreLocalvar );

			bool isSRP = dataCollector.IsTemplate && ( dataCollector.TemplateDataCollectorInstance.IsHDRP || dataCollector.TemplateDataCollectorInstance.IsURP );
			string[] extraTime = isSRP ? SRPExtraTime : StandardExtraTime;

			if ( outputId > 0 && !m_scaleExtraTime[ outputId - 1 ] )
			{
				return extraTime[ outputId - 1 ];
			}

			string multiplier = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
			string timeGlobalVar = isSRP ? TimeSRP : TimeStandard;

			if ( multiplier == "1.0" )
			{
				return outputId > 0 ? extraTime[ outputId - 1 ] : timeGlobalVar;
			}

			if ( outputId > 2 )
			{
				return "( " + extraTime[ outputId - 1 ] + " * " + multiplier + " )";
			}

			string scaledVarName = "mulTime" + OutputId;
			string scaledVarValue = timeGlobalVar + " * " + multiplier;
			dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT, scaledVarName, scaledVarValue );

			if ( outputId == 1 )
			{
				return "sin( " + scaledVarName + " )";
			}

			if ( outputId == 2 )
			{
				return "cos( " + scaledVarName + " )";
			}

			return scaledVarName;
		}

		public override void ReadFromString( ref string[] nodeParams )
		{
			base.ReadFromString( ref nodeParams );
			// @diogo: graphs saved before 19915 load with the extra outputs unscaled, as they shipped;
			// 19915 previews and RC1 saved no toggles, so there the next token must be a bool to read them
			int version = UIUtils.CurrentShaderVersion();
			bool canRead = version >= 19916 || ( version == 19915 && bool.TryParse( nodeParams[ m_currentReadParamIdx ], out _ ) );
			for ( int i = 0; i < m_scaleExtraTime.Length; i++ )
			{
				m_scaleExtraTime[ i ] = canRead && Convert.ToBoolean( GetCurrentParam( ref nodeParams ) );
			}
		}

		public override void WriteToString( ref string nodeInfo, ref string connectionsInfo )
		{
			base.WriteToString( ref nodeInfo, ref connectionsInfo );
			for ( int i = 0; i < m_scaleExtraTime.Length; i++ )
			{
				IOUtils.AddFieldValueToString( ref nodeInfo, m_scaleExtraTime[ i ] );
			}
		}
	}
}
