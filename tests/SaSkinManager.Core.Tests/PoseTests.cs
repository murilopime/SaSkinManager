using System.Numerics;
using SaSkinManager.Core.Formats;
using Xunit;

namespace SaSkinManager.Core.Tests;

public class PoseTests
{
    /// <summary>Dois ossos: raiz na origem e filho em (0,1,0), com a rotação pedida.</summary>
    private static Skeleton Bones(float childAngle, int childId = 2)
    {
        var child = Matrix4x4.CreateRotationZ(childAngle);
        child.Translation = new Vector3(0, 1, 0);
        Assert.True(Matrix4x4.Invert(child, out var inverse));
        return new Skeleton(new[] { 0, childId }, new[] { -1, 0 }, new[] { Matrix4x4.Identity, inverse });
    }

    private static void Near(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 1e-4f, $"esperado {expected}, veio {actual}");

    [Fact]
    public void Bends_a_posed_limb_back_to_the_reference()
    {
        var pose = PedPose.From(Bones(0))!;
        var m = pose.SkinMatrices(Bones(MathF.PI / 2))!;
        // no arquivo, o braço do filho aponta para -X (girado 90°); na referência, aponta para +X
        Near(new Vector3(1, 1, 0), Vector3.Transform(new Vector3(0, 2, 0), m[1]));
        Near(new Vector3(0.5f, 0, 0), Vector3.Transform(new Vector3(0.5f, 0, 0), m[0]));
    }

    [Fact]
    public void Keeps_vertices_when_already_in_reference_pose_and_for_unknown_bones()
    {
        var pose = PedPose.From(Bones(0.3f))!;
        var v = new Vector3(0.2f, 1.5f, 0.1f);
        Near(v, Vector3.Transform(v, pose.SkinMatrices(Bones(0.3f))![1]));
        Near(v, Vector3.Transform(v, pose.SkinMatrices(Bones(1.2f, childId: 99))![1]));
    }
}
