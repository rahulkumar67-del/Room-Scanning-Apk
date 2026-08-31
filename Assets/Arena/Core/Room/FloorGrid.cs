using System.Collections.Generic;
using UnityEngine;

namespace Arena.Core.Room
{
    /// <summary>
    /// A uniform occupancy grid over the room floor, used for ground-enemy navigation
    /// instead of a runtime NavMesh bake. Three reasons for rolling our own:
    /// it is deterministic (so it can be unit tested), it costs nothing to rebuild when
    /// furniture moves, and it gives us the clearance field the AI needs for cover
    /// selection for free.
    /// </summary>
    public sealed class FloorGrid
    {
        public const float DefaultCell = 0.15f;

        readonly bool[] _walkable;
        readonly float[] _clearance;

        public int Width { get; }
        public int Height { get; }
        public float Cell { get; }
        public Vector2 Origin { get; }
        public float FloorY { get; }

        FloorGrid(int w, int h, float cell, Vector2 origin, float floorY)
        {
            Width = w;
            Height = h;
            Cell = cell;
            Origin = origin;
            FloorY = floorY;
            _walkable = new bool[w * h];
            _clearance = new float[w * h];
        }

        public static FloorGrid Build(ArenaRoom room, float cell = DefaultCell, float agentRadius = 0.18f)
        {
            RoomGeometry.Bounds(room.FloorPolygon, out var min, out var max);
            int w = Mathf.Max(1, Mathf.CeilToInt((max.x - min.x) / cell) + 1);
            int h = Mathf.Max(1, Mathf.CeilToInt((max.y - min.y) / cell) + 1);

            var grid = new FloorGrid(w, h, cell, min, room.FloorY);
            var volumes = room.FloorObstacles;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    var p = grid.CellToPoint2D(x, y);
                    float c = RoomGeometry.ObstacleAwareClearance(p, room.FloorPolygon, volumes);
                    int i = y * w + x;
                    grid._clearance[i] = c;
                    grid._walkable[i] = c >= agentRadius;
                }
            }
            return grid;
        }

        public Vector2 CellToPoint2D(int x, int y) =>
            new Vector2(Origin.x + x * Cell, Origin.y + y * Cell);

        public Vector3 CellToWorld(int x, int y)
        {
            var p = CellToPoint2D(x, y);
            return new Vector3(p.x, FloorY, p.y);
        }

        public bool WorldToCell(Vector3 world, out int x, out int y)
        {
            x = Mathf.RoundToInt((world.x - Origin.x) / Cell);
            y = Mathf.RoundToInt((world.z - Origin.y) / Cell);
            return InBounds(x, y);
        }

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public bool IsWalkable(int x, int y) => InBounds(x, y) && _walkable[y * Width + x];

        public bool IsWalkable(Vector3 world) => WorldToCell(world, out int x, out int y) && IsWalkable(x, y);

        /// <summary>Distance to the nearest wall or furniture edge. Negative outside the room.</summary>
        public float ClearanceAt(int x, int y) => InBounds(x, y) ? _clearance[y * Width + x] : -1f;

        public int WalkableCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _walkable.Length; i++) if (_walkable[i]) n++;
                return n;
            }
        }

        /// <summary>Nearest walkable cell to a world point, searched in expanding rings.</summary>
        public bool NearestWalkable(Vector3 world, out int outX, out int outY, int maxRadius = 40)
        {
            WorldToCell(world, out int cx, out int cy);
            if (IsWalkable(cx, cy)) { outX = cx; outY = cy; return true; }

            for (int r = 1; r <= maxRadius; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    for (int dy = -r; dy <= r; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != r) continue;
                        int x = cx + dx, y = cy + dy;
                        if (IsWalkable(x, y)) { outX = x; outY = y; return true; }
                    }
                }
            }
            outX = outY = -1;
            return false;
        }

        /// <summary>
        /// Breadth-first flow field toward a goal. Enemies then just walk downhill, which
        /// means many agents share one field instead of each running its own path search.
        /// </summary>
        public int[] BuildFlowField(Vector3 goalWorld)
        {
            var dist = new int[Width * Height];
            for (int i = 0; i < dist.Length; i++) dist[i] = int.MaxValue;
            if (!NearestWalkable(goalWorld, out int gx, out int gy)) return dist;

            var queue = new Queue<int>();
            int start = gy * Width + gx;
            dist[start] = 0;
            queue.Enqueue(start);

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % Width, cy = cur / Width;
                int nd = dist[cur] + 1;

                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        int nx = cx + dx, ny = cy + dy;
                        if (!IsWalkable(nx, ny)) continue;
                        // Disallow cutting a diagonal between two blocked cells.
                        if (dx != 0 && dy != 0 && (!IsWalkable(cx + dx, cy) || !IsWalkable(cx, cy + dy))) continue;
                        int ni = ny * Width + nx;
                        if (dist[ni] <= nd) continue;
                        dist[ni] = nd;
                        queue.Enqueue(ni);
                    }
                }
            }
            return dist;
        }

        /// <summary>
        /// Next step downhill on a flow field. Returns false when the agent is already at
        /// the goal or is stranded on an unreachable island.
        /// </summary>
        public bool StepDownhill(int[] field, Vector3 from, out Vector3 next)
        {
            next = from;
            if (!NearestWalkable(from, out int cx, out int cy)) return false;

            int cur = field[cy * Width + cx];
            if (cur == 0 || cur == int.MaxValue) return false;

            int bestD = cur;
            int bx = cx, by = cy;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = cx + dx, ny = cy + dy;
                    if (!IsWalkable(nx, ny)) continue;
                    int d = field[ny * Width + nx];
                    if (d < bestD) { bestD = d; bx = nx; by = ny; }
                }
            }
            if (bx == cx && by == cy) return false;
            next = CellToWorld(bx, by);
            return true;
        }
    }
}
