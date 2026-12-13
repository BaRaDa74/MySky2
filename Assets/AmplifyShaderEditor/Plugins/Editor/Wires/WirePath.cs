// Amplify Shader Editor - Visual Shader Editing Tool
// Copyright (c) Amplify Creations, Lda <info@amplify.pt>

using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;

namespace AmplifyShaderEditor
{
	// Builds the bezier chain a wire is drawn with: a single port-to-port segment, or one segment per hop
	// when the wire belongs to ties. Single owner of the tangent rules so hit tests match what is drawn
	[NoAutoStaticsCleanup]
	public static class WirePath
	{
		public struct Segment
		{
			public Vector2 Start;
			public Vector2 StartTangent;
			public Vector2 End;
			public Vector2 EndTangent;
			// A tie-to-tie hop: the control points are the bundle's centre curve, shared by every member,
			// and the wire rides it sideways at an offset blended from StartOffset to EndOffset
			public bool Ribbon;
			public float StartOffset;
			public float EndOffset;
			// The bars' lateral directions ( along which the offsets are measured ), for RibbonNormal
			public Vector2 StartNormal;
			public Vector2 EndNormal;

			public float Length { get { return ( End - Start ).magnitude; } }

			public Vector2 Point( float t )
			{
				float u = 1f - t;
				Vector2 point = u * u * u * Start + 3f * u * u * t * StartTangent + 3f * u * t * t * EndTangent + t * t * t * End;
				if ( Ribbon )
				{
					Vector2 derivative = 3f * u * u * ( StartTangent - Start ) + 6f * u * t * ( EndTangent - StartTangent ) + 3f * t * t * ( End - EndTangent );
					Vector2 normal = RibbonNormal( new Vector2( derivative.y, -derivative.x ), StartNormal, EndNormal, t );
					point += normal * Mathf.Lerp( StartOffset, EndOffset, t * t * ( 3f - 2f * t ) );
				}
				return point;
			}
		}

		private const float RibbonFrameBlend = 0.25f;

		// The direction a ribbon member is offset along at t: the centre curve's normal, blended into each bar's
		// lateral direction over the last RibbonFrameBlend of the hop
		// @diogo: at low tension the curve no longer arrives perpendicular to the bar, so its own normal would
		// carry the members past their slots; blending in the bar frame fans them onto the slots instead
		public static Vector2 RibbonNormal( Vector2 curveNormal, Vector2 startNormal, Vector2 endNormal, float t )
		{
			Vector2 normal = curveNormal.normalized;
			if ( t < RibbonFrameBlend )
			{
				float w = t / RibbonFrameBlend;
				normal = Vector2.Lerp( startNormal, normal, w * w * ( 3f - 2f * w ) );
			}
			else if ( t > 1f - RibbonFrameBlend )
			{
				float w = ( 1f - t ) / RibbonFrameBlend;
				normal = Vector2.Lerp( endNormal, normal, w * w * ( 3f - 2f * w ) );
			}
			return ( normal.sqrMagnitude > 0.000001f ) ? normal.normalized : ( ( t < 0.5f ) ? startNormal : endNormal );
		}

		private const int TieOrderSamples = 32;
		private const float TieTangentFactor = 0.4f;
		private const float TieReorderMargin = 8f;
		private const float FlattenStep = 6f;
		private const int MinFlattenPoints = 8;
		private const int MaxFlattenPoints = 64;
		public const float WireNodeTangentFactor = 0.33f;

		private static readonly List<Segment> s_segments = new List<Segment>();
		private static readonly List<WireTie> s_ties = new List<WireTie>();
		private static readonly List<int> s_tieKeys = new List<int>();
		private static readonly List<Vector2> s_points = new List<Vector2>();

		// Port positions are screen space and already carry ScaledPortsDelta. The returned list is reused
		// by the next call, so callers consume it before building another path
		public static List<Segment> Build( ParentGraph graph, DrawInfo drawInfo, Vector2 startPos, Vector2 endPos, ParentNode inputNode, ParentNode outputNode, int inNodeId, int inPortId )
		{
			s_segments.Clear();
			float invertedZoom = drawInfo.InvertedZoom;

			CollectOrderedTies( graph, drawInfo, startPos, endPos, inputNode, outputNode, inNodeId, inPortId, s_ties );

			if ( s_ties.Count == 0 )
			{
				Segment single = new Segment();
				single.Start = startPos;
				single.End = endPos;
				single.StartTangent = PortStartTangent( startPos, endPos, outputNode, invertedZoom );
				single.EndTangent = PortEndTangent( startPos, endPos, inputNode, invertedZoom );
				s_segments.Add( single );
				return s_segments;
			}

			int tieCount = s_ties.Count;
			s_points.Clear();
			s_points.Add( startPos );
			for ( int i = 0; i < tieCount; i++ )
			{
				s_points.Add( WireTie.ToScreen( s_ties[ i ].SlotPosition( s_ties[ i ].IndexOf( inNodeId, inPortId ) ), drawInfo ) );
			}
			s_points.Add( endPos );

			for ( int hop = 0; hop <= tieCount; hop++ )
			{
				Vector2 a = s_points[ hop ];
				Vector2 b = s_points[ hop + 1 ];
				bool startIsTie = hop > 0;
				bool endIsTie = hop < tieCount;

				Segment segment = new Segment();
				if ( startIsTie && endIsTie )
				{
					// @diogo: one centre curve from bar to bar, shared by every member; each wire is that curve
					// offset sideways by its slot, so the bundle turns as one ribbon at constant spacing
					Vector2 centreA = WireTie.ToScreen( s_ties[ hop - 1 ].Position, drawInfo );
					Vector2 centreB = WireTie.ToScreen( s_ties[ hop ].Position, drawInfo );
					Vector2 dirA = ThroughDirection( hop - 1, hop );
					Vector2 dirB = ThroughDirection( hop, hop + 1 );
					float tieMag = TieTangentMagnitude( centreA, centreB, invertedZoom );
					segment.Ribbon = true;
					segment.Start = centreA;
					segment.End = centreB;
					segment.StartTangent = centreA + dirA * tieMag * s_ties[ hop - 1 ].GetTension( WireTieHitPart.TensionOut );
					segment.EndTangent = centreB - dirB * tieMag * s_ties[ hop ].GetTension( WireTieHitPart.TensionIn );
					segment.StartNormal = new Vector2( dirA.y, -dirA.x );
					segment.EndNormal = new Vector2( dirB.y, -dirB.x );
					segment.StartOffset = Vector2.Dot( a - centreA, segment.StartNormal );
					segment.EndOffset = Vector2.Dot( b - centreB, segment.EndNormal );
				}
				else
				{
					float tieMag = TieTangentMagnitude( a, b, invertedZoom );
					segment.Start = a;
					segment.End = b;
					segment.StartTangent = startIsTie ? a + ThroughDirection( hop - 1, hop ) * tieMag * s_ties[ hop - 1 ].GetTension( WireTieHitPart.TensionOut ) : PortStartTangent( a, b, outputNode, invertedZoom );
					segment.EndTangent = endIsTie ? b - ThroughDirection( hop, hop + 1 ) * tieMag * s_ties[ hop ].GetTension( WireTieHitPart.TensionIn ) : PortEndTangent( a, b, inputNode, invertedZoom );
				}
				s_segments.Add( segment );
			}
			return s_segments;
		}

		// The untensioned control-point length of a hop that starts or ends at a tie, in screen px
		public static float TieTangentMagnitude( Vector2 a, Vector2 b, float invertedZoom )
		{
			return Mathf.Min( ( b - a ).magnitude * TieTangentFactor, Constants.HORIZONTAL_TANGENT_SIZE * invertedZoom );
		}

		// The tie's signed bar normal; it is per tie, never per wire, so every member crosses the same way round
		private static Vector2 ThroughDirection( int tieIdx, int pointIdx )
		{
			return s_ties[ tieIdx ].Through;
		}

		// The ties this wire belongs to, ordered from the output port to the input port by the members' stored
		// ranks. Ties without a valid rank (graphs saved before ranks existed, or ties added programmatically)
		// are ordered geometrically once and the result is written back as ranks. Ranks are renumbered 0..n-1
		// in route order
		public static void CollectOrderedTies( ParentGraph graph, DrawInfo drawInfo, Vector2 startPos, Vector2 endPos, ParentNode inputNode, ParentNode outputNode, int inNodeId, int inPortId, List<WireTie> results )
		{
			results.Clear();
			if ( graph != null && inNodeId > -1 )
			{
				graph.GetWireTiesFor( inNodeId, inPortId, results );
			}
			if ( results.Count > 1 )
			{
				if ( HasValidRanks( results, inNodeId, inPortId ) )
				{
					SortByRank( results, inNodeId, inPortId );
				}
				else
				{
					OrderTiesAlongWire( startPos, endPos, inputNode, outputNode, drawInfo, results );
				}
			}
			ApplyRanks( results, inNodeId, inPortId );
		}

		// Renumbers the wire's ranks to match the given order
		public static void ApplyRanks( List<WireTie> orderedTies, int inNodeId, int inPortId )
		{
			for ( int i = 0; i < orderedTies.Count; i++ )
			{
				orderedTies[ i ].SetRank( inNodeId, inPortId, i );
			}
		}

		private static bool HasValidRanks( List<WireTie> ties, int inNodeId, int inPortId )
		{
			bool valid = true;
			for ( int i = 0; i < ties.Count && valid; i++ )
			{
				int rank = ties[ i ].RankOf( inNodeId, inPortId );
				valid = rank >= 0;
				for ( int j = 0; j < i && valid; j++ )
				{
					valid = ties[ j ].RankOf( inNodeId, inPortId ) != rank;
				}
			}
			return valid;
		}

		private static void SortByRank( List<WireTie> ties, int inNodeId, int inPortId )
		{
			s_tieKeys.Clear();
			for ( int i = 0; i < ties.Count; i++ )
			{
				s_tieKeys.Add( ties[ i ].RankOf( inNodeId, inPortId ) );
			}

			for ( int i = 1; i < ties.Count; i++ )
			{
				WireTie tie = ties[ i ];
				int key = s_tieKeys[ i ];
				int j = i - 1;
				while ( j >= 0 && s_tieKeys[ j ] > key )
				{
					ties[ j + 1 ] = ties[ j ];
					s_tieKeys[ j + 1 ] = s_tieKeys[ j ];
					j--;
				}
				ties[ j + 1 ] = tie;
				s_tieKeys[ j + 1 ] = key;
			}
		}

		private static Vector2 PortStartTangent( Vector2 startPos, Vector2 endPos, ParentNode outputNode, float invertedZoom )
		{
			float mag = ( endPos - startPos ).magnitude;
			if ( outputNode is WireNode wireNode )
			{
				Vector3 tangent = wireNode.TangentDirection;
				return startPos - new Vector2( tangent.x, tangent.y ) * mag * WireNodeTangentFactor * wireNode.GetTension( WireNodeHandleSide.Out );
			}
			float resizedMag = Mathf.Min( mag * 0.66f, Constants.HORIZONTAL_TANGENT_SIZE * invertedZoom );
			return new Vector2( startPos.x + resizedMag, startPos.y );
		}

		private static Vector2 PortEndTangent( Vector2 startPos, Vector2 endPos, ParentNode inputNode, float invertedZoom )
		{
			float mag = ( endPos - startPos ).magnitude;
			if ( inputNode is WireNode wireNode )
			{
				Vector3 tangent = wireNode.TangentDirection;
				return endPos + new Vector2( tangent.x, tangent.y ) * mag * WireNodeTangentFactor * wireNode.GetTension( WireNodeHandleSide.In );
			}
			float resizedMag = Mathf.Min( mag * 0.66f, Constants.HORIZONTAL_TANGENT_SIZE * invertedZoom );
			return new Vector2( endPos.x - resizedMag, endPos.y );
		}

		// @diogo: only bakes an order for ties without stored ranks (closest sample of the untied curve);
		// recomputing it per build made wires jump between ties whenever a node moved
		private static void OrderTiesAlongWire( Vector2 startPos, Vector2 endPos, ParentNode inputNode, ParentNode outputNode, DrawInfo drawInfo, List<WireTie> ties )
		{
			Vector2 startTangent = PortStartTangent( startPos, endPos, outputNode, drawInfo.InvertedZoom );
			Vector2 endTangent = PortEndTangent( startPos, endPos, inputNode, drawInfo.InvertedZoom );
			Vector3[] samples = Handles.MakeBezierPoints( startPos, endPos, startTangent, endTangent, TieOrderSamples );

			s_tieKeys.Clear();
			for ( int i = 0; i < ties.Count; i++ )
			{
				Vector2 center = WireTie.ToScreen( ties[ i ].Position, drawInfo );
				int closest = 0;
				float closestSqr = float.MaxValue;
				for ( int s = 0; s < samples.Length; s++ )
				{
					float sqr = ( new Vector2( samples[ s ].x, samples[ s ].y ) - center ).sqrMagnitude;
					if ( sqr < closestSqr )
					{
						closestSqr = sqr;
						closest = s;
					}
				}
				s_tieKeys.Add( closest );
			}

			for ( int i = 1; i < ties.Count; i++ )
			{
				WireTie tie = ties[ i ];
				int key = s_tieKeys[ i ];
				int j = i - 1;
				while ( j >= 0 && s_tieKeys[ j ] > key )
				{
					ties[ j + 1 ] = ties[ j ];
					s_tieKeys[ j + 1 ] = s_tieKeys[ j ];
					j--;
				}
				ties[ j + 1 ] = tie;
				s_tieKeys[ j + 1 ] = key;
			}
		}

		// Moves a dragged tie past its neighbours along the wire while that shortens the route by more than
		// TieReorderMargin; one hop at a time, so a nudge never sends it across the canvas
		public static void ReorderMovedTie( List<WireTie> orderedTies, WireTie tie, Vector2 startPos, Vector2 endPos, DrawInfo drawInfo )
		{
			int k = orderedTies.IndexOf( tie );
			if ( k < 0 )
			{
				return;
			}

			// @diogo: the margin is hysteresis, so a tie sitting between two equally good spots doesn't flicker
			float margin = TieReorderMargin * drawInfo.InvertedZoom;
			Vector2 tiePos = WireTie.ToScreen( tie.Position, drawInfo );
			int count = orderedTies.Count;
			int maxIterations = count * count;
			for ( int iteration = 0; iteration < maxIterations; iteration++ )
			{
				if ( k > 0 )
				{
					Vector2 neighbour = WireTie.ToScreen( orderedTies[ k - 1 ].Position, drawInfo );
					Vector2 a = ( k - 2 >= 0 ) ? WireTie.ToScreen( orderedTies[ k - 2 ].Position, drawInfo ) : startPos;
					Vector2 b = ( k + 1 < count ) ? WireTie.ToScreen( orderedTies[ k + 1 ].Position, drawInfo ) : endPos;
					float current = ( a - neighbour ).magnitude + ( neighbour - tiePos ).magnitude + ( tiePos - b ).magnitude;
					float swapped = ( a - tiePos ).magnitude + ( tiePos - neighbour ).magnitude + ( neighbour - b ).magnitude;
					if ( swapped < current - margin )
					{
						orderedTies[ k ] = orderedTies[ k - 1 ];
						orderedTies[ k - 1 ] = tie;
						k--;
						continue;
					}
				}

				if ( k < count - 1 )
				{
					Vector2 neighbour = WireTie.ToScreen( orderedTies[ k + 1 ].Position, drawInfo );
					Vector2 a = ( k - 1 >= 0 ) ? WireTie.ToScreen( orderedTies[ k - 1 ].Position, drawInfo ) : startPos;
					Vector2 b = ( k + 2 < count ) ? WireTie.ToScreen( orderedTies[ k + 2 ].Position, drawInfo ) : endPos;
					float current = ( a - tiePos ).magnitude + ( tiePos - neighbour ).magnitude + ( neighbour - b ).magnitude;
					float swapped = ( a - neighbour ).magnitude + ( neighbour - tiePos ).magnitude + ( tiePos - b ).magnitude;
					if ( swapped < current - margin )
					{
						orderedTies[ k ] = orderedTies[ k + 1 ];
						orderedTies[ k + 1 ] = tie;
						k++;
						continue;
					}
				}
				break;
			}
		}

		public static float Distance( List<Segment> segments, Vector2 point )
		{
			float distance = float.MaxValue;
			for ( int i = 0; i < segments.Count; i++ )
			{
				distance = Mathf.Min( distance, SegmentDistance( segments[ i ], point ) );
			}
			return distance;
		}

		// Index of the hop closest to the point; -1 for an empty path
		public static int ClosestSegmentIndex( List<Segment> segments, Vector2 point )
		{
			int closest = -1;
			float closestDistance = float.MaxValue;
			for ( int i = 0; i < segments.Count; i++ )
			{
				float distance = SegmentDistance( segments[ i ], point );
				if ( distance < closestDistance )
				{
					closestDistance = distance;
					closest = i;
				}
			}
			return closest;
		}

		private static float SegmentDistance( Segment segment, Vector2 point )
		{
			if ( !segment.Ribbon )
			{
				return HandleUtility.DistancePointBezier( point, segment.Start, segment.End, segment.StartTangent, segment.EndTangent );
			}

			// @diogo: an offset curve is no bezier, so it is measured against its own flattened samples
			float distance = float.MaxValue;
			int pointCount = SampleCount( segment );
			Vector2 previous = segment.Point( 0 );
			for ( int s = 1; s < pointCount; s++ )
			{
				Vector2 next = segment.Point( s / ( float )( pointCount - 1 ) );
				distance = Mathf.Min( distance, WireTie.DistanceToSegment( point, previous, next ) );
				previous = next;
			}
			return distance;
		}

		private static int SampleCount( Segment segment )
		{
			return Mathf.Clamp( Mathf.RoundToInt( segment.Length / FlattenStep ), MinFlattenPoints, MaxFlattenPoints );
		}

		// First point where the path crosses the stroke a-b, walking from the output port; strokeT is the
		// crossing's parameter along a-b and segmentIndex the hop it was found on (0 when none)
		public static bool FirstCrossing( List<Segment> segments, Vector2 a, Vector2 b, out float strokeT, out Vector2 point, out int segmentIndex )
		{
			strokeT = 0;
			point = Vector2.zero;
			segmentIndex = 0;
			for ( int i = 0; i < segments.Count; i++ )
			{
				Segment segment = segments[ i ];
				int pointCount = SampleCount( segment );
				Vector2 previous = segment.Point( 0 );
				for ( int s = 1; s < pointCount; s++ )
				{
					Vector2 next = segment.Point( s / ( float )( pointCount - 1 ) );
					if ( SegmentsIntersect( previous, next, a, b, out strokeT, out point ) )
					{
						segmentIndex = i;
						return true;
					}
					previous = next;
				}
			}
			return false;
		}

		private static bool SegmentsIntersect( Vector2 p0, Vector2 p1, Vector2 a, Vector2 b, out float strokeT, out Vector2 point )
		{
			strokeT = 0;
			point = Vector2.zero;
			Vector2 r = p1 - p0;
			Vector2 s = b - a;
			float denominator = r.x * s.y - r.y * s.x;
			if ( Mathf.Abs( denominator ) < 1e-6f )
			{
				return false;
			}
			Vector2 qp = a - p0;
			float t = ( qp.x * s.y - qp.y * s.x ) / denominator;
			float u = ( qp.x * r.y - qp.y * r.x ) / denominator;
			if ( t < 0 || t > 1 || u < 0 || u > 1 )
			{
				return false;
			}
			strokeT = u;
			point = p0 + r * t;
			return true;
		}
	}
}
