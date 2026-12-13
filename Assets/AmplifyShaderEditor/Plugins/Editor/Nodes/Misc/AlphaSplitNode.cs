// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using UnityEngine;

namespace AmplifyShaderEditor
{
	[Serializable]
	[NodeAttributes( "Alpha Split", "Vector Operators", "Splits a RGBA vector into RGB and Alpha components.", tags: "rgba split separate" )]
	public sealed class AlphaSplitNode : ParentNode
	{
		protected override void CommonInit( int uniqueId )
		{
			base.CommonInit( uniqueId );
			AddInputPort( WirePortDataType.FLOAT4, false, "RGBA" );
			AddOutputPort( WirePortDataType.FLOAT3, "RGB" );
			AddOutputPort( WirePortDataType.FLOAT, "Alpha" );
			m_useInternalPortData = true;
			m_previewShaderGUID = "84335e596a7e4c968fc02b2790b80839";
		}

		// @diogo: old ids are the "Alpha Split.asset" SF's Function Input node ids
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

		// @diogo: old ids are the "Alpha Split.asset" SF's Function Output node ids
		public override int OutputIdFromDeprecated( int oldOutputId )
		{
			switch ( oldOutputId )
			{
				case 6:
					return 1;
				default:
					return oldOutputId;
			}
		}

		// @diogo: the base per-port preview feeds output N through the masking pass that keeps channel N,
		// which hands Alpha the red channel; each output renders its own pass instead
		public override void RenderNodePreview()
		{
			if ( !HasPreviewShader || !m_initialized )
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
				m_outputPorts[ 0 ].BlitPreview( PreviewMaterial, 0 );
				m_outputPorts[ 1 ].BlitPreview( PreviewMaterial, 1 );
				RenderTexture.active = temp;
			}

			PreviewIsDirty = ContinuousPreviewRefresh;
			FinishPreviewRender = true;
		}

		// @diogo: the old SF input auto-cast, so a converted node loads the last wire's type onto a port that must stay float4
		public override void ReadInputDataFromString( ref string[] nodeParams )
		{
			base.ReadInputDataFromString( ref nodeParams );
			m_inputPorts[ 0 ].ChangeType( WirePortDataType.FLOAT4, false );
		}

		public override string GenerateShaderForOutput( int outputId, ref MasterNodeDataCollector dataCollector, bool ignoreLocalvar )
		{
			if ( m_outputPorts[ outputId ].IsLocalValue( dataCollector.PortCategory ) )
			{
				return m_outputPorts[ outputId ].LocalValue( dataCollector.PortCategory );
			}

			// @diogo: the second output must not re-run the input: its cast allocates a fresh temp and redeclares the local
			string rgbaVarName = "alphaSplitRGBA" + OutputId;
			if ( !dataCollector.HasLocalVariableByName( rgbaVarName ) )
			{
				string input = m_inputPorts[ 0 ].GeneratePortInstructions( ref dataCollector );
				dataCollector.AddLocalVariable( UniqueId, CurrentPrecisionType, WirePortDataType.FLOAT4, rgbaVarName, input );
			}

			string swizzle = outputId == 0 ? ".xyz" : ".w";
			return CreateOutputLocalVariable( outputId, rgbaVarName + swizzle, ref dataCollector );
		}
	}
}
