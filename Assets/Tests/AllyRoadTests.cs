using System;
using System.Collections.Generic;
using System.Reflection;
using Bunker.Simulation;
using NUnit.Framework;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace Bunker.Tests
{
    [TestFixture]
    public class AllyRoadTests
    {
        [Test]
        public void PlanSegment_RespectsPerCardAndLevelTileLimits()
        {
            var built = new HashSet<Vector3Int>();
            int levelMax = 6;

            bool firstValid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(8, 0, 0),
                maxCardTiles: 5, remainingLevelTiles: levelMax - built.Count,
                _ => true, out var first, out _);
            Assert.IsTrue(firstValid);
            Assert.AreEqual(5, first.Count);
            built.UnionWith(first);

            bool secondValid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(8, 0, 0),
                maxCardTiles: 5, remainingLevelTiles: levelMax - built.Count,
                _ => true, out var second, out _);
            Assert.IsTrue(secondValid);
            Assert.AreEqual(1, second.Count);
            built.UnionWith(second);

            bool thirdValid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(10, 0, 0),
                maxCardTiles: 5, remainingLevelTiles: levelMax - built.Count,
                _ => true, out _, out _);
            Assert.IsFalse(thirdValid);
        }

        [Test]
        public void PlanSegment_FallsBackToAlternateLCornerWhenPreferredIsBlocked()
        {
            var built = new HashSet<Vector3Int>();

            bool valid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(2, 2, 0),
                maxCardTiles: 5, remainingLevelTiles: 12,
                cell => cell != new Vector3Int(1, 0, 0),
                out var cells, out _);

            Assert.IsTrue(valid);
            Assert.AreEqual(4, cells.Count);
            Assert.AreEqual(new Vector3Int(0, 1, 0), cells[0]);
            Assert.AreEqual(new Vector3Int(2, 2, 0), cells[cells.Count - 1]);
        }

        [Test]
        public void PlanSegment_RejectsSolidTwoByTwoBlob()
        {
            var built = new HashSet<Vector3Int>
            {
                new Vector3Int(1, 0, 0),
                new Vector3Int(1, 1, 0),
                new Vector3Int(0, 1, 0)
            };

            bool valid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(2, 1, 0),
                maxCardTiles: 5, remainingLevelTiles: 12,
                _ => true, out var cells, out _);

            Assert.IsTrue(valid);
            Assert.IsFalse(cells.Contains(new Vector3Int(2, 0, 0)) && cells.Contains(new Vector3Int(2, 1, 0)));
        }

        // Verifies allies only spawn on an AllyRoadTag road with >= 2 points (no enemy-route fallback)
        [Test]
        public void AllySystem_UsesPreferredAllyRoad_AndSkipsItForDefaultRoundRobin()
        {
            using var world = new World("AllyRoadSimTest");
            var em = world.EntityManager;
            world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();

            var simEntity = em.CreateEntity();
            em.AddComponentData(simEntity, new WaveConfig());
            em.AddComponentData(simEntity, new WaveState { Phase = WavePhase.Spawning });
            em.AddComponentData(simEntity, new GameSession());
            em.AddBuffer<SimEvent>(simEntity);
            em.AddComponent<PrimaryPath>(simEntity);
            var enemyPath = em.AddBuffer<PathPoint>(simEntity);
            enemyPath.Add(new PathPoint { Value = new float3(50f, 0f, 0f) });
            enemyPath.Add(new PathPoint { Value = new float3(10f, 0f, 0f) });

            var customRoad = em.CreateEntity();
            em.AddComponent<AllyRoadTag>(customRoad);
            var customPath = em.AddBuffer<PathPoint>(customRoad);
            customPath.Add(new PathPoint { Value = new float3(0f, 10f, 0f) });
            customPath.Add(new PathPoint { Value = new float3(0f, 0f, 0f) });

            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<AllyRosterBlob>();
            var types = builder.Allocate(ref root.Types, 1);
            types[0] = new AllyTypeDef { Life = 10f, Damage = 1f, AttackInterval = 1f, AttackRange = 1f, MoveSpeed = 1f };
            using var roster = builder.CreateBlobAssetReference<AllyRosterBlob>(Allocator.Persistent);

            var configEntity = em.CreateEntity();
            em.AddComponentData(configEntity, new AllySpawnConfig { Roster = roster });
            var requests = em.AddBuffer<AllySpawnRequest>(configEntity);
            requests.Add(new AllySpawnRequest { TypeIndex = 0, PreferredPath = Entity.Null });
            requests.Add(new AllySpawnRequest { TypeIndex = 0, PreferredPath = simEntity });
            requests.Add(new AllySpawnRequest { TypeIndex = 0, PreferredPath = customRoad });

            world.SetTime(new Unity.Core.TimeData(0.0, 0f));
            world.GetOrCreateSystem<AllySystem>().Update(world.Unmanaged);
            world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>().Update(world.Unmanaged);

            var query = em.CreateEntityQuery(typeof(AllyTag), typeof(AllyPathFollower));
            using var followers = query.ToComponentDataArray<AllyPathFollower>(Allocator.Temp);
            Assert.AreEqual(1, followers.Length);
            Assert.AreEqual(customRoad, followers[0].PathEntity);
        }

        [Test]
        public void PlanSegment_BranchesFromNearestExistingRoadCell()
        {
            var built = new HashSet<Vector3Int>
            {
                new Vector3Int(1, 0, 0),
                new Vector3Int(2, 0, 0),
                new Vector3Int(3, 0, 0)
            };

            bool valid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(3, 3, 0),
                maxCardTiles: 5, remainingLevelTiles: 12,
                _ => true, out var cells, out var anchor);

            Assert.IsTrue(valid);
            Assert.AreEqual(new Vector3Int(3, 0, 0), anchor);
            Assert.AreEqual(3, cells.Count);
            Assert.AreEqual(new Vector3Int(3, 3, 0), cells[cells.Count - 1]);
        }

        [Test]
        public void PlanSegment_ReturnsFalse_WhenBlockedOrZeroBudget()
        {
            var built = new HashSet<Vector3Int>();

            bool zeroBudget = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(3, 0, 0),
                maxCardTiles: 5, remainingLevelTiles: 0,
                _ => true, out var emptyA, out _);
            Assert.IsFalse(zeroBudget);
            Assert.AreEqual(0, emptyA.Count);

            bool blocked = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero, built, new Vector3Int(3, 0, 0),
                maxCardTiles: 5, remainingLevelTiles: 10,
                _ => false, out var emptyB, out _);
            Assert.IsFalse(blocked);
            Assert.AreEqual(0, emptyB.Count);
        }

        [Test]
        public void AllySystem_AllyOnCustomRoad_WalksToTipAndHitsEnemyBase()
        {
            using var world = new World("AllyRoadBaseAttackTest");
            var em = world.EntityManager;
            world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();

            var simEntity = em.CreateEntity();
            em.AddComponentData(simEntity, new WaveConfig());
            em.AddComponentData(simEntity, new WaveState { Phase = WavePhase.Spawning });
            em.AddComponentData(simEntity, new GameSession());
            em.AddBuffer<SimEvent>(simEntity);

            var customRoad = em.CreateEntity();
            em.AddComponent<AllyRoadTag>(customRoad);
            var customPath = em.AddBuffer<PathPoint>(customRoad);
            customPath.Add(new PathPoint { Value = new float3(0f, 5f, 0f) });
            customPath.Add(new PathPoint { Value = new float3(0f, 0f, 0f) });

            var enemyBase = em.CreateEntity();
            em.AddComponent<EnemyBaseTag>(enemyBase);
            em.AddComponentData(enemyBase, LocalTransform.FromPosition(new float3(0f, 8f, 0f)));
            em.AddComponentData(enemyBase, new Health { Value = 50f, Max = 50f });
            em.AddComponentData(enemyBase, new HitBox { HalfExtents = new float2(1f, 1f) });
            em.AddBuffer<DamageRequest>(enemyBase);

            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<AllyRosterBlob>();
            var types = builder.Allocate(ref root.Types, 1);
            types[0] = new AllyTypeDef { Life = 20f, Damage = 5f, AttackInterval = 0.5f, AttackRange = 1.5f, MoveSpeed = 10f };
            using var roster = builder.CreateBlobAssetReference<AllyRosterBlob>(Allocator.Persistent);

            var configEntity = em.CreateEntity();
            em.AddComponentData(configEntity, new AllySpawnConfig { SpawnPosition = float3.zero, Roster = roster });
            var requests = em.AddBuffer<AllySpawnRequest>(configEntity);
            requests.Add(new AllySpawnRequest { TypeIndex = 0, PreferredPath = customRoad });

            var allySystem = world.GetOrCreateSystem<AllySystem>();
            var ecbSystem = world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();

            // Step simulation so ally spawns, walks (0,0)->(0,5)->base at (0,8), and deals damage
            for (int i = 0; i < 20; i++)
            {
                world.SetTime(new Unity.Core.TimeData(i * 0.1, 0.1f));
                allySystem.Update(world.Unmanaged);
                ecbSystem.Update(world.Unmanaged);
            }

            var damageBuffer = em.GetBuffer<DamageRequest>(enemyBase);
            Assert.Greater(damageBuffer.Length, 0);
            Assert.AreEqual(5f, damageBuffer[0].Damage);
        }

        [Test]
        public void AllySystem_AllyOnUnfinishedRoad_ReversesAndPatrolsInsteadOfCrossingMap()
        {
            using var world = new World("AllyRoadPatrolTest");
            var em = world.EntityManager;
            world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();

            var simEntity = em.CreateEntity();
            em.AddComponentData(simEntity, new WaveConfig());
            em.AddComponentData(simEntity, new WaveState { Phase = WavePhase.Spawning });
            em.AddComponentData(simEntity, new GameSession());
            em.AddBuffer<SimEvent>(simEntity);

            // Unfinished road: only goes from (0,0) to (0,4), while enemy base is far away at (0,30)
            var customRoad = em.CreateEntity();
            em.AddComponent<AllyRoadTag>(customRoad);
            var customPath = em.AddBuffer<PathPoint>(customRoad);
            customPath.Add(new PathPoint { Value = new float3(0f, 4f, 0f) });
            customPath.Add(new PathPoint { Value = new float3(0f, 0f, 0f) });

            var enemyBase = em.CreateEntity();
            em.AddComponent<EnemyBaseTag>(enemyBase);
            em.AddComponentData(enemyBase, LocalTransform.FromPosition(new float3(0f, 30f, 0f)));
            em.AddComponentData(enemyBase, new Health { Value = 50f, Max = 50f });
            em.AddComponentData(enemyBase, new HitBox { HalfExtents = new float2(1f, 1f) });
            em.AddBuffer<DamageRequest>(enemyBase);

            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<AllyRosterBlob>();
            var types = builder.Allocate(ref root.Types, 1);
            types[0] = new AllyTypeDef { Life = 20f, Damage = 5f, AttackInterval = 0.5f, AttackRange = 1.5f, MoveSpeed = 10f };
            using var roster = builder.CreateBlobAssetReference<AllyRosterBlob>(Allocator.Persistent);

            var configEntity = em.CreateEntity();
            em.AddComponentData(configEntity, new AllySpawnConfig { SpawnPosition = float3.zero, Roster = roster });
            var requests = em.AddBuffer<AllySpawnRequest>(configEntity);
            requests.Add(new AllySpawnRequest { TypeIndex = 0, PreferredPath = customRoad });

            var allySystem = world.GetOrCreateSystem<AllySystem>();
            var ecbSystem = world.GetOrCreateSystem<EndSimulationEntityCommandBufferSystem>();

            for (int i = 0; i < 15; i++)
            {
                world.SetTime(new Unity.Core.TimeData(i * 0.1, 0.1f));
                allySystem.Update(world.Unmanaged);
                ecbSystem.Update(world.Unmanaged);
            }

            var query = em.CreateEntityQuery(typeof(AllyTag), typeof(LocalTransform), typeof(AllyPathFollower));
            using var transforms = query.ToComponentDataArray<LocalTransform>(Allocator.Temp);
            using var followers = query.ToComponentDataArray<AllyPathFollower>(Allocator.Temp);
            Assert.AreEqual(1, transforms.Length);
            Assert.LessOrEqual(transforms[0].Position.y, 4.1f);
            Assert.AreEqual(1, followers[0].Reversing);
            Assert.AreEqual(0, em.GetBuffer<DamageRequest>(enemyBase).Length);
        }

        [Test]
        public void BuildLeafPaths_StraightRoad_GivesSingleLeaf()
        {
            var bunker = Vector3Int.zero;
            var roadCells = new HashSet<Vector3Int>
            {
                new Vector3Int(1, 0, 0),
                new Vector3Int(2, 0, 0),
                new Vector3Int(3, 0, 0)
            };

            var paths = AllyRoadPlanner.BuildLeafPaths(bunker, roadCells);

            Assert.AreEqual(1, paths.Count);
            Assert.AreEqual(4, paths[0].Count);
            Assert.AreEqual(bunker, paths[0][0]);
            Assert.AreEqual(new Vector3Int(3, 0, 0), paths[0][3]);
            AssertContiguousFromBunker(bunker, paths[0]);
        }

        [Test]
        public void BuildLeafPaths_MidBranch_GivesTwoContiguousLeaves()
        {
            var bunker = Vector3Int.zero;
            var roadCells = new HashSet<Vector3Int>
            {
                new Vector3Int(1, 0, 0),
                new Vector3Int(2, 0, 0),
                new Vector3Int(3, 0, 0),
                new Vector3Int(2, 1, 0),
                new Vector3Int(2, 2, 0)
            };

            var paths = AllyRoadPlanner.BuildLeafPaths(bunker, roadCells);

            Assert.AreEqual(2, paths.Count);
            // Distance 4 leaf (2,2,0) comes before distance 3 leaf (3,0,0)
            Assert.AreEqual(new Vector3Int(2, 2, 0), paths[0][paths[0].Count - 1]);
            Assert.AreEqual(new Vector3Int(3, 0, 0), paths[1][paths[1].Count - 1]);
            AssertContiguousFromBunker(bunker, paths[0]);
            AssertContiguousFromBunker(bunker, paths[1]);
        }

        [Test]
        public void IsRoadTerritory_TruthTable()
        {
            Assert.IsFalse(AllyRoadPlanner.IsRoadTerritory(false, false));
            Assert.IsTrue(AllyRoadPlanner.IsRoadTerritory(true, false));
            Assert.IsTrue(AllyRoadPlanner.IsRoadTerritory(false, true));
            Assert.IsTrue(AllyRoadPlanner.IsRoadTerritory(true, true));
        }

        [Test]
        public void PlanSegment_AcceptsEnemyZoneCell_WhenUsingIsRoadTerritory()
        {
            var built = new HashSet<Vector3Int>();
            var enemyCells = new HashSet<Vector3Int>
            {
                new Vector3Int(1, 0, 0),
                new Vector3Int(2, 0, 0)
            };

            bool valid = AllyRoadPlanner.TryPlanSegment(
                Vector3Int.zero,
                built,
                new Vector3Int(2, 0, 0),
                maxCardTiles: 5,
                remainingLevelTiles: 10,
                cell => AllyRoadPlanner.IsRoadTerritory(inFlagTerritory: false, inEnemyTerritory: enemyCells.Contains(cell)),
                out var planned,
                out _);

            Assert.IsTrue(valid);
            Assert.AreEqual(2, planned.Count);
            Assert.AreEqual(new Vector3Int(1, 0, 0), planned[0]);
            Assert.AreEqual(new Vector3Int(2, 0, 0), planned[1]);
        }

        [Test]
        public void AllyRoadOverlay_FreshlyCreatedDuringPreparation_ReportsShowingArrowsFalse()
        {
            var simBridgeType = Type.GetType("SimulationBridge, Assembly-CSharp");
            Assert.IsNotNull(simBridgeType, "SimulationBridge type not found in Assembly-CSharp.");
            var instanceProp = simBridgeType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            var isPrepProp = simBridgeType.GetProperty("IsPreparationPhase", BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(instanceProp);
            Assert.IsNotNull(isPrepProp);

            Assert.IsNull(instanceProp.GetValue(null));
            Assert.IsTrue((bool)isPrepProp.GetValue(null));

            var overlayType = Type.GetType("AllyRoadOverlay, Assembly-CSharp");
            Assert.IsNotNull(overlayType, "AllyRoadOverlay type not found in Assembly-CSharp.");
            var showingArrowsProp = overlayType.GetProperty("ShowingArrows", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(showingArrowsProp);

            var go = new GameObject("TestAllyRoadOverlay");
            try
            {
                var overlay = go.AddComponent(overlayType);
                overlayType.GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(overlay, null);
                Assert.IsFalse((bool)showingArrowsProp.GetValue(overlay));

                var backingField = overlayType.GetField("backingRenderer", BindingFlags.NonPublic | BindingFlags.Instance);
                var backingRenderer = (MeshRenderer)backingField.GetValue(overlay);
                Assert.IsNotNull(backingRenderer);
                var block = new MaterialPropertyBlock();
                backingRenderer.GetPropertyBlock(block);
                Assert.AreEqual(2f, block.GetFloat("_DashHalfWidth"), 1e-4f,
                    "Ally road backing must frame 1px white dashes in preparation so it stays visible on white ground");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void RouteGeometry_AppendStripWithLateralOffset_JoinsNinetyDegreeCornersCleanly()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            RouteGeometry.AppendStrip(
                new[] { Vector3.zero, new Vector3(4f, 0f, 0f), new Vector3(4f, 3f, 0f) },
                halfWidth: 0.1875f,
                lateralOffset: 0.14f,
                vertices, uvs, triangles);

            Assert.AreEqual(8, vertices.Count);
            Assert.AreEqual(12, triangles.Count);
            // End of leg 0 (verts 2, 3) must coincide with start of leg 1 (verts 4, 5)
            Assert.Less(Vector3.Distance(vertices[2], vertices[4]), 1e-4f, "left corner edge must join without a gap");
            Assert.Less(Vector3.Distance(vertices[3], vertices[5]), 1e-4f, "right corner edge must join without a gap");
        }

        [Test]
        public void RoadCard_OnPlacementAccepted_CapturesPlan_AndIgnoresPostDropRefresh()
        {
            var networkType = Type.GetType("AllyRoadNetwork, Assembly-CSharp");
            var roadCardType = Type.GetType("RoadCard, Assembly-CSharp");
            var roadDefType = Type.GetType("RoadCardDefinition, Assembly-CSharp");
            Assert.IsNotNull(networkType);
            Assert.IsNotNull(roadCardType);
            Assert.IsNotNull(roadDefType);

            var initMethod = networkType.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static);
            var clearMethod = networkType.GetMethod("Clear", BindingFlags.Public | BindingFlags.Static);
            var roadCellsProp = networkType.GetProperty("RoadCells", BindingFlags.Public | BindingFlags.Static);
            var refreshPlanMethod = roadCardType.GetMethod("RefreshPlan", BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(Vector3) }, null);
            var onAcceptedMethod = roadCardType.GetMethod("OnPlacementAccepted", BindingFlags.NonPublic | BindingFlags.Instance);
            var cardBehaviourMethod = roadCardType.GetMethod("CardBehaviour", BindingFlags.NonPublic | BindingFlags.Instance);
            var committedCellsField = roadCardType.GetField("committedCells", BindingFlags.NonPublic | BindingFlags.Instance);
            var hasCapturedPlanField = roadCardType.GetField("hasCapturedPlan", BindingFlags.NonPublic | BindingFlags.Instance);
            var defField = roadCardType.GetField("definition", BindingFlags.Public | BindingFlags.Instance);

            Assert.IsNotNull(refreshPlanMethod);
            Assert.IsNotNull(onAcceptedMethod);
            Assert.IsNotNull(cardBehaviourMethod);
            Assert.IsNotNull(committedCellsField);
            Assert.IsNotNull(hasCapturedPlanField);

            var go = new GameObject("TestRoadCard");
            var def = ScriptableObject.CreateInstance(roadDefType);
            try
            {
                clearMethod.Invoke(null, null);
                initMethod.Invoke(null, new object[] { Vector3.zero, 12 });

                var card = go.AddComponent(roadCardType);
                defField.SetValue(card, def);

                // Plan at (3, 0, 0) and accept placement
                refreshPlanMethod.Invoke(card, new object[] { new Vector3(3f, 0f, 0f) });
                onAcceptedMethod.Invoke(card, null);
                Assert.IsTrue((bool)hasCapturedPlanField.GetValue(card));

                // Simulate pointer moving elsewhere before CardBehaviour runs
                refreshPlanMethod.Invoke(card, new object[] { new Vector3(0f, 3f, 0f) });
                cardBehaviourMethod.Invoke(card, null);

                var roadCells = (IReadOnlyCollection<Vector3Int>)roadCellsProp.GetValue(null);
                var committed = new HashSet<Vector3Int>(roadCells);
                Assert.IsTrue(committed.Contains(new Vector3Int(1, 0, 0)));
                Assert.IsTrue(committed.Contains(new Vector3Int(2, 0, 0)));
                Assert.IsTrue(committed.Contains(new Vector3Int(3, 0, 0)));
                Assert.IsFalse(committed.Contains(new Vector3Int(0, 1, 0)));

                var capturedList = (List<Vector3Int>)committedCellsField.GetValue(card);
                Assert.AreEqual(0, capturedList.Count);
                Assert.IsFalse((bool)hasCapturedPlanField.GetValue(card));
            }
            finally
            {
                clearMethod.Invoke(null, null);
                UnityEngine.Object.DestroyImmediate(def);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void SimulationBridge_SyncAllyRoadPath_AdjustsFollowersOnExtendAndDestroy()
        {
            var simBridgeType = Type.GetType("SimulationBridge, Assembly-CSharp");
            var networkType = Type.GetType("AllyRoadNetwork, Assembly-CSharp");
            Assert.IsNotNull(simBridgeType);
            Assert.IsNotNull(networkType);

            var initMethod = networkType.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static);
            var clearMethod = networkType.GetMethod("Clear", BindingFlags.Public | BindingFlags.Static);
            var commitMethod = networkType.GetMethod("CommitSegment", BindingFlags.Public | BindingFlags.Static);
            var syncMethod = simBridgeType.GetMethod("SyncAllyRoadPath", BindingFlags.Public | BindingFlags.Instance);
            var pathsProp = simBridgeType.GetProperty("AllyRoadPaths", BindingFlags.Public | BindingFlags.Instance);
            var emField = simBridgeType.GetField("em", BindingFlags.NonPublic | BindingFlags.Instance);
            var readyField = simBridgeType.GetField("ready", BindingFlags.NonPublic | BindingFlags.Instance);

            using var world = new World("SyncAllyRoadTestWorld");
            var em = world.EntityManager;
            var go = new GameObject("TestSimulationBridge");
            try
            {
                clearMethod.Invoke(null, null);
                initMethod.Invoke(null, new object[] { Vector3.zero, 20 });
                commitMethod.Invoke(null, new object[] { new[] { new Vector3Int(1, 0, 0), new Vector3Int(2, 0, 0) } });

                var bridge = go.AddComponent(simBridgeType);
                emField.SetValue(bridge, em);
                readyField.SetValue(bridge, true);

                syncMethod.Invoke(bridge, null);
                var paths = (IReadOnlyList<Entity>)pathsProp.GetValue(bridge);
                Assert.AreEqual(1, paths.Count);
                Entity road0 = paths[0];

                // Buffer is [ (2,0,0), (1,0,0), (0,0,0) ]
                var walkingAlly = em.CreateEntity();
                em.AddComponent<AllyTag>(walkingAlly);
                em.AddComponentData(walkingAlly, LocalTransform.FromPosition(new float3(1.5f, 0f, 0f)));
                em.AddComponentData(walkingAlly, new AllyPathFollower { PathEntity = road0, NextIndex = 0, Reversing = 0 });

                var reversingAlly = em.CreateEntity();
                em.AddComponent<AllyTag>(reversingAlly);
                em.AddComponentData(reversingAlly, LocalTransform.FromPosition(new float3(1.8f, 0f, 0f)));
                em.AddComponentData(reversingAlly, new AllyPathFollower { PathEntity = road0, NextIndex = 1, Reversing = 1 });

                // Extend tip to (4,0,0) -> buffer becomes [ (4,0,0), (3,0,0), (2,0,0), (1,0,0), (0,0,0) ]
                commitMethod.Invoke(null, new object[] { new[] { new Vector3Int(3, 0, 0), new Vector3Int(4, 0, 0) } });
                syncMethod.Invoke(bridge, null);

                var walkingAfter = em.GetComponentData<AllyPathFollower>(walkingAlly);
                Assert.AreEqual(road0, walkingAfter.PathEntity);
                Assert.AreEqual(2, walkingAfter.NextIndex);
                Assert.AreEqual(0, walkingAfter.Reversing);

                var reversingAfter = em.GetComponentData<AllyPathFollower>(reversingAlly);
                Assert.AreEqual(road0, reversingAfter.PathEntity);
                Assert.AreEqual(0, reversingAfter.Reversing);
                Assert.AreEqual(2, reversingAfter.NextIndex);

                // Add a second branch so an extra road entity is created, then collapse back to 1 road
                commitMethod.Invoke(null, new object[] { new[] { new Vector3Int(1, 1, 0), new Vector3Int(1, 2, 0) } });
                syncMethod.Invoke(bridge, null);
                Assert.AreEqual(2, paths.Count);
                Entity extraRoad = paths[1];

                var branchAlly = em.CreateEntity();
                em.AddComponent<AllyTag>(branchAlly);
                em.AddComponentData(branchAlly, LocalTransform.FromPosition(new float3(1f, 1.5f, 0f)));
                em.AddComponentData(branchAlly, new AllyPathFollower { PathEntity = extraRoad, NextIndex = 0, Reversing = 1 });

                // Rebuild single straight road so extraRoad is destroyed
                initMethod.Invoke(null, new object[] { Vector3.zero, 20 });
                commitMethod.Invoke(null, new object[] { new[] { new Vector3Int(1, 0, 0), new Vector3Int(2, 0, 0), new Vector3Int(3, 0, 0), new Vector3Int(4, 0, 0) } });
                syncMethod.Invoke(bridge, null);

                Assert.AreEqual(1, paths.Count);
                var reassigned = em.GetComponentData<AllyPathFollower>(branchAlly);
                Assert.AreEqual(paths[0], reassigned.PathEntity);
                Assert.AreEqual(0, reassigned.Reversing);
                Assert.AreEqual(3, reassigned.NextIndex);
            }
            finally
            {
                if (go != null)
                {
                    var bridge = go.GetComponent(simBridgeType);
                    if (bridge != null) readyField.SetValue(bridge, false);
                    UnityEngine.Object.DestroyImmediate(go);
                }
                clearMethod.Invoke(null, null);
            }
        }

        static void AssertContiguousFromBunker(Vector3Int bunker, List<Vector3Int> path)
        {
            Assert.GreaterOrEqual(path.Count, 2);
            Assert.AreEqual(bunker, path[0]);
            for (int i = 1; i < path.Count; i++)
            {
                int manhattan = Mathf.Abs(path[i].x - path[i - 1].x)
                              + Mathf.Abs(path[i].y - path[i - 1].y)
                              + Mathf.Abs(path[i].z - path[i - 1].z);
                Assert.AreEqual(1, manhattan);
            }
        }
    }
}
