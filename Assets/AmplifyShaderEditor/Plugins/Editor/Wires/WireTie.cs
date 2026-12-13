// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;

namespace AmplifyShaderEditor
{
	// A wire is keyed by its input port, which carries exactly one connection
	[Serializable]
	public struct WireTieMember
	{
		public int NodeId;
		public int PortId;
		// Position of the tie along this member's wire, counted from the output port; -1 until ordered
		public int Rank;

		public WireTieMember( int nodeId, int portId ) : this( nodeId, portId, -1 )
		{
		}

		public WireTieMember( int nodeId, int portId, int rank )
		{
			NodeId = nodeId;
			PortId = portId;
			Rank = rank;
		}

		public bool Matches( int nodeId, int portId )
		{
			return NodeId == nodeId && PortId == portId;
		}
	}

	public enum WireTieHitPart
	{
		None,
		Bar,
		RotationKnob,
		TensionIn,
		TensionOut
	}

	// One wire crossed by a tie stroke; Point is in graph space
	public struct WireTieCrossing
	{
		public WireTieMember Member;
		public float StrokeT;
		public Vector2 Point;
	}

	// Binds a set of wires at one canvas point. Between two ties the bound wires run as a parallel,
	// evenly spaced bundle; at the tie each passes through a short bar at its slot ( docs/wire-ties-plan.md )
	[Serializable]
	public sealed class WireTie
	{
		public const float SlotSpacing = 8f;
		private const float BarPadding = 5f;
		private const float BarHalfWidth = 7f;
		private const float RingMargin = 12f;
		// @diogo: the resting tension knob's edge touches the ring from outside; on it, it would read as the rotation knob
		private const float TensionRestMargin = RingHalfWidth + KnobRadius;
		private const float RingHalfWidth = 0.75f;
		private const float HandleHalfWidth = 0.75f;
		private const float KnobRadius = 4.5f;
		private const int RingSegments = 48;
		private const int KnobSegments = 16;
		private const float MinHitRadius = 6f;
		private const float AngleSnapStep = 11.25f;
		private const float AngleLabelGap = 4f;
		private const float AngleLabelAlpha = 0.5f;

		[SerializeField]
		private Vector2 m_position;

		[SerializeField]
		private Vector2 m_axis = Vector2.up;

		[SerializeField]
		private List<WireTieMember> m_members = new List<WireTieMember>();

		[SerializeField]
		private float m_tensionIn = 1f;

		[SerializeField]
		private float m_tensionOut = 1f;

		private bool m_selected = false;

		// Set by Move, consumed by ParentGraph.ReorderMovedWireTies on the next draw
		private bool m_moved = false;

		// Snapped drags round the unsnapped position, accumulated from where the gesture started, to the
		// grid the way ParentNode.Move does; setting Position directly restarts the accumulation
		private Vector2 m_cachedPos;
		private Vector2 m_accumDelta;

		// Per-frame: the bar normal signed along the bundle's travel, shared by every member so they all
		// take the ribbon's frame the same way round ( ParentGraph.UpdateWireTieThrough )
		private Vector2 m_through = Vector2.right;
		private Vector2 m_chordSum = Vector2.right;

		// Per-frame slot layout along the bar, centred, from the members' drawn strip widths
		// ( ParentGraph.UpdateWireTieLayout ); null or stale falls back to a plain SlotSpacing pitch
		private float[] m_slotOffsets = null;
		private float m_slotHalfExtent = 0;

		// Per-frame: the bundle's mean control-point length in screen px on each side ( ParentGraph.UpdateWireTieLayout )
		private float m_tensionBaseIn = 0;
		private float m_tensionBaseOut = 0;

		public WireTie( Vector2 position, Vector2 axis, List<WireTieMember> members )
		{
			m_position = position;
			m_cachedPos = position;
			m_axis = axis.normalized;
			m_members = members;
		}

		public void Move( Vector2 delta, bool snap )
		{
			if ( snap )
			{
				m_accumDelta += delta;
				m_position.x = Mathf.Round( ( m_cachedPos.x + m_accumDelta.x ) / Constants.GRID_SNAP_X ) * Constants.GRID_SNAP_X;
				m_position.y = Mathf.Round( ( m_cachedPos.y + m_accumDelta.y ) / Constants.GRID_SNAP_Y ) * Constants.GRID_SNAP_Y;
			}
			else
			{
				m_position += delta;
				m_cachedPos = m_position;
				m_accumDelta = Vector2.zero;
			}
			m_moved = true;
		}

		public bool ConsumeMoved()
		{
			bool moved = m_moved;
			m_moved = false;
			return moved;
		}

		public int RankOf( int nodeId, int portId )
		{
			int index = IndexOf( nodeId, portId );
			return ( index > -1 ) ? m_members[ index ].Rank : -1;
		}

		public void SetRank( int nodeId, int portId, int rank )
		{
			int index = IndexOf( nodeId, portId );
			if ( index > -1 && m_members[ index ].Rank != rank )
			{
				m_members[ index ] = new WireTieMember( nodeId, portId, rank );
			}
		}

		public int IndexOf( int nodeId, int portId )
		{
			for ( int i = 0; i < m_members.Count; i++ )
			{
				if ( m_members[ i ].Matches( nodeId, portId ) )
				{
					return i;
				}
			}
			return -1;
		}

		public bool Contains( int nodeId, int portId )
		{
			return IndexOf( nodeId, portId ) > -1;
		}

		public bool RemoveMember( int nodeId, int portId )
		{
			int index = IndexOf( nodeId, portId );
			if ( index > -1 )
			{
				m_members.RemoveAt( index );
			}
			return index > -1;
		}

		public int SharedMemberCount( WireTie other )
		{
			int count = 0;
			for ( int i = 0; i < m_members.Count; i++ )
			{
				if ( other.Contains( m_members[ i ].NodeId, m_members[ i ].PortId ) )
				{
					count++;
				}
			}
			return count;
		}

		// Graph-space geometry
		private bool HasSlotLayout { get { return m_slotOffsets != null && m_slotOffsets.Length == m_members.Count; } }
		public float HalfLength { get { return ( HasSlotLayout ? m_slotHalfExtent : ( m_members.Count - 1 ) * SlotSpacing * 0.5f ) + BarPadding; } }
		public Vector2 Normal { get { return new Vector2( -m_axis.y, m_axis.x ); } }
		public Vector2 KnobPosition { get { return m_position + m_axis * ( HalfLength + RingMargin ); } }

		public Vector2 SlotPosition( int slotIdx )
		{
			float offset = HasSlotLayout ? m_slotOffsets[ slotIdx ] : ( slotIdx - ( m_members.Count - 1 ) * 0.5f ) * SlotSpacing;
			return m_position + m_axis * offset;
		}

		public void SetSlotLayout( float[] offsets, float halfExtent )
		{
			m_slotOffsets = offsets;
			m_slotHalfExtent = halfExtent;
		}

		public float GetTension( WireTieHitPart side )
		{
			return ( side == WireTieHitPart.TensionIn ) ? m_tensionIn : m_tensionOut;
		}

		public void SetTension( WireTieHitPart side, float value )
		{
			value = Mathf.Clamp( value, WireNode.MinTension, WireNode.MaxTension );
			if ( side == WireTieHitPart.TensionIn )
			{
				m_tensionIn = value;
			}
			else
			{
				m_tensionOut = value;
			}
		}

		public void SetTensionBase( float inBase, float outBase )
		{
			m_tensionBaseIn = inBase;
			m_tensionBaseOut = outBase;
		}

		public float TensionBase( WireTieHitPart side )
		{
			return ( side == WireTieHitPart.TensionIn ) ? m_tensionBaseIn : m_tensionBaseOut;
		}

		// Wires arrive from the -Through side and leave on the +Through side
		public Vector2 TensionDirection( WireTieHitPart side )
		{
			return ( side == WireTieHitPart.TensionIn ) ? -m_through : m_through;
		}

		// The knob rests on the rotation ring at zero tension and slides outward along the bar normal
		public float TensionRestOffset( DrawInfo drawInfo )
		{
			return ( HalfLength + RingMargin + TensionRestMargin ) * drawInfo.InvertedZoom;
		}

		public Vector2 TensionKnob( WireTieHitPart side, DrawInfo drawInfo )
		{
			return ToScreen( m_position, drawInfo ) + TensionDirection( side ) * ( TensionRestOffset( drawInfo ) + TensionBase( side ) * GetTension( side ) );
		}

		// Signed distance of the member's slot from the bar centre across the through direction, the side
		// WirePath offsets that member to on a tie-to-tie hop
		public float ThroughOffset( int nodeId, int portId )
		{
			Vector2 side = new Vector2( m_through.y, -m_through.x );
			return Vector2.Dot( SlotPosition( IndexOf( nodeId, portId ) ) - m_position, side );
		}

		public Vector2 Through { get { return m_through; } }

		// @diogo: one sign for the whole tie, from the sum of its members' chords; signing per wire let
		// wires entering from different sides take the ribbon mirrored and cross inside the bundle
		public void SetThrough( Vector2 chordSum )
		{
			if ( chordSum.sqrMagnitude > 0.0001f )
			{
				m_chordSum = chordSum;
			}
			UpdateThrough();
		}

		private void UpdateThrough()
		{
			Vector2 normal = Normal;
			m_through = ( Vector2.Dot( normal, m_chordSum ) < 0 ) ? -normal : normal;
		}

		// @diogo: ties stroked in opposite directions across one bundle must still agree on slot order,
		// so a fresh axis is flipped into a fixed half-plane; rotation bypasses this on purpose ( §6 )
		public static Vector2 CanonicalAxis( Vector2 axis )
		{
			axis.Normalize();
			bool flip = ( axis.y < -0.0001f ) || ( Mathf.Abs( axis.y ) <= 0.0001f && axis.x < 0 );
			return flip ? -axis : axis;
		}

		// Rounds the knob direction to the nearest AngleSnapStep, which divides 90° so every right angle is a stop
		public static Vector2 SnapAxis( Vector2 axis )
		{
			float angle = Mathf.Round( Mathf.Atan2( axis.y, axis.x ) * Mathf.Rad2Deg / AngleSnapStep ) * AngleSnapStep * Mathf.Deg2Rad;
			return new Vector2( Mathf.Cos( angle ), Mathf.Sin( angle ) );
		}

		public static Vector2 ToScreen( Vector2 graphPos, DrawInfo drawInfo )
		{
			return ( graphPos + drawInfo.CameraOffset ) * drawInfo.InvertedZoom;
		}

		public static float DistanceToSegment( Vector2 point, Vector2 a, Vector2 b )
		{
			Vector2 ab = b - a;
			float sqrLen = ab.sqrMagnitude;
			float t = ( sqrLen > 0 ) ? Mathf.Clamp01( Vector2.Dot( point - a, ab ) / sqrLen ) : 0f;
			return ( point - ( a + ab * t ) ).magnitude;
		}

		public WireTieHitPart HitTest( Vector2 screenPos, DrawInfo drawInfo, bool gizmos )
		{
			WireTieHitPart result = WireTieHitPart.None;
			if ( m_selected && gizmos )
			{
				Vector2 knob = ToScreen( KnobPosition, drawInfo );
				float knobRadius = Mathf.Max( MinHitRadius, KnobRadius * drawInfo.InvertedZoom + 3f );
				if ( ( screenPos - knob ).sqrMagnitude <= knobRadius * knobRadius )
				{
					result = WireTieHitPart.RotationKnob;
				}

				if ( result == WireTieHitPart.None && ( screenPos - TensionKnob( WireTieHitPart.TensionIn, drawInfo ) ).sqrMagnitude <= knobRadius * knobRadius )
				{
					result = WireTieHitPart.TensionIn;
				}

				if ( result == WireTieHitPart.None && ( screenPos - TensionKnob( WireTieHitPart.TensionOut, drawInfo ) ).sqrMagnitude <= knobRadius * knobRadius )
				{
					result = WireTieHitPart.TensionOut;
				}
			}

			if ( result == WireTieHitPart.None )
			{
				Vector2 a = ToScreen( m_position - m_axis * HalfLength, drawInfo );
				Vector2 b = ToScreen( m_position + m_axis * HalfLength, drawInfo );
				float threshold = Mathf.Max( MinHitRadius, BarHalfWidth * drawInfo.InvertedZoom + 3f );
				if ( DistanceToSegment( screenPos, a, b ) <= threshold )
				{
					result = WireTieHitPart.Bar;
				}
			}
			return result;
		}

		public void Draw( DrawInfo drawInfo, bool hovered, bool rotating, bool gizmos, WireTieHitPart hoveredPart )
		{
			float invertedZoom = drawInfo.InvertedZoom;
			Vector2 a = ToScreen( m_position - m_axis * HalfLength, drawInfo );
			Vector2 b = ToScreen( m_position + m_axis * HalfLength, drawInfo );
			Color color = m_selected ? Constants.NodeSelectedColor : ( hovered ? Constants.WireTieHoverColor : Constants.WireTieColor );
			GLDraw.DrawLine( a, b, color, BarHalfWidth * invertedZoom );

			if ( m_selected && gizmos )
			{
				Vector2 center = ToScreen( m_position, drawInfo );
				float ringRadius = ( HalfLength + RingMargin ) * invertedZoom;
				GLDraw.DrawCircle( center, ringRadius, Constants.WireTieGizmoColor, RingHalfWidth * invertedZoom, RingSegments );
				// @diogo: a ring as wide as its radius is a filled disc
				float knobHalf = KnobRadius * 0.5f * invertedZoom;
				GLDraw.DrawCircle( ToScreen( KnobPosition, drawInfo ), knobHalf, color, knobHalf, KnobSegments );

				DrawTensionHandle( WireTieHitPart.TensionIn, drawInfo, center, hoveredPart );
				DrawTensionHandle( WireTieHitPart.TensionOut, drawInfo, center, hoveredPart );

				if ( rotating )
				{
					// @diogo: clears the knob as it passes the top of the ring
					DrawAngleLabel( new Vector2( center.x, center.y - ringRadius - KnobRadius * invertedZoom - AngleLabelGap ) );
				}
			}
		}

		// The stub starts at the ring, not the centre, so it does not cross the bar
		private void DrawTensionHandle( WireTieHitPart side, DrawInfo drawInfo, Vector2 center, WireTieHitPart hoveredPart )
		{
			float invertedZoom = drawInfo.InvertedZoom;
			Vector2 ringPoint = center + TensionDirection( side ) * ( HalfLength + RingMargin ) * invertedZoom;
			GLDraw.DrawHandle( ringPoint, TensionKnob( side, drawInfo ), Constants.WireTieGizmoColor, HandleHalfWidth * invertedZoom, ( hoveredPart == side ) ? Constants.WireTieHoverColor : Constants.NodeSelectedColor, KnobRadius * invertedZoom, KnobSegments );
		}

		// Counter-clockwise from the right, as seen on screen, faded and centred above labelBottom
		private void DrawAngleLabel( Vector2 labelBottom )
		{
			// @diogo: rounded before wrapping so a snapped axis a hair under 0 reads 0, not 360
			float degrees = Mathf.Repeat( Mathf.Round( -Mathf.Atan2( m_axis.y, m_axis.x ) * Mathf.Rad2Deg * 100f ) * 0.01f, 360f );
			GUIContent content = new GUIContent( degrees.ToString( "0.##", CultureInfo.InvariantCulture ) + "°" );
			Vector2 size = EditorStyles.whiteLabel.CalcSize( content );
			Color cachedColor = GUI.color;
			Color tint = Constants.WireTieGizmoColor;
			tint.a *= AngleLabelAlpha;
			GUI.color = tint;
			GUI.Label( new Rect( labelBottom.x - size.x * 0.5f, labelBottom.y - size.y, size.x, size.y ), content, EditorStyles.whiteLabel );
			GUI.color = cachedColor;
		}

		// Slots the wires shared with the reference tie in the reference's order, keeping unshared wires
		// at their crossing slots. The axis is flipped first when the two strokes crossed the bundle in
		// opposite directions, so flipping alone already fixes the common case
		public void AdoptOrderFrom( WireTie reference )
		{
			List<int> sharedSlots = new List<int>();
			List<int> referenceIdx = new List<int>();
			CollectShared( reference, sharedSlots, referenceIdx );
			if ( sharedSlots.Count < 2 )
			{
				return;
			}

			int agree = 0;
			int disagree = 0;
			for ( int i = 0; i < referenceIdx.Count; i++ )
			{
				for ( int j = i + 1; j < referenceIdx.Count; j++ )
				{
					if ( referenceIdx[ i ] < referenceIdx[ j ] )
					{
						agree++;
					}
					else
					{
						disagree++;
					}
				}
			}

			if ( disagree > agree )
			{
				m_axis = -m_axis;
				m_members.Reverse();
				CollectShared( reference, sharedSlots, referenceIdx );
			}

			WireTieMember[] ordered = new WireTieMember[ sharedSlots.Count ];
			int[] keys = new int[ sharedSlots.Count ];
			for ( int i = 0; i < sharedSlots.Count; i++ )
			{
				ordered[ i ] = m_members[ sharedSlots[ i ] ];
				keys[ i ] = referenceIdx[ i ];
			}
			Array.Sort( keys, ordered );
			for ( int i = 0; i < sharedSlots.Count; i++ )
			{
				m_members[ sharedSlots[ i ] ] = ordered[ i ];
			}
		}

		private void CollectShared( WireTie reference, List<int> sharedSlots, List<int> referenceIdx )
		{
			sharedSlots.Clear();
			referenceIdx.Clear();
			for ( int i = 0; i < m_members.Count; i++ )
			{
				int index = reference.IndexOf( m_members[ i ].NodeId, m_members[ i ].PortId );
				if ( index > -1 )
				{
					sharedSlots.Add( i );
					referenceIdx.Add( index );
				}
			}
		}

		public void WriteToString( ref string buffer )
		{
			JsonGraphFormat.AppendTieLine( ref buffer, m_position, m_axis, m_tensionIn, m_tensionOut, m_members );
		}

		// Split-instruction layout: [ "WireTie", x, y, ax, ay, "in,out", "nodeId,portId,rank", ... ]; rank is absent in older graphs
		public static WireTie FromParameters( string[] parameters )
		{
			WireTie tie = null;
			try
			{
				Vector2 position = new Vector2( float.Parse( parameters[ 1 ], CultureInfo.InvariantCulture ), float.Parse( parameters[ 2 ], CultureInfo.InvariantCulture ) );
				Vector2 axis = new Vector2( float.Parse( parameters[ 3 ], CultureInfo.InvariantCulture ), float.Parse( parameters[ 4 ], CultureInfo.InvariantCulture ) );
				string[] tension = parameters[ 5 ].Split( IOUtils.VECTOR_SEPARATOR );
				List<WireTieMember> members = new List<WireTieMember>( parameters.Length - 6 );
				for ( int i = 6; i < parameters.Length; i++ )
				{
					string[] ids = parameters[ i ].Split( IOUtils.VECTOR_SEPARATOR );
					int rank = ( ids.Length > 2 ) ? int.Parse( ids[ 2 ], CultureInfo.InvariantCulture ) : -1;
					members.Add( new WireTieMember( int.Parse( ids[ 0 ], CultureInfo.InvariantCulture ), int.Parse( ids[ 1 ], CultureInfo.InvariantCulture ), rank ) );
				}
				tie = new WireTie( position, axis, members );
				tie.SetTension( WireTieHitPart.TensionIn, float.Parse( tension[ 0 ], CultureInfo.InvariantCulture ) );
				tie.SetTension( WireTieHitPart.TensionOut, float.Parse( tension[ 1 ], CultureInfo.InvariantCulture ) );
			}
			catch ( Exception e )
			{
				Debug.LogException( e );
			}
			return tie;
		}

		public Vector2 Position
		{
			get { return m_position; }
			set
			{
				m_position = value;
				m_cachedPos = value;
				m_accumDelta = Vector2.zero;
			}
		}
		public Vector2 Axis
		{
			get { return m_axis; }
			set
			{
				m_axis = value.normalized;
				UpdateThrough();
			}
		}
		public List<WireTieMember> Members { get { return m_members; } }
		public bool Selected { get { return m_selected; } set { m_selected = value; } }
	}
}
