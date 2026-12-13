// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AmplifyShaderEditor
{
	// Shader function references and dependency ordering shared by every batch resave front-end
	// ( Shader Utility, Batch Sets, Batch Update Shaders, AmplifyShaderBatchAPI ). See
	// docs/shader-function-batch-resave.md.
	public static class AmplifyShaderBatchDependencies
	{
		public struct FunctionRef
		{
			public string Name;
			public string GUID;
		}

		public static bool IsShaderFunctionPath( string assetPath )
		{
			return assetPath != null && assetPath.EndsWith( ".asset", StringComparison.OrdinalIgnoreCase );
		}

		// Graph text of a batch item: the file itself for a shader, FunctionInfo for a shader function. Null
		// when it cannot be read.
		public static string ReadGraphText( string assetPath )
		{
			string text = null;
			if ( IsShaderFunctionPath( assetPath ) )
			{
				// @diogo: Unity YAML escapes every quote inside the serialized string, so the JSON node lines of
				// a function can only be parsed from the loaded asset, never from the .asset file text.
				AmplifyShaderFunction function = AssetDatabase.LoadAssetAtPath<AmplifyShaderFunction>( assetPath );
				if ( function != null )
				{
					text = function.FunctionInfo;
				}
			}
			else
			{
				try
				{
					text = File.ReadAllText( assetPath );
				}
				catch ( Exception )
				{
					text = null;
				}
			}
			return text;
		}

		// Every shader function directly referenced by a graph's text, in order of appearance, from both JSON
		// and legacy node lines. Deduplicated by name and GUID.
		public static List<FunctionRef> FindFunctionRefs( string text )
		{
			const string marker = "AmplifyShaderEditor.FunctionNode";
			List<FunctionRef> refs = new List<FunctionRef>();
			if ( string.IsNullOrEmpty( text ) )
			{
				return refs;
			}
			int pos = 0;
			while ( ( pos = text.IndexOf( marker, pos, StringComparison.Ordinal ) ) >= 0 )
			{
				int after = pos + marker.Length;
				// @diogo: ',' assembly-qualified, ';' bare (older graphs); anything else is a longer type name.
				char delimiter = after < text.Length ? text[ after ] : '\0';
				if ( pos > 0 && ( delimiter == ',' || delimiter == ';' ) )
				{
					string funcName = null;
					string funcGUID = null;
					bool parsed = false;
					if ( text[ pos - 1 ] == '"' )
					{
						parsed = TryParseJsonFunctionRef( text, pos, out funcName, out funcGUID );
					}
					else if ( text[ pos - 1 ] == ';' )
					{
						parsed = TryParseLegacyFunctionRef( text, pos, out funcName, out funcGUID );
					}
					if ( parsed && !Contains( refs, funcName, funcGUID ) )
					{
						refs.Add( new FunctionRef { Name = funcName, GUID = funcGUID } );
					}
				}
				pos = after;
			}
			return refs;
		}

		private static bool Contains( List<FunctionRef> refs, string funcName, string funcGUID )
		{
			for ( int i = 0; i < refs.Count; i++ )
			{
				if ( string.Equals( refs[ i ].Name, funcName, StringComparison.Ordinal ) && string.Equals( refs[ i ].GUID, funcGUID, StringComparison.Ordinal ) )
				{
					return true;
				}
			}
			return false;
		}

		// Asset path of the function a reference points to, mirroring FunctionNode.ReadFromString: the GUID
		// first, then an exact ( case-insensitive ) filename match. Null when neither resolves.
		public static string ResolveFunctionPath( FunctionRef reference )
		{
			string path = null;
			if ( IsFunctionGUID( reference.GUID ) )
			{
				path = AssetDatabase.GUIDToAssetPath( reference.GUID );
			}
			if ( string.IsNullOrEmpty( path ) && !string.IsNullOrEmpty( reference.Name ) )
			{
				path = null;
				foreach ( string guid in AssetDatabase.FindAssets( "t:AmplifyShaderFunction " + reference.Name ) )
				{
					string candidate = AssetDatabase.GUIDToAssetPath( guid );
					if ( Path.GetFileNameWithoutExtension( candidate ).Equals( reference.Name, StringComparison.OrdinalIgnoreCase ) )
					{
						path = candidate;
						break;
					}
				}
			}
			return path;
		}

		// Reorders a batch so every shader function precedes the functions and shaders that use it. Items with
		// no in-batch dependency keep their relative order, and nothing outside the batch is pulled in.
		public static string[] Order( string[] assetList )
		{
			if ( assetList == null || assetList.Length < 2 )
			{
				return assetList;
			}

			Dictionary<string, int> functionIndex = new Dictionary<string, int>( StringComparer.OrdinalIgnoreCase );
			for ( int i = 0; i < assetList.Length; i++ )
			{
				if ( IsShaderFunctionPath( assetList[ i ] ) && !functionIndex.ContainsKey( assetList[ i ] ) )
				{
					functionIndex.Add( assetList[ i ], i );
				}
			}
			// @diogo: edges only ever point at functions, so a shader-only batch is returned without reading a file
			if ( functionIndex.Count == 0 )
			{
				return assetList;
			}

			int count = assetList.Length;
			List<int>[] dependents = new List<int>[ count ];
			int[] pending = new int[ count ];
			for ( int i = 0; i < count; i++ )
			{
				foreach ( FunctionRef reference in FindFunctionRefs( ReadGraphText( assetList[ i ] ) ) )
				{
					string path = ResolveFunctionPath( reference );
					if ( path != null && functionIndex.TryGetValue( path, out int dependency ) && dependency != i )
					{
						if ( dependents[ dependency ] == null )
						{
							dependents[ dependency ] = new List<int>();
						}
						dependents[ dependency ].Add( i );
						pending[ i ]++;
					}
				}
			}

			string[] ordered = new string[ count ];
			bool[] emitted = new bool[ count ];
			int emittedCount = 0;
			while ( emittedCount < count )
			{
				int next = -1;
				for ( int i = 0; i < count; i++ )
				{
					if ( !emitted[ i ] && pending[ i ] == 0 )
					{
						next = i;
						break;
					}
				}
				if ( next < 0 )
				{
					Debug.LogWarning( "[AmplifyShaderEditor] Shader function dependency cycle in batch; the remaining items keep their original order." );
					for ( int i = 0; i < count; i++ )
					{
						if ( !emitted[ i ] )
						{
							emitted[ i ] = true;
							ordered[ emittedCount++ ] = assetList[ i ];
						}
					}
					break;
				}
				emitted[ next ] = true;
				ordered[ emittedCount++ ] = assetList[ next ];
				if ( dependents[ next ] != null )
				{
					for ( int i = 0; i < dependents[ next ].Count; i++ )
					{
						pending[ dependents[ next ][ i ] ]--;
					}
				}
			}
			return ordered;
		}

		// @diogo: Graphs older than version 13704 store no GUID at all, and a mis-parse must never read as
		// "missing"; anything that is not 32 hex chars falls back to the filename match alone.
		public static bool IsFunctionGUID( string value )
		{
			if ( string.IsNullOrEmpty( value ) || value.Length != 32 )
			{
				return false;
			}
			foreach ( char c in value )
			{
				bool isHex = ( c >= '0' && c <= '9' ) || ( c >= 'a' && c <= 'f' ) || ( c >= 'A' && c <= 'F' );
				if ( !isHex )
				{
					return false;
				}
			}
			return true;
		}

		// @diogo: Params are ["precision","?",funcName,orderIndex,headerTitle,graphId,funcGUID,options,...].
		private static bool TryParseJsonFunctionRef( string text, int pos, out string funcName, out string funcGUID )
		{
			funcName = null;
			funcGUID = null;
			int lineEnd = text.IndexOf( '\n', pos );
			if ( lineEnd < 0 )
			{
				lineEnd = text.Length;
			}
			int paramsIdx = text.IndexOf( "\"params\":[", pos, lineEnd - pos, StringComparison.Ordinal );
			if ( paramsIdx < 0 )
			{
				return false;
			}
			int strPos = paramsIdx + 10;
			for ( int paramIdx = 0; paramIdx <= 6 && strPos < lineEnd; paramIdx++ )
			{
				int openQ = text.IndexOf( '"', strPos );
				if ( openQ < 0 || openQ >= lineEnd )
				{
					break;
				}
				int closeQ = text.IndexOf( '"', openQ + 1 );
				if ( closeQ < 0 || closeQ >= lineEnd )
				{
					break;
				}
				if ( paramIdx == 2 )
				{
					funcName = text.Substring( openQ + 1, closeQ - openQ - 1 );
				}
				else if ( paramIdx == 6 )
				{
					funcGUID = text.Substring( openQ + 1, closeQ - openQ - 1 );
				}
				strPos = closeQ + 1;
			}
			return funcName != null;
		}

		// @diogo: Fields after the type are id, pos, precision, ?, funcName, orderIndex, headerTitle, graphId,
		// funcGUID, options; so funcName is 5 separators in and funcGUID 3 more past its terminator.
		private static bool TryParseLegacyFunctionRef( string text, int pos, out string funcName, out string funcGUID )
		{
			funcName = null;
			funcGUID = null;
			int fp = pos;
			for ( int i = 0; i < 5; i++ )
			{
				fp = text.IndexOf( ';', fp + 1 );
				if ( fp < 0 )
				{
					return false;
				}
			}
			int nameStart = fp + 1;
			int nameEnd = text.IndexOf( ';', nameStart );
			if ( nameEnd <= nameStart )
			{
				return false;
			}
			funcName = text.Substring( nameStart, nameEnd - nameStart ).Trim();

			fp = nameEnd;
			for ( int i = 0; i < 3; i++ )
			{
				fp = text.IndexOf( ';', fp + 1 );
				if ( fp < 0 )
				{
					return true;
				}
			}
			int guidStart = fp + 1;
			int guidEnd = text.IndexOf( ';', guidStart );
			if ( guidEnd > guidStart )
			{
				funcGUID = text.Substring( guidStart, guidEnd - guidStart ).Trim();
			}
			return true;
		}
	}
}
