using Godot;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using IronfallGodot.Core;

namespace IronfallGodot.World;

public partial class TerrainChunkStreamer : Node3D
{
    private const int GridCols = 12;
    private const int Lod0Segs = 40;
    private const int Lod1Segs = 12;

    private struct ChunkMeshData
    {
        public Vector3[] Verts;
        public Vector3[] Normals;
        public Vector2[] Uvs;
        public Color[] Colors;
        public int[] Indices;
    }

    private struct ChunkPairData
    {
        public ChunkMeshData Lod0;
        public ChunkMeshData Lod1;
    }

    private class ChunkEntry
    {
        public int Cx, Cz;
        public float CenterX, CenterZ;
        public MeshInstance3D? Mesh0;
        public MeshInstance3D? Mesh1;
        public StaticBody3D? Body;
        public bool Built;
        public Task<ChunkPairData>? PrecomputeTask;
    }

    private readonly List<ChunkEntry> _chunks = new();
    private ShaderMaterial _terrainMat = null!;
    private float _totalSize;
    private float _chunkSize;
    private float _halfTotal;
    private int _buildCursor;
    private CancellationTokenSource _cts = new();

    private static readonly Color RoadAsphaltColor = new(0.212f, 0.220f, 0.227f);
    private static readonly Color RoadDamagedColor = new(0.294f, 0.278f, 0.255f);
    private static readonly Color RoadDirtColor = new(0.361f, 0.314f, 0.243f);
    private static readonly Color RoadShoulderColor = new(0.388f, 0.349f, 0.286f);
    private static readonly Color WetSandColor = new(0.557f, 0.486f, 0.337f);
    private static readonly Color WetSoilColor = new(0.259f, 0.227f, 0.180f);
    private static readonly Color CliffRockColor = new(0.361f, 0.376f, 0.400f);

    public bool InitialBuildComplete => _buildCursor >= _chunks.Count;

    public override void _Ready()
    {
        _totalSize = GameConstants.WorldHalfSize * 2f + 260f;
        _chunkSize = _totalSize / GridCols;
        _halfTotal = _totalSize * 0.5f;

        var shader = ResourceLoader.Load<Shader>("res://assets/shaders/terrain.gdshader");
        _terrainMat = new ShaderMaterial { Shader = shader };
        var rock = MaterialBank.Instance.GetBankMaterial("rock");
        if (rock.AlbedoTexture != null) _terrainMat.SetShaderParameter("albedo_tex", rock.AlbedoTexture);
        if (rock.NormalTexture != null) _terrainMat.SetShaderParameter("normal_tex", rock.NormalTexture);
        if (rock.RoughnessTexture != null) _terrainMat.SetShaderParameter("rough_tex", rock.RoughnessTexture);

        for (int cz = 0; cz < GridCols; cz++)
        {
            for (int cx = 0; cx < GridCols; cx++)
            {
                float centerX = -_halfTotal + (cx + 0.5f) * _chunkSize;
                float centerZ = -_halfTotal + (cz + 0.5f) * _chunkSize;
                _chunks.Add(new ChunkEntry { Cx = cx, Cz = cz, CenterX = centerX, CenterZ = centerZ });
            }
        }
    }

    public override void _ExitTree()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    public async Task PrebuildPriorityChunksAsync(Vector3 focusPos, float priorityRadius = 440f, Action<string>? onProgress = null)
    {
        // Order chunks by proximity to player spawn so nearby terrain loads first
        _chunks.Sort((a, b) =>
        {
            float da = GameMath.Hypot(a.CenterX - focusPos.X, a.CenterZ - focusPos.Z);
            float db = GameMath.Hypot(b.CenterX - focusPos.X, b.CenterZ - focusPos.Z);
            return da.CompareTo(db);
        });
        _buildCursor = 0;

        var priority = new List<ChunkEntry>();
        foreach (var ch in _chunks)
        {
            if (ch.Built) continue;
            if (GameMath.Hypot(ch.CenterX - focusPos.X, ch.CenterZ - focusPos.Z) <= priorityRadius || priority.Count < 9)
                priority.Add(ch);
        }

        int total = priority.Count;
        int done = 0;
        var token = _cts.Token;

        // Precompute mesh data on thread-pool in small batches to keep UI responsive
        const int batchSize = 4;
        for (int i = 0; i < priority.Count; i += batchSize)
        {
            if (token.IsCancellationRequested || !GodotObject.IsInstanceValid(this) || !IsInsideTree())
                return;

            int end = Math.Min(priority.Count, i + batchSize);
            var tasks = new List<Task<ChunkPairData>>(end - i);
            for (int k = i; k < end; k++)
            {
                var ch = priority[k];
                tasks.Add(Task.Run(() => new ChunkPairData
                {
                    Lod0 = ComputeLodMeshData(ch.CenterX, ch.CenterZ, Lod0Segs, 0f),
                    Lod1 = ComputeLodMeshData(ch.CenterX, ch.CenterZ, Lod1Segs, 0.14f),
                }, token));
            }

            var results = await Task.WhenAll(tasks);
            if (token.IsCancellationRequested || !GodotObject.IsInstanceValid(this) || !IsInsideTree())
                return;

            for (int k = i; k < end; k++)
            {
                FinalizeChunkFromData(priority[k], results[k - i]);
                done++;
            }

            onProgress?.Invoke($"Генерация ландшафта ({done}/{total})...");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        // Advance cursor past already-built priority chunks and kick off async precompute for next chunks
        while (_buildCursor < _chunks.Count && _chunks[_buildCursor].Built)
            _buildCursor++;

        EnsureChunkCollisionAround(focusPos, 340f);
    }

    public void BuildChunksBatch(int maxCount)
    {
        int built = 0;
        var token = _cts.Token;

        // Keep up to 4 background precomputations in flight so _Process never stalls the main thread
        int queued = 0;
        for (int i = _buildCursor; i < _chunks.Count && queued < 4; i++)
        {
            var c = _chunks[i];
            if (c.Built) continue;
            if (c.PrecomputeTask == null)
            {
                c.PrecomputeTask = Task.Run(() => new ChunkPairData
                {
                    Lod0 = ComputeLodMeshData(c.CenterX, c.CenterZ, Lod0Segs, 0f),
                    Lod1 = ComputeLodMeshData(c.CenterX, c.CenterZ, Lod1Segs, 0.14f),
                }, token);
            }
            queued++;
        }

        while (_buildCursor < _chunks.Count && built < maxCount)
        {
            var ch = _chunks[_buildCursor];
            if (ch.Built)
            {
                _buildCursor++;
                continue;
            }
            if (ch.PrecomputeTask == null || !ch.PrecomputeTask.IsCompleted)
                break;

            if (ch.PrecomputeTask.IsCompletedSuccessfully)
                FinalizeChunkFromData(ch, ch.PrecomputeTask.Result);
            else
                BuildChunkSync(ch);

            ch.PrecomputeTask = null;
            _buildCursor++;
            built++;
        }
    }

    public void EnsureChunkCollisionAround(Vector3 pos, float radius = 260f)
    {
        foreach (var ch in _chunks)
        {
            if (!ch.Built || ch.Mesh0 == null) continue;
            float d = GameMath.Hypot(ch.CenterX - pos.X, ch.CenterZ - pos.Z);
            bool needCol = d < radius;
            if (needCol && ch.Body == null)
            {
                var colMesh = ch.Mesh0.Mesh;
                if (colMesh != null)
                {
                    var body = new StaticBody3D { Name = $"TerrainCol_{ch.Cx}_{ch.Cz}" };
                    body.Position = ch.Mesh0.Position;
                    var shape = colMesh.CreateTrimeshShape();
                    var cs = new CollisionShape3D { Shape = shape };
                    body.AddChild(cs);
                    AddChild(body);
                    ch.Body = body;
                }
            }
            else if (!needCol && ch.Body != null)
            {
                ch.Body.QueueFree();
                ch.Body = null;
            }
        }
    }

    public void UpdateVisibility(Vector3 playerPos, float drawDistance)
    {
        float chunkHalfDiag = _chunkSize * 0.72f;
        float maxDist = drawDistance + chunkHalfDiag + 140f;
        float lodSwitch = MathF.Min(drawDistance * 0.58f, 300f);

        foreach (var ch in _chunks)
        {
            if (!ch.Built || ch.Mesh0 == null || ch.Mesh1 == null) continue;
            float dist = GameMath.Hypot(ch.CenterX - playerPos.X, ch.CenterZ - playerPos.Z);
            if (dist > maxDist)
            {
                ch.Mesh0.Visible = false;
                ch.Mesh1.Visible = false;
            }
            else if (dist > lodSwitch)
            {
                ch.Mesh0.Visible = false;
                ch.Mesh1.Visible = true;
            }
            else
            {
                ch.Mesh0.Visible = true;
                ch.Mesh1.Visible = false;
            }
        }
        EnsureChunkCollisionAround(playerPos, 320f);
    }

    private void BuildChunkSync(ChunkEntry ch)
    {
        var data = new ChunkPairData
        {
            Lod0 = ComputeLodMeshData(ch.CenterX, ch.CenterZ, Lod0Segs, 0f),
            Lod1 = ComputeLodMeshData(ch.CenterX, ch.CenterZ, Lod1Segs, 0.14f),
        };
        FinalizeChunkFromData(ch, data);
    }

    private void FinalizeChunkFromData(ChunkEntry ch, ChunkPairData pair)
    {
        if (ch.Built) return;
        var m0 = CreateArrayMesh(pair.Lod0);
        var m1 = CreateArrayMesh(pair.Lod1);

        ch.Mesh0 = new MeshInstance3D
        {
            Name = $"Terrain_{ch.Cx}_{ch.Cz}_L0",
            Mesh = m0,
            MaterialOverride = _terrainMat,
            Position = new Vector3(ch.CenterX, 0f, ch.CenterZ),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        ch.Mesh1 = new MeshInstance3D
        {
            Name = $"Terrain_{ch.Cx}_{ch.Cz}_L1",
            Mesh = m1,
            MaterialOverride = _terrainMat,
            Position = new Vector3(ch.CenterX, 0f, ch.CenterZ),
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(ch.Mesh0);
        AddChild(ch.Mesh1);
        ch.Built = true;
    }

    private static ArrayMesh CreateArrayMesh(ChunkMeshData data)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = data.Verts;
        arrays[(int)Mesh.ArrayType.Normal] = data.Normals;
        arrays[(int)Mesh.ArrayType.TexUV] = data.Uvs;
        arrays[(int)Mesh.ArrayType.Color] = data.Colors;
        arrays[(int)Mesh.ArrayType.Index] = data.Indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    private ChunkMeshData ComputeLodMeshData(float centerX, float centerZ, int segs, float dropBorderY)
    {
        int vertsPerRow = segs + 1;
        int vertCount = vertsPerRow * vertsPerRow;
        var verts = new Vector3[vertCount];
        var normals = new Vector3[vertCount];
        var uvs = new Vector2[vertCount];
        var colors = new Color[vertCount];

        float half = _chunkSize * 0.5f;
        float step = _chunkSize / segs;

        for (int gz = 0; gz < vertsPerRow; gz++)
        {
            float lz = -half + gz * step;
            float wz = centerZ + lz;
            for (int gx = 0; gx < vertsPerRow; gx++)
            {
                float lx = -half + gx * step;
                float wx = centerX + lx;
                int idx = gz * vertsPerRow + gx;
                float y = WorldNoise.GetTerrainHeight(wx, wz);
                if (dropBorderY > 0f && (gx == 0 || gx == segs || gz == 0 || gz == segs))
                    y -= dropBorderY;

                verts[idx] = new Vector3(lx, y, lz);
                uvs[idx] = new Vector2((wx + _halfTotal) / _totalSize, (wz + _halfTotal) / _totalSize);
                colors[idx] = ComputeTerrainColor(wx, wz, y);

                float hL = WorldNoise.GetTerrainHeight(wx - 1.5f, wz);
                float hR = WorldNoise.GetTerrainHeight(wx + 1.5f, wz);
                float hD = WorldNoise.GetTerrainHeight(wx, wz - 1.5f);
                float hU = WorldNoise.GetTerrainHeight(wx, wz + 1.5f);
                normals[idx] = new Vector3(hL - hR, 3.0f, hD - hU).Normalized();
            }
        }

        int[] indices = new int[segs * segs * 6];
        int p = 0;
        for (int gz = 0; gz < segs; gz++)
        {
            for (int gx = 0; gx < segs; gx++)
            {
                int i00 = gz * vertsPerRow + gx;
                int i10 = i00 + 1;
                int i01 = i00 + vertsPerRow;
                int i11 = i01 + 1;
                indices[p++] = i00; indices[p++] = i10; indices[p++] = i01;
                indices[p++] = i10; indices[p++] = i11; indices[p++] = i01;
            }
        }

        return new ChunkMeshData
        {
            Verts = verts,
            Normals = normals,
            Uvs = uvs,
            Colors = colors,
            Indices = indices,
        };
    }

    private static Color ComputeTerrainColor(float x, float z, float y)
    {
        string biome = WorldNoise.GetBiome(x, z);
        var roadInfo = WorldNoise.GetRoadSurfaceAt(x, z);
        float road = roadInfo.Factor;
        float slope = WorldNoise.GetTerrainSlope(x, z);
        float swamp = WorldNoise.GetSwampFactor(x, z);
        float patch = MathF.Sin(x * 0.055f) * MathF.Cos(z * 0.055f) * 0.08f + MathF.Sin(x * 0.16f + z * 0.13f) * 0.045f;

        Color c;
        switch (biome)
        {
            case "ocean":
                c = new Color(0.388f, 0.345f, 0.259f);
                break;
            case "beach":
                c = new Color(0.761f, 0.682f, 0.486f);
                if (y < GameConstants.WaterLevel + 0.8f) c = c.Lerp(WetSandColor, 0.68f);
                break;
            case "swamp":
                float swShade = 0.9f + patch * 0.75f;
                c = y < 0.38f
                    ? new Color(0.17f * swShade, 0.2f * swShade, 0.14f * swShade)
                    : new Color(0.24f * swShade, 0.29f * swShade, 0.16f * swShade);
                break;
            case "snow":
                float sShade = 0.94f + patch * 0.32f;
                c = new Color(0.83f * sShade, 0.88f * sShade, 0.92f * sShade);
                break;
            case "desert":
                float dShade = 0.95f + patch * 0.55f;
                c = new Color(0.71f * dShade, 0.58f * dShade, 0.38f * dShade);
                break;
            case "mountain":
                float mShade = 0.93f + patch * 0.6f;
                c = new Color(0.39f * mShade, 0.41f * mShade, 0.43f * mShade);
                break;
            case "plains":
                float pShade = 0.94f + patch * 0.6f;
                c = new Color(0.34f * pShade, 0.43f * pShade, 0.21f * pShade);
                break;
            default:
                float fShade = 0.92f + patch * 0.7f;
                c = new Color(0.24f * fShade, 0.34f * fShade, 0.17f * fShade);
                break;
        }

        if (slope > 0.29f && biome != "ocean")
        {
            float rockFactor = MathF.Min(1f, (slope - 0.29f) / 0.24f);
            c = c.Lerp(CliffRockColor, rockFactor * (biome == "snow" ? 0.68f : 0.9f));
        }
        if (swamp < 0.2f && y > GameConstants.WaterLevel - 0.15f && y < GameConstants.WaterLevel + 0.95f && biome != "snow")
            c = c.Lerp(WetSoilColor, 0.38f);
        if (road > 0.04f && y > GameConstants.WaterLevel + 0.25f)
        {
            if (road < 0.42f) c = c.Lerp(RoadShoulderColor, MathF.Min(1f, road / 0.42f) * 0.76f);
            else if (roadInfo.Surface == "asphalt") c = c.Lerp(RoadAsphaltColor, MathF.Min(1f, (road - 0.15f) * 1.15f) * 0.92f);
            else if (roadInfo.Surface == "damaged") c = c.Lerp(RoadDamagedColor, MathF.Min(1f, (road - 0.1f) * 1.1f) * 0.88f);
            else c = c.Lerp(RoadDirtColor, MathF.Min(1f, road * 1.05f) * 0.85f);
        }
        return c;
    }
}
