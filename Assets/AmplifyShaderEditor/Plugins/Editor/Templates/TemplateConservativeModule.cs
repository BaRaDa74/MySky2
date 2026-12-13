// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using UnityEngine;
using UnityEditor;
using System;

namespace AmplifyShaderEditor
{
	[Serializable]
	public sealed class TemplateConservativeModule : TemplateModuleParent
	{
		private const string ConservativeFormatStr = "Conservative ";
		private const string ConservativeStr = "Conservative Rasterization";

		public TemplateConservativeModule() : base( ConservativeStr ) { }

		[SerializeField]
		private bool m_conservative = false;

		[SerializeField]
		private InlineProperty m_inlineConservative = new InlineProperty();

		public void CopyFrom( TemplateConservativeModule other, bool allData, bool copyPropertyName = false )
		{
			if ( allData )
			{
				m_independentModule = other.IndependentModule;
			}

			m_conservative = other.Conservative;
			m_inlineConservative.CopyFrom( other.ConservativeInlineProperty, copyPropertyName );
		}

		public void ConfigureFromTemplateData( TemplateConservativeData data )
		{
			bool newValidData = ( data.DataCheck == TemplateDataCheck.Valid );

			if ( newValidData && m_validData != newValidData )
			{
				m_independentModule = data.IndependentModule;
				if ( string.IsNullOrEmpty( data.InlineData ) )
				{
					m_conservative = data.ConservativeData;
					m_inlineConservative.IntValue = m_conservative ? 1 : 0;
					m_inlineConservative.ResetProperty();
				}
				else
				{
					m_inlineConservative.SetInlineByName( data.InlineData );
				}
			}

			m_validData = newValidData;
		}

		public override void Draw( UndoParentNode owner, bool style = true )
		{
			EditorGUI.BeginChangeCheck();
			m_inlineConservative.CustomDrawer( ref owner, ( x ) => { m_conservative = owner.EditorGUILayoutToggle( ConservativeStr, m_conservative ); }, ConservativeStr );
			if ( EditorGUI.EndChangeCheck() )
			{
				m_inlineConservative.IntValue = m_conservative ? 1 : 0;
				m_isDirty = true;
			}
		}

		public override void ReadFromString( ref uint index, ref string[] nodeParams )
		{
			bool validDataOnMeta = Convert.ToBoolean( nodeParams[ index++ ] );
			if ( validDataOnMeta )
			{
				m_inlineConservative.ReadFromString( ref index, ref nodeParams );
				m_conservative = m_inlineConservative.IntValue == 1;
			}
		}

		public override void WriteToString( ref string nodeInfo )
		{
			IOUtils.AddFieldValueToString( ref nodeInfo, m_validData );
			if ( m_validData )
			{
				m_inlineConservative.WriteToString( ref nodeInfo );
			}
		}

		public override string GenerateShaderData( bool isSubShader )
		{
			return ConservativeFormatStr + m_inlineConservative.GetValueOrProperty( m_conservative ? "True" : "False" );
		}

		public override void Destroy()
		{
			base.Destroy();
			m_inlineConservative = null;
		}

		public bool Conservative { get { return m_conservative; } }
		public InlineProperty ConservativeInlineProperty { get { return m_inlineConservative; } }
	}
}
