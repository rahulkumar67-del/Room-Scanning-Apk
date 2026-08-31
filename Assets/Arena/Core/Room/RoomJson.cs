using System;
using UnityEngine;

namespace Arena.Core.Room
{
    /// <summary>
    /// Serialises an <see cref="ArenaRoom"/> to JSON and back.
    ///
    /// Two jobs, both load-bearing. On device it dumps the player's real scanned room so
    /// it can be pulled off over adb and replayed on a desktop for tuning - which means
    /// wave balance is tested against rooms that actually exist, not only invented ones.
    /// In co-op it is the payload the host sends the guest, so the guest never has to scan:
    /// anchor transforms and semantic labels only, never mesh.
    ///
    /// Uses a hand-rolled DTO rather than JsonUtility on ArenaRoom directly because
    /// JsonUtility will not serialise the Vector2[] floor polygon reliably across versions.
    /// </summary>
    public static class RoomJson
    {
        const int FormatVersion = 1;

        [Serializable]
        class Dto
        {
            public int version = FormatVersion;
            public string id;
            public float floorY;
            public float ceilingY;
            public float[] floorPolygon = Array.Empty<float>();
            public PlaneDto[] planes = Array.Empty<PlaneDto>();
            public VolumeDto[] volumes = Array.Empty<VolumeDto>();
        }

        [Serializable]
        class PlaneDto
        {
            public int kind;
            public float cx, cy, cz;
            public float nx, ny, nz;
            public float width, height;
        }

        [Serializable]
        class VolumeDto
        {
            public int kind;
            public float cx, cy, cz;
            public float sx, sy, sz;
            public float yaw;
        }

        public static string Serialize(ArenaRoom room, bool pretty = true)
        {
            if (room == null) throw new ArgumentNullException(nameof(room));

            var dto = new Dto
            {
                id = room.Id,
                floorY = room.FloorY,
                ceilingY = room.CeilingY,
                floorPolygon = new float[room.FloorPolygon.Length * 2],
                planes = new PlaneDto[room.Planes.Length],
                volumes = new VolumeDto[room.Volumes.Length],
            };

            for (int i = 0; i < room.FloorPolygon.Length; i++)
            {
                dto.floorPolygon[i * 2] = room.FloorPolygon[i].x;
                dto.floorPolygon[i * 2 + 1] = room.FloorPolygon[i].y;
            }

            for (int i = 0; i < room.Planes.Length; i++)
            {
                var p = room.Planes[i];
                dto.planes[i] = new PlaneDto
                {
                    kind = (int)p.Kind,
                    cx = p.Center.x, cy = p.Center.y, cz = p.Center.z,
                    nx = p.Normal.x, ny = p.Normal.y, nz = p.Normal.z,
                    width = p.Width, height = p.Height,
                };
            }

            for (int i = 0; i < room.Volumes.Length; i++)
            {
                var v = room.Volumes[i];
                dto.volumes[i] = new VolumeDto
                {
                    kind = (int)v.Kind,
                    cx = v.Center.x, cy = v.Center.y, cz = v.Center.z,
                    sx = v.Size.x, sy = v.Size.y, sz = v.Size.z,
                    yaw = v.YawDegrees,
                };
            }

            return JsonUtility.ToJson(dto, pretty);
        }

        public static bool TryDeserialize(string json, out ArenaRoom room, out string error)
        {
            room = null;
            error = null;

            if (string.IsNullOrWhiteSpace(json))
            {
                error = "Empty room JSON.";
                return false;
            }

            Dto dto;
            try
            {
                dto = JsonUtility.FromJson<Dto>(json);
            }
            catch (Exception e)
            {
                error = "Malformed room JSON: " + e.Message;
                return false;
            }

            if (dto == null)
            {
                error = "Malformed room JSON.";
                return false;
            }

            if (dto.version > FormatVersion)
            {
                error = $"Room JSON is version {dto.version}; this build understands {FormatVersion}.";
                return false;
            }

            if (dto.floorPolygon == null || dto.floorPolygon.Length < 6 || dto.floorPolygon.Length % 2 != 0)
            {
                error = "Room JSON has no usable floor polygon.";
                return false;
            }

            var poly = new Vector2[dto.floorPolygon.Length / 2];
            for (int i = 0; i < poly.Length; i++)
                poly[i] = new Vector2(dto.floorPolygon[i * 2], dto.floorPolygon[i * 2 + 1]);

            var planes = new RoomPlane[dto.planes?.Length ?? 0];
            for (int i = 0; i < planes.Length; i++)
            {
                var p = dto.planes[i];
                planes[i] = new RoomPlane
                {
                    Kind = (SurfaceKind)p.kind,
                    Center = new Vector3(p.cx, p.cy, p.cz),
                    Normal = new Vector3(p.nx, p.ny, p.nz),
                    Width = p.width,
                    Height = p.height,
                };
            }

            var volumes = new RoomVolume[dto.volumes?.Length ?? 0];
            for (int i = 0; i < volumes.Length; i++)
            {
                var v = dto.volumes[i];
                volumes[i] = new RoomVolume
                {
                    Kind = (SurfaceKind)v.kind,
                    Center = new Vector3(v.cx, v.cy, v.cz),
                    Size = new Vector3(v.sx, v.sy, v.sz),
                    YawDegrees = v.yaw,
                };
            }

            room = new ArenaRoom
            {
                Id = string.IsNullOrEmpty(dto.id) ? "room" : dto.id,
                FloorY = dto.floorY,
                CeilingY = dto.ceilingY,
                FloorPolygon = poly,
                Planes = planes,
                Volumes = volumes,
            };
            return true;
        }
    }

    /// <summary>Replays a captured room. The bridge between a real scan and a desktop test.</summary>
    public sealed class SerializedRoomSource : IRoomSource
    {
        readonly string _json;
        readonly string _label;

        public SerializedRoomSource(string json, string label = "captured room")
        {
            _json = json;
            _label = label;
        }

        public string SourceName => "JSON (" + _label + ")";

        public void BeginLoad(Action<ArenaRoom> onLoaded, Action<string> onFailed)
        {
            if (RoomJson.TryDeserialize(_json, out var room, out var error)) onLoaded(room);
            else onFailed(error);
        }
    }
}
