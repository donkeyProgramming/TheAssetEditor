using System.Numerics;
using SharpGLTF.Schema2;

namespace Editors.GltfImportExport.Importing.Importers.GltfToRmv.Helper;

// Matrix checks shared by the glTF skeleton and animation importers
internal static class GltfMatrixMath
{
    public const float Tolerance = 0.0001f;

    public static bool HasShear(Matrix4x4 matrix)
    {
        var x = new Vector3(matrix.M11, matrix.M12, matrix.M13);
        var y = new Vector3(matrix.M21, matrix.M22, matrix.M23);
        var z = new Vector3(matrix.M31, matrix.M32, matrix.M33);
        if (x.LengthSquared() <= 0 || y.LengthSquared() <= 0 || z.LengthSquared() <= 0)
            return false;

        x = Vector3.Normalize(x);
        y = Vector3.Normalize(y);
        z = Vector3.Normalize(z);
        return Math.Abs(Vector3.Dot(x, y)) > Tolerance ||
               Math.Abs(Vector3.Dot(x, z)) > Tolerance ||
               Math.Abs(Vector3.Dot(y, z)) > Tolerance;
    }

    public static bool IsUnitScale(Vector3 scale, float tolerance = Tolerance) =>
        Math.Abs(scale.X - 1) <= tolerance &&
        Math.Abs(scale.Y - 1) <= tolerance &&
        Math.Abs(scale.Z - 1) <= tolerance;

    // False when any element differs by more than the tolerance, or isn't a number
    public static bool AreNearlyEqual(Matrix4x4 first, Matrix4x4 second, float tolerance = Tolerance)
    {
        var difference = first - second;
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                if (!(Math.Abs(difference[row, column]) <= tolerance))
                    return false;
            }
        }
        return true;
    }

    // A node's world matrix through its visual parents; with an animation, as posed at that time
    public static Matrix4x4 GetVisualWorldMatrix(Node node, Animation? animation = null, float time = 0)
    {
        Matrix4x4 GetLocalMatrix(Node current)
        {
            if (animation == null)
                return current.LocalMatrix;

            var transform = current.GetLocalTransform(animation, time);
            return Matrix4x4.CreateScale(transform.Scale) *
                   Matrix4x4.CreateFromQuaternion(transform.Rotation) *
                   Matrix4x4.CreateTranslation(transform.Translation);
        }

        var worldMatrix = GetLocalMatrix(node);
        for (var parent = node.VisualParent; parent != null; parent = parent.VisualParent)
            worldMatrix *= GetLocalMatrix(parent);

        return worldMatrix;
    }
}
