// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System.Collections.Generic;
using System.Text.RegularExpressions;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	// Which stretches of a pass body the running editor's UNITY_VERSION drops, so the variant count can skip
	// the #if branches the compiler never sees. A condition is decided by its UNITY_VERSION comparisons alone
	// (&&, ||, ! and parentheses evaluated three-valued); whatever else it depends on leaves its branch live.
	[NoAutoStaticsCleanup]
	public class TemplateVersionGuards
	{
		private const string DirectivePattern = @"^[ \t]*#[ \t]*(ifdef|ifndef|if|elif|else|endif)\b[ \t]*([^\r\n]*?)[ \t]*\r?$";
		private static readonly Regex ComparisonRegex = new Regex( @"\GUNITY_VERSION[ \t]*(>=|<=|==|!=|>|<)[ \t]*(\d+)" );
		private static readonly Regex AtomRegex = new Regex( @"\G(?:\d+|\w+(?:[ \t]*\([^()]*\))?)" );
		private static readonly Regex TailRegex = new Regex( @"\G[ \t]*(>=|<=|==|!=|>|<)[ \t]*(?:\d+|\w+)" );

		private enum Value
		{
			False,
			True,
			Unknown
		}

		private struct Frame
		{
			public bool Versioned;
			public bool Taken;
			public bool ParentLive;
		}

		private List<int> m_deadStarts = new List<int>();
		private List<int> m_deadEnds = new List<int>();

		public TemplateVersionGuards( string body )
		{
			Stack<Frame> frames = new Stack<Frame>();
			bool live = true;
			foreach ( Match match in Regex.Matches( body, DirectivePattern, RegexOptions.Multiline ) )
			{
				string directive = match.Groups[ 1 ].Value;
				string condition = match.Groups[ 2 ].Value;
				bool wasLive = live;
				if ( directive == "if" || directive == "ifdef" || directive == "ifndef" )
				{
					Frame frame = new Frame() { ParentLive = live };
					Value value = ( directive == "if" ) ? Evaluate( condition ) : Value.Unknown;
					frame.Versioned = value != Value.Unknown;
					frame.Taken = value != Value.False;
					frames.Push( frame );
					live = frame.ParentLive && frame.Taken;
				}
				else if ( frames.Count > 0 )
				{
					Frame frame = frames.Pop();
					if ( directive == "endif" )
					{
						live = frame.ParentLive;
					}
					else
					{
						Value value = ( directive == "else" ) ? Value.True : Evaluate( condition );
						bool branchLive = !frame.Versioned || ( !frame.Taken && value != Value.False );
						frame.Taken |= branchLive;
						frames.Push( frame );
						live = frame.ParentLive && branchLive;
					}
				}

				if ( wasLive && !live )
				{
					m_deadStarts.Add( match.Index + match.Length );
				}
				else if ( !wasLive && live )
				{
					m_deadEnds.Add( match.Index );
				}
			}
			if ( m_deadEnds.Count < m_deadStarts.Count )
			{
				m_deadEnds.Add( body.Length );
			}
		}

		public bool IsLive( int index )
		{
			bool live = true;
			for ( int i = 0; i < m_deadStarts.Count && live; i++ )
			{
				live = index < m_deadStarts[ i ] || index >= m_deadEnds[ i ];
			}
			return live;
		}

		private static Value Evaluate( string condition )
		{
			int pos = 0;
			return Or( condition, ref pos );
		}

		private static Value Or( string text, ref int pos )
		{
			Value value = And( text, ref pos );
			while ( Accept( text, ref pos, "||" ) )
			{
				Value right = And( text, ref pos );
				value = ( value == Value.True || right == Value.True ) ? Value.True : ( value == Value.False && right == Value.False ) ? Value.False : Value.Unknown;
			}
			return value;
		}

		private static Value And( string text, ref int pos )
		{
			Value value = Not( text, ref pos );
			while ( Accept( text, ref pos, "&&" ) )
			{
				Value right = Not( text, ref pos );
				value = ( value == Value.False || right == Value.False ) ? Value.False : ( value == Value.True && right == Value.True ) ? Value.True : Value.Unknown;
			}
			return value;
		}

		private static Value Not( string text, ref int pos )
		{
			Value value;
			if ( Accept( text, ref pos, "!" ) )
			{
				value = Not( text, ref pos );
				value = ( value == Value.True ) ? Value.False : ( value == Value.False ) ? Value.True : Value.Unknown;
			}
			else
			{
				value = Atom( text, ref pos );
			}
			return value;
		}

		private static Value Atom( string text, ref int pos )
		{
			Value value = Value.Unknown;
			if ( Accept( text, ref pos, "(" ) )
			{
				value = Or( text, ref pos );
				Accept( text, ref pos, ")" );
			}
			else
			{
				SkipSpace( text, ref pos );
				Match comparison = ComparisonRegex.Match( text, pos );
				if ( comparison.Success )
				{
					value = Compare( comparison.Groups[ 1 ].Value, int.Parse( comparison.Groups[ 2 ].Value ) ) ? Value.True : Value.False;
					pos = comparison.Index + comparison.Length;
				}
				else
				{
					Match atom = AtomRegex.Match( text, pos );
					pos = atom.Success ? atom.Index + atom.Length : text.Length;
					// @diogo: a comparison of some other macro reads as one atom, operator and operand included
					Match tail = TailRegex.Match( text, pos );
					if ( tail.Success )
					{
						pos = tail.Index + tail.Length;
					}
				}
			}
			return value;
		}

		private static bool Accept( string text, ref int pos, string token )
		{
			SkipSpace( text, ref pos );
			bool accepted = string.CompareOrdinal( text, pos, token, 0, token.Length ) == 0;
			if ( accepted )
			{
				pos += token.Length;
			}
			return accepted;
		}

		private static void SkipSpace( string text, ref int pos )
		{
			while ( pos < text.Length && ( text[ pos ] == ' ' || text[ pos ] == '\t' ) )
			{
				pos++;
			}
		}

		private static bool Compare( string op, int version )
		{
			int editor = UnityVersionUtils.EditorVersion;
			switch ( op )
			{
				case ">=": return editor >= version;
				case "<=": return editor <= version;
				case "==": return editor == version;
				case "!=": return editor != version;
				case ">": return editor > version;
				default: return editor < version;
			}
		}
	}
}
