// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	// Collects the uniforms and textures declared unconditionally by the files a template body includes
	[NoAutoStaticsCleanup]
	public static class TemplateIncludeScanner
	{
		[Serializable]
		private class CacheRoot
		{
			public int Version;
			public List<CachedFile> Files = new List<CachedFile>();
		}

		[Serializable]
		private class CachedFile
		{
			public string FullPath;
			public long Ticks;
			public long Length;
			public List<CachedInclude> Includes = new List<CachedInclude>();
			public List<CachedDeclaration> Declarations = new List<CachedDeclaration>();
		}

		[Serializable]
		private class CachedInclude
		{
			public string Raw;
			public string Resolved;
			public bool Conditional;
		}

		[Serializable]
		private class CachedDeclaration
		{
			// HLSL type, or the declaring macro when IsMacro is set
			public string Type;
			public string Name;
			public bool IsMacro;
		}

		private const int CacheVersion = 1;
		private const string PackagesPrefix = "Packages/";
		private const string AssetsPrefix = "Assets/";
		private const string LegacyMacroPrefix = "UNITY_DECLARE_";
		private const string InstancedPropMacro = "UNITY_DEFINE_INSTANCED_PROP";

		private const string SurfaceShaderIncludes =
			"#include \"HLSLSupport.cginc\"\n" +
			"#include \"UnityShaderVariables.cginc\"\n" +
			"#include \"UnityShaderUtilities.cginc\"\n" +
			"#include \"UnityCG.cginc\"\n" +
			"#include \"Lighting.cginc\"\n" +
			"#include \"UnityPBSLighting.cginc\"\n" +
			"#include \"AutoLight.cginc\"\n";

		private static readonly object m_lock = new object();
		private static readonly Dictionary<string, WirePortDataType> m_macroWireTypes = CreateMacroWireTypes();
		private static readonly HashSet<string> m_validated = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		private static readonly Dictionary<string, string> m_resolvedPaths = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
		private static readonly string m_projectRoot = Path.GetDirectoryName( Application.dataPath );
		private static readonly string m_builtinIncludes = FindBuiltinIncludes();
		private static readonly string m_cachePath = Path.Combine( m_projectRoot, "Library/AmplifyShaderEditor/IncludeScanCache.json" );

		private static Dictionary<string, CachedFile> m_files;
		private static Dictionary<string, string> m_packagePaths;
		private static Dictionary<string, TemplateShaderPropertyData> m_surfaceShaderGlobals;
		private static volatile bool m_dirty;
		private static bool m_saveHooked;

		// @diogo: Unity 6000.3 moved the built-in cginc folder under Resources
		private static string FindBuiltinIncludes()
		{
			string path = EditorApplication.applicationContentsPath + "/CGIncludes";
			if ( !Directory.Exists( path ) )
			{
				path = EditorApplication.applicationContentsPath + "/Resources/CGIncludes";
			}
			return path;
		}

		// Readies the main-thread-only state before templates are parsed on worker threads
		public static void Prepare()
		{
			lock ( m_lock )
			{
				LoadCache();
				EnsurePackagePaths();
			}

			// @diogo: the save runs from the main-thread update tick, since workers only set the dirty flag
			if ( !m_saveHooked )
			{
				m_saveHooked = true;
				EditorApplication.update += SaveIfDirty;
			}
		}

		private static void EnsurePackagePaths()
		{
			if ( m_packagePaths == null )
			{
				try
				{
					Dictionary<string, string> packagePaths = new Dictionary<string, string>( StringComparer.Ordinal );
					foreach ( UnityEditor.PackageManager.PackageInfo package in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages() )
					{
						packagePaths[ package.name ] = package.resolvedPath;
					}
					m_packagePaths = packagePaths;
				}
				catch ( Exception )
				{
					// @diogo: the package API throws off the main thread; staying null lets the next call retry
				}
			}
		}

		// Appends one PropertyType.Global entry per name declared unconditionally by the include files reachable
		// from body through unconditional include lines. Names already present in duplicatesHelper are not added;
		// when such an entry is a Properties-block property (PropertyType.Property) that an include declares
		// unconditionally, its UniformDeclaredUnconditionally flag is set to true instead. Every appended entry is
		// also added to duplicatesHelper.
		public static void AppendIncludeGlobals( string body, string bodyDirectory, ref List<TemplateShaderPropertyData> globalsList, ref Dictionary<string, TemplateShaderPropertyData> duplicatesHelper, int subShaderId, int passId )
		{
			if ( string.IsNullOrEmpty( body ) || body.IndexOf( "include", StringComparison.Ordinal ) < 0 )
			{
				return;
			}

			CachedFile root = Parse( body, false );
			lock ( m_lock )
			{
				LoadCache();
				ResolveIncludes( root, bodyDirectory );
				HashSet<string> visited = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
				Queue<CachedFile> pending = new Queue<CachedFile>();
				pending.Enqueue( root );
				while ( pending.Count > 0 )
				{
					CachedFile file = pending.Dequeue();
					foreach ( CachedInclude include in file.Includes )
					{
						if ( include.Conditional || string.IsNullOrEmpty( include.Resolved ) || !visited.Add( include.Resolved ) )
						{
							continue;
						}

						CachedFile next = GetFile( include.Resolved );
						if ( next == null && file != root )
						{
							// @diogo: the cached target is gone (e.g. a moved package), resolve the raw path again
							string resolved = Resolve( include.Raw, Path.GetDirectoryName( file.FullPath ) );
							if ( resolved != include.Resolved )
							{
								include.Resolved = resolved;
								MarkDirty();
								if ( resolved.Length > 0 && visited.Add( resolved ) )
								{
									next = GetFile( resolved );
								}
							}
						}

						if ( next != null )
						{
							AppendDeclarations( next, globalsList, duplicatesHelper, subShaderId, passId );
							pending.Enqueue( next );
						}
					}
				}
			}
		}

		// True when name is declared unconditionally by the includes Unity adds to every surface shader. Main thread only.
		public static bool IsSurfaceShaderGlobal( string name )
		{
			if ( m_surfaceShaderGlobals == null )
			{
				m_surfaceShaderGlobals = ScanIncludes( SurfaceShaderIncludes, m_builtinIncludes );
			}
			return m_surfaceShaderGlobals.ContainsKey( name );
		}

		// Names declared unconditionally by the files the given include lines reach; relative paths are tried
		// against directory first. Main thread only.
		public static Dictionary<string, TemplateShaderPropertyData> ScanIncludes( string includes, string directory )
		{
			Prepare();
			List<TemplateShaderPropertyData> globals = new List<TemplateShaderPropertyData>();
			Dictionary<string, TemplateShaderPropertyData> names = new Dictionary<string, TemplateShaderPropertyData>();
			AppendIncludeGlobals( includes, directory, ref globals, ref names, -1, -1 );
			return names;
		}

		private static void AppendDeclarations(CachedFile file, List<TemplateShaderPropertyData> globalsList, Dictionary<string, TemplateShaderPropertyData> duplicatesHelper, int subShaderId, int passId )
		{
			foreach ( CachedDeclaration declaration in file.Declarations )
			{
				if ( duplicatesHelper.TryGetValue( declaration.Name, out TemplateShaderPropertyData declaredData ) )
				{
					if ( declaredData.PropertyType == PropertyType.Property )
					{
						declaredData.UniformDeclaredUnconditionally = true;
					}
				}
				else
				{
					WirePortDataType wireType;
					PrecisionType precisionType = PrecisionType.Float;
					bool known;
					if ( declaration.IsMacro )
					{
						known = m_macroWireTypes.TryGetValue( declaration.Type, out wireType );
					}
					else
					{
						known = TemplateHelperFunctions.CgToWirePortType.TryGetValue( declaration.Type, out wireType ) && TemplateHelperFunctions.CgToPrecisionType.TryGetValue( declaration.Type, out precisionType );
					}

					if ( known )
					{
						TemplateShaderPropertyData newData = new TemplateShaderPropertyData( -1, string.Empty, string.Empty, string.Empty, declaration.Name, wireType, PropertyType.Global, subShaderId, passId, declaration.IsMacro, precisionType );
						newData.DeclaredAsLegacySampler = !declaration.IsMacro && TemplateHelperFunctions.CgLegacySamplerTypes.Contains( declaration.Type );
						duplicatesHelper.Add( newData.PropertyName, newData );
						globalsList.Add( newData );
					}
				}
			}
		}

		// Returns the parsed include file at path, validating it against disk at most once per domain reload
		private static CachedFile GetFile( string path )
		{
			m_files.TryGetValue( path, out CachedFile file );
			if ( m_validated.Add( path ) )
			{
				FileInfo info = new FileInfo( path );
				if ( !info.Exists )
				{
					if ( file != null )
					{
						m_files.Remove( path );
						MarkDirty();
					}
					file = null;
				}
				else if ( file == null || file.Ticks != info.LastWriteTimeUtc.Ticks || file.Length != info.Length )
				{
					file = ReadFile( path, info );
					if ( file != null )
					{
						m_files[ path ] = file;
					}
					else
					{
						m_files.Remove( path );
						// @diogo: a read that failed ( e.g. a sharing violation during import ) is retried on the next scan
						m_validated.Remove( path );
					}
					MarkDirty();
				}
				else if ( ResolveIncludes( file, Path.GetDirectoryName( path ) ) )
				{
					MarkDirty();
				}
			}
			return file;
		}

		private static CachedFile ReadFile( string path, FileInfo info )
		{
			CachedFile file = null;
			try
			{
				file = Parse( File.ReadAllText( path ), true );
				file.FullPath = path;
				file.Ticks = info.LastWriteTimeUtc.Ticks;
				file.Length = info.Length;
				ResolveIncludes( file, Path.GetDirectoryName( path ) );
			}
			catch ( Exception )
			{
				file = null;
			}
			return file;
		}

		// Resolves the unconditional includes that have no resolved path yet; true when any got one
		private static bool ResolveIncludes( CachedFile file, string directory )
		{
			bool resolvedAny = false;
			foreach ( CachedInclude include in file.Includes )
			{
				if ( !include.Conditional && string.IsNullOrEmpty( include.Resolved ) )
				{
					include.Resolved = Resolve( include.Raw, directory );
					resolvedAny |= include.Resolved.Length > 0;
				}
			}
			return resolvedAny;
		}

		private static string Resolve( string raw, string directory )
		{
			// @diogo: template passes repeat the same includes, and each lookup costs file system calls
			string key = directory + "|" + raw;
			if ( !m_resolvedPaths.TryGetValue( key, out string resolved ) )
			{
				string path = raw.Replace( '\\', '/' );
				bool memoize = true;
				resolved = string.Empty;
				if ( path.StartsWith( PackagesPrefix, StringComparison.Ordinal ) )
				{
					EnsurePackagePaths();

					// @diogo: without a package list the miss is not final, so it must not be remembered
					memoize = m_packagePaths != null;
					int slash = path.IndexOf( '/', PackagesPrefix.Length );
					if ( memoize && slash > PackagesPrefix.Length && m_packagePaths.TryGetValue( path.Substring( PackagesPrefix.Length, slash - PackagesPrefix.Length ), out string packagePath ) )
					{
						resolved = ExistingFullPath( packagePath, path.Substring( slash + 1 ) );
					}
				}
				else if ( path.StartsWith( AssetsPrefix, StringComparison.Ordinal ) )
				{
					resolved = ExistingFullPath( m_projectRoot, path );
				}
				else
				{
					resolved = ExistingFullPath( directory, path );
					if ( resolved.Length == 0 )
					{
						resolved = ExistingFullPath( m_builtinIncludes, path );
					}
				}
				if ( memoize )
				{
					m_resolvedPaths.Add( key, resolved );
				}
			}
			return resolved;
		}

		private static string ExistingFullPath( string directory, string relativePath )
		{
			string result = string.Empty;
			try
			{
				string fullPath = Path.GetFullPath( Path.Combine( directory, relativePath ) );
				if ( File.Exists( fullPath ) )
				{
					result = fullPath;
				}
			}
			catch ( Exception )
			{
			}
			return result;
		}

		// Single pass over the text: include lines (unresolved), and when collectDeclarations the declarations
		// sitting outside every preprocessor conditional and brace block
		private static CachedFile Parse( string text, bool collectDeclarations )
		{
			CachedFile file = new CachedFile();
			char[] s = StripComments( text );
			int length = s.Length;
			int conditionalDepth = 0;
			int guardDepth = 0;
			int braceDepth = 0;
			int directiveCount = 0;
			bool continued = false;
			string guardName = null;
			int lineStart = 0;
			while ( lineStart < length )
			{
				int lineEnd = Array.IndexOf( s, '\n', lineStart );
				if ( lineEnd < 0 )
				{
					lineEnd = length;
				}

				int at = SkipBlanks( s, lineStart, lineEnd );
				if ( continued )
				{
					continued = EndsWithBackslash( s, at, lineEnd );
				}
				else if ( at < lineEnd && s[ at ] == '#' )
				{
					directiveCount++;
					int keywordStart = SkipBlanks( s, at + 1, lineEnd );
					int keywordEnd = SkipWord( s, keywordStart, lineEnd );
					if ( IsWord( s, keywordStart, keywordEnd, "if" ) || IsWord( s, keywordStart, keywordEnd, "ifdef" ) || IsWord( s, keywordStart, keywordEnd, "ifndef" ) )
					{
						conditionalDepth++;
						if ( directiveCount == 1 )
						{
							guardName = ReadGuardName( s, keywordStart, keywordEnd, lineEnd );
						}
					}
					else if ( IsWord( s, keywordStart, keywordEnd, "endif" ) )
					{
						if ( conditionalDepth > 0 )
						{
							conditionalDepth--;
						}
						if ( conditionalDepth == 0 )
						{
							guardDepth = 0;
						}
					}
					else if ( directiveCount == 2 && guardName != null && IsWord( s, keywordStart, keywordEnd, "define" ) )
					{
						int nameStart = SkipBlanks( s, keywordEnd, lineEnd );
						if ( IsWord( s, nameStart, SkipWord( s, nameStart, lineEnd ), guardName ) )
						{
							guardDepth = 1;
						}
					}
					else if ( IsWord( s, keywordStart, keywordEnd, "include" ) || IsWord( s, keywordStart, keywordEnd, "include_with_pragmas" ) )
					{
						AddInclude( file, s, keywordEnd, lineEnd, conditionalDepth > guardDepth );
					}


					// @diogo: a directive and its backslash continuations are macro text, so neither declarations nor braces count
					continued = EndsWithBackslash( s, at, lineEnd );
				}
				else if ( collectDeclarations )
				{
					// @diogo: braces are counted per statement, so locals in a one-line function body never pass as globals
					int statementStart = at;
					while ( statementStart < lineEnd )
					{
						int semicolon = Array.IndexOf( s, ';', statementStart, lineEnd - statementStart );
						int statementEnd = ( semicolon < 0 ) ? lineEnd : semicolon + 1;
						if ( braceDepth == 0 && conditionalDepth <= guardDepth )
						{
							AddDeclaration( file, s, statementStart, statementEnd );
						}
						braceDepth = CountBraces( s, statementStart, statementEnd, braceDepth );
						statementStart = SkipBlanks( s, statementEnd, lineEnd );
					}
				}
				lineStart = lineEnd + 1;
			}
			return file;
		}

		private static int CountBraces( char[] s, int start, int end, int depth )
		{
			for ( int i = start; i < end; i++ )
			{
				if ( s[ i ] == '{' )
				{
					depth++;
				}
				else if ( s[ i ] == '}' && depth > 0 )
				{
					depth--;
				}
			}
			return depth;
		}

		private static bool EndsWithBackslash( char[] s, int start, int end )
		{
			int i = end - 1;
			while ( i >= start && ( s[ i ] == ' ' || s[ i ] == '\t' ) )
			{
				i--;
			}
			return i >= start && s[ i ] == '\\';
		}

		// Copies text with comments and carriage returns blanked out, newlines kept so lines stay intact
		private static char[] StripComments( string text )
		{
			char[] s = text.ToCharArray();
			int length = s.Length;
			for ( int i = 0; i < length; i++ )
			{
				char c = s[ i ];
				if ( c == '\r' )
				{
					s[ i ] = ' ';
				}
				else if ( c == '/' && i + 1 < length && s[ i + 1 ] == '/' )
				{
					while ( i < length && s[ i ] != '\n' )
					{
						s[ i ] = ' ';
						i++;
					}
				}
				else if ( c == '/' && i + 1 < length && s[ i + 1 ] == '*' )
				{
					s[ i ] = ' ';
					s[ i + 1 ] = ' ';
					i += 2;
					while ( i < length && !( s[ i ] == '*' && i + 1 < length && s[ i + 1 ] == '/' ) )
					{
						if ( s[ i ] != '\n' )
						{
							s[ i ] = ' ';
						}
						i++;
					}
					if ( i < length )
					{
						s[ i ] = ' ';
						s[ i + 1 ] = ' ';
						i++;
					}
				}
			}
			return s;
		}

		// Name guarded by "#ifndef NAME", "#if !defined(NAME)" or "#if !defined NAME", otherwise null
		private static string ReadGuardName( char[] s, int keywordStart, int keywordEnd, int lineEnd )
		{
			string guardName = null;
			int nameStart = SkipBlanks( s, keywordEnd, lineEnd );
			if ( IsWord( s, keywordStart, keywordEnd, "ifndef" ) )
			{
				int nameEnd = SkipWord( s, nameStart, lineEnd );
				if ( nameEnd > nameStart )
				{
					guardName = new string( s, nameStart, nameEnd - nameStart );
				}
			}
			else if ( IsWord( s, keywordStart, keywordEnd, "if" ) && nameStart < lineEnd && s[ nameStart ] == '!' )
			{
				int definedStart = SkipBlanks( s, nameStart + 1, lineEnd );
				int definedEnd = SkipWord( s, definedStart, lineEnd );
				if ( IsWord( s, definedStart, definedEnd, "defined" ) )
				{
					int i = SkipBlanks( s, definedEnd, lineEnd );
					bool parenthesized = i < lineEnd && s[ i ] == '(';
					if ( parenthesized )
					{
						i = SkipBlanks( s, i + 1, lineEnd );
					}
					int nameEnd = SkipWord( s, i, lineEnd );
					int rest = SkipBlanks( s, nameEnd, lineEnd );
					if ( parenthesized && rest < lineEnd && s[ rest ] == ')' )
					{
						rest = SkipBlanks( s, rest + 1, lineEnd );
						parenthesized = false;
					}
					if ( nameEnd > i && !parenthesized && rest == lineEnd )
					{
						guardName = new string( s, i, nameEnd - i );
					}
				}
			}
			return guardName;
		}

		private static void AddInclude( CachedFile file, char[] s, int start, int lineEnd, bool conditional )
		{
			int open = SkipBlanks( s, start, lineEnd );
			if ( open < lineEnd && ( s[ open ] == '"' || s[ open ] == '<' ) )
			{
				char closing = ( s[ open ] == '"' ) ? '"' : '>';
				int close = Array.IndexOf( s, closing, open + 1, lineEnd - open - 1 );
				if ( close > open + 1 )
				{
					file.Includes.Add( new CachedInclude { Raw = new string( s, open + 1, close - open - 1 ), Resolved = string.Empty, Conditional = conditional } );
				}
			}
		}

		// Recognises one statement as "[uniform] type name;", a texture/sampler declaration macro or UNITY_DEFINE_INSTANCED_PROP
		private static void AddDeclaration( CachedFile file, char[] s, int start, int end )
		{
			int typeStart = start;
			int typeEnd = SkipWord( s, start, end );
			if ( IsWord( s, typeStart, typeEnd, "uniform" ) )
			{
				int next = SkipBlanks( s, typeEnd, end );
				if ( next > typeEnd && SkipWord( s, next, end ) > next )
				{
					typeStart = next;
					typeEnd = SkipWord( s, next, end );
				}
			}

			if ( typeEnd > typeStart )
			{
				int nameStart = SkipBlanks( s, typeEnd, end );
				int nameEnd = SkipWord( s, nameStart, end );
				if ( nameStart > typeEnd && nameEnd > nameStart )
				{
					int semicolon = SkipBlanks( s, nameEnd, end );
					if ( semicolon < end && s[ semicolon ] == ';' && SkipBlanks( s, semicolon + 1, end ) == end )
					{
						string type = new string( s, typeStart, typeEnd - typeStart );
						if ( TemplateHelperFunctions.CgToWirePortType.ContainsKey( type ) )
						{
							file.Declarations.Add( new CachedDeclaration { Type = type, Name = new string( s, nameStart, nameEnd - nameStart ) } );
						}
					}
				}
				else if ( typeStart == start && nameStart < end && s[ nameStart ] == '(' )
				{
					AddMacroDeclaration( file, new string( s, typeStart, typeEnd - typeStart ), s, nameStart, end );
				}
			}
		}

		private static void AddMacroDeclaration( CachedFile file, string macro, char[] s, int openParenthesis, int end )
		{
			int argumentStart = SkipBlanks( s, openParenthesis + 1, end );
			int argumentEnd = SkipWord( s, argumentStart, end );
			int next = SkipBlanks( s, argumentEnd, end );
			if ( argumentEnd > argumentStart && next < end )
			{
				if ( s[ next ] == ')' && m_macroWireTypes.ContainsKey( macro ) )
				{
					int semicolon = SkipBlanks( s, next + 1, end );
					if ( macro.StartsWith( LegacyMacroPrefix, StringComparison.Ordinal ) || ( semicolon < end && s[ semicolon ] == ';' ) )
					{
						file.Declarations.Add( new CachedDeclaration { Type = macro, Name = new string( s, argumentStart, argumentEnd - argumentStart ), IsMacro = true } );
					}
				}
				else if ( s[ next ] == ',' && macro == InstancedPropMacro )
				{
					int nameStart = SkipBlanks( s, next + 1, end );
					int nameEnd = SkipWord( s, nameStart, end );
					int close = SkipBlanks( s, nameEnd, end );
					if ( nameEnd > nameStart && close < end && s[ close ] == ')' )
					{
						string type = new string( s, argumentStart, argumentEnd - argumentStart );
						if ( TemplateHelperFunctions.CgToWirePortType.ContainsKey( type ) )
						{
							file.Declarations.Add( new CachedDeclaration { Type = type, Name = new string( s, nameStart, nameEnd - nameStart ) } );
						}
					}
				}
			}
		}

		private static Dictionary<string, WirePortDataType> CreateMacroWireTypes()
		{
			Dictionary<string, WirePortDataType> wireTypes = new Dictionary<string, WirePortDataType>( StringComparer.Ordinal )
			{
				{ "SAMPLER", WirePortDataType.SAMPLERSTATE },
				{ "UNITY_DECLARE_SCREENSPACE_TEXTURE", WirePortDataType.SAMPLER2D }
			};
			string[] textureMacros = { "TEXTURE2D", "TEXTURE2D_X", "TEXTURE2D_ARRAY", "TEXTURE2D_X_ARRAY", "TEXTURE3D", "TEXTURECUBE", "TEXTURECUBE_ARRAY" };
			WirePortDataType[] textureTypes = { WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER2DARRAY, WirePortDataType.SAMPLER2DARRAY, WirePortDataType.SAMPLER3D, WirePortDataType.SAMPLERCUBE, WirePortDataType.SAMPLERCUBE };
			for ( int i = 0; i < textureMacros.Length; i++ )
			{
				wireTypes.Add( textureMacros[ i ], textureTypes[ i ] );
				wireTypes.Add( textureMacros[ i ] + "_HALF", textureTypes[ i ] );
				wireTypes.Add( textureMacros[ i ] + "_FLOAT", textureTypes[ i ] );
			}

			string[] legacyMacros = { "UNITY_DECLARE_TEX2D", "UNITY_DECLARE_TEX3D", "UNITY_DECLARE_TEX2DARRAY", "UNITY_DECLARE_TEXCUBE", "UNITY_DECLARE_TEXCUBEARRAY" };
			WirePortDataType[] legacyTypes = { WirePortDataType.SAMPLER2D, WirePortDataType.SAMPLER3D, WirePortDataType.SAMPLER2DARRAY, WirePortDataType.SAMPLERCUBE, WirePortDataType.SAMPLERCUBE };
			string[] precisionSuffixes = { string.Empty, "_FLOAT", "_HALF" };
			for ( int i = 0; i < legacyMacros.Length; i++ )
			{
				// @diogo: only the 2D and 3D forms have _FLOAT/_HALF variants in HLSLSupport.cginc
				int precisionCount = ( i < 2 ) ? precisionSuffixes.Length : 1;
				for ( int j = 0; j < precisionCount; j++ )
				{
					wireTypes.Add( legacyMacros[ i ] + precisionSuffixes[ j ], legacyTypes[ i ] );
					wireTypes.Add( legacyMacros[ i ] + "_NOSAMPLER" + precisionSuffixes[ j ], legacyTypes[ i ] );
				}
			}
			return wireTypes;
		}

		private static bool IsWordChar( char c )
		{
			return c == '_' || char.IsLetterOrDigit( c );
		}

		private static bool IsWord( char[] s, int start, int end, string word )
		{
			bool equal = ( end - start ) == word.Length;
			for ( int i = 0; equal && i < word.Length; i++ )
			{
				equal = s[ start + i ] == word[ i ];
			}
			return equal;
		}

		private static int SkipBlanks( char[] s, int i, int end )
		{
			while ( i < end && ( s[ i ] == ' ' || s[ i ] == '\t' ) )
			{
				i++;
			}
			return i;
		}

		private static int SkipWord( char[] s, int i, int end )
		{
			while ( i < end && IsWordChar( s[ i ] ) )
			{
				i++;
			}
			return i;
		}

		private static void LoadCache()
		{
			if ( m_files == null )
			{
				m_files = new Dictionary<string, CachedFile>( StringComparer.OrdinalIgnoreCase );
				try
				{
					if ( File.Exists( m_cachePath ) )
					{
						CacheRoot cache = JsonUtility.FromJson<CacheRoot>( File.ReadAllText( m_cachePath ) );
						if ( cache != null && cache.Version == CacheVersion )
						{
							foreach ( CachedFile file in cache.Files )
							{
								m_files[ file.FullPath ] = file;
							}
						}
					}
				}
				catch ( Exception )
				{
				}
			}
		}

		private static void MarkDirty()
		{
			m_dirty = true;
		}

		// @diogo: deferred to the next editor tick so a run of templates initializing back to back writes the cache once
		private static void SaveIfDirty()
		{
			if ( !m_dirty )
			{
				return;
			}

			lock ( m_lock )
			{
				m_dirty = false;
				try
				{
					CacheRoot cache = new CacheRoot { Version = CacheVersion, Files = new List<CachedFile>( m_files.Values ) };
					Directory.CreateDirectory( Path.GetDirectoryName( m_cachePath ) );
					File.WriteAllText( m_cachePath, JsonUtility.ToJson( cache ) );
				}
				catch ( Exception )
				{
				}
			}
		}
	}
}
