using System.Collections.Generic;
using Arena.Core.Room;
using UnityEngine;

namespace Arena.XR.Meta
{
    /// <summary>
    /// Gives the real room a physical body: invisible colliders on walls, floor and
    /// furniture, so virtual things collide with and hide behind the player's actual
    /// living room.
    ///
    /// Built from our own <see cref="ArenaRoom"/> rather than MRUK's EffectMesh so the
    /// identical colliders exist in the desktop simulator. A difference in physics
    /// between the two builds would mean the simulator stops predicting the headset,
    /// which is the one thing that must not happen.
    ///
    /// The renderers are depth-only: they write depth without colour, so virtual objects
    /// are correctly hidden behind real furniture while the passthrough view of the room
    /// shows through untouched.
    /// </summary>
    public sealed class RoomEffectMesh : MonoBehaviour
    {
        [Tooltip("Depth-only material. Assigned by the scene builder.")]
        public Material OcclusionMaterial;

        [Tooltip("Draw the room as visible boxes. Useful on a desk, wrong in passthrough.")]
        public bool DebugVisible;

        [Tooltip("Physics layer for room geometry, so shots can test it separately.")]
        public int RoomLayer;

        readonly List<GameObject> _spawned = new List<GameObject>();

        public void Build(RoomAnalysis analysis)
        {
            Clear();
            if (analysis == null) return;

            var room = analysis.Room;
            BuildFloorAndCeiling(room);

            foreach (var p in room.Planes)
            {
                if (p.Kind != SurfaceKind.WallFace) continue;
                var go = Box("Wall_" + p.Kind,
                    p.Center - p.Normal * 0.04f,
                    Quaternion.LookRotation(p.Normal, Vector3.up),
                    new Vector3(p.Width, p.Height, 0.08f));
                go.isStatic = true;
            }

            // Only real, floor-standing furniture gets a body. A wall-mounted television
            // must not become an invisible pillar in the middle of the room.
            foreach (var v in room.FloorObstacles)
            {
                Box("Furniture_" + v.Kind, v.Center, v.Rotation, v.Size);
            }

            Debug.Log($"[Arena] Room collision built: {_spawned.Count} pieces.");
        }

        void BuildFloorAndCeiling(ArenaRoom room)
        {
            RoomGeometry.Bounds(room.FloorPolygon, out var min, out var max);
            var size = max - min;
            var centre = (min + max) * 0.5f;

            Box("Floor",
                new Vector3(centre.x, room.FloorY - 0.05f, centre.y),
                Quaternion.identity,
                new Vector3(size.x, 0.1f, size.y));

            Box("Ceiling",
                new Vector3(centre.x, room.CeilingY + 0.05f, centre.y),
                Quaternion.identity,
                new Vector3(size.x, 0.1f, size.y));
        }

        GameObject Box(string name, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(transform, worldPositionStays: true);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            if (RoomLayer > 0) go.layer = RoomLayer;

            var r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (DebugVisible)
                {
                    // Leave whatever material the primitive came with.
                }
                else if (OcclusionMaterial != null)
                {
                    r.sharedMaterial = OcclusionMaterial;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                else
                {
                    // No occlusion material: better to be invisible than to paint a grey
                    // box over the player's actual sofa.
                    r.enabled = false;
                }
            }

            _spawned.Add(go);
            return go;
        }

        public void Clear()
        {
            foreach (var go in _spawned)
            {
                if (go == null) continue;
                if (Application.isPlaying) Destroy(go);
                else DestroyImmediate(go);
            }
            _spawned.Clear();
        }
    }
}
