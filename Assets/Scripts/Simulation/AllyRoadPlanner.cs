using System;
using System.Collections.Generic;
using UnityEngine;

namespace Bunker.Simulation
{
    // Pure grid planning logic for player-built ally roads: orthogonal L-segments connected
    // to the bunker or existing road cells, capped by per-card and per-level budgets, without 2x2 blobs.
    public static class AllyRoadPlanner
    {
        public static bool TryPlanSegment(
            Vector3Int bunkerCell,
            HashSet<Vector3Int> existingRoadCells,
            Vector3Int targetCell,
            int maxCardTiles,
            int remainingLevelTiles,
            Func<Vector3Int, bool> isCellAllowed,
            out List<Vector3Int> plannedCells,
            out Vector3Int anchorCell)
        {
            plannedCells = new List<Vector3Int>();
            anchorCell = bunkerCell;

            int budget = Math.Min(Math.Max(1, maxCardTiles), Math.Max(0, remainingLevelTiles));
            if (budget <= 0)
                return false;

            anchorCell = FindNearestAnchor(bunkerCell, existingRoadCells, targetCell);
            if (targetCell == anchorCell)
                return false;

            bool preferHorizontalFirst = Mathf.Abs(targetCell.x - anchorCell.x) >= Mathf.Abs(targetCell.y - anchorCell.y);

            var primary = new List<Vector3Int>();
            bool hasPrimary = TryBuildLPath(bunkerCell, existingRoadCells, anchorCell, targetCell, preferHorizontalFirst, budget, isCellAllowed, primary);

            var alternate = new List<Vector3Int>();
            bool hasAlternate = TryBuildLPath(bunkerCell, existingRoadCells, anchorCell, targetCell, !preferHorizontalFirst, budget, isCellAllowed, alternate);

            List<Vector3Int> best = PickBetterCandidate(primary, hasPrimary, alternate, hasAlternate, targetCell);

            bool reachedTarget = best != null && best.Count > 0 && best[best.Count - 1] == targetCell;
            if (!reachedTarget)
            {
                var bfs = new List<Vector3Int>();
                if (TryBuildBfsPath(bunkerCell, existingRoadCells, anchorCell, targetCell, budget, isCellAllowed, bfs))
                    best = PickBetterCandidate(best, best != null && best.Count > 0, bfs, true, targetCell);
            }

            if (best != null && best.Count > 0)
            {
                plannedCells.AddRange(best);
                return true;
            }

            plannedCells.Clear();
            return false;
        }

        static List<Vector3Int> PickBetterCandidate(
            List<Vector3Int> a, bool hasA,
            List<Vector3Int> b, bool hasB,
            Vector3Int targetCell)
        {
            if (!hasA && !hasB) return null;
            if (hasA && !hasB) return a;
            if (!hasA && hasB) return b;

            int distA = Manhattan(a[a.Count - 1], targetCell);
            int distB = Manhattan(b[b.Count - 1], targetCell);
            if (distA != distB)
                return distA < distB ? a : b;

            // Same distance to target: prefer the candidate that needed fewer tiles (or primary on tie)
            return b.Count < a.Count ? b : a;
        }

        static bool TryBuildBfsPath(
            Vector3Int bunkerCell,
            HashSet<Vector3Int> existingRoadCells,
            Vector3Int anchor,
            Vector3Int target,
            int maxCount,
            Func<Vector3Int, bool> isCellAllowed,
            List<Vector3Int> output)
        {
            output.Clear();
            var parent = new Dictionary<Vector3Int, Vector3Int>();
            var depth = new Dictionary<Vector3Int, int> { [anchor] = 0 };
            var queue = new Queue<Vector3Int>();
            queue.Enqueue(anchor);

            Vector3Int bestCell = anchor;
            int bestDist = Manhattan(anchor, target);
            int bestDepth = 0;

            while (queue.Count > 0)
            {
                var curr = queue.Dequeue();
                int currDepth = depth[curr];
                if (currDepth >= maxCount)
                    continue;

                for (int i = 0; i < FourNeighbours.Length; i++)
                {
                    var next = curr + FourNeighbours[i];
                    if (next == bunkerCell || depth.ContainsKey(next))
                        continue;
                    if (existingRoadCells != null && existingRoadCells.Contains(next))
                        continue;
                    if (isCellAllowed != null && !isCellAllowed(next))
                        continue;

                    // Validate against 2x2 solid squares using the candidate path back to anchor
                    var pathSet = new HashSet<Vector3Int>();
                    var trace = curr;
                    while (trace != anchor)
                    {
                        pathSet.Add(trace);
                        trace = parent[trace];
                    }
                    if (CreatesSolidSquare(next, existingRoadCells, pathSet))
                        continue;

                    int nextDepth = currDepth + 1;
                    depth[next] = nextDepth;
                    parent[next] = curr;
                    queue.Enqueue(next);

                    int d = Manhattan(next, target);
                    if (d < bestDist || (d == bestDist && nextDepth < bestDepth))
                    {
                        bestDist = d;
                        bestDepth = nextDepth;
                        bestCell = next;
                        if (d == 0)
                            break;
                    }
                }

                if (bestDist == 0)
                    break;
            }

            if (bestCell == anchor)
                return false;

            var currOut = bestCell;
            while (currOut != anchor)
            {
                output.Add(currOut);
                currOut = parent[currOut];
            }
            output.Reverse();
            return output.Count > 0;
        }

        static Vector3Int FindNearestAnchor(Vector3Int bunkerCell, HashSet<Vector3Int> existingRoadCells, Vector3Int targetCell)
        {
            if (existingRoadCells == null || existingRoadCells.Count == 0)
                return bunkerCell;

            Vector3Int best = bunkerCell;
            int bestDist = Manhattan(bunkerCell, targetCell);

            foreach (var cell in existingRoadCells)
            {
                int d = Manhattan(cell, targetCell);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = cell;
                }
            }
            return best;
        }

        static bool TryBuildLPath(
            Vector3Int bunkerCell,
            HashSet<Vector3Int> existingRoadCells,
            Vector3Int anchor,
            Vector3Int target,
            bool horizontalFirst,
            int maxCount,
            Func<Vector3Int, bool> isCellAllowed,
            List<Vector3Int> output)
        {
            output.Clear();
            var pending = new HashSet<Vector3Int>();
            Vector3Int current = anchor;

            if (horizontalFirst)
            {
                if (!StepAxis(bunkerCell, existingRoadCells, ref current, target.x, true, maxCount, pending, isCellAllowed, output))
                    return output.Count > 0;
                StepAxis(bunkerCell, existingRoadCells, ref current, target.y, false, maxCount, pending, isCellAllowed, output);
            }
            else
            {
                if (!StepAxis(bunkerCell, existingRoadCells, ref current, target.y, false, maxCount, pending, isCellAllowed, output))
                    return output.Count > 0;
                StepAxis(bunkerCell, existingRoadCells, ref current, target.x, true, maxCount, pending, isCellAllowed, output);
            }

            return output.Count > 0;
        }

        static bool StepAxis(
            Vector3Int bunkerCell,
            HashSet<Vector3Int> existingRoadCells,
            ref Vector3Int current,
            int targetCoord,
            bool xAxis,
            int maxCount,
            HashSet<Vector3Int> pending,
            Func<Vector3Int, bool> isCellAllowed,
            List<Vector3Int> output)
        {
            int coord = xAxis ? current.x : current.y;
            int dir = Math.Sign(targetCoord - coord);
            if (dir == 0)
                return true;

            while ((xAxis ? current.x : current.y) != targetCoord && output.Count < maxCount)
            {
                Vector3Int next = current;
                if (xAxis) next.x += dir;
                else next.y += dir;

                if (next == bunkerCell || pending.Contains(next) || (existingRoadCells != null && existingRoadCells.Contains(next)))
                    return false;

                if (CreatesSolidSquare(next, existingRoadCells, pending))
                    return false;

                if (isCellAllowed != null && !isCellAllowed(next))
                    return false;

                output.Add(next);
                pending.Add(next);
                current = next;
            }
            return true;
        }

        // Prevents messy 2x2 road blobs so ally paths stay clean and readable
        static bool CreatesSolidSquare(Vector3Int cell, HashSet<Vector3Int> existingRoadCells, HashSet<Vector3Int> pending)
        {
            for (int ox = -1; ox <= 0; ox++)
            {
                for (int oy = -1; oy <= 0; oy++)
                {
                    int count = 0;
                    for (int dx = 0; dx <= 1; dx++)
                    {
                        for (int dy = 0; dy <= 1; dy++)
                        {
                            var c = new Vector3Int(cell.x + ox + dx, cell.y + oy + dy, cell.z);
                            if (c == cell || pending.Contains(c) || (existingRoadCells != null && existingRoadCells.Contains(c)))
                                count++;
                        }
                    }
                    if (count == 4)
                        return true;
                }
            }
            return false;
        }

        static readonly Vector3Int[] FourNeighbours =
        {
            Vector3Int.right,
            Vector3Int.left,
            Vector3Int.up,
            Vector3Int.down
        };

        public static bool IsRoadTerritory(bool inFlagTerritory, bool inEnemyTerritory) => inFlagTerritory || inEnemyTerritory;

        // BFS over 4-neighbour road cells starting at bunkerCell; returns one bunker-first path per leaf
        // (reachable road cell with exactly 1 road neighbour, counting bunkerCell), ordered by distance desc, then x, then y.
        public static List<List<Vector3Int>> BuildLeafPaths(Vector3Int bunkerCell, IReadOnlyCollection<Vector3Int> roadCells)
        {
            var paths = new List<List<Vector3Int>>();
            if (roadCells == null || roadCells.Count == 0)
                return paths;

            var roadSet = new HashSet<Vector3Int>(roadCells);
            var parent = new Dictionary<Vector3Int, Vector3Int>();
            var dist = new Dictionary<Vector3Int, int> { [bunkerCell] = 0 };
            var queue = new Queue<Vector3Int>();
            queue.Enqueue(bunkerCell);

            while (queue.Count > 0)
            {
                var curr = queue.Dequeue();
                int nextDist = dist[curr] + 1;
                for (int i = 0; i < FourNeighbours.Length; i++)
                {
                    var next = curr + FourNeighbours[i];
                    if (next == bunkerCell || !roadSet.Contains(next) || dist.ContainsKey(next))
                        continue;
                    dist[next] = nextDist;
                    parent[next] = curr;
                    queue.Enqueue(next);
                }
            }

            var leaves = new List<Vector3Int>();
            foreach (var kvp in dist)
            {
                var cell = kvp.Key;
                if (cell == bunkerCell)
                    continue;

                int neighbours = 0;
                for (int i = 0; i < FourNeighbours.Length; i++)
                {
                    var n = cell + FourNeighbours[i];
                    if (n == bunkerCell || roadSet.Contains(n))
                        neighbours++;
                }
                if (neighbours == 1)
                    leaves.Add(cell);
            }

            leaves.Sort((a, b) =>
            {
                int cmp = dist[b].CompareTo(dist[a]);
                if (cmp != 0) return cmp;
                cmp = a.x.CompareTo(b.x);
                if (cmp != 0) return cmp;
                cmp = a.y.CompareTo(b.y);
                return cmp != 0 ? cmp : a.z.CompareTo(b.z);
            });

            for (int i = 0; i < leaves.Count; i++)
            {
                var leaf = leaves[i];
                var path = new List<Vector3Int>(dist[leaf] + 1);
                var curr = leaf;
                while (curr != bunkerCell)
                {
                    path.Add(curr);
                    curr = parent[curr];
                }
                path.Add(bunkerCell);
                path.Reverse();
                paths.Add(path);
            }

            return paths;
        }

        static int Manhattan(Vector3Int a, Vector3Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);
    }
}
