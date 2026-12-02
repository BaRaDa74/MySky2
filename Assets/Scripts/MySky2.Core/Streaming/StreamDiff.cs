using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;

namespace MySky2.Core.Streaming
{
    /// <summary>
    /// The sectors that entered and left the streamed neighbourhood in one <see cref="SectorStreamer"/>
    /// update (§9). A teleport produces a single diff — never the intermediate neighbourhoods a naive
    /// step-by-step streamer would visit.
    ///
    /// <para>
    /// The lists are materialised arrays owned by this value, so a diff stays valid after the streamer
    /// runs again. An unchanged update returns <see cref="Empty"/>, whose lists are <see cref="Array.Empty{T}"/>.
    /// </para>
    /// </summary>
    public readonly struct StreamDiff
    {
        private static readonly StreamDiff EmptyDiff =
            new StreamDiff(Array.Empty<SectorCoord>(), Array.Empty<SectorCoord>());

        /// <summary>The diff for an update that changed nothing.</summary>
        public static StreamDiff Empty { get { return EmptyDiff; } }

        public StreamDiff(IReadOnlyList<SectorCoord> entered, IReadOnlyList<SectorCoord> left)
        {
            Entered = entered ?? Array.Empty<SectorCoord>();
            Left = left ?? Array.Empty<SectorCoord>();
            Changed = Entered.Count > 0 || Left.Count > 0;
        }

        /// <summary>Sectors now active that were not active before.</summary>
        public IReadOnlyList<SectorCoord> Entered { get; }

        /// <summary>Sectors no longer active that were active before.</summary>
        public IReadOnlyList<SectorCoord> Left { get; }

        /// <summary>False only for <see cref="Empty"/>; never inferred from list identity.</summary>
        public bool Changed { get; }
    }
}
