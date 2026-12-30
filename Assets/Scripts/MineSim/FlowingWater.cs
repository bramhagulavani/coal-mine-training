using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CoalMineVR.MineSim
{
    /// <summary>
    /// A thin film of water that runs in the drain and down wet walls. One mesh and one material: the texture moves,
    /// not the mesh. Build it in mine space, before the mine is bent. It is then cut into sections like the pipes.
    /// </summary>
    internal sealed class FlowingWater
    {
        public const string ObjectName = "RunningWater";

        private const float Speed = 0.11f;          // texture lengths per second, 16 cm/s in the drain
        private const float DrainLength = 1.5f;     // metres for one length of the texture
        private const float WallLength = 1.1f;
        private const float Reach = 22f;            // metres along the tunnel
        private const float Thickness = 0.008f;     // in front of the rock

        private static readonly int Picture = Shader.PropertyToID("_BaseMap");

        private readonly CmvrCaveKit.MeshBuilder mesh = new CmvrCaveKit.MeshBuilder(1);
        private readonly List<MeshRenderer> pieces = new List<MeshRenderer>();
        private readonly List<float> places = new List<float>();
        private float moved;

        /// <summary>Set up as transparent by the caller, who also gives it its textures.</summary>
        public Material Material { get; }

        public FlowingWater(Material material)
        {
            Material = material;
        }

        /// <summary>A level strip along z. The floor of the drain rises out of it at the sides.</summary>
        public void AddDrain(float left, float right, float level, float from, float to)
        {
            const float step = 0.5f;
            const int across = 3;
            int rows = Mathf.CeilToInt((to - from) / step), first = mesh.v.Count;
            for (int i = 0; i <= rows; i++)
                for (int j = 0; j <= across; j++)
                {
                    float z = Mathf.Lerp(from, to, (float)i / rows), x = Mathf.Lerp(left, right, (float)j / across);
                    mesh.Vert(new Vector3(x, level, z), new Vector2(x / DrainLength, -z / DrainLength), new Color(1f, 1f, 1f, i == 0 || i == rows ? 0f : 0.75f));
                }
            Fill(first, rows, across, Vector3.up);
        }

        /// <summary>Water that comes out of a bed in the left rib and runs down to the floor. It lies on the corners of the rock mesh.</summary>
        /// <param name="ringStep">Distance of the rings of the rock mesh along the tunnel.</param>
        public void AddWall(CmvrCaveKit.Tunnel tunnel, float ringStep, int firstRing, int rings, float top)
        {
            const int layers = 14;                  // rows of the rib in the rock mesh
            int first = mesh.v.Count;
            for (int i = 0; i <= rings; i++)
            {
                float along = (firstRing + i) * ringStep, foot = tunnel.RibPoint(along, -1, -10f).y;
                float edge = Mathf.Sin(Mathf.PI * i / rings);
                float source = top - 0.5f * CmvrCaveKit.Hash01(firstRing + i, 5, 311);
                for (int k = 0; k <= layers; k++)
                {
                    float y = Mathf.Lerp(foot, tunnel.shoulderY, (float)k / layers);
                    Vector3 at = tunnel.RibPoint(along, -1, y) + tunnel.Inward(-1f) * Thickness;
                    float below = Mathf.Clamp01((source - y) / 0.45f);
                    mesh.Vert(at, new Vector2(along / WallLength, y / WallLength), new Color(1f, 1f, 1f, 0.6f * edge * below));
                }
            }
            Fill(first, rings, layers, tunnel.Inward(-1f));
        }

        private void Fill(int first, int rows, int across, Vector3 facing)
        {
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < across; j++)
                {
                    int a = first + i * (across + 1) + j;
                    if (mesh.col[a].a + mesh.col[a + 1].a + mesh.col[a + across + 1].a + mesh.col[a + across + 2].a <= 0f) continue;
                    mesh.QuadFacing(0, a, a + 1, a + across + 2, a + across + 1, facing);
                }
        }

        public void Spawn(Transform parent, List<Object> assets)
        {
            CmvrCaveKit.Spawn(ObjectName, parent, mesh.ToMesh(assets, ObjectName), Material, Vector3.zero, Quaternion.identity);
        }

        /// <summary>One piece of the bent water. Far ones are left out, because the haze hides them.</summary>
        /// <param name="z">Middle of the piece along the tunnel.</param>
        public void AddPiece(MeshRenderer piece, float z)
        {
            pieces.Add(piece);
            places.Add(z);
        }

        /// <param name="traineeZ">Place of the trainee along the tunnel.</param>
        public void Update(float seconds, float traineeZ)
        {
            for (int i = 0; i < pieces.Count; i++)
            {
                bool near = Mathf.Abs(places[i] - traineeZ) < Reach;
                if (pieces[i].enabled != near) pieces[i].enabled = near;
            }
            // The texture repeats after 1. The small number keeps the movement smooth in a long session.
            moved = Mathf.Repeat(moved + seconds * Speed, 1f);
            Material.SetTextureOffset(Picture, new Vector2(0f, moved));
        }
    }
}
