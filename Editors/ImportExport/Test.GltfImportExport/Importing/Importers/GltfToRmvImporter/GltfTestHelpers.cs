using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv;
using Editors.GltfImportExport.Importing.Importers.GltfToRmv.Helper;
using GameWorld.Core.Services;
using Moq;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;

namespace Test.GltfImportExport.Importing.Importers.GltfImporterTest;

// Builders the glTF import tests share
internal static class GltfTestHelpers
{
    // A vertex at (x, y) facing +Z, fully weighted to joint 0
    public static VertexBuilder<VertexPositionNormalTangent, VertexTexture1, VertexJoints4> CreateVertex(float x, float y)
    {
        var vertex = new VertexBuilder<VertexPositionNormalTangent, VertexTexture1, VertexJoints4>();
        vertex.Geometry.Position = new Vector3(x, y, 0);
        vertex.Geometry.Normal = Vector3.UnitZ;
        vertex.Geometry.Tangent = new Vector4(1, 0, 0, 1);
        vertex.Material.TexCoord = new Vector2(x, y);
        vertex.Skinning.SetBindings((0, 1), (0, 0), (0, 0), (0, 0));
        return vertex;
    }

    // A 4x4 PNG of one colour
    public static string CreatePng(string directory, string fileName, Color color, PixelFormat pixelFormat = PixelFormat.Format32bppArgb)
    {
        var path = Path.Combine(directory, fileName);
        using var bitmap = new Bitmap(4, 4, pixelFormat);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        bitmap.Save(path, ImageFormat.Png);
        return path;
    }

    // An importer whose pack service lists the given containers and writes to destination through a real service
    public static GltfImporter CreateImporterWritingThrough(IPackFileContainer destination, IPackFileService writer,
        Func<List<IPackFileContainer>> containers, Action? beforeWrite = null)
    {
        var packFileService = new Mock<IPackFileService>();
        packFileService
            .Setup(service => service.GetAllPackfileContainers())
            .Returns(containers);
        packFileService
            .Setup(service => service.AddFilesToPack(destination, It.IsAny<List<NewPackFileEntry>>()))
            .Callback<IPackFileContainer, List<NewPackFileEntry>>((container, entries) =>
            {
                beforeWrite?.Invoke();
                writer.AddFilesToPack(container, entries);
            });
        return new GltfImporter(packFileService.Object, Mock.Of<ISkeletonAnimationLookUpHelper>(), new RmvMaterialBuilder());
    }
}
