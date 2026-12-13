// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using UnityEngine;
using UnityEditor;
using System;
using System.Linq;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	// A foldout of its own for the options of one additional options block.
	[Serializable]
	public class TemplateOptionsGroup
	{
		public string Name;
		public bool Closed;
	}

	[Serializable]
	[NoAutoStaticsCleanup]
	public class TemplateOptionsUIHelper
	{
		public struct ReadOptions
		{
			public string Name;
			public string Selection;
			public Int64 Timestamp;
		}
		private const string CustomOptionsLabel = " Custom Options";

		private bool m_isSubShader = false;

		[SerializeField]
		private List<TemplateOptionsGroup> m_groups = new List<TemplateOptionsGroup>();

		[SerializeField]
		private string m_passCustomOptionsLabel = CustomOptionsLabel;

		[SerializeField]
		private bool m_passCustomOptionsClosed = false;

		[SerializeField]
		private int m_passCustomOptionsSizeCheck = 0;

		[SerializeField]
		private List<TemplateOptionUIItem> m_passCustomOptionsUI = new List<TemplateOptionUIItem>();

		[NonSerialized]
		private Dictionary<string, TemplateOptionUIItem> m_passCustomOptionsUIDict = new Dictionary<string, TemplateOptionUIItem>();

		[NonSerialized]
		private TemplateMultiPassMasterNode m_owner;

		[NonSerialized]
		private List<ReadOptions> m_readOptions = null;

		[SerializeField]
		private List<TemplateOptionPortItem> m_passCustomOptionsPorts = new List<TemplateOptionPortItem>();

		public TemplateOptionsUIHelper( bool isSubShader )
		{
			m_isSubShader = isSubShader;
		}

		public void CopyOptionsValuesFrom( TemplateOptionsUIHelper origin )
		{
			for( int i = 0; i < origin.PassCustomOptionsUI.Count; i++ )
			{
				m_passCustomOptionsUI[ i ].CopyValuesFrom( origin.PassCustomOptionsUI[ i ] );
			}
		}

		public void Destroy()
		{
			for( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
			{
				m_passCustomOptionsUI[ i ].Destroy();
			}

			m_passCustomOptionsUI.Clear();
			m_passCustomOptionsUI = null;

			m_passCustomOptionsUIDict.Clear();
			m_passCustomOptionsUIDict = null;

			m_passCustomOptionsPorts.Clear();
			m_passCustomOptionsPorts = null;
		}

		public void DrawCustomOptions( TemplateMultiPassMasterNode owner )
		{
			m_owner = owner;

			if( m_passCustomOptionsUI.Count > 0 )
			{
				// @diogo: keyed by scope too, since the SubShader and Pass panels can show the same group at once
				string keyPrefix = m_isSubShader ? "TemplateSubShaderOptions." : "TemplatePassOptions.";
				if ( m_passCustomOptionsUI.Exists( ( x ) => string.IsNullOrEmpty( x.Options.Group ) ) )
				{
					string key = keyPrefix + "Custom";
					bool foldout = NodeUtils.GetSessionFoldout( key, !m_passCustomOptionsClosed );
					NodeUtils.DrawNestedPropertyGroup( ref foldout, m_passCustomOptionsLabel, DrawCustomOptionsBlock );
					NodeUtils.SetSessionFoldout( key, foldout );
				}
				for ( int i = 0; i < m_groups.Count; i++ )
				{
					TemplateOptionsGroup group = m_groups[ i ];
					string key = keyPrefix + "Group." + group.Name;
					bool foldout = NodeUtils.GetSessionFoldout( key, !group.Closed );
					NodeUtils.DrawNestedPropertyGroup( ref foldout, " " + group.Name, () => DrawGroupBlock( group ) );
					NodeUtils.SetSessionFoldout( key, foldout );
				}
			}
		}

		public void DrawCustomOptionsBlock()
		{
			float currWidth = EditorGUIUtility.labelWidth;
			float size = Mathf.Max( UIUtils.CurrentWindow.ParametersWindow.TransformedArea.width * 0.385f, 0 );
			EditorGUIUtility.labelWidth = size;
			for( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
			{
				if ( string.IsNullOrEmpty( m_passCustomOptionsUI[ i ].Options.Group ) )
				{
					m_passCustomOptionsUI[ i ].Draw( m_owner );
				}
			}
			EditorGUILayout.Space();
			EditorGUIUtility.labelWidth = currWidth;
		}

		// A group foldout: the variant count lines, the group's rows with the
		// multiplier each row removes, and a Reset button back to the template defaults.
		private void DrawGroupBlock( TemplateOptionsGroup group )
		{
			float currWidth = EditorGUIUtility.labelWidth;
			float size = Mathf.Max( UIUtils.CurrentWindow.ParametersWindow.TransformedArea.width * 0.385f, 0 );
			EditorGUIUtility.labelWidth = size;
			if ( m_isSubShader )
			{
				DrawVariantCount();
			}
			for ( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
			{
				TemplateOptionUIItem item = m_passCustomOptionsUI[ i ];
				if ( item.Options.Group != group.Name )
				{
					continue;
				}
				item.Draw( m_owner, RowMultiplier( item ) );
			}
			EditorGUILayout.Space();
			EditorGUILayout.BeginHorizontal();
			if ( m_isSubShader && TemplateMatchProject.Supports( m_owner.CurrentTemplate.SRPtype ) && !m_passCustomOptionsUI.Exists( ( x ) => x.Options.Group == group.Name && !x.Options.MatchProject ) )
			{
				if ( GUILayout.Button( MatchProjectContent ) )
				{
					MatchProject( m_owner, group.Name );
				}
			}
			if ( GUILayout.Button( "Reset" ) )
			{
				for ( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
				{
					TemplateOptionUIItem item = m_passCustomOptionsUI[ i ];
					if ( item.Options.Group == group.Name )
					{
						// @diogo: hidden rows change silently, their parent's cascade already accounts for them
						if ( item.IsVisible )
						{
							item.SetOptionFromUser( item.Options.DefaultOptionIndex );
						}
						else
						{
							item.CurrentOptionIdx = item.Options.DefaultOptionIndex;
						}
					}
				}
			}
			EditorGUILayout.EndHorizontal();
			EditorGUILayout.Space();
			EditorGUIUtility.labelWidth = currWidth;
		}

		private static readonly GUIContent MatchProjectContent = new GUIContent( "Match Project", "Unticks the features none of this project's pipeline assets can produce, reading the Graphics default and every Quality level. Only unticks, never ticks, and only when pressed.\nIn-house use: a shader distributed through the Asset Store must keep every feature its buyers may need." );

		// Unticks the group's visible toggle rows that Match Project reports as unsupported and reports the rest.
		public void MatchProject( TemplateMultiPassMasterNode owner, string groupName )
		{
			TemplateMatchProject.Result result = TemplateMatchProject.Evaluate( owner.CurrentTemplate.SRPtype );
			List<string> unticked = new List<string>();
			for ( int i = 0; i < result.Unsupported.Count; i++ )
			{
				string name = result.Unsupported[ i ];
				TemplateOptionUIItem item = m_passCustomOptionsUI.Find( ( x ) => x.Options.Group == groupName && x.Options.Name.Trim() == name );
				if ( item != null && item.IsVisible && item.Options.UIWidget == AseOptionsUIWidget.Toggle && item.CurrentOption != 0 )
				{
					item.SetOptionFromUser( 0 );
					unticked.Add( name );
				}
			}
			string summary = ( result.AssetCount == 0 ) ? "Match Project: no pipeline asset to read." :
				( unticked.Count == 0 ) ? "Match Project: every feature is used by the project's " + result.AssetCount + " pipeline asset(s)." :
				"Match Project unticked: " + string.Join( ", ", unticked ) + ".";
			UIUtils.ShowMessage( owner.UniqueId, summary );
			for ( int i = 0; i < result.Disagreements.Count; i++ )
			{
				UIUtils.ShowMessage( owner.UniqueId, "Match Project kept " + result.Disagreements[ i ] + ": the assets disagree.", MessageSeverity.Warning );
			}
			for ( int i = 0; i < result.Notes.Count; i++ )
			{
				UIUtils.ShowMessage( owner.UniqueId, "Match Project: " + result.Notes[ i ] );
			}
		}

		// "Variants  <floor> (up to <ceiling>)", each "full -> remaining" while the graph has unsaved edits,
		// summed over the passes with the per-pass table in the tooltip, and the graph's own keyword variants
		// from the last build against the Shader Variant Limit.
		private void DrawVariantCount()
		{
			string table = string.Empty;
			HashSet<string> stripped = new HashSet<string>();
			long stereo = TemplateVariantCount.StereoVariants( m_owner.CurrentTemplate.SRPtype );
			long floorFull = stereo;
			long floorLeft = stereo;
			long ceilingFull = stereo;
			long ceilingLeft = stereo;
			bool pendingBuild = false;
			long keywordVariants = 1;
			bool editing = m_owner.ContainerGraph.ParentWindow.ShaderIsModified;
			List<TemplateMultiPassMasterNode> nodes = m_owner.ContainerGraph.GetMultiPassMasterNodes( m_owner.LODIndex );
			for ( int i = 0; i < nodes.Count; i++ )
			{
				if ( !m_owner.PassSelector.IsVisible( i ) )
				{
					continue;
				}
				nodes[ i ].CollectStrippedKeywords( stripped );
				pendingBuild |= !nodes[ i ].HasBuildPragmas;
				keywordVariants = Math.Max( keywordVariants, nodes[ i ].KeywordVariants );
				long passFloorFull = TemplateVariantCount.PassVariants( nodes[ i ], null, true );
				long passFloorLeft = TemplateVariantCount.PassVariants( nodes[ i ], stripped, true );
				long passCeilingFull = TemplateVariantCount.PassVariants( nodes[ i ], null, false );
				long passCeilingLeft = TemplateVariantCount.PassVariants( nodes[ i ], stripped, false );
				floorFull += passFloorFull;
				floorLeft += passFloorLeft;
				ceilingFull += passCeilingFull;
				ceilingLeft += passCeilingLeft;
				table += "\n" + nodes[ i ].PassName + ": " + TemplateVariantCount.FormatRange( passFloorFull, passFloorLeft, editing ) + " (up to " + TemplateVariantCount.FormatRange( passCeilingFull, passCeilingLeft, editing ) + ")";
			}
			string count = TemplateVariantCount.FormatRange( floorFull, floorLeft, editing ) + " (up to " + TemplateVariantCount.FormatRange( ceilingFull, ceilingLeft, editing ) + ")" + ( pendingBuild ? " *" : string.Empty );
			string countTooltip = "First the variants every material of this shader compiles (multi_compile sets; the inspector's count with Skip unused shader_features on for one material), then the ceiling with every shader_feature combination in use (the inspector's count with that option off). Both cover the template, its options and the graph's own keywords from the last build, summed over the passes, before and after the features unticked below." + ( pendingBuild ? "\n* The graph's own keyword sets join the count after the next build." : string.Empty ) + table;
			EditorGUILayout.LabelField( new GUIContent( "Variants", countTooltip ), new GUIContent( count, countTooltip ) );

			bool enforced = Preferences.Project.EnforceShaderVariantLimit;
			bool over = enforced && keywordVariants > Preferences.Project.ShaderVariantLimit;
			string limit = enforced ? " / " + TemplateVariantCount.Format( Preferences.Project.ShaderVariantLimit ) + " limit" : string.Empty;
			Color cachedColor = GUI.contentColor;
			if ( over )
			{
				GUI.contentColor = Color.red;
			}
			string limitTooltip = "Variants from the graph's own Static Switch keywords in the largest pass and stage, as of the last build, against the Shader Variant Limit under Preferences > Amplify Shader Editor > Project.";
			EditorGUILayout.LabelField( new GUIContent( "Keyword variants", limitTooltip ), new GUIContent( TemplateVariantCount.Format( keywordVariants ) + limit, limitTooltip ) );
			GUI.contentColor = cachedColor;
		}

		// "xN" for the variants the row's StripKeywords lines remove from the pass they hit hardest.
		private string RowMultiplier( TemplateOptionUIItem item )
		{
			string suffix = string.Empty;
			double factor = 1;
			HashSet<string> keywords = new HashSet<string>();
			TemplateActionItemGrid.TemplateActionItemRow[] rows = item.Options.ActionsPerOption.Rows;
			for ( int r = 0; r < rows.Length; r++ )
			{
				keywords.Clear();
				string passNames = null;
				for ( int a = 0; a < rows[ r ].Columns.Length; a++ )
				{
					TemplateActionItem action = rows[ r ].Columns[ a ];
					if ( action.ActionType == AseOptionsActionType.StripKeywords )
					{
						keywords.UnionWith( action.ActionData.Split( TemplateHelperFunctions.PragmaKeywordSeparators, StringSplitOptions.RemoveEmptyEntries ) );
						passNames = action.PassName;
					}
				}
				if ( keywords.Count > 0 )
				{
					factor = Math.Max( factor, StripFactor( keywords, passNames ) );
				}
			}
			if ( factor > 1.01 )
			{
				suffix = "x" + factor.ToString( "0.#" );
			}
			return suffix;
		}

		// Largest ratio, over the passes a StripKeywords line names (all of them without a pass column on
		// a subshader block, the owner's pass on a pass block), between the pass's variants and what is
		// left once only these keywords are stripped.
		private double StripFactor( HashSet<string> keywords, string passNames )
		{
			double factor = 1;
			List<TemplateMultiPassMasterNode> nodes = new List<TemplateMultiPassMasterNode>();
			if ( !string.IsNullOrEmpty( passNames ) )
			{
				string[] names = passNames.Split( ',' );
				for ( int i = 0; i < names.Length; i++ )
				{
					TemplateMultiPassMasterNode passNode = m_owner.ContainerGraph.GetMasterNodeOfPass( names[ i ], m_owner.LODIndex );
					if ( passNode != null )
					{
						nodes.Add( passNode );
					}
				}
			}
			else if ( m_isSubShader )
			{
				nodes.AddRange( m_owner.ContainerGraph.GetMultiPassMasterNodes( m_owner.LODIndex ) );
			}
			else
			{
				nodes.Add( m_owner );
			}
			for ( int i = 0; i < nodes.Count; i++ )
			{
				long full = TemplateVariantCount.PassVariants( nodes[ i ], null, true );
				long left = TemplateVariantCount.PassVariants( nodes[ i ], keywords, true );
				factor = Math.Max( factor, ( double )full / left );
			}
			return factor;
		}

		private InputPort MatchInputPortForTemplateAction( TemplateMultiPassMasterNode passMasterNode, TemplateActionItem action )
		{
			InputPort port;
			if ( action.ActionDataIdx > -1 )
			{
				port = passMasterNode.GetInputPortByUniqueId( action.ActionDataIdx );
			}
			else
			{
				// @diogo: hacky.. but it'll have to do, for crude backwards compatibility
				if ( action.ActionData.StartsWith( "_" ) )
				{
					port = passMasterNode.GetInputPortByExternalLinkId( action.ActionData );
				}
				else
				{
					port = passMasterNode.GetInputPortByName( action.ActionData );
				}
			}
			return port;
		}

		private bool TestActionItemConditional( TemplateActionItem actionItem, TemplateActionItemConditional conditional )
		{
			bool succeeded = true;
			if ( conditional != null && conditional.IsValid )
			{
				TemplateOptionUIItem referenceItem = m_passCustomOptionsUI.Find( x => ( x.Options.Name.Equals( conditional.Option ) ) );
				if ( referenceItem != null )
				{
					bool equal = conditional.Value.Equals( referenceItem.Options.Options[ referenceItem.CurrentOption ] );
					if ( conditional.Condition == TemplateActionItemConditional.Conditional.Equal )
					{
						succeeded = equal;
					}
					else if ( conditional.Condition == TemplateActionItemConditional.Conditional.NotEqual )
					{
						succeeded = !equal;
					}
				}
			}
			return succeeded;
		}

		// During shader load the per-pass option cascade can run before every pass has an instantiated
		// master node (e.g. a shader saved before new passes were added to the template); those are
		// reconciled by the deferred options refresh. Only warn when the pass is genuinely missing from
		// the template definition, which points to an actual authoring typo.
		private void LogMissingPass( TemplateMultiPassMasterNode owner, TemplateActionItem action )
		{
			if ( owner.CurrentTemplate != null && owner.CurrentTemplate.ContainsPass( action.PassName ) )
			{
				return;
			}
			Debug.LogFormat( "Could not find pass {0} for action {1} '{2}' on template {3}", action.PassName, action.ActionType, action.ActionData, owner.CurrentTemplate.DefaultShaderName );
		}

		public void OnCustomOptionSelected( bool actionFromUser, bool isRefreshing, bool invertAction, TemplateMultiPassMasterNode owner, TemplateOptionUIItem uiItem, int recursionLevel, params TemplateActionItem[] validActions )
		{
			uiItem.CheckOnExecute = false;
			for( int i = 0; i < validActions.Length; i++ )
			{
				// @diogo: test option conditional before continuing
				if ( !TestActionItemConditional( validActions[ i ], validActions[ i ].OptionConditional ) )
				{
					continue;
				}

				// @diogo: test action conditional before continuing
				if ( !TestActionItemConditional( validActions[ i ], validActions[ i ].ActionConditional ) )
				{
					continue;
				}

				AseOptionsActionType actionType = validActions[ i ].ActionType;
				if( invertAction )
				{
					if( !TemplateOptionsToolsHelper.InvertAction( validActions[ i ].ActionType, ref actionType ) )
					{
						continue;
					}
				}

				switch( actionType )
				{
					case AseOptionsActionType.RefreshOption:
					{
						if ( !uiItem.IsVisible || recursionLevel > 0 )
							break;

						TemplateOptionUIItem item = m_passCustomOptionsUI.Find( x => ( x.Options.Name.Equals( validActions[ i ].ActionData ) ) );
						if ( item != null )
						{
							item.Update( recursionLevel + 1, isRefreshing );
						}
						else
						{
							Debug.LogFormat( "Could not find Option {0} for action '{1}' on template {2}", validActions[ i ].ActionData, validActions[ i ].ActionType, owner.CurrentTemplate.DefaultShaderName );
						}
					}
					break;
					case AseOptionsActionType.ShowOption:
					{
						TemplateOptionUIItem item = m_passCustomOptionsUI.Find( x => ( x.Options.Name.Equals( validActions[ i ].ActionData ) ) );
						if( item != null )
						{
							if( isRefreshing )
							{
								string optionId = validActions[ i ].PassName + validActions[ i ].ActionData + "Option";
								TemplatesManager.Instance.SetOptionsValue( optionId, true );
							}

							// this prevents options from showing up when loading by checking if they were hidden by another option
							// it works on the assumption that an option that may possible hide this one is checked first
							if( !isRefreshing )
								item.IsVisible = true;
							else if( item.WasVisible )
								item.IsVisible = true;

							if( !invertAction && validActions[ i ].ActionDataIdx > -1 )
								item.CurrentOption = validActions[ i ].ActionDataIdx;

							item.CheckEnDisable( actionFromUser, isRefreshing );
						}
						else
						{
							Debug.LogFormat( "Could not find Option {0} for action '{1}' on template {2}", validActions[ i ].ActionData, validActions[ i ].ActionType, owner.CurrentTemplate.DefaultShaderName );
						}
					}
					break;
					case AseOptionsActionType.HideOption:
					{
						TemplateOptionUIItem item = m_passCustomOptionsUI.Find( x => ( x.Options.Name.Equals( validActions[ i ].ActionData ) ) );
						if( item != null )
						{
							bool flag = false;
							if( isRefreshing )
							{
								string optionId = validActions[ i ].PassName + validActions[ i ].ActionData + "Option";
								flag = TemplatesManager.Instance.SetOptionsValue( optionId, false );

								// @diogo: a hidden driver's disable cascade must force its child hidden; the accumulator's
								// "show wins" bias would otherwise keep e.g. _TessValue visible after Tessellation is turned
								// off, because the Type sub-option showed it earlier in the timestamp-ordered replay
								if( !uiItem.IsVisible )
								{
									flag = false;
								}
							}

							item.IsVisible = false || flag;
							if( !invertAction && validActions[ i ].ActionDataIdx > -1 )
								item.CurrentOption = validActions[ i ].ActionDataIdx;

							item.CheckEnDisable( actionFromUser, isRefreshing );
						}
						else
						{
							Debug.LogFormat( "Could not find Option {0} for action '{1}' on template {2}", validActions[ i ].ActionData, validActions[ i ].ActionType, owner.CurrentTemplate.DefaultShaderName );
						}
					}
					break;
					case AseOptionsActionType.SetOption:
					{
						if( !uiItem.IsVisible )
							break;

						TemplateOptionUIItem item = m_passCustomOptionsUI.Find( x => ( x.Options.Name.Equals( validActions[ i ].ActionData ) ) );
						if( item != null )
						{
							item.CurrentOption = validActions[ i ].ActionDataIdx;
							item.Update( recursionLevel, isRefreshing );
						}
						else
						{
							Debug.LogFormat( "Could not find Option {0} for action '{1}' on template {2}", validActions[ i ].ActionData, validActions[ i ].ActionType, owner.CurrentTemplate.DefaultShaderName );
						}
					}
					break;
					case AseOptionsActionType.HidePort:
					{
						TemplateMultiPassMasterNode passMasterNode = owner;
						if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName,owner.LODIndex );
						}

						if( passMasterNode != null )
						{
							InputPort port = MatchInputPortForTemplateAction( passMasterNode, validActions[ i ] );
							if( port != null )
							{
								if( isRefreshing )
								{
									string optionId = validActions[ i ].PassName + port.Name;
									TemplatesManager.Instance.SetOptionsValue( optionId, port.IsConnected );
									port.Visible = port.IsConnected;
									TemplatesManager.Instance.SetPortShownOnRefresh( port, false );
								}
								else
								{
									port.Visible = false;
								}
								passMasterNode.SizeIsDirty = true;
							}
							else
							{
								Debug.LogFormat( "Could not find port {0},{1} for action '{2}' on template {3}", validActions[ i ].ActionDataIdx, validActions[ i ].ActionData, validActions[ i ].ActionType, owner.CurrentTemplate.DefaultShaderName );
							}
						}
						else
						{
							LogMissingPass( owner, validActions[ i ] );
						}
					}
					break;
					case AseOptionsActionType.ShowPort:
					{
						if( !uiItem.IsVisible )
							break;

						TemplateMultiPassMasterNode passMasterNode = owner;
						if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
						}

						if( passMasterNode != null )
						{
							InputPort port = MatchInputPortForTemplateAction( passMasterNode, validActions[ i ] );
							if( port != null )
							{
								if( isRefreshing )
								{
									string optionId = validActions[ i ].PassName + port.Name;
									TemplatesManager.Instance.SetOptionsValue( optionId, true );
									TemplatesManager.Instance.SetPortShownOnRefresh( port, true );
								}

								port.Visible = true;
								passMasterNode.SizeIsDirty = true;
							}
							else
							{
								Debug.LogFormat( "Could not find port {0},{1} for action '{2}' on template {3}", validActions[ i ].ActionDataIdx, validActions[ i ].ActionData, validActions[ i ].ActionType, owner.CurrentTemplate.DefaultShaderName );
							}
						}
						else
						{
							LogMissingPass( owner, validActions[ i ] );
						}
					}
					break;
					case AseOptionsActionType.SetPortName:
					{
						if( !uiItem.IsVisible )
							break;

						TemplateMultiPassMasterNode passMasterNode = owner;
						if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
						}

						if( passMasterNode != null )
						{
							InputPort port = MatchInputPortForTemplateAction( passMasterNode, validActions[ i ] );
							if( port != null )
							{
								port.Name = validActions[ i ].ActionData2;
								passMasterNode.SizeIsDirty = true;
							}
							else
							{
								Debug.LogFormat( "Could not find port {0},{1} for action '{2}' on template {3}", validActions[ i ].ActionData, validActions[ i ].ActionType, validActions[ i ].ActionData, owner.CurrentTemplate.DefaultShaderName );
							}
						}
						else
						{
							LogMissingPass( owner, validActions[ i ] );
						}
					}
					break;
					case AseOptionsActionType.SetDefine:
					{
						if( !uiItem.IsVisible )
						{
							uiItem.CheckOnExecute = true;
							break;
						}

						//Debug.Log( "DEFINE " + validActions[ i ].ActionData );
						if( validActions[ i ].AllPasses )
						{
							string actionData = validActions[ i ].ActionData;
							string defineValue = string.Empty;
							bool isPragma = false;
							if( actionData.StartsWith( "pragma" ) )
							{
								defineValue = "#" + actionData;
								isPragma = true;
							}
							else
							{
								defineValue = "#define " + validActions[ i ].ActionData;
							}
							if( isRefreshing )
							{
								TemplatesManager.Instance.SetOptionsValue( defineValue, true );
							}
							List<TemplateMultiPassMasterNode> nodes = owner.ContainerGraph.GetMultiPassMasterNodes( owner.LODIndex );
							int count = nodes.Count;
							for( int nodeIdx = 0; nodeIdx < count; nodeIdx++ )
							{
								nodes[ nodeIdx ].OptionsDefineContainer.AddDirective( defineValue, false, isPragma );
							}
						}
						else if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							TemplateMultiPassMasterNode passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
							if( passMasterNode != null )
							{
								string actionData = validActions[ i ].ActionData;
								string defineValue = string.Empty;
								bool isPragma = false;
								if( actionData.StartsWith( "pragma" ) )
								{
									defineValue = "#" + actionData;
									isPragma = true;
								}
								else
								{
									defineValue = "#define " + validActions[ i ].ActionData;
								}
								if( isRefreshing )
								{
									string optionsId = validActions[ i ].PassName + defineValue;
									TemplatesManager.Instance.SetOptionsValue( optionsId, true );
								}
								passMasterNode.OptionsDefineContainer.AddDirective( defineValue, false, isPragma );
							}
							else
							{
								LogMissingPass( owner, validActions[ i ] );
							}
						}
						else
						{
							uiItem.CheckOnExecute = true;
						}
					}
					break;
					case AseOptionsActionType.RemoveDefine:
					{
						//Debug.Log( "UNDEFINE " + validActions[ i ].ActionData );
						if( validActions[ i ].AllPasses )
						{
							string actionData = validActions[ i ].ActionData;
							string defineValue = string.Empty;
							if( actionData.StartsWith( "pragma" ) )
							{
								defineValue = "#" + actionData;
							}
							else
							{
								defineValue = "#define " + validActions[ i ].ActionData;
							}

							bool flag = false;
							if( isRefreshing )
							{
								flag = TemplatesManager.Instance.SetOptionsValue( defineValue, false );
							}

							if( !flag )
							{
								List<TemplateMultiPassMasterNode> nodes = owner.ContainerGraph.GetMultiPassMasterNodes( owner.LODIndex );
								int count = nodes.Count;
								for( int nodeIdx = 0; nodeIdx < count; nodeIdx++ )
								{
									nodes[ nodeIdx ].OptionsDefineContainer.RemoveDirective( defineValue );
								}
							}
						}
						else if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							TemplateMultiPassMasterNode passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
							if( passMasterNode != null )
							{
								string actionData = validActions[ i ].ActionData;
								string defineValue = string.Empty;
								if( actionData.StartsWith( "pragma" ) )
								{
									defineValue = "#" + actionData;
								}
								else
								{
									defineValue = "#define " + validActions[ i ].ActionData;
								}
								bool flag = false;
								if( isRefreshing )
								{
									string optionId = validActions[ i ].PassName + defineValue;
									flag = TemplatesManager.Instance.SetOptionsValue( optionId, false );
								}
								if( !flag )
								{
									passMasterNode.OptionsDefineContainer.RemoveDirective( defineValue );
								}
							}
							else
							{
								LogMissingPass( owner, validActions[ i ] );
							}
						}
						else
						{
							uiItem.CheckOnExecute = false;
						}
					}
					break;
					case AseOptionsActionType.SetUndefine:
					{
						if( !uiItem.IsVisible )
						{
							uiItem.CheckOnExecute = true;
							break;
						}

						if( validActions[ i ].AllPasses )
						{
							string defineValue = "#undef " + validActions[ i ].ActionData;
							if( isRefreshing )
							{
								TemplatesManager.Instance.SetOptionsValue( defineValue, true );
							}
							List<TemplateMultiPassMasterNode> nodes = owner.ContainerGraph.GetMultiPassMasterNodes(owner.LODIndex);
							int count = nodes.Count;
							for( int nodeIdx = 0; nodeIdx < count; nodeIdx++ )
							{
								nodes[ nodeIdx ].OptionsDefineContainer.AddDirective( defineValue, false );
							}
						}
						else if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							TemplateMultiPassMasterNode passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
							if( passMasterNode != null )
							{
								string defineValue = "#undef " + validActions[ i ].ActionData;
								if( isRefreshing )
								{
									string optionsId = validActions[ i ].PassName + defineValue;
									TemplatesManager.Instance.SetOptionsValue( optionsId, true );
								}
								passMasterNode.OptionsDefineContainer.AddDirective( defineValue, false );
							}
							else
							{
								LogMissingPass( owner, validActions[ i ] );
							}
						}
						else
						{
							uiItem.CheckOnExecute = true;
						}
					}
					break;
					case AseOptionsActionType.RemoveUndefine:
					{
						if( validActions[ i ].AllPasses )
						{
							string defineValue = "#undef " + validActions[ i ].ActionData;
							bool flag = false;
							if( isRefreshing )
							{
								flag = TemplatesManager.Instance.SetOptionsValue( defineValue, false );
							}

							if( !flag )
							{
								List<TemplateMultiPassMasterNode> nodes = owner.ContainerGraph.GetMultiPassMasterNodes( owner.LODIndex );
								int count = nodes.Count;
								for( int nodeIdx = 0; nodeIdx < count; nodeIdx++ )
								{
									nodes[ nodeIdx ].OptionsDefineContainer.RemoveDirective( defineValue );
								}
							}
						}
						else if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							TemplateMultiPassMasterNode passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
							if( passMasterNode != null )
							{
								bool flag = false;
								string defineValue = "#undef " + validActions[ i ].ActionData;
								if( isRefreshing )
								{
									string optionId = validActions[ i ].PassName + defineValue;
									flag = TemplatesManager.Instance.SetOptionsValue( optionId, false );
								}

								if( !flag )
								{
									passMasterNode.OptionsDefineContainer.RemoveDirective( defineValue );
								}
							}
							else
							{
								LogMissingPass( owner, validActions[ i ] );
							}
						}
						else
						{
							uiItem.CheckOnExecute = false;
						}
					}
					break;
					case AseOptionsActionType.StripKeywords:
					{
						// @diogo: declarative, read back from the current selections at build time by CollectStrippedKeywords
					}
					break;
					case AseOptionsActionType.ExcludePass:
					{
						string optionId = validActions[ i ].ActionData + "Pass";
						//bool flag = isRefreshing ? TemplatesManager.Instance.SetOptionsValue( optionId, false ) : false;
						//if( !flag )
						//	owner.SetPassVisible( validActions[ i ].ActionData, false );
						TemplatesManager.Instance.SetOptionsValue( optionId , false ) ;
						owner.SetPassVisible( validActions[ i ].ActionData , false );
					}
					break;


					case AseOptionsActionType.IncludePass:
					{
						// @diogo: the disable row describes the hidden state, so its include must run even though the
						// item is already hidden when CheckEnDisable fires it (URP 17 Lit SSR Contribute Transparent)
						if( !uiItem.IsVisible && !uiItem.IsDisableRow( validActions ) )
							break;

						// @diogo: on refresh the saved Available Passes selection wins over the option's include
						if( isRefreshing )
						{
							break;
						}

						string optionId = validActions[ i ].ActionData + "Pass";
						TemplatesManager.Instance.SetOptionsValue( optionId, true );
						owner.SetPassVisible( validActions[ i ].ActionData, true );
					}
					break;
					case AseOptionsActionType.SetPropertyOnPass:
					{
						//Debug.Log( "PASSPROP " + validActions[ i ].ActionData );
						//Refresh happens on hotcode reload and shader load and in those situation
						// The property own serialization handles its setup
						if( isRefreshing && ( !owner.ApplyOptionPropertyActionsOnRefresh || !uiItem.IsVisible ) )
							continue;

						if( !string.IsNullOrEmpty( validActions[ i ].PassName ) )
						{
							TemplateMultiPassMasterNode passMasterNode = owner.ContainerGraph.GetMasterNodeOfPass( validActions[ i ].PassName, owner.LODIndex );
							if( passMasterNode != null )
							{
								passMasterNode.SetPropertyActionFromItem( actionFromUser, passMasterNode.PassModule, validActions[ i ] );
							}
							else
							{
								LogMissingPass( owner, validActions[ i ] );
							}
						}
						else
						{
							owner.SetPropertyActionFromItem( actionFromUser, owner.PassModule, validActions[ i ] );
						}
					}
					break;
					case AseOptionsActionType.SetPropertyOnSubShader:
					{
						//Refresh happens on hotcode reload and shader load and in those situation
						// The property own serialization handles its setup
						if( isRefreshing && ( !owner.ApplyOptionPropertyActionsOnRefresh || !uiItem.IsVisible ) )
							continue;

						owner.SetPropertyActionFromItem( actionFromUser, owner.SubShaderModule, validActions[ i ] );
					}
					break;
					case AseOptionsActionType.SetShaderProperty:
					{
						//This action is only check when shader is compiled over
						//the TemplateMultiPassMasterNode via the on CheckPropertyChangesOnOptions() method
					}
					break;
					case AseOptionsActionType.ExcludeAllPassesBut:
					{
						//This action is only check when shader is compiled over
						//the TemplateMultiPassMasterNode via the on CheckExcludeAllPassOptions() method
					}
					break;
					case AseOptionsActionType.SetMaterialProperty:
					{
						if( isRefreshing )
							continue;

						if( !uiItem.IsVisible )
							break;

						if( owner.ContainerGraph.CurrentMaterial != null )
						{
							string prop = validActions[ i ].ActionData;
							if( owner.ContainerGraph.CurrentMaterial.HasProperty( prop ) )
							{
								if( uiItem.Options.UIWidget == AseOptionsUIWidget.Float || uiItem.Options.UIWidget == AseOptionsUIWidget.FloatRange )
									owner.ContainerGraph.CurrentMaterial.SetFloat( prop, uiItem.CurrentFieldValue );
								else
									owner.ContainerGraph.CurrentMaterial.SetInt( prop, (int)uiItem.CurrentFieldValue );

								if( MaterialInspector.Instance != null )
									MaterialInspector.Instance.Repaint();
							}
						}
					}
					break;
				}
			}
		}

		public void SetupCustomOptionsFromTemplate( TemplateMultiPassMasterNode owner, bool newTemplate )
		{
			TemplateOptionsContainer customOptionsContainer = m_isSubShader ? owner.SubShader.CustomOptionsContainer : owner.Pass.CustomOptionsContainer;

			if( !newTemplate && customOptionsContainer.BodyLength == m_passCustomOptionsSizeCheck )
			{
				for( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
				{
					if( m_passCustomOptionsUI[ i ].EmptyEvent )
					{
						if( m_isSubShader )
						{
							m_passCustomOptionsUI[ i ].OnActionPerformedEvt += owner.OnCustomSubShaderOptionSelected;
						}
						else
						{
							m_passCustomOptionsUI[ i ].OnActionPerformedEvt += owner.OnCustomPassOptionSelected;
						}
					}
				}
				return;
			}

			m_passCustomOptionsLabel = string.IsNullOrEmpty( customOptionsContainer.Name ) ? CustomOptionsLabel : " " + customOptionsContainer.Name;
			m_passCustomOptionsClosed = customOptionsContainer.FoldoutClosed;

			for( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
			{
				m_passCustomOptionsUI[ i ].Destroy();
			}

			m_passCustomOptionsUI.Clear();
			m_passCustomOptionsUIDict.Clear();
			m_passCustomOptionsPorts.Clear();
			m_groups.Clear();

			if( customOptionsContainer.Enabled )
			{
				m_passCustomOptionsSizeCheck = customOptionsContainer.BodyLength;
				for( int i = 0; i < customOptionsContainer.Options.Length; i++ )
				{
					switch( customOptionsContainer.Options[ i ].Type )
					{
						case AseOptionsType.Option:
						{
							TemplateOptionUIItem item = new TemplateOptionUIItem( customOptionsContainer.Options[ i ] );
							if( m_isSubShader )
							{
								item.OnActionPerformedEvt += owner.OnCustomSubShaderOptionSelected;
							}
							else
							{
								item.OnActionPerformedEvt += owner.OnCustomPassOptionSelected;
							}

							m_passCustomOptionsUI.Add( item );
							m_passCustomOptionsUIDict.Add( customOptionsContainer.Options[ i ].Id, item );

							string group = customOptionsContainer.Options[ i ].Group;
							if ( !string.IsNullOrEmpty( group ) && !m_groups.Exists( ( x ) => x.Name == group ) )
							{
								m_groups.Add( new TemplateOptionsGroup() { Name = group, Closed = customOptionsContainer.ClosedGroups.Contains( group ) } );
							}
						}
						break;
						case AseOptionsType.Port:
						{
							TemplateOptionPortItem item = new TemplateOptionPortItem( owner, customOptionsContainer.Options[ i ] );
							m_passCustomOptionsPorts.Add( item );
							//if( m_isSubShader )
							//{
							//	if( string.IsNullOrEmpty( customOptionsContainer.Options[ i ].Id ) )
							//	{
							//		//No pass name selected. inject on all passes
							//		TemplateOptionPortItem item = new TemplateOptionPortItem( owner, customOptionsContainer.Options[ i ] );
							//		m_passCustomOptionsPorts.Add( item );
							//	}
							//	else if( customOptionsContainer.Options[ i ].Id.Equals( owner.PassName ) )
							//	{
							//		TemplateOptionPortItem item = new TemplateOptionPortItem( owner, customOptionsContainer.Options[ i ] );
							//		m_passCustomOptionsPorts.Add( item );
							//	}
							//}
							//else
							//{
							//	TemplateOptionPortItem item = new TemplateOptionPortItem( owner, customOptionsContainer.Options[ i ] );
							//	m_passCustomOptionsPorts.Add( item );
							//}
						}
						break;
						case AseOptionsType.Field:
						{
							TemplateOptionUIItem item = new TemplateOptionUIItem( customOptionsContainer.Options[ i ] );
							if( m_isSubShader )
							{
								item.OnActionPerformedEvt += owner.OnCustomSubShaderOptionSelected;
							}
							else
							{
								item.OnActionPerformedEvt += owner.OnCustomPassOptionSelected;
							}

							m_passCustomOptionsUI.Add( item );
							m_passCustomOptionsUIDict.Add( customOptionsContainer.Options[ i ].Id, item );
						}
						break;
					}
				}
			}
			else
			{
				m_passCustomOptionsSizeCheck = 0;
			}
		}

		// Adds to keywords every keyword the current selections strip from the named pass: a visible option
		// contributes the StripKeywords lines of its selected value, a hidden one those of its disable value.
		// Subshader lines without a pass column apply to every pass; pass-block lines to their own pass.
		public void CollectStrippedKeywords( string passName, HashSet<string> keywords )
		{
			for ( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
			{
				TemplateOptionUIItem uiItem = m_passCustomOptionsUI[ i ];
				int selection = uiItem.IsVisible ? uiItem.CurrentOption : uiItem.Options.DisableIdx;
				if ( selection < 0 )
				{
					continue;
				}
				TemplateActionItem[] actions = uiItem.Options.ActionsPerOption[ selection ];
				for ( int j = 0; j < actions.Length; j++ )
				{
					TemplateActionItem action = actions[ j ];
					if ( action.ActionType != AseOptionsActionType.StripKeywords ||
						!TestActionItemConditional( action, action.OptionConditional ) ||
						!TestActionItemConditional( action, action.ActionConditional ) )
					{
						continue;
					}
					bool applies = string.IsNullOrEmpty( action.PassName ) || Array.IndexOf( action.PassName.Split( ',' ), passName ) >= 0;
					if ( applies )
					{
						keywords.UnionWith( action.ActionData.Split( TemplateHelperFunctions.PragmaKeywordSeparators, StringSplitOptions.RemoveEmptyEntries ) );
					}
				}
			}
		}

		public void SetCustomOptionsInfo( TemplateMultiPassMasterNode masterNode, ref MasterNodeDataCollector dataCollector )
		{
			if( masterNode == null )
				return;

			for( int i = 0; i < m_passCustomOptionsUI.Count; i++ )
			{
				m_passCustomOptionsUI[ i ].FillDataCollector( ref dataCollector );
			}

			for( int i = 0; i < m_passCustomOptionsPorts.Count; i++ )
			{
				m_passCustomOptionsPorts[ i ].FillDataCollector( masterNode, ref dataCollector );
			}
		}

		public void CheckImediateActionsForPort( TemplateMultiPassMasterNode masterNode , int portId )
		{
			for( int i = 0; i < m_passCustomOptionsPorts.Count; i++ )
			{
				m_passCustomOptionsPorts[ i ].CheckImediateActionsForPort( masterNode, portId );
			}
		}

		public void SetSubShaderCustomOptionsPortsInfo( TemplateMultiPassMasterNode masterNode, ref MasterNodeDataCollector dataCollector  )
		{
			if( masterNode == null )
				return;


			//for( int i = 0; i < m_passCustomOptionsPorts.Count; i++ )
			//{
			//	if( string.IsNullOrEmpty( m_passCustomOptionsPorts[ i ].Options.Id ) ||
			//		masterNode.PassUniqueName.Equals( m_passCustomOptionsPorts[ i ].Options.Id ) )
			//	{
			//		m_passCustomOptionsPorts[ i ].FillDataCollector( masterNode, ref dataCollector );
			//	}
			//}

			for( int i = 0; i < m_passCustomOptionsPorts.Count; i++ )
			{
				m_passCustomOptionsPorts[ i ].SubShaderFillDataCollector( masterNode, ref dataCollector );
			}
		}

		public void RefreshCustomOptionsDict()
		{
			if( m_passCustomOptionsUIDict.Count != m_passCustomOptionsUI.Count )
			{
				m_passCustomOptionsUIDict.Clear();
				int count = m_passCustomOptionsUI.Count;
				for( int i = 0; i < count; i++ )
				{
					m_passCustomOptionsUIDict.Add( m_passCustomOptionsUI[ i ].Options.Id, m_passCustomOptionsUI[ i ] );
				}
			}
		}

		public void ReadFromString( ref uint index, ref string[] nodeParams )
		{
			RefreshCustomOptionsDict();
			int savedOptions = Convert.ToInt32( nodeParams[ index++ ] );
			m_readOptions = new List<ReadOptions>();
			for( int i = 0; i < savedOptions; i++ )
			{
				string optionName = nodeParams[ index++ ];

				// @diogo: In cases like "Category,InvertActionOnDeselection", the actual name should only be the first
				//        part, to avoid conflicts with the template definition.
				optionName = optionName.Split( TemplateOptionsToolsHelper.OptionsDataSeparator )[ 0 ];

				string optionSelection = nodeParams[ index++ ];
				Int64 optionTimestamp = ( UIUtils.CurrentShaderVersion() > 18929 ) ? Convert.ToInt64( nodeParams[ index++ ] ):0;
				m_readOptions.Add( new ReadOptions() { Name = optionName , Selection = optionSelection , Timestamp = optionTimestamp });

			}
		}

		// Takes over selections another node read from the file, to be applied by this one's SetReadOptions
		public void CopyReadOptionsFrom( TemplateOptionsUIHelper other )
		{
			m_readOptions = ( other.m_readOptions != null ) ? new List<ReadOptions>( other.m_readOptions ) : null;
		}

		public void WriteToString( ref string nodeInfo )
		{
			int optionsCount = m_passCustomOptionsUI.Count;
			IOUtils.AddFieldValueToString( ref nodeInfo , optionsCount );
			for( int i = 0 ; i < optionsCount ; i++ )
			{
				IOUtils.AddFieldValueToString( ref nodeInfo , m_passCustomOptionsUI[ i ].Options.Id );
				if( m_passCustomOptionsUI[ i ].Options.Type == AseOptionsType.Field )
					IOUtils.AddFieldValueToString( ref nodeInfo , m_passCustomOptionsUI[ i ].FieldValue.WriteToSingle() );
				else
					IOUtils.AddFieldValueToString( ref nodeInfo , m_passCustomOptionsUI[ i ].CurrentOption );

				IOUtils.AddFieldValueToString( ref nodeInfo , m_passCustomOptionsUI[ i ].LastClickedTimestamp );
			}

		}

		// Moves selections saved under an option's old id (template Upgrade lines) onto the option that replaced it
		private void UpgradeReadOptions()
		{
			RefreshCustomOptionsDict();
			for ( int i = m_readOptions.Count - 1; i >= 0; i-- )
			{
				string name = m_readOptions[ i ].Name;
				if ( m_passCustomOptionsUIDict.ContainsKey( name ) )
				{
					continue;
				}

				TemplateOptionsItem target = null;
				TemplateOptionUpgrade upgrade = null;
				for ( int j = 0; j < m_passCustomOptionsUI.Count && upgrade == null; j++ )
				{
					List<TemplateOptionUpgrade> upgrades = m_passCustomOptionsUI[ j ].Options.Upgrades;
					if ( upgrades != null )
					{
						upgrade = upgrades.Find( u => u.OldId.Equals( name ) );
						target = m_passCustomOptionsUI[ j ].Options;
					}
				}

				if ( upgrade == null )
				{
					continue;
				}

				string selection = m_readOptions[ i ].Selection;
				if ( target.Type != AseOptionsType.Field && upgrade.IndexMap.Length > 0 )
				{
					int oldIdx = Convert.ToInt32( selection );
					int newIdx = ( oldIdx >= 0 && oldIdx < upgrade.IndexMap.Length ) ? upgrade.IndexMap[ oldIdx ] : -1;
					if ( newIdx < 0 )
					{
						m_readOptions.RemoveAt( i );
						continue;
					}
					selection = newIdx.ToString();
				}

				m_readOptions[ i ] = new ReadOptions() { Name = target.Id, Selection = selection, Timestamp = m_readOptions[ i ].Timestamp };
			}
		}

		public void SetReadOptions()
		{
			if( m_readOptions != null )
			{
				UpgradeReadOptions();
				for( int i = 0 ; i < m_readOptions.Count ; i++ )
				{
					if( m_passCustomOptionsUIDict.ContainsKey( m_readOptions[ i ].Name ) )
					{
						m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].LastClickedTimestamp = m_readOptions[ i ].Timestamp;
						if( m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].Options.Type == AseOptionsType.Field )
						{
							m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].FieldValue.ReadFromSingle( m_readOptions[ i ].Selection );

							// @diogo: the field's saved binding is only read here, once the graph is loaded, so revert a
							//         dangling reference right away
							m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].FieldValue.RevertIfUnresolved();
							m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].SyncFieldOption();

							foreach( var item in m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].Options.ActionsPerOption.Rows )
							{
								if( item.Columns.Length > 0 && item.Columns[ 0 ].ActionType == AseOptionsActionType.SetMaterialProperty )
								{
									if( UIUtils.CurrentWindow.CurrentGraph.CurrentMaterial != null )
									{
										if( UIUtils.CurrentWindow.CurrentGraph.CurrentMaterial.HasProperty( item.Columns[ 0 ].ActionData ) )
										{
											m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].CurrentFieldValue = UIUtils.CurrentWindow.CurrentGraph.CurrentMaterial.GetFloat( item.Columns[ 0 ].ActionData );
										}
									}
								}
							}
						}
						else
							m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ].CurrentOptionIdx = Convert.ToInt32( m_readOptions[ i ].Selection );
					}
				}
			}
		}

		// @diogo: applies only the saved non-field option selections, so the load-time reservation/visibility
		// cascade ( RegisterProperties ) runs from the saved state instead of template defaults. Field options
		// are left to the deferred SetReadOptions, whose RevertIfUnresolved needs the fully-loaded graph.
		public void SetReadOptionSelections()
		{
			if( m_readOptions == null )
				return;

			UpgradeReadOptions();

			for( int i = 0 ; i < m_readOptions.Count ; i++ )
			{
				if( m_passCustomOptionsUIDict.ContainsKey( m_readOptions[ i ].Name ) )
				{
					TemplateOptionUIItem item = m_passCustomOptionsUIDict[ m_readOptions[ i ].Name ];
					if( item.Options.Type != AseOptionsType.Field )
					{
						item.LastClickedTimestamp = m_readOptions[ i ].Timestamp;
						item.CurrentOptionIdx = Convert.ToInt32( m_readOptions[ i ].Selection );
					}
				}
			}
		}

		public void Refresh()
		{
			//int count = m_passCustomOptionsUI.Count;
			//for( int i = 0; i < count; i++ )
			//{
			//	m_passCustomOptionsUI[ i ].Refresh();
			//}
			List<TemplateOptionUIItem> sortedList = m_passCustomOptionsUI.OrderBy( item => item.LastClickedTimestamp ).ToList();
			int count = sortedList.Count;
			for( int i = 0 ; i < count ; i++ )
			{
				sortedList[ i ].Update();
			}
		}

		public void CheckDisable()
		{
			int count = m_passCustomOptionsUI.Count;
			for( int i = 0; i < count; i++ )
			{
				m_passCustomOptionsUI[ i ].CheckEnDisable( false, false );
			}
		}

		public List<TemplateOptionUIItem> PassCustomOptionsUI { get { return m_passCustomOptionsUI; } }
	}
}
