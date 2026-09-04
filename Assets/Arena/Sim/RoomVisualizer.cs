using System.Collections.Generic;
using Arena.Core.Room;
using UnityEngine;

namespace Arena.Sim
{
    /// <summary>
    /// Turns an <see cref="ArenaRoom"/> into visible, collidable geometry.
    ///
    /// On a headset the real room is already there and this is not used; in the simulator
    /// it stands in for passthrough so the same gameplay code has floors to walk on and
    /// furniture to hide behind. It is also what the co-op guest would see - a stylised
    /// reconstruction of the host's room rather than a photoreal one.
    /// </summary>
    public sealed class RoomVisualizer : MonoBehaviour
    {
        public bool ShowAnalysisOverlay = true;

        [Header("Materials")]
        [Tooltip("Assigned by ArenaSceneBuilder. Must be real assets: Shader.Find cannot " +
                 "reach URP shaders in a player build unless something references them.")]
        public Material SurfaceMaterial;

        readonly List<GameObject> _spawned = new List<GameObject>();
        readonly List<Material> _instanced = new List<Material>();
        RoomAnalysis _analysis;

        // Deliberately separated in value, not hue. The simulator stands in for
        // passthrough, and if floor, wall and furniture sit within a few percent of each
        // other the room reads as fog and it becomes impossible to judge whether cover is
        // being used properly.
        static readonly Color FloorColor = new Color(0.09f, 0.10f, 0.12f);
        static readonly Color WallColor = new Color(0.20f, 0.22f, 0.26f);
        static readonly Color FurnitureColor = new Color(0.42f, 0.45f, 0.51f);
        static readonly Color BreachColor = new Color(0.85f, 0.25f, 0.35f);
        static readonly Color SupplyColor = new Color(0.30f, 0.80f, 0.55f);

        public void Rebuild(RoomAnalysis analysis)
        {
            Clear();
            _analysis = analysis;
            if (analysis == null) return;

            var room = analysis.Room;
            BuildFloor(room);
            BuildWalls(room);
            BuildFurniture(room);

            if (ShowAnalysisOverlay)
            {
                foreach (var b in analysis.Breaches) BuildMarker(b.Position, BreachColor, 0.16f, "Breach");
                foreach (var s in analysis.Supplies) BuildMarker(s.Position, SupplyColor, 0.12f, "Supply");
            }
        }

        public void Clear()
        {
            foreach (var go in _spawned)
                if (go != null) Discard(go);
            _spawned.Clear();

            // Instanced materials are not owned by any asset, so they leak unless freed.
            foreach (var m in _instanced)
                if (m != null) Discard(m);
            _instanced.Clear();
        }

        static void Discard(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void BuildFloor(ArenaRoom room)
        {
            RoomGeometry.Bounds(room.FloorPolygon, out var min, out var max);
            var size = max - min;
            var center = (min + max) * 0.5f;

            // A slab rather than a plane so the player cannot fall through at the seams.
            var go = Primitive(PrimitiveType.Cube, "Floor", FloorColor);
            go.transform.SetPositionAndRotation(
                new Vector3(center.x, room.FloorY - 0.05f, center.y), Quaternion.identity);
            go.transform.localScale = new Vector3(size.x, 0.1f, size.y);
        }

        void BuildWalls(ArenaRoom room)
        {
            foreach (var p in room.Planes)
            {
                if (p.Kind != SurfaceKind.WallFace) continue;

                var go = Primitive(PrimitiveType.Cube, "Wall", WallColor);
                // Face along the plane normal, then give it a little thickness.
                go.transform.SetPositionAndRotation(
                    p.Center - p.Normal * 0.05f,
                    Quaternion.LookRotation(p.Normal, Vector3.up));
                go.transform.localScale = new Vector3(p.Width, p.Height, 0.1f);
            }
        }

        void BuildFurniture(ArenaRoom room)
        {
            foreach (var v in room.Volumes)
            {
                if (!v.Kind.OccupiesFloor()) continue;

                var go = Primitive(PrimitiveType.Cube, v.Kind.ToString(), FurnitureColor);
                go.transform.SetPositionAndRotation(v.Center, v.Rotation);
                go.transform.localScale = v.Size;
            }
        }

        void BuildMarker(Vector3 pos, Color color, float size, string label)
        {
            var go = Primitive(PrimitiveType.Sphere, label, color);
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * size;

            // Markers are signposts, not obstacles.
            var col = go.GetComponent<Collider>();
            if (col != null) DestroyImmediate(col);
        }

        GameObject Primitive(PrimitiveType type, string name, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(transform, worldPositionStays: true);

            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                var mat = NewMaterial(color);
                if (mat != null) r.sharedMaterial = mat;
            }

            _spawned.Add(go);
            return go;
        }

        /// <summary>
        /// Clones the assigned surface material and tints it.
        ///
        /// The material has to arrive as a serialized asset reference. Shader.Find only
        /// searches shaders the build actually included, and a URP shader nothing
        /// references is stripped - so building the material from Shader.Find works in
        /// the Editor and then returns null in a player, which is exactly the kind of
        /// bug that only shows up in the build you hand to someone.
        /// </summary>
        Material NewMaterial(Color color)
        {
            var basis = SurfaceMaterial;
            if (basis == null)
            {
                // Editor-only convenience so the visualiser still works if the scene was
                // hand-made without going through ArenaSceneBuilder.
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                if (shader == null)
                {
                    Debug.LogWarning(
                        "[Arena] RoomVisualizer has no SurfaceMaterial and no fallback shader. " +
                        "Run Arena > Rebuild All Scenes.");
                    return null;
                }
                basis = new Material(shader);
                _instanced.Add(basis);
            }

            var mat = new Material(basis) { color = color };
            _instanced.Add(mat);
            return mat;
        }

        void OnDrawGizmos()
        {
            if (_analysis == null || !ShowAnalysisOverlay) return;

            var room = _analysis.Room;

            // Floor outline.
            Gizmos.color = Color.cyan;
            var poly = room.FloorPolygon;
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Length];
                Gizmos.DrawLine(
                    new Vector3(a.x, room.FloorY + 0.02f, a.y),
                    new Vector3(b.x, room.FloorY + 0.02f, b.y));
            }

            // Largest clear circle - the melee-safety measure.
            Gizmos.color = Color.yellow;
            DrawCircle(_analysis.InscribedCenter, _analysis.InscribedRadius);

            // Cover, coloured by how much of you it hides.
            foreach (var c in _analysis.Cover)
            {
                Gizmos.color = c.Class switch
                {
                    CoverClass.High => new Color(0.2f, 0.9f, 0.3f),
                    CoverClass.Mid => new Color(0.9f, 0.8f, 0.2f),
                    _ => new Color(0.9f, 0.5f, 0.2f),
                };
                Gizmos.matrix = Matrix4x4.TRS(c.Volume.Center, c.Volume.Rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, c.Volume.Size * 1.02f);
                Gizmos.matrix = Matrix4x4.identity;
            }

            // Breach directions.
            Gizmos.color = BreachColor;
            foreach (var b in _analysis.Breaches)
                Gizmos.DrawRay(b.Position, b.Normal * 0.5f);
        }

        static void DrawCircle(Vector3 center, float radius, int segments = 48)
        {
            var prev = center + new Vector3(radius, 0.02f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                var next = center + new Vector3(Mathf.Cos(a) * radius, 0.02f, Mathf.Sin(a) * radius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
