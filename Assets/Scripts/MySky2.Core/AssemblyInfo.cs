using System.Runtime.CompilerServices;

// SectorMath is internal (§6.4) but is the highest-risk maths in the project, so the EditMode
// tests exercise it directly. Publishing it would invite the second copy §6.4 exists to prevent.
[assembly: InternalsVisibleTo("MySky2.Core.Tests.EditMode")]
