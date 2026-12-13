using UnityEditor;
using UnityEngine;
using System;
using System.Collections.Generic;

namespace AmplifyShaderEditor
{
	[Serializable]
	public class PassVisibleOptionsItems
	{
		public bool Visible;
		public string Name;
		public int Idx = -1;
	}

	[Serializable]
	public class TemplatePassSelectorHelper
	{
		private const string Label = " Available Passes";
		private const string FoldoutKey = "TemplateAvailablePasses";

		[SerializeField]
		private PassVisibleOptionsItems[] m_currentPasses;

		[NonSerialized]
		private Dictionary<string, PassVisibleOptionsItems> m_currentPassesDict;

		[SerializeField]
		private int m_mainPassId;

		// Toggles read by position from a file older than 19915, held until the pass nodes can resolve them
		[NonSerialized]
		private bool[] m_legacyVisibility;

		public void CopyFrom( TemplatePassSelectorHelper from )
		{
			for( int i = 0; i < from.AvailablePasses.Length; i++ )
			{
				SetPassVisible( from.AvailablePasses[ i ].Name, from.AvailablePasses[ i ].Visible );
			}
		}

		public void Setup( TemplateSubShader subShader )
		{
			if( m_currentPasses == null )
			{
				m_currentPassesDict = new Dictionary<string, PassVisibleOptionsItems>();
				m_currentPasses = new PassVisibleOptionsItems[ subShader.Passes.Count ];
				for( int i = 0; i < m_currentPasses.Length; i++ )
				{
					if( subShader.Passes[ i ].IsMainPass )
						m_mainPassId = i;

					m_currentPasses[ i ] = new PassVisibleOptionsItems() { Name = subShader.Passes[ i ].PassNameContainer.Data, Visible = true, Idx = i };
					m_currentPassesDict.Add( m_currentPasses[ i ].Name, m_currentPasses[ i ] );
				}
			}
		}

		public void Clear()
		{
			m_currentPasses = null;

			if( m_currentPassesDict != null )
				m_currentPassesDict.Clear();

			m_currentPassesDict = null;
		}

		public void Reset()
		{
			m_legacyVisibility = null;
			if ( m_currentPasses == null )
			{
				return;
			}

			for ( int i = 0; i < m_currentPasses.Length; i++ )
			{
				m_currentPasses[ i ].Visible = true;
			}
		}

		public void Destroy()
		{
			m_currentPasses = null;

			if( m_currentPassesDict != null )
				m_currentPassesDict.Clear();

			m_currentPassesDict = null;
		}

		public void Draw( TemplateMultiPassMasterNode owner )
		{
			if( m_currentPasses.Length < 2 )
				return;

			bool foldout = NodeUtils.GetSessionFoldout( FoldoutKey, false );
			NodeUtils.DrawNestedPropertyGroup( ref foldout, Label, () =>
			{
				for( int i = 0; i < m_currentPasses.Length; i++ )
				{
					EditorGUI.BeginChangeCheck();
					m_currentPasses[ i ].Visible = owner.EditorGUILayoutToggleLeft( m_currentPasses[ i ].Name, m_currentPasses[ i ].Visible );
					if( EditorGUI.EndChangeCheck() )
					{
						owner.ContainerGraph.GetMultiPassMasterNodes( owner.LODIndex)[ m_currentPasses[ i ].Idx ].IsInvisible = !m_currentPasses[ i ].Visible;
					}

				}
				EditorGUILayout.Space();
			} );
			NodeUtils.SetSessionFoldout( FoldoutKey, foldout );
		}

		public void ReadFromString( ref uint index, ref string[] nodeParams )
		{
			int passAmount = Convert.ToInt32( nodeParams[ index++ ] );
			// @diogo: keyed by pass name so a template reorder or removal leaves each toggle on its own pass; older
			// files only hold the position, which ApplyLegacyVisibility maps back through each node's saved index
			bool byName = UIUtils.CurrentShaderVersion() >= 19915;
			m_legacyVisibility = byName ? null : new bool[ passAmount ];
			for( int i = 0; i < passAmount; i++ )
			{
				string passName = byName ? nodeParams[ index++ ] : string.Empty;
				bool value = Convert.ToBoolean( nodeParams[ index++ ] );
				if ( byName )
				{
					// @diogo: a node that was main when saved but no longer is still has to consume its fields
					if ( m_currentPasses != null )
					{
						SetPassVisible( passName, value );
					}
				}
				else
				{
					m_legacyVisibility[ i ] = value;
				}
			}
		}

		// Resolves toggles saved by position through the pass index each node carried in the file, so they
		// follow their pass even when the template has since reordered, inserted or dropped passes
		public void ApplyLegacyVisibility( List<TemplateMultiPassMasterNode> nodes, int subShaderIdx )
		{
			if ( m_legacyVisibility == null || m_currentPasses == null )
			{
				return;
			}

			for ( int i = 0; i < nodes.Count; i++ )
			{
				int savedPassIdx = nodes[ i ].SavedPassIdx;
				if ( !nodes[ i ].InvalidNode && nodes[ i ].SubShaderIdx == subShaderIdx && savedPassIdx >= 0 && savedPassIdx < m_legacyVisibility.Length )
				{
					SetPassVisible( nodes[ i ].OriginalPassName, m_legacyVisibility[ savedPassIdx ] );
				}
			}
			m_legacyVisibility = null;
		}

		public void WriteToString( ref string nodeInfo )
		{
			IOUtils.AddFieldValueToString( ref nodeInfo, m_currentPasses.Length );
			for( int i = 0; i < m_currentPasses.Length; i++ )
			{
				IOUtils.AddFieldValueToString( ref nodeInfo, m_currentPasses[ i ].Name );
				IOUtils.AddFieldValueToString( ref nodeInfo, m_currentPasses[ i ].Visible );
			}
		}

		public void SetPassVisible( string passName, bool visible )
		{
			bool refresh = false;
			if( m_currentPassesDict == null )
			{
				m_currentPassesDict = new Dictionary<string, PassVisibleOptionsItems>();
				refresh = true;
			}
			else if( m_currentPassesDict.Count != m_currentPasses.Length )
			{
				refresh = true;
			}

			if( refresh )
			{
				for( int i = 0; i < m_currentPasses.Length; i++ )
				{
					m_currentPassesDict.Add( m_currentPasses[ i ].Name, m_currentPasses[ i ] );
				}
			}

			if( m_currentPassesDict.ContainsKey( passName ) )
			{
				m_currentPassesDict[ passName ].Visible = visible;
			}
		}

		public int LastActivePass
		{
			get
			{
				if( m_currentPasses != null )
				{
					for( int i = m_currentPasses.Length - 1; i > -1; i-- )
					{
						if( m_currentPasses[ i ].Visible )
							return i;
					}
				}
				m_currentPasses[ m_mainPassId ].Visible = true;
				return m_mainPassId;
			}
		}
		public bool IsVisible( int passId ) { return m_currentPasses[ passId ].Visible; }
		public int PassCount { get { return ( m_currentPasses != null ) ? m_currentPasses.Length : 0; } }
		private PassVisibleOptionsItems[] AvailablePasses { get { return m_currentPasses; } }
	}
}
