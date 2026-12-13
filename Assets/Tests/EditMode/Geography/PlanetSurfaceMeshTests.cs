using System;
using System.Collections.Generic;
using MySky2.Core.Coordinates;
using MySky2.Core.Geography;
using NUnit.Framework;

namespace MySky2.Core.Tests.Geography
{
    /// <summary>
    /// Spec: planet-geography-spec.md §8. These tests check the geometry the renderer receives:
    /// winding, no degenerate faces, shared coastline vertices and convergence with resolution.
    /// </summary>
    public sealed class PlanetSurfaceMeshTests
    {
        private const ulong Seed = 0x5EED5EED5EED5EEDUL;

        [Test]
        public void Icosphere_LevelsAreWellFormed()
        {
            for (int level = 0; level <= 3; level++)
            {
                Icosphere sphere = Icosphere.Create(level);

                Assert.That(sphere.Level, Is.EqualTo(level));
                Assert.That(sphere.Triangles.Length, Is.EqualTo(20 * Pow4(level) * 3));

                for (int i = 0; i < sphere.Vertices.Length; i++)
                {
                    Assert.That(sphere.Vertices[i].Length, Is.EqualTo(1.0).Within(1e-12));
                }

                for (int i = 0; i < sphere.Triangles.Length; i++)
                {
                    Assert.That(sphere.Triangles[i], Is.InRange(0, sphere.Vertices.Length - 1));
                }
            }

            Assert.That(Icosphere.Create(-5).Level, Is.EqualTo(Icosphere.MinLevel));
            Assert.That(Icosphere.Create(99).Level, Is.EqualTo(Icosphere.MaxLevel));
        }

        [Test]
        public void Mesh_TrianglesAreWoundOutward()
        {
            PlanetSurfaceMesh mesh = Build(3);

            AssertOutward(mesh, mesh.LandTriangles, "land");
            AssertOutward(mesh, mesh.SeaTriangles, "sea");
        }

        [Test]
        public void Mesh_HasNoDegenerateTriangles()
        {
            PlanetSurfaceMesh mesh = Build(3);

            AssertNoDegenerate(mesh, mesh.LandTriangles);
            AssertNoDegenerate(mesh, mesh.SeaTriangles);

            for (int i = 0; i < mesh.Vertices.Length; i++)
            {
                Assert.That(mesh.Vertices[i].Length, Is.EqualTo(1.0).Within(1e-12));
            }
        }

        [Test]
        public void Mesh_CoversTheWholeSphere()
        {
            PlanetSurfaceMesh mesh = Build(3);

            double land = Area(mesh, mesh.LandTriangles);
            double sea = Area(mesh, mesh.SeaTriangles);
            double area = land + sea;

            // A flat triangle under a sphere loses a little area, so compare against 99% of 4 pi;
            // a hole in the surface would be far larger than that.
            Assert.That(area, Is.GreaterThan(4.0 * Math.PI * 0.99), "the mesh has a hole");

            // The land share on the mesh is approximate: flat triangles near a steep coast gain a
            // little area. The exact coverage test lives in PlanetGeographyTests; this one only
            // catches a gross split, such as a planet that came out all land.
            double coverage = land / area;
            Assert.That(
                coverage,
                Is.EqualTo(PlanetGeographySettings.DefaultCoverage).Within(0.06),
                "the mesh land share is " + coverage);
        }

        [Test]
        public void Mesh_CoastlineVerticesAreSharedByLandAndSea()
        {
            PlanetSurfaceMesh mesh = Build(3);

            var inLand = new bool[mesh.Vertices.Length];
            var inSea = new bool[mesh.Vertices.Length];

            for (int i = 0; i < mesh.LandTriangles.Length; i++)
            {
                inLand[mesh.LandTriangles[i]] = true;
            }

            for (int i = 0; i < mesh.SeaTriangles.Length; i++)
            {
                inSea[mesh.SeaTriangles[i]] = true;
            }

            Assert.That(mesh.CoastlineSegments.Length, Is.GreaterThan(0));

            for (int i = 0; i < mesh.CoastlineSegments.Length; i += 2)
            {
                int first = mesh.CoastlineSegments[i];
                int second = mesh.CoastlineSegments[i + 1];

                Assert.That(first, Is.Not.EqualTo(second), "zero-length coast segment");
                Assert.That(inLand[first], Is.True, "coast vertex is not in a land triangle");
                Assert.That(inSea[first], Is.True, "coast vertex is not in a sea triangle");
                Assert.That(inLand[second], Is.True, "coast vertex is not in a land triangle");
                Assert.That(inSea[second], Is.True, "coast vertex is not in a sea triangle");
            }
        }

        // A coast vertex is placed by interpolating the field between two sphere vertices, so its
        // own value should be near the sea level. At a finer level the edge is shorter and the point
        // is closer to the true coast line: the average error must fall, not grow.
        [Test]
        public void Mesh_CoastlineConvergesWithResolution()
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));

            double coarse = CoastError(geography, 3);
            double fine = CoastError(geography, 4);

            Assert.That(coarse, Is.LessThan(0.25), "the coast is far from the field at level 3");
            Assert.That(fine, Is.LessThan(coarse * 1.05), "a finer mesh made the average coast worse");
            Assert.That(fine, Is.LessThan(0.25), "the coast is far from the field at level 4");
        }

        [Test]
        public void Mesh_IsReproducible()
        {
            PlanetSurfaceMesh first = Build(3);
            PlanetSurfaceMesh second = Build(3);

            Assert.That(second.Vertices.Length, Is.EqualTo(first.Vertices.Length));
            Assert.That(second.LandTriangles.Length, Is.EqualTo(first.LandTriangles.Length));
            Assert.That(second.SeaTriangles.Length, Is.EqualTo(first.SeaTriangles.Length));
            Assert.That(second.SeaLevel, Is.EqualTo(first.SeaLevel));

            for (int i = 0; i < first.Vertices.Length; i++)
            {
                Assert.That(second.Vertices[i], Is.EqualTo(first.Vertices[i]));
            }
        }

        private static PlanetSurfaceMesh Build(int level)
        {
            PlanetGeography geography = PlanetGeography.Create(PlanetGeographySettings.FromSeed(Seed));
            return PlanetSurfaceMeshBuilder.Build(geography, level);
        }

        /// <summary>Mean distance of a coast vertex from the sea level, over every coast segment.</summary>
        private static double CoastError(PlanetGeography geography, int level)
        {
            PlanetSurfaceMesh mesh = PlanetSurfaceMeshBuilder.Build(geography, level);
            double total = 0.0;
            int count = 0;

            for (int i = 0; i < mesh.CoastlineSegments.Length; i++)
            {
                Vec3d point = mesh.Vertices[mesh.CoastlineSegments[i]];
                total += Math.Abs(geography.Field(point) - geography.SeaLevel);
                count++;
            }

            return count > 0 ? total / count : 0.0;
        }

        private static void AssertOutward(PlanetSurfaceMesh mesh, int[] triangles, string label)
        {
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vec3d a = mesh.Vertices[triangles[i]];
                Vec3d b = mesh.Vertices[triangles[i + 1]];
                Vec3d c = mesh.Vertices[triangles[i + 2]];

                Vec3d ab = b - a;
                Vec3d ac = c - a;
                double cx = ab.Y * ac.Z - ab.Z * ac.Y;
                double cy = ab.Z * ac.X - ab.X * ac.Z;
                double cz = ab.X * ac.Y - ab.Y * ac.X;

                double outward = cx * a.X + cy * a.Y + cz * a.Z;
                Assert.That(outward, Is.GreaterThan(0.0), label + " triangle " + (i / 3) + " faces inward");
            }
        }

        private static void AssertNoDegenerate(PlanetSurfaceMesh mesh, int[] triangles)
        {
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i];
                int b = triangles[i + 1];
                int c = triangles[i + 2];

                Assert.That(a, Is.Not.EqualTo(b));
                Assert.That(b, Is.Not.EqualTo(c));
                Assert.That(a, Is.Not.EqualTo(c));

                Assert.That(AreaSquared(mesh.Vertices[a], mesh.Vertices[b], mesh.Vertices[c]), Is.GreaterThan(0.0));
            }
        }

        private static double Area(PlanetSurfaceMesh mesh, int[] triangles)
        {
            double total = 0.0;

            for (int i = 0; i < triangles.Length; i += 3)
            {
                total += 0.5 * Math.Sqrt(AreaSquared(
                    mesh.Vertices[triangles[i]],
                    mesh.Vertices[triangles[i + 1]],
                    mesh.Vertices[triangles[i + 2]]));
            }

            return total;
        }

        private static double AreaSquared(in Vec3d a, in Vec3d b, in Vec3d c)
        {
            double abx = b.X - a.X;
            double aby = b.Y - a.Y;
            double abz = b.Z - a.Z;

            double acx = c.X - a.X;
            double acy = c.Y - a.Y;
            double acz = c.Z - a.Z;

            double cx = aby * acz - abz * acy;
            double cy = abz * acx - abx * acz;
            double cz = abx * acy - aby * acx;

            return cx * cx + cy * cy + cz * cz;
        }

        private static int Pow4(int level)
        {
            int result = 1;
            for (int i = 0; i < level; i++)
            {
                result *= 4;
            }

            return result;
        }
    }
}
