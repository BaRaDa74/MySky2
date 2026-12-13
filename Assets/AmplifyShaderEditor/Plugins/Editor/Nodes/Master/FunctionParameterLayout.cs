// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>
using System;
using UnityEngine;
using UnityEditor;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	// How a Function Input or Function Switch is laid out on the inspector of the Function nodes using it.
	[Serializable]
	[NoAutoStaticsCleanup]
	public sealed class FunctionParameterLayout
	{
		private const string FoldoutStr = "Layout";
		private static readonly GUIContent CategoryContent = new GUIContent( "Category", "Places this parameter in a collapsible section on the Function node inspector. Adjacent parameters with the same category share one section." );
		private static readonly GUIContent TooltipContent = new GUIContent( "Tooltip", "Shown when hovering this parameter on the Function node inspector." );
		private static readonly GUIContent SpaceBeforeContent = new GUIContent( "Space Before", "Adds a vertical space above this parameter on the Function node inspector." );

		[SerializeField]
		private string m_category = string.Empty;

		[SerializeField]
		private string m_tooltip = string.Empty;

		[SerializeField]
		private bool m_spaceBefore = false;

		private bool m_foldout = true;

		public void DrawGroup( UndoParentNode owner )
		{
			NodeUtils.DrawPropertyGroup( ref m_foldout, FoldoutStr, () => Draw( owner ) );
		}

		private void Draw( UndoParentNode owner )
		{
			m_category = owner.EditorGUILayoutTextField( CategoryContent, m_category );
			m_tooltip = owner.EditorGUILayoutTextField( TooltipContent, m_tooltip );
			m_spaceBefore = owner.EditorGUILayoutToggle( SpaceBeforeContent, m_spaceBefore );
		}

		public void ReadFromString( ref uint index, ref string[] nodeParams )
		{
			m_category = nodeParams[ index++ ];
			m_tooltip = nodeParams[ index++ ];
			m_spaceBefore = Convert.ToBoolean( nodeParams[ index++ ] );
		}

		public void WriteToString( ref string nodeInfo )
		{
			IOUtils.AddFieldValueToString( ref nodeInfo, m_category );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_tooltip );
			IOUtils.AddFieldValueToString( ref nodeInfo, m_spaceBefore );
		}

		public bool Foldout { get { return m_foldout; } set { m_foldout = value; } }
		public string Category { get { return m_category; } }
		public string Tooltip { get { return m_tooltip; } }
		public bool SpaceBefore { get { return m_spaceBefore; } }
	}
}
