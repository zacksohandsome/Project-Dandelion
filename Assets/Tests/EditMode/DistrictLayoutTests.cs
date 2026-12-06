using Dandelion.Expedition;
using NUnit.Framework;
using UnityEngine;

namespace Dandelion.Tests
{
    public sealed class DistrictLayoutTests
    {
        [Test]
        public void DistrictResourcesContainOnlyTheMainline()
        {
            var districts = System.Array.ConvertAll(Resources.LoadAll<DistrictDefinition>("Districts"), definition => definition.district);
            Assert.That(districts, Is.EquivalentTo(new[]
                { CargoDistrict.LiveHolding, CargoDistrict.Equipment, CargoDistrict.ColdChain, CargoDistrict.AnomalyArchive }));
        }

        [TestCase(CargoDistrict.LiveHolding)]
        [TestCase(CargoDistrict.Equipment)]
        public void DistrictAssetsGenerateForManySeeds(CargoDistrict district)
        {
            DistrictDefinition definition = DistrictDefinition.Load(district);
            Assert.That(definition, Is.Not.Null);
            for (int seed = 1; seed <= 32; seed++)
            {
                Assert.That(DistrictLayout.TryGenerate(definition, seed, out DistrictFloorLayout[] floors, out string error),
                    Is.True, $"Seed {seed}: {error}");
                Assert.That(floors.Length, Is.EqualTo(2));
                Assert.That(floors[0].Marker(DistrictMarkerKind.Shop), Is.Not.Null);
                Assert.That(floors[1].Marker(DistrictMarkerKind.Lever), Is.Not.Null);
            }
        }

        [Test]
        public void GeneratedGeometryRoundTripsAndOnlyChangesOnANewGeneration()
        {
            DistrictDefinition definition = DistrictDefinition.Load(CargoDistrict.LiveHolding);
            Assert.That(DistrictLayout.TryGenerate(definition, 31, out DistrictFloorLayout[] first, out string error), Is.True, error);
            Assert.That(DistrictLayout.TryGenerate(definition, 31, out DistrictFloorLayout[] repeated, out error), Is.True, error);
            Assert.That(DistrictLayout.TryGenerate(definition, 32, out DistrictFloorLayout[] different, out error), Is.True, error);
            string json = JsonUtility.ToJson(first[1]);
            DistrictFloorLayout restored = JsonUtility.FromJson<DistrictFloorLayout>(json);
            Assert.That(restored.IsValid(), Is.True);
            Assert.That(JsonUtility.ToJson(repeated[1]), Is.EqualTo(json));
            Assert.That(JsonUtility.ToJson(different[1]), Is.Not.EqualTo(json));
            Assert.That(restored.rooms[restored.bossRoom].Contains(restored.exit), Is.True);
        }

        [Test]
        public void TooSmallRobotRoomReportsRoomAndFloor()
        {
            DistrictDefinition original = DistrictDefinition.Load(CargoDistrict.Equipment);
            DistrictDefinition definition = Object.Instantiate(original);
            try
            {
                definition.floors[1].rooms[1].size = new Vector2Int(3, 3);
                Assert.That(DistrictLayout.TryGenerate(definition, 1, out _, out string error), Is.False);
                Assert.That(error, Does.Contain("floor 2").And.Contain("Room 2").And.Contain("4 × 4"));
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }

        [TestCase(CargoDistrict.LiveHolding)]
        [TestCase(CargoDistrict.Equipment)]
        [TestCase(CargoDistrict.ColdChain)]
        [TestCase(CargoDistrict.AnomalyArchive)]
        public void MainlineBossTemplatesGenerateAndContainEvacuation(CargoDistrict district)
        {
            DistrictDefinition definition = DistrictDefinition.Load(district);
            Assert.That(definition.floors[1].rooms[3].template, Is.Not.Null);
            for (int seed = 0; seed < 32; seed++)
            {
                Assert.That(DistrictLayout.TryGenerate(definition, seed, out DistrictFloorLayout[] floors, out string error),
                    Is.True, $"Seed {seed}: {error}");
                Assert.That(floors[1].rooms[floors[1].bossRoom].Contains(floors[1].exit), Is.True);
            }
        }

        [TestCase(1)]
        [TestCase(3)]
        public void FloorCountIsTakenFromTheConfiguredList(int count)
        {
            DistrictDefinition definition = Object.Instantiate(DistrictDefinition.Load(CargoDistrict.Equipment));
            try
            {
                DistrictFloorDefinition first = definition.floors[0];
                definition.floors = new DistrictFloorDefinition[count];
                System.Array.Fill(definition.floors, first);
                Assert.That(DistrictLayout.TryGenerate(definition, 395, out DistrictFloorLayout[] floors, out string error), Is.True, error);
                Assert.That(floors.Length, Is.EqualTo(count));
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }

        [Test]
        public void TileOwnedByAnotherDistrictReportsRoomAndOwner()
        {
            DistrictDefinition original = DistrictDefinition.Load(CargoDistrict.Equipment);
            DistrictDefinition definition = Object.Instantiate(original);
            try
            {
                definition.floors[0].rooms[0].ground = DistrictDefinition.Load(CargoDistrict.ColdChain).ground;
                Assert.That(DistrictLayout.TryGenerate(definition, 19, out _, out string error), Is.False);
                Assert.That(error, Does.Contain("Equipment").And.Contain("floor 1").And.Contain("Arrival bay").And.Contain("ColdChain"));
            }
            finally
            {
                Object.DestroyImmediate(definition);
            }
        }
    }
}
