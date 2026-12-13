// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AmplifyShaderEditor
{
	// Match Project for the Supported Features foldout: reads every URP or HDRP asset the Graphics and Quality
	// settings reference and names the features none of them can produce. Pipeline types and members are
	// reached by name so this compiles without either package installed. Only ever run from the button.
	public static class TemplateMatchProject
	{
		public class Result
		{
			public int AssetCount = 0;
			// rows no asset can produce, by trimmed row name
			public List<string> Unsupported = new List<string>();
			// rows some assets produce and others do not, kept on
			public List<string> Disagreements = new List<string>();
			// multi-state rows and pass hints, reported only
			public List<string> Notes = new List<string>();
		}

		public static bool Supports( TemplateSRPType srpType )
		{
			return srpType == TemplateSRPType.URP || srpType == TemplateSRPType.HDRP;
		}

		public static Result Evaluate( TemplateSRPType srpType )
		{
			Result result = new Result();
			string assetTypeName = ( srpType == TemplateSRPType.URP ) ? "UniversalRenderPipelineAsset" : "HDRenderPipelineAsset";
			List<RenderPipelineAsset> assets = ProjectAssets( assetTypeName );
			result.AssetCount = assets.Count;
			if ( assets.Count == 0 )
			{
				result.Notes.Add( "No " + assetTypeName + " is referenced by the Graphics or Quality settings." );
				return result;
			}

			Dictionary<string, List<bool>> support = new Dictionary<string, List<bool>>();
			for ( int i = 0; i < assets.Count; i++ )
			{
				Dictionary<string, bool> features = ( srpType == TemplateSRPType.URP ) ? UrpFeatures( assets[ i ], result.Notes ) : HdrpFeatures( assets[ i ], result.Notes );
				foreach ( KeyValuePair<string, bool> feature in features )
				{
					if ( !support.ContainsKey( feature.Key ) )
					{
						support.Add( feature.Key, new List<bool>() );
					}
					support[ feature.Key ].Add( feature.Value );
				}
			}
			foreach ( KeyValuePair<string, bool> feature in GraphicsStrippingFeatures() )
			{
				support.Add( feature.Key, new List<bool>() { feature.Value } );
			}

			foreach ( KeyValuePair<string, List<bool>> feature in support )
			{
				int producing = feature.Value.FindAll( ( x ) => x ).Count;
				if ( producing == 0 )
				{
					result.Unsupported.Add( feature.Key );
				}
				else if ( producing < feature.Value.Count )
				{
					result.Disagreements.Add( feature.Key + " (" + producing + " of " + feature.Value.Count + " assets)" );
				}
			}
			return result;
		}

		// The Graphics default plus one per Quality level, distinct, of the given pipeline asset type.
		private static List<RenderPipelineAsset> ProjectAssets( string typeName )
		{
			List<RenderPipelineAsset> assets = new List<RenderPipelineAsset>();
			Add( assets, GraphicsSettings.defaultRenderPipeline, typeName );
			for ( int i = 0; i < QualitySettings.names.Length; i++ )
			{
				Add( assets, QualitySettings.GetRenderPipelineAssetAt( i ), typeName );
			}
			return assets;
		}

		private static void Add( List<RenderPipelineAsset> assets, RenderPipelineAsset asset, string typeName )
		{
			if ( asset != null && asset.GetType().Name == typeName && !assets.Contains( asset ) )
			{
				assets.Add( asset );
			}
		}

		private static Dictionary<string, bool> UrpFeatures( RenderPipelineAsset asset, List<string> notes )
		{
			Dictionary<string, bool> features = new Dictionary<string, bool>();
			bool mainShadows = Flag( asset, "supportsMainLightShadows", true );
			features[ "Main Light Shadows" ] = mainShadows;
			features[ "Shadow Cascades" ] = mainShadows && Number( asset, "shadowCascadeCount", 4 ) > 1;
			features[ "Soft Shadows" ] = Flag( asset, "supportsSoftShadows", true );
			string lightsMode = Name( asset, "additionalLightsRenderingMode", "PerPixel" );
			bool additionalLights = lightsMode != "Disabled";
			features[ "Additional Lights" ] = additionalLights;
			features[ "Additional Light Shadows" ] = additionalLights && lightsMode != "PerVertex" && Flag( asset, "supportsAdditionalLightShadows", true );
			features[ "Light Cookies" ] = Flag( asset, "supportsLightCookies", true );
			features[ "Reflection Probe Blending" ] = Flag( asset, "reflectionProbeBlending", true );
			features[ "Rendering Layers" ] = Flag( asset, "useRenderingLayers", true );
			object probeSystem = Member( asset, "lightProbeSystem" );
			if ( probeSystem != null )
			{
				features[ "Adaptive Probe Volumes" ] = probeSystem.ToString() == "ProbeVolumes";
			}

			bool decals = false;
			bool occlusion = false;
			bool deferred = false;
			IEnumerable renderers = Member( asset, "m_RendererDataList" ) as IEnumerable;
			if ( renderers != null )
			{
				foreach ( object renderer in renderers )
				{
					if ( renderer == null )
					{
						continue;
					}
					deferred |= Name( renderer, "renderingMode", "Forward" ) == "Deferred";
					IEnumerable rendererFeatures = Member( renderer, "rendererFeatures" ) as IEnumerable;
					if ( rendererFeatures != null )
					{
						foreach ( object feature in rendererFeatures )
						{
							string featureType = ( feature != null ) ? feature.GetType().Name : string.Empty;
							decals |= featureType == "DecalRendererFeature";
							occlusion |= featureType == "ScreenSpaceAmbientOcclusion";
						}
					}
				}
				features[ "Decals" ] = decals;
				features[ "Receive SSAO" ] = occlusion;
			}
			if ( !deferred )
			{
				notes.Add( asset.name + ": no renderer is Deferred, so the GBuffer pass is never used (Forward Only in Additional Options)." );
			}
			return features;
		}

		private static Dictionary<string, bool> HdrpFeatures( RenderPipelineAsset asset, List<string> notes )
		{
			Dictionary<string, bool> features = new Dictionary<string, bool>();
			object settings = Member( asset, "currentPlatformRenderPipelineSettings" );
			if ( settings == null )
			{
				notes.Add( asset.name + ": render pipeline settings could not be read." );
				return features;
			}
			features[ "Shadowmask" ] = Flag( settings, "supportShadowMask", true );
			features[ "Decals" ] = Flag( settings, "supportDecals", true );
			features[ "Rendering Layers" ] = Flag( settings, "supportLightLayers", true ) || Flag( settings, "supportDecalLayers", true ) || Flag( settings, "renderingLayerMaskBuffer", true );
			features[ "MSAA" ] = Flag( settings, "supportMSAA", true ) && Name( settings, "msaaSampleCount", "MSAA4x" ) != "None";
			features[ "Adaptive Probe Volumes" ] = Flag( settings, "supportProbeVolume", true );
			object shadows = Member( settings, "hdShadowInitParams" );
			if ( shadows != null )
			{
				features[ "Screen Space Shadows" ] = Flag( shadows, "supportScreenSpaceShadow", true );
				notes.Add( asset.name + ": shadow filtering quality is " + Name( shadows, "punctualShadowFilteringQuality", "Medium" ) + " (punctual), " + Name( shadows, "directionalShadowFilteringQuality", "Medium" ) + " (directional)." );
			}
			return features;
		}

		// Lightmap and fog stripping modes are project-wide, so they decide once for every asset. Read from the
		// serialized Graphics settings, whose field names have outlived the editor API around them.
		private static Dictionary<string, bool> GraphicsStrippingFeatures()
		{
			Dictionary<string, bool> features = new Dictionary<string, bool>();
			SerializedObject graphics = new SerializedObject( GraphicsSettings.GetGraphicsSettings() );
			if ( Setting( graphics, "m_LightmapStripping" ) == 1 )
			{
				bool directional = Setting( graphics, "m_LightmapKeepDirCombined" ) == 1 || Setting( graphics, "m_LightmapKeepDynamicDirCombined" ) == 1;
				bool realtime = Setting( graphics, "m_LightmapKeepDynamicPlain" ) == 1 || Setting( graphics, "m_LightmapKeepDynamicDirCombined" ) == 1;
				bool any = Setting( graphics, "m_LightmapKeepPlain" ) == 1 || Setting( graphics, "m_LightmapKeepShadowMask" ) == 1 || Setting( graphics, "m_LightmapKeepSubtractive" ) == 1 || directional || realtime;
				features[ "Lightmaps" ] = any;
				features[ "Directional Lightmaps" ] = directional;
				features[ "Realtime GI (Enlighten)" ] = realtime;
			}
			if ( Setting( graphics, "m_FogStripping" ) == 1 )
			{
				features[ "Fog" ] = Setting( graphics, "m_FogKeepLinear" ) == 1 || Setting( graphics, "m_FogKeepExp" ) == 1 || Setting( graphics, "m_FogKeepExp2" ) == 1;
			}
			return features;
		}

		// Int or bool serialized setting as an int, -1 when the field is missing.
		private static int Setting( SerializedObject graphics, string name )
		{
			SerializedProperty property = graphics.FindProperty( name );
			int value = -1;
			if ( property != null )
			{
				value = ( property.propertyType == SerializedPropertyType.Boolean ) ? ( property.boolValue ? 1 : 0 ) : property.intValue;
			}
			return value;
		}

		// Public or private field or property by name, null when the type has none.
		private static object Member( object target, string name )
		{
			object value = null;
			if ( target != null )
			{
				BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
				PropertyInfo property = target.GetType().GetProperty( name, flags );
				if ( property != null )
				{
					value = property.GetValue( target, null );
				}
				else
				{
					FieldInfo field = target.GetType().GetField( name, flags );
					if ( field != null )
					{
						value = field.GetValue( target );
					}
				}
			}
			return value;
		}

		// Unknown members read as the given default so a renamed property keeps a feature on rather than unticking it.
		private static bool Flag( object target, string name, bool missing )
		{
			object value = Member( target, name );
			return ( value is bool flag ) ? flag : missing;
		}

		private static int Number( object target, string name, int missing )
		{
			object value = Member( target, name );
			return ( value is int number ) ? number : missing;
		}

		private static string Name( object target, string name, string missing )
		{
			object value = Member( target, name );
			return ( value != null ) ? value.ToString() : missing;
		}
	}
}
