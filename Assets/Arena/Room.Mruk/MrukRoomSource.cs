using System;
using System.Collections.Generic;
using Arena.Core.Room;
using UnityEngine;

#if ARENA_HAS_MRUK
using Meta.XR.MRUtilityKit;
#endif

namespace Arena.Room.Mruk
{
    /// <summary>
    /// The one and only file in this project that knows Meta's room types exist.
    ///
    /// Everything downstream reads <see cref="ArenaRoom"/>, so when the Meta SDK moves its
    /// API - which it does between versions - the blast radius is this file. If the package
    /// is not installed the class still compiles, and reports a clear failure at runtime,
    /// which keeps the desktop simulator working on a machine with no XR packages at all.
    /// </summary>
    public sealed class MrukRoomSource : IRoomSource
    {
        /// <summary>
        /// When true and the headset has no scan yet, MRUK sends the user through the
        /// system Space Setup flow and we consume the result when they return.
        /// </summary>
        public bool RequestScanIfMissing { get; set; } = true;

        public string SourceName => "MRUK (device scan)";

        public void BeginLoad(Action<ArenaRoom> onLoaded, Action<string> onFailed)
        {
#if ARENA_HAS_MRUK
            LoadAsync(onLoaded, onFailed);
#else
            onFailed("Meta MR Utility Kit is not installed in this project, so a real room " +
                     "cannot be loaded. Play the desktop simulator instead.");
#endif
        }

#if ARENA_HAS_MRUK
        async void LoadAsync(Action<ArenaRoom> onLoaded, Action<string> onFailed)
        {
            try
            {
                if (MRUK.Instance == null)
                {
                    onFailed("No MRUK instance in the scene. Add the MRUK prefab to the arena scene.");
                    return;
                }

                var result = await MRUK.Instance.LoadSceneFromDevice(
                    requestSceneCaptureIfNoDataFound: RequestScanIfMissing);

                if (result != MRUK.LoadDeviceResult.Success)
                {
                    onFailed(DescribeFailure(result));
                    return;
                }

                var room = MRUK.Instance.GetCurrentRoom();
                if (room == null)
                {
                    onFailed("Scene data loaded but no room was found. Re-run Space Setup.");
                    return;
                }

                onLoaded(Convert(room));
            }
            catch (Exception e)
            {
                onFailed("Failed to read the room scan: " + e.Message);
            }
        }

        /// <summary>Player-facing text for each way loading can fail. No enum names leak out.</summary>
        static string DescribeFailure(MRUK.LoadDeviceResult r) => r switch
        {
            MRUK.LoadDeviceResult.NoScenePermission =>
                "This app needs permission to use your room scan. Grant it in Settings and try again.",
            MRUK.LoadDeviceResult.NoRoomsFound =>
                "No room scan found on this headset. Run Space Setup, then come back.",
            _ => "Could not load your room scan (" + r + "). Try running Space Setup again.",
        };

        /// <summary>Translates one MRUK room into our own model. The whole adapter, in one place.</summary>
        public static ArenaRoom Convert(MRUKRoom src)
        {
            var planes = new List<RoomPlane>();
            var volumes = new List<RoomVolume>();

            float floorY = 0f;
            float ceilingY = 2.5f;
            Vector2[] floorPolygon = Array.Empty<Vector2>();

            var floorAnchor = src.FloorAnchor;
            if (floorAnchor != null)
            {
                floorY = floorAnchor.transform.position.y;
                floorPolygon = BoundaryToWorldXZ(floorAnchor);
            }

            var ceilingAnchor = src.CeilingAnchor;
            if (ceilingAnchor != null) ceilingY = ceilingAnchor.transform.position.y;

            foreach (var anchor in src.Anchors)
            {
                if (anchor == null) continue;
                var kind = ToSurfaceKind(anchor.Label);

                // A single anchor can carry both a plane and a volume; take each on its merits.
                if (anchor.VolumeBounds.HasValue && kind.OccupiesFloor())
                {
                    var b = anchor.VolumeBounds.Value;
                    var t = anchor.transform;

                    // MRUK volume bounds are local and Z-forward-negative; convert to a
                    // world-space centre with a yaw-only rotation, which is all we model.
                    var localCenter = b.center;
                    var worldCenter = t.TransformPoint(localCenter);
                    var size = new Vector3(b.size.x, b.size.z, b.size.y);
                    worldCenter = new Vector3(worldCenter.x, floorY + size.y * 0.5f, worldCenter.z);

                    volumes.Add(new RoomVolume
                    {
                        Kind = kind,
                        Center = worldCenter,
                        Size = size,
                        YawDegrees = t.eulerAngles.y,
                    });
                }
                else if (anchor.PlaneRect.HasValue)
                {
                    var r = anchor.PlaneRect.Value;
                    var t = anchor.transform;

                    planes.Add(new RoomPlane
                    {
                        Kind = kind,
                        Center = t.position,
                        // MRUK planes face -Z; our convention is a normal pointing into the room.
                        Normal = -t.forward,
                        Width = r.size.x,
                        Height = r.size.y,
                    });
                }
            }

            // A scan with no explicit floor plane still needs a polygon to play in.
            if (floorPolygon.Length < 3) floorPolygon = FallbackFloorFromWalls(planes, out floorY);

            return new ArenaRoom
            {
                Id = src.Anchor.Uuid.ToString(),
                FloorY = floorY,
                CeilingY = Mathf.Max(ceilingY, floorY + 1.0f),
                FloorPolygon = floorPolygon,
                Planes = planes.ToArray(),
                Volumes = volumes.ToArray(),
            };
        }

        static Vector2[] BoundaryToWorldXZ(MRUKAnchor floor)
        {
            var boundary = floor.PlaneBoundary2D;
            if (boundary == null || boundary.Count < 3) return Array.Empty<Vector2>();

            var poly = new Vector2[boundary.Count];
            for (int i = 0; i < boundary.Count; i++)
            {
                var w = floor.transform.TransformPoint(new Vector3(boundary[i].x, boundary[i].y, 0f));
                poly[i] = new Vector2(w.x, w.z);
            }

            // Our geometry assumes counter-clockwise winding; MRUK does not guarantee it.
            if (RoomGeometry.SignedArea(poly) < 0f) Array.Reverse(poly);
            return poly;
        }

        /// <summary>Last resort: box the walls so a room without a floor plane is still playable.</summary>
        static Vector2[] FallbackFloorFromWalls(List<RoomPlane> planes, out float floorY)
        {
            floorY = 0f;
            var pts = new List<Vector2>();
            float lowest = float.MaxValue;

            foreach (var p in planes)
            {
                if (p.Kind != SurfaceKind.WallFace) continue;
                pts.Add(new Vector2(p.Center.x, p.Center.z));
                lowest = Mathf.Min(lowest, p.Center.y - p.Height * 0.5f);
            }
            if (pts.Count < 3) return Array.Empty<Vector2>();

            if (lowest < float.MaxValue) floorY = lowest;

            Vector2 min = pts[0], max = pts[0];
            foreach (var p in pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            var center = (min + max) * 0.5f;
            return RoomGeometry.Rectangle(max.x - min.x, max.y - min.y, center);
        }

        /// <summary>
        /// Meta's labels to ours. Anything unmapped becomes <see cref="SurfaceKind.Other"/>,
        /// which is treated as generic furniture - the safe default, since an unknown solid
        /// should block bullets rather than be walked through.
        /// </summary>
        public static SurfaceKind ToSurfaceKind(MRUKAnchor.SceneLabels label)
        {
            if ((label & MRUKAnchor.SceneLabels.FLOOR) != 0) return SurfaceKind.Floor;
            if ((label & MRUKAnchor.SceneLabels.CEILING) != 0) return SurfaceKind.Ceiling;
            if ((label & MRUKAnchor.SceneLabels.WALL_FACE) != 0) return SurfaceKind.WallFace;
            if ((label & MRUKAnchor.SceneLabels.INNER_WALL_FACE) != 0) return SurfaceKind.WallFace;
            if ((label & MRUKAnchor.SceneLabels.TABLE) != 0) return SurfaceKind.Table;
            if ((label & MRUKAnchor.SceneLabels.COUCH) != 0) return SurfaceKind.Couch;
            if ((label & MRUKAnchor.SceneLabels.STORAGE) != 0) return SurfaceKind.Storage;
            if ((label & MRUKAnchor.SceneLabels.BED) != 0) return SurfaceKind.Bed;
            if ((label & MRUKAnchor.SceneLabels.SCREEN) != 0) return SurfaceKind.Screen;
            if ((label & MRUKAnchor.SceneLabels.DOOR_FRAME) != 0) return SurfaceKind.DoorFrame;
            if ((label & MRUKAnchor.SceneLabels.WINDOW_FRAME) != 0) return SurfaceKind.WindowFrame;
            if ((label & MRUKAnchor.SceneLabels.PLANT) != 0) return SurfaceKind.Plant;
            return SurfaceKind.Other;
        }
#endif
    }
}
