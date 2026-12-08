using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace SaSkinManager.Core.Formats;

/// <summary>Um pedaço da malha que usa um único material (textura).</summary>
public sealed class MeshPart
{
    public string Texture { get; init; } = "";
    /// <summary>Cor do material (RGBA).</summary>
    public uint Color { get; init; } = 0xFFFFFFFF;
    /// <summary>Índices de triângulos (3 por triângulo) no array de vértices da geometria.</summary>
    public List<int> Indices { get; } = new();
}

/// <summary>Geometria pronta para desenhar: posições (Z para cima, como no jogo), UVs e partes por material.</summary>
public sealed class MeshGeometry
{
    public Vector3[] Positions { get; init; } = Array.Empty<Vector3>();
    public Vector2[] Uvs { get; init; } = Array.Empty<Vector2>();
    public Vector3[]? Normals { get; init; }
    public List<MeshPart> Parts { get; } = new();
}

public sealed class DffModel
{
    public List<MeshGeometry> Geometries { get; } = new();

    public int TriangleCount => Geometries.Sum(g => g.Parts.Sum(p => p.Indices.Count / 3));

    public (Vector3 Min, Vector3 Max) Bounds()
    {
        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);
        foreach (var g in Geometries)
        foreach (var v in g.Positions)
        {
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
        }
        return Geometries.Count == 0 || min.X > max.X ? (Vector3.Zero, Vector3.Zero) : (min, max);
    }
}

/// <summary>
/// Leitor da geometria de um DFF (RenderWare Clump) para a prévia 3D: vértices, UVs, triângulos e
/// nome da textura de cada material. Usa a pose de repouso (os peds do SA já guardam os vértices
/// em pé, no espaço do modelo), então não precisa aplicar o esqueleto.
/// </summary>
public static class DffMesh
{
    private const uint FrameList = 0x0E;
    private const uint Geometry = 0x0F;
    private const uint Clump = 0x10;
    private const uint Atomic = 0x14;
    private const uint GeometryList = 0x1A;
    private const uint MaterialList = 0x08;
    private const uint Material = 0x07;
    private const uint Texture = 0x06;
    private const uint String = 0x02;
    private const uint BinMesh = 0x50E;
    private const uint SkinPlugin = 0x116;
    private const uint HAnimPlugin = 0x11E;

    private const int FlagTriStrip = 0x01;
    private const int FlagPositions = 0x02;
    private const int FlagTextured = 0x04;
    private const int FlagPrelit = 0x08;
    private const int FlagNormals = 0x10;
    private const int FlagTextured2 = 0x80;
    private const int FlagNative = 0x01000000;

    /// <summary>Esqueleto da primeira geometria com pele (null se o modelo não tiver).</summary>
    public static Skeleton? ReadSkeleton(byte[] dff)
    {
        if (!RwChunk.TryRead(dff, 0, out var clump) || clump.Type != Clump) return null;
        try
        {
            var parts = Children(dff, clump).ToList();
            var frameList = parts.FirstOrDefault(c => c.Type == FrameList);
            var geoList = parts.FirstOrDefault(c => c.Type == GeometryList);
            if (frameList.Type != FrameList || geoList.Type != GeometryList) return null;
            foreach (var g in Children(dff, geoList).Where(g => g.Type == Geometry))
                if (ReadSkin(dff, g) is { } skin)
                    return BuildSkeleton(dff, frameList, skin.InverseBind);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException) { }
        return null;
    }

    private sealed record SkinData(byte[] Indices, float[] Weights, Matrix4x4[] InverseBind);

    private static SkinData? ReadSkin(byte[] d, RwChunk geo)
    {
        var kids = Children(d, geo).ToList();
        var st = kids.FirstOrDefault(k => k.Type == RwChunk.Struct);
        var ext = kids.FirstOrDefault(k => k.Type == RwChunk.Extension);
        if (st.Size < 16 || ext.Type != RwChunk.Extension) return null;
        var skin = Children(d, ext).FirstOrDefault(k => k.Type == SkinPlugin);
        if (skin.Type != SkinPlugin || skin.Size < 4) return null;

        int numVerts = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(st.DataOffset + 8));
        var s = d.AsSpan(skin.DataOffset, (int)skin.Size);
        int bones = s[0], used = s[1];
        int p = 4 + used;
        if (bones == 0 || numVerts <= 0 || p + (long)numVerts * 20 + bones * 64 > s.Length) return null;
        var indices = s.Slice(p, numVerts * 4).ToArray();
        p += numVerts * 4;
        var weights = new float[numVerts * 4];
        for (int i = 0; i < weights.Length; i++) weights[i] = F32(s, ref p);
        var inverse = new Matrix4x4[bones];
        for (int b = 0; b < bones; b++)
        {
            if (used == 0) p += 4; // versões antigas têm um marcador antes de cada matriz
            var f = new float[16];
            for (int k = 0; k < 16; k++) f[k] = F32(s, ref p);
            // a 4ª coluna do arquivo não é usada pelo jogo (pode ter lixo)
            inverse[b] = new Matrix4x4(f[0], f[1], f[2], 0, f[4], f[5], f[6], 0, f[8], f[9], f[10], 0, f[12], f[13], f[14], 1);
        }
        return new SkinData(indices, weights, inverse);
    }

    /// <summary>
    /// Ids dos ossos pela tabela do HAnim (mesma ordem das matrizes do Skin) e o pai de cada um
    /// pela hierarquia de frames.
    /// </summary>
    private static Skeleton? BuildSkeleton(byte[] d, RwChunk frameList, Matrix4x4[] inverseBind)
    {
        var kids = Children(d, frameList).ToList();
        var st = kids.FirstOrDefault(k => k.Type == RwChunk.Struct);
        if (st.Size < 4) return null;
        int frames = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(st.DataOffset));
        if (frames <= 0 || frames > 4096 || 4 + (long)frames * 56 > st.Size) return null;
        var parent = new int[frames];
        for (int i = 0; i < frames; i++)
            parent[i] = BinaryPrimitives.ReadInt32LittleEndian(d.AsSpan(st.DataOffset + 4 + i * 56 + 48));

        var idOfFrame = new Dictionary<int, int>();
        int[]? ids = null;
        var extensions = kids.Where(k => k.Type == RwChunk.Extension).ToList();
        for (int f = 0; f < extensions.Count && f < frames; f++)
        {
            var h = Children(d, extensions[f]).FirstOrDefault(k => k.Type == HAnimPlugin);
            if (h.Type != HAnimPlugin || h.Size < 12) continue;
            var s = d.AsSpan(h.DataOffset, (int)h.Size);
            int p = 4;
            int id = (int)U32(s, ref p);
            int count = (int)U32(s, ref p);
            idOfFrame[f] = id;
            if (count != inverseBind.Length || 20 + count * 12 > s.Length) continue;
            p += 8; // flags e tamanho do keyframe
            ids = new int[count];
            for (int i = 0; i < count; i++)
            {
                ids[i] = (int)U32(s, ref p);
                p += 8; // índice e tipo
            }
        }
        if (ids is null) return null;

        var boneOfId = new Dictionary<int, int>();
        for (int i = 0; i < ids.Length; i++) boneOfId.TryAdd(ids[i], i);
        var parents = new int[ids.Length];
        Array.Fill(parents, -1);
        foreach (var (frame, id) in idOfFrame)
        {
            if (!boneOfId.TryGetValue(id, out int bone)) continue;
            int up = parent[frame];
            for (int guard = 0; up >= 0 && up < frames && guard < frames; guard++, up = parent[up])
                if (idOfFrame.TryGetValue(up, out int upId) && boneOfId.TryGetValue(upId, out int upBone) && upBone != bone)
                {
                    parents[bone] = upBone;
                    break;
                }
        }
        // só pode haver uma raiz; senão o esqueleto não foi lido direito
        return parents.Count(x => x < 0) == 1 ? new Skeleton(ids, parents, inverseBind) : null;
    }

    private static MeshGeometry Posed(MeshGeometry g, SkinData skin, Matrix4x4[] bones)
    {
        int n = g.Positions.Length;
        if (skin.Indices.Length < n * 4) return g;
        var positions = new Vector3[n];
        var normals = g.Normals is null ? null : new Vector3[n];
        for (int v = 0; v < n; v++)
        {
            Vector3 position = default, normal = default;
            float total = 0;
            for (int k = 0; k < 4; k++)
            {
                float w = skin.Weights[v * 4 + k];
                int b = skin.Indices[v * 4 + k];
                if (w <= 0 || b >= bones.Length) continue;
                position += Vector3.Transform(g.Positions[v], bones[b]) * w;
                if (normals is not null) normal += Vector3.TransformNormal(g.Normals![v], bones[b]) * w;
                total += w;
            }
            positions[v] = total > 0 ? position / total : g.Positions[v];
            if (normals is not null) normals[v] = total > 0 && normal.LengthSquared() > 1e-8f ? Vector3.Normalize(normal) : g.Normals![v];
        }
        var result = new MeshGeometry { Positions = positions, Uvs = g.Uvs, Normals = normals };
        result.Parts.AddRange(g.Parts);
        return result;
    }

    /// <param name="pose">Pose padrão para mostrar todos do mesmo jeito (null = como está no arquivo).</param>
    public static DffModel Read(byte[] dff, PedPose? pose = null)
    {
        if (!RwChunk.TryRead(dff, 0, out var clump) || clump.Type != Clump)
            throw new InvalidDataException(L.T("Não é um arquivo .dff válido.", "Not a valid .dff file."));

        var geometries = new List<MeshGeometry?>();
        var atomics = new List<(int Frame, int Geometry)>();
        var frames = new List<Matrix4x4>();
        var skins = new List<SkinData?>();
        RwChunk frameChunk = default;
        foreach (var c in Children(dff, clump))
        {
            if (c.Type == FrameList)
            {
                frameChunk = c;
                try { frames = ReadFrames(dff, c); }
                catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { frames = new(); }
            }
            else if (c.Type == GeometryList)
            {
                foreach (var g in Children(dff, c))
                    if (g.Type == Geometry)
                    {
                        MeshGeometry? geo = null;
                        try { geo = ReadGeometry(dff, g); }
                        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidDataException) { }
                        geometries.Add(geo);
                        SkinData? skin = null;
                        try { if (pose is not null) skin = ReadSkin(dff, g); }
                        catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { }
                        skins.Add(skin);
                    }
            }
            else if (c.Type == Atomic)
            {
                var st = Children(dff, c).FirstOrDefault(x => x.Type == RwChunk.Struct);
                if (st.Size >= 8)
                    atomics.Add(((int)BinaryPrimitives.ReadUInt32LittleEndian(dff.AsSpan(st.DataOffset)),
                                 (int)BinaryPrimitives.ReadUInt32LittleEndian(dff.AsSpan(st.DataOffset + 4))));
            }
        }

        var model = new DffModel();
        var used = atomics.Count > 0 ? atomics : Enumerable.Range(0, geometries.Count).Select(i => (Frame: -1, Geometry: i)).ToList();
        var done = new HashSet<int>();
        foreach (var (frame, i) in used)
        {
            if (i < 0 || i >= geometries.Count || geometries[i] is not { } g || g.Parts.Count == 0 || !done.Add(i)) continue;
            // a pose é aplicada ainda no espaço da geometria, antes do frame do atomic
            if (pose is not null && skins[i] is { } skin && frameChunk.Type == FrameList)
            {
                try
                {
                    if (BuildSkeleton(dff, frameChunk, skin.InverseBind) is { } skeleton && pose.SkinMatrices(skeleton) is { } bones)
                        g = Posed(g, skin, bones);
                }
                catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { }
            }
            // a geometria fica no espaço do frame do atomic: leva para o espaço do modelo
            if (frame >= 0 && frame < frames.Count && !frames[frame].IsIdentity) g = Transformed(g, frames[frame]);
            model.Geometries.Add(g);
        }
        if (model.Geometries.Count == 0)
            throw new InvalidDataException(L.T("O .dff não tem geometria para mostrar.", "The .dff has no geometry to show."));
        return model;
    }

    /// <summary>Matriz de cada frame já no espaço do modelo (multiplicada pelos pais).</summary>
    private static List<Matrix4x4> ReadFrames(byte[] d, RwChunk list)
    {
        var st = Children(d, list).FirstOrDefault(k => k.Type == RwChunk.Struct);
        var result = new List<Matrix4x4>();
        if (st.Size < 4) return result;
        var s = d.AsSpan(st.DataOffset, (int)st.Size);
        int p = 0;
        int n = (int)U32(s, ref p);
        if (n < 0 || n > 4096) return result;
        for (int i = 0; i < n; i++)
        {
            float[] f = new float[12];
            for (int k = 0; k < 12; k++) f[k] = F32(s, ref p);
            int parent = (int)U32(s, ref p);
            p += 4; // flags
            // linhas: right, up, at, posição (vetor linha: v * M)
            var local = new Matrix4x4(f[0], f[1], f[2], 0, f[3], f[4], f[5], 0, f[6], f[7], f[8], 0, f[9], f[10], f[11], 1);
            result.Add(parent >= 0 && parent < i ? local * result[parent] : local);
        }
        return result;
    }

    private static MeshGeometry Transformed(MeshGeometry g, Matrix4x4 m)
    {
        var t = new MeshGeometry
        {
            Positions = g.Positions.Select(v => Vector3.Transform(v, m)).ToArray(),
            Uvs = g.Uvs,
            Normals = g.Normals?.Select(n => Vector3.Normalize(Vector3.TransformNormal(n, m))).ToArray(),
        };
        t.Parts.AddRange(g.Parts);
        return t;
    }

    private static MeshGeometry ReadGeometry(byte[] d, RwChunk geo)
    {
        var kids = Children(d, geo).ToList();
        var st = kids.First(k => k.Type == RwChunk.Struct);
        var s = d.AsSpan(st.DataOffset, (int)st.Size);
        int p = 0;
        int flags = (int)U32(s, ref p);
        int numTris = (int)U32(s, ref p);
        int numVerts = (int)U32(s, ref p);
        int numMorph = (int)U32(s, ref p);
        if (numVerts <= 0 || numVerts > 1_000_000 || numTris < 0 || numTris > 2_000_000)
            throw new InvalidDataException();
        if (Version(st.LibraryId) < 0x34000) p += 12; // ambiente/especular/difusa (versões antigas)

        var uvs = new Vector2[numVerts];
        var tris = new List<(int A, int B, int C, int Mat)>();
        if ((flags & FlagNative) == 0)
        {
            if ((flags & FlagPrelit) != 0) p += numVerts * 4;
            int sets = (flags >> 16) & 0xFF;
            if (sets == 0) sets = (flags & FlagTextured2) != 0 ? 2 : (flags & FlagTextured) != 0 ? 1 : 0;
            for (int set = 0; set < sets; set++)
                for (int i = 0; i < numVerts; i++)
                {
                    float u = F32(s, ref p), v = F32(s, ref p);
                    if (set == 0) uvs[i] = new Vector2(u, v);
                }
            for (int i = 0; i < numTris; i++)
            {
                int b = U16(s, ref p), a = U16(s, ref p), mat = U16(s, ref p), c = U16(s, ref p);
                tris.Add((a, b, c, mat));
            }
        }

        Vector3[]? positions = null;
        Vector3[]? normals = null;
        if (numMorph > 0)
        {
            p += 16; // esfera de contorno
            int hasVerts = (int)U32(s, ref p);
            int hasNormals = (int)U32(s, ref p);
            if (hasVerts != 0)
            {
                positions = new Vector3[numVerts];
                for (int i = 0; i < numVerts; i++) positions[i] = new Vector3(F32(s, ref p), F32(s, ref p), F32(s, ref p));
            }
            if (hasNormals != 0)
            {
                normals = new Vector3[numVerts];
                for (int i = 0; i < numVerts; i++) normals[i] = new Vector3(F32(s, ref p), F32(s, ref p), F32(s, ref p));
            }
        }
        if (positions is null) throw new InvalidDataException();

        // materiais
        var mats = new List<(string Tex, uint Color)>();
        var matList = kids.FirstOrDefault(k => k.Type == MaterialList);
        if (matList.Type == MaterialList) mats = ReadMaterials(d, matList);

        var geometry = new MeshGeometry { Positions = positions, Uvs = uvs, Normals = normals };
        MeshPart PartFor(int mat)
        {
            var (tex, col) = mat >= 0 && mat < mats.Count ? mats[mat] : ("", 0xFFFFFFFFu);
            var part = geometry.Parts.FirstOrDefault(x => x.Texture == tex && x.Color == col);
            if (part is null) geometry.Parts.Add(part = new MeshPart { Texture = tex, Color = col });
            return part;
        }

        // o Bin Mesh (listas/strips por material) é o mais confiável quando existe
        var ext = kids.FirstOrDefault(k => k.Type == RwChunk.Extension);
        var bin = ext.Type == RwChunk.Extension ? Children(d, ext).FirstOrDefault(k => k.Type == BinMesh) : default;
        bool fromBin = false;
        if (bin.Type == BinMesh && (flags & FlagNative) == 0)
        {
            try { fromBin = ReadBinMesh(d, bin, numVerts, PartFor); }
            catch (Exception e) when (e is ArgumentOutOfRangeException or IndexOutOfRangeException) { fromBin = false; }
            if (!fromBin) geometry.Parts.Clear();
        }
        if (!fromBin)
        {
            foreach (var (a, b, c, mat) in tris)
            {
                if (a >= numVerts || b >= numVerts || c >= numVerts) continue;
                var part = PartFor(mat);
                part.Indices.Add(a); part.Indices.Add(b); part.Indices.Add(c);
            }
        }
        geometry.Parts.RemoveAll(x => x.Indices.Count == 0);
        return geometry;
    }

    private static bool ReadBinMesh(byte[] d, RwChunk bin, int numVerts, Func<int, MeshPart> partFor)
    {
        var s = d.AsSpan(bin.DataOffset, (int)bin.Size);
        int p = 0;
        uint type = U32(s, ref p); // 0 = lista de triângulos, 1 = strip
        int splits = (int)U32(s, ref p);
        p += 4; // total de índices
        if (splits <= 0 || splits > 4096) return false;
        bool any = false;
        for (int k = 0; k < splits; k++)
        {
            int n = (int)U32(s, ref p);
            int mat = (int)U32(s, ref p);
            if (n < 0 || p + n * 4 > s.Length) return false;
            var idx = new int[n];
            for (int i = 0; i < n; i++)
            {
                idx[i] = (int)U32(s, ref p);
                if (idx[i] >= numVerts) return false;
            }
            var part = partFor(mat);
            if (type == 1)
            {
                for (int i = 2; i < n; i++)
                {
                    int a = idx[i - 2], b = idx[i - 1], c = idx[i];
                    if (a == b || b == c || a == c) continue; // triângulo degenerado
                    if ((i & 1) == 0) { part.Indices.Add(a); part.Indices.Add(b); part.Indices.Add(c); }
                    else { part.Indices.Add(b); part.Indices.Add(a); part.Indices.Add(c); }
                }
            }
            else
            {
                for (int i = 0; i + 2 < n; i += 3) { part.Indices.Add(idx[i]); part.Indices.Add(idx[i + 1]); part.Indices.Add(idx[i + 2]); }
            }
            any |= n > 0;
        }
        return any;
    }

    private static List<(string, uint)> ReadMaterials(byte[] d, RwChunk list)
    {
        var result = new List<(string, uint)>();
        var kids = Children(d, list).ToList();
        var st = kids.FirstOrDefault(k => k.Type == RwChunk.Struct);
        var refs = new List<int>();
        if (st.Size >= 4)
        {
            var s = d.AsSpan(st.DataOffset, (int)st.Size);
            int p = 0;
            int n = (int)U32(s, ref p);
            for (int i = 0; i < n && p + 4 <= s.Length; i++) refs.Add((int)U32(s, ref p));
        }
        var unique = new List<(string, uint)>();
        foreach (var m in kids.Where(k => k.Type == Material)) unique.Add(ReadMaterial(d, m));
        int next = 0;
        foreach (int r in refs)
        {
            if (r < 0) result.Add(next < unique.Count ? unique[next++] : ("", 0xFFFFFFFF));
            else result.Add(r < result.Count ? result[r] : ("", 0xFFFFFFFF));
        }
        if (refs.Count == 0) result.AddRange(unique);
        return result;
    }

    private static (string, uint) ReadMaterial(byte[] d, RwChunk mat)
    {
        string tex = "";
        uint color = 0xFFFFFFFF;
        foreach (var k in Children(d, mat))
        {
            if (k.Type == RwChunk.Struct && k.Size >= 8)
                color = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(k.DataOffset + 4));
            else if (k.Type == Texture)
            {
                var name = Children(d, k).FirstOrDefault(x => x.Type == String);
                if (name.Type == String) tex = ReadString(d.AsSpan(name.DataOffset, (int)name.Size));
            }
        }
        return (tex, color);
    }

    /// <summary>Versão da biblioteca RenderWare (ex.: 0x36003 para o SA).</summary>
    private static uint Version(uint libId) =>
        (libId & 0xFFFF0000) != 0 ? ((libId >> 14) & 0x3FF00) + 0x30000 | ((libId >> 16) & 0x3F) : libId << 8;

    private static IEnumerable<RwChunk> Children(byte[] d, RwChunk parent)
    {
        int pos = parent.DataOffset;
        while (RwChunk.TryRead(d, pos, out var c) && c.End <= parent.End)
        {
            yield return c;
            if (c.End <= pos) yield break;
            pos = c.End;
        }
    }

    private static uint U32(ReadOnlySpan<byte> s, ref int p) { uint v = BinaryPrimitives.ReadUInt32LittleEndian(s[p..]); p += 4; return v; }
    private static int U16(ReadOnlySpan<byte> s, ref int p) { int v = BinaryPrimitives.ReadUInt16LittleEndian(s[p..]); p += 2; return v; }
    private static float F32(ReadOnlySpan<byte> s, ref int p) { float v = BinaryPrimitives.ReadSingleLittleEndian(s[p..]); p += 4; return v; }

    private static string ReadString(ReadOnlySpan<byte> s)
    {
        int z = s.IndexOf((byte)0);
        return Encoding.ASCII.GetString(z < 0 ? s : s[..z]).Trim();
    }
}
