using System.Numerics;

namespace SaSkinManager.Core.Formats;

/// <summary>
/// Esqueleto de um personagem: id de cada osso, o pai dele e a matriz inversa de repouso (do plugin Skin).
/// </summary>
public sealed record Skeleton(int[] Ids, int[] Parents, Matrix4x4[] InverseBind);

/// <summary>
/// Pose padrão para a prévia. Alguns modelos do jogo foram salvos em poses diferentes (correndo,
/// pernas cruzadas…); no jogo as animações corrigem isso. Aqui os ossos de cada modelo recebem as
/// rotações de um modelo de referência (male01), mantendo as proporções do próprio personagem.
/// </summary>
public sealed class PedPose
{
    private readonly Dictionary<int, Matrix4x4> _rotations = new();
    private Matrix4x4 _rootInverse = Matrix4x4.Identity;

    public static PedPose? From(Skeleton? reference)
    {
        if (reference is null) return null;
        var pose = new PedPose();
        for (int i = 0; i < reference.Ids.Length; i++)
        {
            if (!Matrix4x4.Invert(reference.InverseBind[i], out var bind)) return null;
            var rotation = Rotation(bind);
            pose._rotations.TryAdd(reference.Ids[i], rotation);
            if (reference.Parents[i] < 0 && Matrix4x4.Invert(rotation, out var inverse)) pose._rootInverse = inverse;
        }
        return pose;
    }

    /// <summary>
    /// Uma matriz por osso que leva um vértice da pose salva no arquivo para a pose de referência.
    /// Null se o esqueleto estiver incompleto ou inválido.
    /// </summary>
    public Matrix4x4[]? SkinMatrices(Skeleton s)
    {
        int n = s.Ids.Length;
        var bind = new Matrix4x4[n];
        for (int i = 0; i < n; i++)
            if (!Matrix4x4.Invert(s.InverseBind[i], out bind[i])) return null;
        int root = Array.FindIndex(s.Parents, p => p < 0);
        if (root < 0) return null;
        var rootRotation = Rotation(bind[root]);

        var posed = new Matrix4x4?[n];
        Matrix4x4? Pose(int i, int depth)
        {
            if (posed[i] is { } done) return done;
            if (depth > n) return null; // ciclo
            int parent = s.Parents[i];
            if (parent < 0) return posed[i] = bind[i];
            if (parent >= n || Pose(parent, depth + 1) is not { } parentWorld) return null;

            Matrix4x4 rotation;
            if (_rotations.TryGetValue(s.Ids[i], out var reference))
                // relativa à raiz, para funcionar com modelos orientados de outro jeito
                rotation = reference * _rootInverse * rootRotation;
            else
            {
                // osso que a referência não tem (rosto das cutscenes): acompanha o pai
                if (!Matrix4x4.Invert(Rotation(bind[parent]), out var parentInverse)) return null;
                rotation = Rotation(bind[i]) * parentInverse * Rotation(parentWorld);
            }
            // a posição vem do próprio modelo: mesmo comprimento de osso, na direção do pai já posado
            var local = Vector3.Transform(bind[i].Translation, s.InverseBind[parent]);
            rotation.Translation = Vector3.Transform(local, parentWorld);
            return posed[i] = rotation;
        }

        var result = new Matrix4x4[n];
        for (int i = 0; i < n; i++)
        {
            if (Pose(i, 0) is not { } world) return null;
            result[i] = s.InverseBind[i] * world;
        }
        return result;
    }

    private static Matrix4x4 Rotation(Matrix4x4 m)
    {
        m.Translation = Vector3.Zero;
        return m;
    }
}
