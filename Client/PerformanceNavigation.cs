using System;
using System.Collections.Generic;
using System.Drawing;

namespace DeadSignalNative
{
    internal sealed partial class GameForm
    {
        // Parent wiring (keep signatures/arguments of the original delegating methods):
        // IsBlocked -> PerformanceIsBlocked; ShotBlockedAt -> PerformanceShotBlockedAt;
        // SolidPropBlocksSegment -> PerformanceSolidPropBlocksSegment;
        // TileBlockedAt -> PerformanceTileBlockedAt; TileAt -> PerformanceTileAt;
        // ClosedDoorAtCell -> PerformanceClosedDoorAtCell;
        // TryUnreachablePathTargetForZombie -> PerformanceTryUnreachablePathTargetForZombie.
        // UpdateGame: BeginPerformanceNavigationTick(dt) after the SMP early return.
        // BuildPathWalkableCache: SynchronizePerformanceNavigationWorld first.
        // CompletePathFieldRebuild: PerformanceNavigationPathFieldRebuilt last.
        // ResetPathFieldInvalidation/MarkAllSpatialIndexesDirty/InvalidateRoomUnlockCache:
        // call InvalidatePerformanceNavigationWorld. Also call immediately after prop
        // replacement/destruction in ApplyRemoteProp/DestroyProp, or any mid-tick
        // X/Y/Scale/Key/Room/visual geometry/BaseMap edits. Do NOT wire this to generic
        // MarkPathFieldDirty: ordinary target changes must retain shared components.
        private const int PerformanceNavigationNodesPerTick = 4096;
        private const int PerformanceNavigationNodesPerQuery = 128;
        private const int PerformanceNavigationQueryLimit = 256;
        private const int PerformanceNavigationRadiusLimit = 64;
        private const double PerformanceNavigationTargetRefreshSeconds = 0.20;
        private static readonly int[] performanceNavigationDx = { 1, -1, 0, 0, 1, -1, 1, -1 };
        private static readonly int[] performanceNavigationDy = { 0, 0, 1, -1, 1, 1, -1, -1 };
        private NativeContent performanceNavigationContent;
        private readonly List<PerformancePropSnapshot> performanceNavigationProps = new List<PerformancePropSnapshot>();
        private readonly List<PerformanceDoorSnapshot> performanceNavigationDoors = new List<PerformanceDoorSnapshot>();
        private readonly WorldSpatialIndex<WorldProp> performanceCollisionIndex = new WorldSpatialIndex<WorldProp>(4.0);
        private readonly List<WorldProp> performanceCollisionCandidates = new List<WorldProp>(32);
        private bool performanceCollisionDirty = true;
        private bool performanceNavigationWorldDirty = true;
        private bool performanceNavigationTopologyDirty = true;
        private double performanceCollisionMaxRadius;
        private bool[] performanceClosedDoorCells;
        private bool[] performanceNavigationWalkable;
        private bool[] performanceNavigationReachable;
        private int[] performanceNavigationComponentIds;
        private readonly List<PerformanceNavigationComponent> performanceNavigationComponents = new List<PerformanceNavigationComponent>();
        private PerformanceNavigationComponent performanceNavigationBuilding;
        private readonly Queue<PerformanceNavigationCandidates> performanceNavigationCandidateBuilds = new Queue<PerformanceNavigationCandidates>();
        private readonly Queue<PerformanceNavigationCandidates> performanceNavigationCandidateOrder = new Queue<PerformanceNavigationCandidates>();
        private readonly Dictionary<PerformanceNavigationQueryKey, PerformanceNavigationQuery> performanceNavigationQueries = new Dictionary<PerformanceNavigationQueryKey, PerformanceNavigationQuery>();
        private readonly Queue<PerformanceNavigationQueryKey> performanceNavigationQueryOrder = new Queue<PerformanceNavigationQueryKey>();
        private readonly Dictionary<Zombie, PerformanceNavigationQuery> performanceNavigationFollowers = new Dictionary<Zombie, PerformanceNavigationQuery>();
        private readonly Queue<Zombie> performanceNavigationFollowerOrder = new Queue<Zombie>();
        private double performanceNavigationTime;
        private int performanceNavigationBudget = PerformanceNavigationNodesPerTick;
        private long performanceNavigationVisited;
        private long performanceNavigationSearches;
        private long performanceNavigationQueryNodes;
        private long performanceNavigationRadiusNodes;
        private long performanceCollisionExactTests;

        private struct PerformancePropSnapshot
        {
            internal WorldProp Prop;
            internal double X, Y, Scale, SolidRadius;
            internal string Key, Room;
            internal bool Destroyed, ShootThrough;

            internal bool Matches(WorldProp prop, PropVisualDef visual)
            {
                return ReferenceEquals(Prop, prop) && X.Equals(prop.X) && Y.Equals(prop.Y)
                    && Scale.Equals(prop.Scale) && SolidRadius.Equals(visual.SolidRadius)
                    && Key == prop.Key && Room == prop.Room && Destroyed == prop.Destroyed
                    && ShootThrough == visual.ShootThrough;
            }
        }

        private struct PerformanceDoorSnapshot
        {
            internal WorldDoor Door;
            internal int X, Y, W, H;
            internal bool Open;
            internal string Unlocks;

            internal bool Matches(WorldDoor door)
            {
                return ReferenceEquals(Door, door) && (door == null ||
                    (X == door.X && Y == door.Y && W == door.W && H == door.H && Open == door.Open && Unlocks == door.Unlocks));
            }
        }

        // InvalidateRoomUnlockCache, MarkAllSpatialIndexesDirty, prop mutation and map
        // replacement must call this before another collision/routing query can run.
        private void InvalidatePerformanceNavigationWorld()
        {
            deathmatchNavigationContent = null;
            performanceNavigationWorldDirty = true;
            performanceCollisionDirty = true;
            performanceClosedDoorCells = null;
            performanceNavigationTopologyDirty = true;
            PerformanceNavigationClearComponents();
        }

        private void BeginPerformanceNavigationTick(double dt = 1.0 / 60.0, int nodeBudget = PerformanceNavigationNodesPerTick)
        {
            performanceNavigationBudget = Math.Max(1, Math.Min(PerformanceNavigationNodesPerTick, nodeBudget));
            if (!BadNumber(dt)) performanceNavigationTime += Math.Max(0.0, dt);
            SynchronizePerformanceNavigationWorld();
            if (!performanceNavigationTopologyDirty)
            {
                PerformanceNavigationContinueComponent();
                PerformanceNavigationContinueCandidates();
                // Resume actors in rotating order before admitting this tick's new
                // positions. A moving early actor cannot monopolize all fresh work.
                int followers = performanceNavigationFollowerOrder.Count;
                for (int i = 0; i < followers && performanceNavigationBudget > 0; i++)
                {
                    Zombie actor = performanceNavigationFollowerOrder.Dequeue();
                    performanceNavigationFollowerOrder.Enqueue(actor);
                    PerformanceNavigationQuery query = performanceNavigationFollowers[actor];
                    if (!query.Complete) PerformanceNavigationContinueQuery(query);
                }
            }
        }

        // One exact snapshot comparison per tick, not one full-prop scan per query.
        // Explicit invalidation covers mutations occurring after this tick's comparison.
        private void SynchronizePerformanceNavigationWorld()
        {
            bool changed = performanceNavigationWorldDirty || !ReferenceEquals(performanceNavigationContent, content)
                || performanceNavigationProps.Count != worldProps.Count || performanceNavigationDoors.Count != worldDoors.Count;
            if (!changed)
            {
                for (int i = 0; i < worldProps.Count; i++)
                {
                    WorldProp prop = worldProps[i];
                    if (!performanceNavigationProps[i].Matches(prop, VisualFor(prop.Key))) { changed = true; break; }
                }
            }
            if (!changed)
            {
                for (int i = 0; i < worldDoors.Count; i++)
                    if (!performanceNavigationDoors[i].Matches(worldDoors[i])) { changed = true; break; }
            }
            if (!changed) return;
            performanceNavigationContent = content;
            performanceNavigationWorldDirty = false;
            performanceNavigationProps.Clear();
            foreach (WorldProp prop in worldProps)
            {
                PropVisualDef visual = VisualFor(prop.Key);
                performanceNavigationProps.Add(new PerformancePropSnapshot { Prop = prop, X = prop.X, Y = prop.Y,
                    Scale = prop.Scale, SolidRadius = visual.SolidRadius, Key = prop.Key, Room = prop.Room,
                    Destroyed = prop.Destroyed, ShootThrough = visual.ShootThrough });
            }
            performanceNavigationDoors.Clear();
            foreach (WorldDoor door in worldDoors)
                performanceNavigationDoors.Add(door == null ? new PerformanceDoorSnapshot() :
                    new PerformanceDoorSnapshot { Door = door, X = door.X, Y = door.Y, W = door.W, H = door.H, Open = door.Open, Unlocks = door.Unlocks });
            performanceCollisionDirty = true;
            performanceClosedDoorCells = null;
            performanceNavigationTopologyDirty = true;
            PerformanceNavigationClearComponents();
            roomUnlockCache.Clear();
            MarkPathFieldDirty("performance navigation topology", true);
        }

        private void EnsurePerformanceCollisionIndex()
        {
            if (performanceNavigationWorldDirty || !ReferenceEquals(performanceNavigationContent, content)
                || performanceNavigationProps.Count != worldProps.Count || performanceNavigationDoors.Count != worldDoors.Count)
                SynchronizePerformanceNavigationWorld();
            if (!performanceCollisionDirty) return;
            performanceCollisionIndex.Clear();
            performanceCollisionMaxRadius = 0.0;
            foreach (WorldProp prop in worldProps)
            {
                PropVisualDef visual = VisualFor(prop.Key);
                // Include locked/destroyed props: narrowphase reads live rules, and
                // destroyed replacements can become solid again within the same tick.
                if (visual.SolidRadius <= 0) continue;
                performanceCollisionIndex.Add(prop, prop.X, prop.Y);
                performanceCollisionMaxRadius = Math.Max(performanceCollisionMaxRadius, Math.Abs(visual.SolidRadius * prop.Scale));
            }
            performanceCollisionDirty = false;
        }

        private List<WorldProp> PerformanceCollisionQuery(double x1, double y1, double x2, double y2, double radius)
        {
            EnsurePerformanceCollisionIndex();
            // WorldSpatialIndex uses a square query. This contains the entire expanded
            // swept AABB, including large props whose centers lie outside the segment.
            double halfSpan = Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)) * 0.5;
            return performanceCollisionIndex.Query(x1 * 0.5 + x2 * 0.5, y1 * 0.5 + y2 * 0.5,
                halfSpan + Math.Abs(radius) + performanceCollisionMaxRadius, performanceCollisionCandidates);
        }

        private bool PerformanceIsBlocked(double x, double y, double radius, bool player)
        {
            if (PerformanceTileBlockedAt(x, y, radius)) return true;
            List<WorldProp> candidates = PerformanceCollisionQuery(x, y, x, y, radius);
            for (int i = 0; i < candidates.Count; i++)
            {
                WorldProp prop = candidates[i];
                if (prop.Destroyed || !IsRoomUnlocked(prop.Room)) continue;
                PropVisualDef visual = VisualFor(prop.Key);
                if (visual.SolidRadius <= 0) continue;
                if (player && visual.Jumpable && playerZ >= visual.JumpClearZ) continue;
                double blockRadius = radius + visual.SolidRadius * prop.Scale;
                performanceCollisionExactTests++;
                if (DistanceSquared(x, y, prop.X, prop.Y) < blockRadius * blockRadius) return true;
            }
            return false;
        }

        private bool PerformanceShotBlockedAt(double x, double y, double radius)
        {
            if (PerformanceTileBlockedAt(x, y, radius)) return true;
            return PerformanceSolidPropBlocksSegment(x, y, x, y, radius, true);
        }

        private bool PerformanceSolidPropBlocksSegment(double x1, double y1, double x2, double y2, double radius, bool ignoreShootThrough)
        {
            List<WorldProp> candidates = PerformanceCollisionQuery(x1, y1, x2, y2, radius);
            for (int i = 0; i < candidates.Count; i++)
            {
                WorldProp prop = candidates[i];
                if (prop.Destroyed || !IsRoomUnlocked(prop.Room)) continue;
                PropVisualDef visual = VisualFor(prop.Key);
                if (visual.SolidRadius <= 0 || (ignoreShootThrough && visual.ShootThrough)) continue;
                double blockRadius = radius + visual.SolidRadius * prop.Scale;
                performanceCollisionExactTests++;
                if (DistancePointToSegmentSquared(prop.X, prop.Y, x1, y1, x2, y2) < blockRadius * blockRadius) return true;
            }
            return false;
        }

        private bool PerformanceTileBlockedAt(double x, double y, double radius)
        {
            return PerformanceTileAt(FastFloor(x), FastFloor(y)) > 0
                || PerformanceTileAt(FastFloor(x - radius), FastFloor(y - radius)) > 0
                || PerformanceTileAt(FastFloor(x + radius), FastFloor(y - radius)) > 0
                || PerformanceTileAt(FastFloor(x - radius), FastFloor(y + radius)) > 0
                || PerformanceTileAt(FastFloor(x + radius), FastFloor(y + radius)) > 0;
        }

        private int PerformanceTileAt(int x, int y)
        {
            if (!content.IsInside(x, y)) return 1;
            int tile = content.BaseMap[x, y];
            return tile > 0 ? tile : (PerformanceClosedDoorAtCell(x, y) ? 4 : 0);
        }

        private bool PerformanceClosedDoorAtCell(int x, int y)
        {
            EnsurePerformanceCollisionIndex();
            if (!content.IsInside(x, y)) return false;
            if (performanceClosedDoorCells == null)
            {
                performanceClosedDoorCells = new bool[content.MapW * content.MapH];
                foreach (WorldDoor door in worldDoors)
                {
                    if (door == null || door.Open) continue;
                    int maxX = (int)Math.Min(content.MapW, (long)door.X + door.W);
                    int maxY = (int)Math.Min(content.MapH, (long)door.Y + door.H);
                    for (int yy = Math.Max(0, door.Y); yy < maxY; yy++)
                    for (int xx = Math.Max(0, door.X); xx < maxX; xx++)
                        performanceClosedDoorCells[CellIndex(xx, yy)] = true;
                }
            }
            return performanceClosedDoorCells[CellIndex(x, y)];
        }

        private void PerformanceNavigationClearQueries()
        {
            performanceNavigationQueries.Clear();
            performanceNavigationQueryOrder.Clear();
            performanceNavigationFollowers.Clear();
            performanceNavigationFollowerOrder.Clear();
        }

        private void PerformanceNavigationClearComponents()
        {
            performanceNavigationComponentIds = null;
            performanceNavigationComponents.Clear();
            performanceNavigationBuilding = null;
            performanceNavigationCandidateBuilds.Clear();
            performanceNavigationCandidateOrder.Clear();
            performanceNavigationWalkable = null;
            performanceNavigationReachable = null;
            PerformanceNavigationClearQueries();
        }

        // Call at the END of CompletePathFieldRebuild. Target movement must not discard
        // the shared components when walkability has not changed.
        private void PerformanceNavigationPathFieldRebuilt()
        {
            int count = content.MapW * content.MapH;
            bool topology = performanceNavigationWalkable == null || performanceNavigationWalkable.Length != count;
            bool targets = performanceNavigationReachable == null || performanceNavigationReachable.Length != count;
            if (!topology)
                for (int i = 0; i < count; i++)
                    if (performanceNavigationWalkable[i] != pathWalkableCache[i]) { topology = true; break; }
            if (!targets)
                for (int i = 0; i < count; i++)
                    if (performanceNavigationReachable[i] != (pathDistances[i] >= 0)) { targets = true; break; }
            if (topology)
            {
                PerformanceNavigationClearComponents();
                performanceNavigationWalkable = (bool[])pathWalkableCache.Clone();
                performanceNavigationComponentIds = new int[count];
            }
            if (topology || targets)
            {
                PerformanceNavigationClearQueries();
                performanceNavigationReachable = new bool[count];
                for (int i = 0; i < count; i++) performanceNavigationReachable[i] = pathDistances[i] >= 0;
            }
            performanceNavigationTopologyDirty = false;
        }

        private sealed class PerformanceNavigationNode
        {
            internal int MinX, MinY, MaxX, MaxY;
            internal PerformanceNavigationNode Left, Right;
            internal bool Leaf { get { return MinX == MaxX && MinY == MaxY; } }
        }

        private sealed class PerformanceNavigationComponent
        {
            internal int Id, Head;
            internal bool Complete;
            internal readonly List<int> Cells = new List<int>();
            internal readonly Dictionary<double, PerformanceNavigationCandidates> Radii = new Dictionary<double, PerformanceNavigationCandidates>();
        }

        private sealed class PerformanceNavigationCandidates
        {
            internal PerformanceNavigationComponent Component;
            internal double Radius;
            internal int Head;
            internal bool Complete;
            internal PerformanceNavigationNode Root;
            internal readonly Dictionary<int, PerformanceNavigationNode> Doors = new Dictionary<int, PerformanceNavigationNode>();
        }

        private PerformanceNavigationNode PerformanceNavigationInsert(PerformanceNavigationNode node, int x, int y, int minX, int minY, int maxX, int maxY)
        {
            if (node == null) node = new PerformanceNavigationNode { MinX = minX, MinY = minY, MaxX = maxX, MaxY = maxY };
            if (node.Leaf) return node;
            if (maxX - minX >= maxY - minY)
            {
                int mid = minX + (maxX - minX) / 2;
                if (x <= mid) node.Left = PerformanceNavigationInsert(node.Left, x, y, minX, minY, mid, maxY);
                else node.Right = PerformanceNavigationInsert(node.Right, x, y, mid + 1, minY, maxX, maxY);
            }
            else
            {
                int mid = minY + (maxY - minY) / 2;
                if (y <= mid) node.Left = PerformanceNavigationInsert(node.Left, x, y, minX, minY, maxX, mid);
                else node.Right = PerformanceNavigationInsert(node.Right, x, y, minX, mid + 1, maxX, maxY);
            }
            return node;
        }

        private void PerformanceNavigationContinueComponent()
        {
            PerformanceNavigationComponent component = performanceNavigationBuilding;
            if (component == null) return;
            while (component.Head < component.Cells.Count && performanceNavigationBudget > 0)
            {
                performanceNavigationBudget--;
                performanceNavigationVisited++;
                int cell = component.Cells[component.Head++];
                int x = cell % content.MapW, y = cell / content.MapW;
                for (int i = 0; i < performanceNavigationDx.Length; i++)
                {
                    int dx = performanceNavigationDx[i], dy = performanceNavigationDy[i];
                    int nx = x + dx, ny = y + dy;
                    if (!WalkableCell(nx, ny)) continue;
                    if (dx != 0 && dy != 0 && (!WalkableCell(x + dx, y) || !WalkableCell(x, y + dy))) continue;
                    int next = CellIndex(nx, ny);
                    if (performanceNavigationComponentIds[next] != 0) continue;
                    performanceNavigationComponentIds[next] = component.Id;
                    component.Cells.Add(next);
                }
            }
            if (component.Head == component.Cells.Count)
            {
                component.Complete = true;
                performanceNavigationBuilding = null;
            }
        }

        // Radius validity depends only on geometry, never on the moving enemy/target.
        // Expensive negative stand tests therefore finish once and are shared even
        // when every enemy and target crosses a cell boundary on every update.
        private void PerformanceNavigationContinueCandidates()
        {
            while (performanceNavigationCandidateBuilds.Count > 0)
            {
                PerformanceNavigationCandidates candidates = performanceNavigationCandidateBuilds.Peek();
                while (candidates.Head < candidates.Component.Cells.Count && performanceNavigationBudget > 0)
                {
                    performanceNavigationBudget--;
                    performanceNavigationRadiusNodes++;
                    int cell = candidates.Component.Cells[candidates.Head++];
                    int x = cell % content.MapW, y = cell / content.MapW;
                    if (PerformanceIsBlocked(x + 0.5, y + 0.5, Math.Max(0.12, candidates.Radius), false)) continue;
                    candidates.Root = PerformanceNavigationInsert(candidates.Root, x, y, 0, 0, content.MapW - 1, content.MapH - 1);
                    for (int d = 0; d < worldDoors.Count; d++)
                    {
                        WorldDoor door = worldDoors[d];
                        if (door == null || door.Open || !CellAdjacentToDoor(x, y, door)) continue;
                        PerformanceNavigationNode node;
                        candidates.Doors.TryGetValue(d, out node);
                        candidates.Doors[d] = PerformanceNavigationInsert(node, x, y, 0, 0, content.MapW - 1, content.MapH - 1);
                        break;
                    }
                }
                if (candidates.Head != candidates.Component.Cells.Count) return;
                candidates.Complete = true;
                performanceNavigationCandidateBuilds.Dequeue();
            }
        }

        private struct PerformanceNavigationQueryKey : IEquatable<PerformanceNavigationQueryKey>
        {
            internal int Component, Player, CellX, CellY, TargetCellX, TargetCellY;
            internal double Radius;
            public bool Equals(PerformanceNavigationQueryKey other)
            {
                return Component == other.Component && Player == other.Player && CellX == other.CellX && CellY == other.CellY
                    && TargetCellX == other.TargetCellX && TargetCellY == other.TargetCellY && Radius.Equals(other.Radius);
            }
            public override bool Equals(object value) { return value is PerformanceNavigationQueryKey && Equals((PerformanceNavigationQueryKey)value); }
            public override int GetHashCode()
            {
                unchecked { return (((((Component * 397 ^ Player) * 397 ^ CellX) * 397 ^ CellY) * 397 ^ TargetCellX) * 397 ^ TargetCellY) * 397 ^ Radius.GetHashCode(); }
            }
        }

        private struct PerformanceNavigationWork
        {
            internal PerformanceNavigationNode Node;
            internal int Door;
            internal double Bound;
        }

        private struct PerformanceNavigationDoorCost
        {
            internal double Bonus, TargetCost;
        }

        private sealed class PerformanceNavigationQuery
        {
            internal PerformanceNavigationQueryKey Key;
            internal PerformanceNavigationCandidates Candidates;
            internal double X, Y, TargetX, TargetY, SnapshotTime;
            internal readonly List<PerformanceNavigationWork> Heap = new List<PerformanceNavigationWork>();
            internal readonly Dictionary<int, PerformanceNavigationDoorCost> DoorCosts = new Dictionary<int, PerformanceNavigationDoorCost>();
            internal bool AnyPhase, Complete, Found;
            internal double Best = double.MaxValue;
            internal PointF Point;
        }

        private double PerformanceNavigationBound(PerformanceNavigationQuery query, PerformanceNavigationNode node, int doorIndex)
        {
            double nearestX = Clamp(query.X, node.MinX + 0.5, node.MaxX + 0.5);
            double nearestY = Clamp(query.Y, node.MinY + 0.5, node.MaxY + 0.5);
            double fromEnemy = DistanceSquared(nearestX, nearestY, query.X, query.Y);
            if (doorIndex >= 0)
            {
                // Keep the original evaluation order at leaves, including its ties.
                PerformanceNavigationDoorCost cost = query.DoorCosts[doorIndex];
                return cost.Bonus + fromEnemy * 0.08 + cost.TargetCost;
            }
            // The weighted quadratic has one continuous minimizer. Clamping that
            // minimizer gives a tight bound, including for far-away moving targets.
            nearestX = Clamp((query.TargetX + query.X * 0.02) / 1.02, node.MinX + 0.5, node.MaxX + 0.5);
            nearestY = Clamp((query.TargetY + query.Y * 0.02) / 1.02, node.MinY + 0.5, node.MaxY + 0.5);
            return DistanceSquared(nearestX, nearestY, query.TargetX, query.TargetY)
                + DistanceSquared(nearestX, nearestY, query.X, query.Y) * 0.02;
        }

        private void PerformanceNavigationPush(PerformanceNavigationQuery query, PerformanceNavigationNode node, int door)
        {
            if (node == null) return;
            double bound = PerformanceNavigationBound(query, node, door);
            if (bound > query.Best) return;
            PerformanceNavigationWork work = new PerformanceNavigationWork { Node = node, Door = door, Bound = bound };
            int index = query.Heap.Count;
            query.Heap.Add(work);
            while (index > 0)
            {
                int parent = (index - 1) / 2;
                if (query.Heap[parent].Bound <= bound) break;
                query.Heap[index] = query.Heap[parent];
                index = parent;
            }
            query.Heap[index] = work;
        }

        private static PerformanceNavigationWork PerformanceNavigationPop(PerformanceNavigationQuery query)
        {
            PerformanceNavigationWork result = query.Heap[0];
            int lastIndex = query.Heap.Count - 1;
            PerformanceNavigationWork last = query.Heap[lastIndex];
            query.Heap.RemoveAt(lastIndex);
            if (lastIndex == 0) return result;
            int index = 0;
            while (index * 2 + 1 < lastIndex)
            {
                int child = index * 2 + 1;
                if (child + 1 < lastIndex && query.Heap[child + 1].Bound < query.Heap[child].Bound) child++;
                if (query.Heap[child].Bound >= last.Bound) break;
                query.Heap[index] = query.Heap[child];
                index = child;
            }
            query.Heap[index] = last;
            return result;
        }

        private void PerformanceNavigationContinueQuery(PerformanceNavigationQuery query)
        {
            int remaining = PerformanceNavigationNodesPerQuery;
            while (!query.Complete)
            {
                if (query.Heap.Count == 0)
                {
                    if (!query.AnyPhase && !query.Found)
                    {
                        query.AnyPhase = true;
                        PerformanceNavigationPush(query, query.Candidates.Root, -1);
                        if (query.Heap.Count == 0) { query.Complete = true; return; }
                    }
                    else { query.Complete = true; return; }
                }
                if (performanceNavigationBudget <= 0 || remaining-- <= 0) return;
                performanceNavigationBudget--;
                performanceNavigationQueryNodes++;
                PerformanceNavigationWork work = PerformanceNavigationPop(query);
                if (work.Bound > query.Best) { query.Heap.Clear(); continue; }
                if (!work.Node.Leaf)
                {
                    PerformanceNavigationPush(query, work.Node.Left, work.Door);
                    PerformanceNavigationPush(query, work.Node.Right, work.Door);
                    continue;
                }
                double x = work.Node.MinX + 0.5, y = work.Node.MinY + 0.5;
                if (!query.Found || work.Bound < query.Best || (work.Bound == query.Best
                    && (y < query.Point.Y || (y == query.Point.Y && x < query.Point.X))))
                {
                    query.Best = work.Bound;
                    query.Point = new PointF((float)x, (float)y);
                    query.Found = true;
                }
            }
        }

        private bool PerformanceTryUnreachablePathTargetForZombie(Zombie z, TargetPoint target, out PointF point)
        {
            point = PointF.Empty;
            if (z == null || target.IsDecoy || BadNumber(z.X) || BadNumber(z.Y) || BadNumber(z.Radius)
                || BadNumber(target.X) || BadNumber(target.Y)) return false;
            EnsurePerformanceCollisionIndex();
            if (performanceNavigationTopologyDirty) RebuildPathField();
            int x = FastFloor(z.X), y = FastFloor(z.Y);
            if (!content.IsInside(x, y) || !WalkableCell(x, y)) return false;
            // A topology refresh can connect this cell. Let the normal field take over
            // next update without spending any disconnected search work this update.
            point = new PointF((float)z.X, (float)z.Y);
            if (pathDistances[CellIndex(x, y)] >= 0) return true;
            int id = performanceNavigationComponentIds[CellIndex(x, y)];
            if (id == 0 && performanceNavigationBuilding == null)
            {
                PerformanceNavigationComponent created = new PerformanceNavigationComponent { Id = performanceNavigationComponents.Count + 1 };
                created.Cells.Add(CellIndex(x, y));
                performanceNavigationComponentIds[CellIndex(x, y)] = created.Id;
                performanceNavigationComponents.Add(created);
                performanceNavigationBuilding = created;
                performanceNavigationSearches++;
                id = created.Id;
            }
            PerformanceNavigationContinueComponent();
            if (id == 0) id = performanceNavigationComponentIds[CellIndex(x, y)];
            if (id == 0) return true;
            PerformanceNavigationComponent component = performanceNavigationComponents[id - 1];
            if (!component.Complete) return true;
            PerformanceNavigationCandidates candidates;
            if (!component.Radii.TryGetValue(z.Radius, out candidates))
            {
                if (performanceNavigationCandidateOrder.Count >= PerformanceNavigationRadiusLimit)
                {
                    PerformanceNavigationCandidates oldest = performanceNavigationCandidateOrder.Peek();
                    if (!oldest.Complete) return true;
                    performanceNavigationCandidateOrder.Dequeue();
                    oldest.Component.Radii.Remove(oldest.Radius);
                    PerformanceNavigationClearQueries();
                }
                candidates = new PerformanceNavigationCandidates { Component = component, Radius = z.Radius };
                component.Radii.Add(z.Radius, candidates);
                performanceNavigationCandidateOrder.Enqueue(candidates);
                performanceNavigationCandidateBuilds.Enqueue(candidates);
            }
            PerformanceNavigationContinueCandidates();
            if (!candidates.Complete) return true;
            PerformanceNavigationQueryKey key = new PerformanceNavigationQueryKey { Component = id, Player = target.PlayerIndex,
                CellX = x, CellY = y, TargetCellX = FastFloor(target.X), TargetCellY = FastFloor(target.Y), Radius = z.Radius };
            PerformanceNavigationQuery query;
            // Pin unfinished work to its actor across cell boundaries. Geometry and
            // target ownership invalidate immediately; continuous motion does not.
            bool pinned = performanceNavigationFollowers.TryGetValue(z, out query) && !query.Complete
                && ReferenceEquals(query.Candidates, candidates) && query.Key.Player == target.PlayerIndex;
            if (!pinned)
            {
                bool exists = performanceNavigationQueries.TryGetValue(key, out query);
                bool expired = exists && query.Complete && performanceNavigationTime - query.SnapshotTime >= PerformanceNavigationTargetRefreshSeconds
                    && (query.X != z.X || query.Y != z.Y || query.TargetX != target.X || query.TargetY != target.Y);
                if (!exists || expired)
                {
                    if (!exists)
                    {
                        if (performanceNavigationQueries.Count >= PerformanceNavigationQueryLimit)
                            performanceNavigationQueries.Remove(performanceNavigationQueryOrder.Dequeue());
                        performanceNavigationQueryOrder.Enqueue(key);
                    }
                    query = new PerformanceNavigationQuery { Key = key, Candidates = candidates, X = z.X, Y = z.Y,
                        TargetX = target.X, TargetY = target.Y, SnapshotTime = performanceNavigationTime };
                    foreach (KeyValuePair<int, PerformanceNavigationNode> candidate in candidates.Doors)
                    {
                        WorldDoor door = worldDoors[candidate.Key];
                        query.DoorCosts[candidate.Key] = new PerformanceNavigationDoorCost { Bonus = ClosedDoorHasPathSide(door) ? -100000.0 : 0.0,
                            TargetCost = DistanceSquared(door.X + door.W * 0.5, door.Y + door.H * 0.5, target.X, target.Y) * 0.18 };
                        PerformanceNavigationPush(query, candidate.Value, candidate.Key);
                    }
                    performanceNavigationQueries[key] = query;
                }
            }
            if (!performanceNavigationFollowers.ContainsKey(z))
            {
                if (performanceNavigationFollowers.Count >= PerformanceNavigationQueryLimit)
                    performanceNavigationFollowers.Remove(performanceNavigationFollowerOrder.Dequeue());
                performanceNavigationFollowerOrder.Enqueue(z);
            }
            performanceNavigationFollowers[z] = query;
            PerformanceNavigationContinueQuery(query);
            if (query.Complete && !query.Found) { point = PointF.Empty; return false; }
            // Do not publish a stale moving-target result just because its work was
            // budget-delayed. It is completed (never restarted), then refreshed on
            // the next request. Static targets/actors can keep their exact result.
            bool fresh = performanceNavigationTime - query.SnapshotTime < PerformanceNavigationTargetRefreshSeconds
                || (query.X == z.X && query.Y == z.Y && query.TargetX == target.X && query.TargetY == target.Y);
            if (query.Found && fresh) point = query.Point;
            return true;
        }
    }
}
