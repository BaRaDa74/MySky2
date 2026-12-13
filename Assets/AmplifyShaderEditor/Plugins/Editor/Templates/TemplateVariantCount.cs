// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	// Variant inventory arithmetic for the Supported Features foldout, counting the way the shader inspector
	// does: per pass, the keyword combinations of the vertex and of the fragment stage, the larger of the two.
	[NoAutoStaticsCleanup]
	public static class TemplateVariantCount
	{
		public enum Stage
		{
			All,
			Vertex,
			Fragment,
			None
		}

		private struct IncludeSet
		{
			public string Verb;
			public string[] Keywords;

			public IncludeSet( string verb, params string[] keywords )
			{
				Verb = verb;
				Keywords = keywords;
			}
		}

		// Keyword sets pulled in by #include_with_pragmas, keyed by file name; the body scan cannot see inside
		// them, so the verbs and sizes come from the URP 17 ShaderLibrary sources.
		private static readonly Dictionary<string, IncludeSet> IncludePulledSets = new Dictionary<string, IncludeSet>
		{
			{ "DOTS.hlsl", new IncludeSet( "multi_compile", "_", "DOTS_INSTANCING_ON" ) },
			{ "RenderingLayers.hlsl", new IncludeSet( "multi_compile_fragment", "_", "_WRITE_RENDERING_LAYERS" ) },
			{ "ProbeVolumeVariants.hlsl", new IncludeSet( "multi_compile", "_", "PROBE_VOLUMES_L1", "PROBE_VOLUMES_L2" ) },
			{ "Fog.hlsl", new IncludeSet( "multi_compile_fragment", "_", "FOG_LINEAR", "FOG_EXP", "FOG_EXP2" ) },
			{ "FoveatedRenderingKeywords.hlsl", new IncludeSet( "dynamic_branch", "_", "_FOVEATED_RENDERING_NON_UNIFORM_RASTER" ) }
		};

		// Keyword lists behind the pragma verbs that carry none of their own.
		private static readonly Dictionary<string, string[]> VerbKeywords = new Dictionary<string, string[]>
		{
			{ "multi_compile_fog", new string[] { "_", "FOG_LINEAR", "FOG_EXP", "FOG_EXP2" } },
			{ "multi_compile_instancing", new string[] { "_", "INSTANCING_ON" } }
		};

		// Variants of the Built-in lighting macro verbs, whose combinations Unity prunes internally, as
		// ShaderUtil.GetVariantCount reports them on 6000.0; stripping cannot reach inside these.
		private static readonly Dictionary<string, long> VerbVariants = new Dictionary<string, long>
		{
			{ "multi_compile_fwdbase", 83 },
			{ "multi_compile_fwdbasealpha", 19 },
			{ "multi_compile_fwdadd", 5 },
			{ "multi_compile_fwdadd_fullshadows", 47 },
			{ "multi_compile_lightpass", 47 },
			{ "multi_compile_prepassfinal", 38 },
			{ "multi_compile_shadowcaster", 2 },
			{ "multi_compile_particles", 2 }
		};

		private static GUIStyle m_rightLabel = null;

		public static GUIStyle RightLabel
		{
			get
			{
				if ( m_rightLabel == null )
				{
					m_rightLabel = new GUIStyle( EditorStyles.label ) { alignment = TextAnchor.MiddleRight };
				}
				return m_rightLabel;
			}
		}

		// Variants Unity adds once to an SRP shader for the XR stereo keywords: a flat group beside the keyword
		// combinations, not a multiplier (ShaderUtil.GetVariantCount on 6000.0; HDRP assumed like URP).
		public static long StereoVariants( TemplateSRPType type )
		{
			return ( type == TemplateSRPType.BiRP ) ? 0 : 4;
		}

		public static bool IsSetVerb( string verb )
		{
			return verb.StartsWith( "multi_compile" ) || verb.StartsWith( "shader_feature" ) || verb.StartsWith( "dynamic_branch" );
		}

		// The stage a verb's keywords compile for: both for plain verbs, one for a _vertex or _fragment suffix,
		// none for the hull, domain, geometry and raytracing suffixes, which a template pass has no program for.
		public static Stage StageOf( string verb )
		{
			Stage stage = Stage.All;
			string suffix = verb.Substring( verb.LastIndexOf( '_' ) + 1 );
			if ( suffix == "vertex" )
			{
				stage = Stage.Vertex;
			}
			else if ( suffix == "fragment" )
			{
				stage = Stage.Fragment;
			}
			else if ( suffix == "hull" || suffix == "domain" || suffix == "geometry" || suffix == "raytracing" )
			{
				stage = Stage.None;
			}
			return stage;
		}

		// Verb and keywords of a "#pragma multi_compile* / shader_feature* / dynamic_branch* ..." line, false
		// for any other line; a trailing // comment is dropped.
		public static bool ParseSet( string line, out string verb, out string[] keywords )
		{
			verb = null;
			keywords = null;
			int comment = line.IndexOf( "//" );
			string code = ( comment < 0 ) ? line : line.Substring( 0, comment );
			string[] tokens = code.Split( TemplateHelperFunctions.PragmaKeywordSeparators, StringSplitOptions.RemoveEmptyEntries );
			if ( tokens.Length > 1 && tokens[ 0 ] == "#pragma" && IsSetVerb( tokens[ 1 ] ) )
			{
				verb = tokens[ 1 ];
				keywords = new string[ tokens.Length - 2 ];
				Array.Copy( tokens, 2, keywords, 0, keywords.Length );
			}
			return verb != null;
		}

		// Variants one keyword set contributes after stripping: its surviving entries, a lone keyword counting
		// its implicit off state, and a set with nothing left counting one. A verb without a keyword list
		// expands through VerbKeywords, or is the flat size VerbVariants gives it.
		public static long SetSize( string verb, IList<string> keywords, HashSet<string> stripped )
		{
			long size = 0;
			bool flat = keywords.Count == 0 && verb != null && VerbVariants.TryGetValue( verb, out size );
			if ( !flat )
			{
				string[] expanded;
				if ( keywords.Count == 0 && verb != null && VerbKeywords.TryGetValue( verb, out expanded ) )
				{
					keywords = expanded;
				}
				int remaining = 0;
				for ( int i = 0; i < keywords.Count; i++ )
				{
					if ( stripped == null || !stripped.Contains( keywords[ i ] ) )
					{
						remaining++;
					}
				}
				size = Math.Max( remaining, 1 );
				if ( keywords.Count == 1 && remaining == 1 )
				{
					size = 2;
				}
			}
			return size;
		}

		public static void Multiply( ref long vertex, ref long fragment, Stage stage, long size )
		{
			if ( stage == Stage.All || stage == Stage.Vertex )
			{
				vertex *= size;
			}
			if ( stage == Stage.All || stage == Stage.Fragment )
			{
				fragment *= size;
			}
		}

		// Verb and keywords of a collector entry: the "#pragma" line inside whatever #if wrapper the entry carries,
		// false when there is none or the wrapper's UNITY_VERSION condition drops it on the running editor.
		public static bool ParseEntry( PropertyDataCollector entry, out string verb, out string[] keywords )
		{
			verb = null;
			keywords = null;
			string text = entry.PropertyName;
			int start = text.IndexOf( "#pragma " );
			if ( start >= 0 && ( text.IndexOf( "#if" ) < 0 || new TemplateVersionGuards( text ).IsLive( start ) ) )
			{
				int end = text.IndexOf( '\n', start );
				ParseSet( ( end < 0 ) ? text.Substring( start ) : text.Substring( start, end - start ), out verb, out keywords );
			}
			return verb != null;
		}

		// Whether a set counts per material: only multi_compile sets compile for every material, a
		// shader_feature set only for the combinations materials use and a dynamic_branch set never.
		private static bool CountsPerMaterial( string verb, bool perMaterial )
		{
			return !perMaterial || verb.StartsWith( "multi_compile" );
		}

		// Larger stage over the pass body sets the running Unity version keeps, the include-pulled sets, the
		// option-injected pragmas and the keyword sets the graph itself added on its last build (Static
		// Switches, lighting nodes, Rendering Options), which stripping never touches. perMaterial gives the
		// floor every material of the shader compiles, otherwise the ceiling with every combination in use.
		public static long PassVariants( TemplateMultiPassMasterNode pass, HashSet<string> stripped, bool perMaterial )
		{
			long vertex = 1;
			long fragment = 1;
			string verb;
			string[] keywords;
			List<TemplatePragmaSetData> sets = pass.Pass.Modules.BodyPragmaSets;
			for ( int i = 0; i < sets.Count; i++ )
			{
				if ( !sets[ i ].VersionDead && CountsPerMaterial( sets[ i ].Verb, perMaterial ) )
				{
					Multiply( ref vertex, ref fragment, StageOf( sets[ i ].Verb ), SetSize( sets[ i ].Verb, sets[ i ].Keywords, stripped ) );
				}
			}
			List<string> includes = pass.Pass.Modules.IncludeWithPragmas;
			for ( int i = 0; i < includes.Count; i++ )
			{
				IncludeSet set;
				if ( IncludePulledSets.TryGetValue( includes[ i ], out set ) && CountsPerMaterial( set.Verb, perMaterial ) )
				{
					Multiply( ref vertex, ref fragment, StageOf( set.Verb ), SetSize( null, set.Keywords, stripped ) );
				}
			}
			List<PropertyDataCollector> injected = pass.OptionsDefineContainer.DefinesList;
			for ( int i = 0; i < injected.Count; i++ )
			{
				if ( ParseEntry( injected[ i ], out verb, out keywords ) && CountsPerMaterial( verb, perMaterial ) )
				{
					Multiply( ref vertex, ref fragment, StageOf( verb ), SetSize( verb, keywords, stripped ) );
				}
			}
			List<PropertyDataCollector> graph = pass.LastBuildPragmas;
			if ( graph != null )
			{
				for ( int i = 0; i < graph.Count; i++ )
				{
					if ( ParseEntry( graph[ i ], out verb, out keywords ) && CountsPerMaterial( verb, perMaterial ) )
					{
						Multiply( ref vertex, ref fragment, StageOf( verb ), SetSize( verb, keywords, null ) );
					}
				}
			}
			return Math.Max( vertex, fragment );
		}

		// Rebuilds every pass node's build-time pragma snapshot from the shader saved next to the graph, so a
		// loaded graph counts its own keyword sets before its first build. A set line in a pass of the file is
		// the graph's when neither the template body, as the current options rewrite it, nor the
		// option-injected pragmas account for it. SubShaders come in file order, the main one first and then
		// one per LOD, since every template places its LOD tag after the main SubShader.
		public static void ReadBuildPragmas( string shaderText, ParentGraph graph )
		{
			TemplateVersionGuards guards = new TemplateVersionGuards( shaderText );
			Dictionary<TemplateMultiPassMasterNode, List<PropertyDataCollector>> found = new Dictionary<TemplateMultiPassMasterNode, List<PropertyDataCollector>>();
			HashSet<string> templateSets = null;
			List<TemplateMultiPassMasterNode> passes = null;
			TemplateMultiPassMasterNode pass = null;
			int subShader = -1;
			int pos = 0;
			while ( pos < shaderText.Length )
			{
				int end = shaderText.IndexOf( '\n', pos );
				if ( end < 0 )
				{
					end = shaderText.Length;
				}
				int start = pos;
				while ( start < end && ( shaderText[ start ] == '\t' || shaderText[ start ] == ' ' ) )
				{
					start++;
				}
				if ( IsWord( shaderText, start, end, "SubShader" ) )
				{
					subShader++;
					passes = ( subShader == 0 ) ? graph.GetMultiPassMasterNodes( -1 ) : ( ( subShader <= graph.LodMultiPassMasternodes.Count ) ? graph.GetMultiPassMasterNodes( subShader - 1 ) : null );
					pass = null;
				}
				else if ( passes != null && string.CompareOrdinal( shaderText, start, "Name \"", 0, 6 ) == 0 )
				{
					int quote = shaderText.IndexOf( '"', start + 6 );
					string name = ( quote < 0 || quote > end ) ? string.Empty : shaderText.Substring( start + 6, quote - start - 6 );
					pass = passes.Find( ( x ) => x.PassName == name );
					if ( pass != null && !found.ContainsKey( pass ) )
					{
						found.Add( pass, new List<PropertyDataCollector>() );
						templateSets = TemplateSets( pass );
					}
				}
				else if ( pass != null && string.CompareOrdinal( shaderText, start, "#pragma", 0, 7 ) == 0 && guards.IsLive( start ) )
				{
					string verb;
					string[] keywords;
					if ( ParseSet( shaderText.Substring( start, end - start ).TrimEnd( '\r' ), out verb, out keywords ) && !templateSets.Contains( Canonical( verb, keywords ) ) )
					{
						found[ pass ].Add( new PropertyDataCollector( -1, "#pragma " + Canonical( verb, keywords ) ) );
					}
				}
				pos = end + 1;
			}
			foreach ( KeyValuePair<TemplateMultiPassMasterNode, List<PropertyDataCollector>> entry in found )
			{
				entry.Key.SetBuildPragmas( entry.Value );
			}
		}

		// Whether the line opens this ShaderLab block: the keyword alone or followed by its opening brace.
		private static bool IsWord( string text, int start, int end, string word )
		{
			bool match = end - start >= word.Length && string.CompareOrdinal( text, start, word, 0, word.Length ) == 0;
			if ( match )
			{
				int next = start + word.Length;
				while ( next < end && ( text[ next ] == ' ' || text[ next ] == '\t' ) )
				{
					next++;
				}
				match = next == end || text[ next ] == '{' || text[ next ] == '\r';
			}
			return match;
		}

		// The set lines the template writes into the pass under the current options: body sets with the
		// stripped keywords removed, as ApplyStrippedKeywords rewrites them, plus the option-injected pragmas.
		private static HashSet<string> TemplateSets( TemplateMultiPassMasterNode pass )
		{
			HashSet<string> result = new HashSet<string>();
			HashSet<string> stripped = new HashSet<string>();
			pass.CollectStrippedKeywords( stripped );
			List<TemplatePragmaSetData> sets = pass.Pass.Modules.BodyPragmaSets;
			for ( int i = 0; i < sets.Count; i++ )
			{
				List<string> kept = new List<string>();
				for ( int j = 0; j < sets[ i ].Keywords.Length; j++ )
				{
					if ( !stripped.Contains( sets[ i ].Keywords[ j ] ) )
					{
						kept.Add( sets[ i ].Keywords[ j ] );
					}
				}
				if ( kept.Count == sets[ i ].Keywords.Length || kept.Exists( ( keyword ) => keyword != "_" ) )
				{
					result.Add( Canonical( sets[ i ].Verb, kept ) );
				}
			}
			List<PropertyDataCollector> injected = pass.OptionsDefineContainer.DefinesList;
			for ( int i = 0; i < injected.Count; i++ )
			{
				string verb;
				string[] keywords;
				if ( ParseEntry( injected[ i ], out verb, out keywords ) )
				{
					result.Add( Canonical( verb, keywords ) );
				}
			}
			return result;
		}

		private static string Canonical( string verb, IList<string> keywords )
		{
			return ( keywords.Count == 0 ) ? verb : verb + " " + string.Join( " ", keywords );
		}

		// "full -> left" while editing and stripping changes it, otherwise just "left".
		public static string FormatRange( long full, long left, bool editing )
		{
			return ( !editing || left == full ) ? Format( left ) : Format( full ) + " -> " + Format( left );
		}

		// Plain below 1000, then K / M / B rounded to whole units, the unit glued to the number as Unity prints it.
		public static string Format( long count )
		{
			string text;
			if ( count < 1000 )
			{
				text = count.ToString();
			}
			else if ( count < 1000000 )
			{
				text = Math.Round( count / 1000.0 ) + "K";
			}
			else if ( count < 1000000000 )
			{
				text = Math.Round( count / 1000000.0 ) + "M";
			}
			else
			{
				text = Math.Round( count / 1000000000.0 ) + "B";
			}
			return text;
		}
	}
}
