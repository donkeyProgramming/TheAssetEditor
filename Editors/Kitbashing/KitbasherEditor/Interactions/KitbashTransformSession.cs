using System.Runtime.InteropServices;
using GameWorld.Core.Components;
using GameWorld.Core.Components.Selection;
using GameWorld.Core.Rendering;
using GameWorld.Core.Rendering.Geometry;
using GameWorld.Core.SceneNodes;
using Microsoft.Xna.Framework;
using Shared.Core.Events;

namespace Editors.KitbasherEditor.Interactions
{
    internal sealed class KitbashTransformSession : IKitbashTransformSession
    {
        private readonly CommandManager _commands;
        private readonly Func<Rmv2MeshNode, bool> _isAttached;
        private readonly Action _finished;
        private readonly Vector3 _pivot;
        private readonly string _hint;
        private readonly Target[] _targets;
        private MeshData[] _preview;
        private bool _closed;

        private KitbashTransformSession(CommandManager commands, Func<Rmv2MeshNode, bool> isAttached, Action finished,
            in KitbashTransformRequest request, Target[] targets)
        {
            _commands = commands;
            _isAttached = isAttached;
            _finished = finished;
            _pivot = request.WorldPivot;
            _hint = string.IsNullOrWhiteSpace(request.HintText) ? "Kitbash transform" : request.HintText;
            _targets = targets;
            _preview = targets.Select(target => target.Baseline).ToArray();
        }

        internal static KitbashTransformSession? Begin(CommandManager commands, Func<Rmv2MeshNode, bool> isAttached,
            Action finished, ISelectionState selection, in KitbashTransformRequest request)
        {
            if (!Finite(request.WorldPivot) || selection.SelectionCount() == 0 ||
                selection.Mode is not (GeometrySelectionMode.Object or GeometrySelectionMode.Vertex or GeometrySelectionMode.Edge or GeometrySelectionMode.Face))
                return null;

            var targets = new List<Target>();
            var geometries = new HashSet<MeshObject>();
            foreach (var node in selection.SelectedObjects())
            {
                if (node is not Rmv2MeshNode { IsEditable: true, IsSelectable: true, Geometry: { } geometry } mesh ||
                    !isAttached(mesh) || !geometries.Add(geometry) || geometry.GetGeometryContext() == null ||
                    geometry.VertexArray.Length == 0)
                    return null;

                var vertices = GetVertices(selection, geometry).Distinct().ToArray();
                if (vertices.Length == 0 || vertices.Any(index => (uint)index >= (uint)geometry.VertexCount()))
                    return null;

                var pose = new RenderedMeshPose(mesh);
                var transforms = new VertexTransform[vertices.Length];
                for (var i = 0; i < vertices.Length; i++)
                {
                    var forward = pose.GetAffineLocalToWorld(vertices[i]);
                    if (!TryInvert(forward, out var inverse))
                        return null;
                    transforms[i] = new VertexTransform(vertices[i], forward, inverse);
                }
                targets.Add(new Target(mesh, geometry, MeshData.Capture(geometry), transforms));
            }

            return targets.Count == 0 ? null : new KitbashTransformSession(commands, isAttached, finished, request, targets.ToArray());
        }

        private static IEnumerable<int> GetVertices(ISelectionState state, MeshObject geometry) => state switch
        {
            ObjectSelectionState => Enumerable.Range(0, geometry.VertexCount()),
            VertexSelectionState vertex => vertex.SelectedVertices,
            EdgeSelectionState edge => ((EdgeSelectionState)edge.Clone()).SelectedEdges
                .SelectMany(item => new[] { item.MinVertexIndex, item.MaxVertexIndex }),
            FaceSelectionState face => face.SelectedFaces.SelectMany(offset =>
                IsFace(geometry, offset) ? new[] { (int)geometry.IndexArray[offset], geometry.IndexArray[offset + 1],
                    geometry.IndexArray[offset + 2] } : [-1]),
            _ => [],
        };

        internal static bool IsFace(MeshObject geometry, int offset) =>
            offset >= 0 && offset % 3 == 0 && offset <= geometry.IndexArray.Length - 3 &&
            geometry.IndexArray[offset] < geometry.VertexCount() &&
            geometry.IndexArray[offset + 1] < geometry.VertexCount() &&
            geometry.IndexArray[offset + 2] < geometry.VertexCount();

        internal bool IsValid => _targets.Select((target, index) => IsCurrent(target, _preview[index], _isAttached)).All(valid => valid);

        public bool TryReplacePreview(in KitbashTransformDelta delta)
        {
            if (_closed || !IsValid || !Finite(delta.Translation) || !Finite(delta.Scale) ||
                delta.Scale.X == 0 || delta.Scale.Y == 0 || delta.Scale.Z == 0)
                return false;

            var rotationLength = delta.Rotation.LengthSquared();
            if (!float.IsFinite(rotationLength) || rotationLength == 0)
                return false;
            var rotation = Matrix.CreateFromQuaternion(Quaternion.Normalize(delta.Rotation));
            var linear = Matrix.CreateScale(delta.Scale) * rotation;
            var translationOnly = linear == Matrix.Identity;
            var world = translationOnly ? Matrix.CreateTranslation(delta.Translation) :
                Matrix.CreateTranslation(-_pivot) * linear * Matrix.CreateTranslation(_pivot + delta.Translation);
            if (!TryInvert(world, out _))
                return false;

            var mirrored = linear.Determinant() < 0;
            var next = new MeshData[_targets.Length];
            for (var i = 0; i < _targets.Length; i++)
            {
                if (!TryCreatePreview(_targets[i], world, translationOnly, mirrored, out var preview))
                    return false;
                next[i] = preview;
            }

            Apply(_targets, _preview, next, _isAttached);
            _preview = next;
            return true;
        }

        private static bool TryCreatePreview(Target target, Matrix world, bool translationOnly, bool mirrored, out MeshData preview)
        {
            var baseline = target.Baseline;
            preview = baseline;
            if (world == Matrix.Identity)
                return true;

            var vertices = (VertexPositionNormalTextureCustom[])baseline.Vertices.Clone();
            foreach (var (index, forward, inverse) in target.Vertices)
            {
                var local = forward * world * inverse;
                ref var vertex = ref vertices[index];
                var position = translationOnly
                    ? vertex.Position3() + Vector3.TransformNormal(world.Translation, inverse)
                    : Vector3.Transform(vertex.Position3(), local);
                if (!Finite(position))
                    return false;

                vertex.Position = new Vector4(position, vertex.Position.W);
                if (translationOnly)
                    continue;

                if (!TryInvert(local, out var inverseLocal))
                    return false;
                vertex.Normal = Normalize(Vector3.TransformNormal(vertex.Normal, Matrix.Transpose(inverseLocal)));
                vertex.Tangent = Normalize(Vector3.TransformNormal(vertex.Tangent, local));
                vertex.BiNormal = Normalize(Vector3.TransformNormal(vertex.BiNormal, local));
                if (!Finite(vertex.Normal) || !Finite(vertex.Tangent) || !Finite(vertex.BiNormal))
                    return false;
            }

            var indices = baseline.Indices;
            if (mirrored)
            {
                indices = (ushort[])indices.Clone();
                var moved = target.Vertices.Select(vertex => vertex.Index).ToHashSet();
                for (var i = 0; i + 2 < indices.Length; i += 3)
                {
                    if (moved.Contains(indices[i]) && moved.Contains(indices[i + 1]) && moved.Contains(indices[i + 2]))
                        (indices[i + 1], indices[i + 2]) = (indices[i + 2], indices[i + 1]);
                }
            }

            preview = new MeshData(vertices, indices);
            return true;
        }

        public bool TryCommit()
        {
            if (_closed)
                return false;
            if (!IsValid)
            {
                Cancel();
                return false;
            }

            var changes = new List<TargetChange>();
            for (var i = 0; i < _targets.Length; i++)
            {
                var change = TargetChange.Create(_targets[i], _preview[i]);
                if (change != null)
                    changes.Add(change);
            }
            Finish();
            return changes.Count > 0 && _commands.TryRegisterApplied(new TransformCommand(_hint, changes.ToArray(), _isAttached), true);
        }

        public void Cancel()
        {
            if (_closed)
                return;

            try
            {
                var current = _targets.Select(target => MeshData.Capture(target.Geometry)).ToArray();
                var restored = _targets.Select((target, index) => RemovePreview(target, current[index], _preview[index])).ToArray();
                for (var i = 0; i < _targets.Length; i++)
                    WriteCpu(_targets[i].Geometry, current[i], restored[i]);
                RefreshAllBuffers(_targets, current, restored, _isAttached, _targets.Length);
            }
            finally { Finish(); }
        }

        private static MeshData RemovePreview(Target target, MeshData current, MeshData preview)
        {
            var baseline = target.Baseline;
            if (current.SameAs(preview))
                return baseline;

            // Restore previewed fields that still match the preview. Leave concurrent edits intact.
            var vertices = (VertexPositionNormalTextureCustom[])current.Vertices.Clone();
            if (vertices.Length == preview.Vertices.Length)
            {
                foreach (var (index, _, _) in target.Vertices)
                {
                    ref var vertex = ref vertices[index];
                    var shown = preview.Vertices[index];
                    var original = baseline.Vertices[index];
                    if (vertex.Position == shown.Position) vertex.Position = original.Position;
                    if (vertex.Normal == shown.Normal) vertex.Normal = original.Normal;
                    if (vertex.Tangent == shown.Tangent) vertex.Tangent = original.Tangent;
                    if (vertex.BiNormal == shown.BiNormal) vertex.BiNormal = original.BiNormal;
                }
            }

            var indices = (ushort[])current.Indices.Clone();
            if (indices.Length == preview.Indices.Length)
            {
                for (var i = 0; i + 2 < indices.Length; i += 3)
                {
                    if (indices.AsSpan(i, 3).SequenceEqual(preview.Indices.AsSpan(i, 3)))
                        baseline.Indices.AsSpan(i, 3).CopyTo(indices.AsSpan(i, 3));
                }
            }
            return new MeshData(vertices, indices);
        }

        public void Dispose() => Cancel();

        private void Finish()
        {
            _closed = true;
            _finished();
        }

        private static bool IsCurrent(Target target, MeshData expected, Func<Rmv2MeshNode, bool> isAttached) =>
            target.Mesh.IsEditable && target.Mesh.IsSelectable && isAttached(target.Mesh) &&
            ReferenceEquals(target.Mesh.Geometry, target.Geometry) &&
            SameVertices(target.Geometry.VertexArray, expected.Vertices) &&
            target.Geometry.IndexArray.AsSpan().SequenceEqual(expected.Indices);

        private static void Apply(Target[] targets, MeshData[] previous, MeshData[] next, Func<Rmv2MeshNode, bool> isAttached)
        {
            for (var i = 0; i < targets.Length; i++)
                WriteCpu(targets[i].Geometry, previous[i], next[i]);

            var refreshed = 0;
            try
            {
                for (; refreshed < targets.Length; refreshed++)
                    RefreshBuffers(targets[refreshed], previous[refreshed], next[refreshed], isAttached);
            }
            catch (Exception failure)
            {
                for (var i = 0; i < targets.Length; i++)
                    WriteCpu(targets[i].Geometry, next[i], previous[i]);
                try { RefreshAllBuffers(targets, next, previous, isAttached, refreshed + 1); }
                catch (Exception recoveryFailure) { throw new AggregateException(failure, recoveryFailure); }
                throw;
            }
        }

        private static void RefreshAllBuffers(Target[] targets, MeshData[] previous, MeshData[] next,
            Func<Rmv2MeshNode, bool> isAttached, int count)
        {
            List<Exception>? errors = null;
            for (var i = 0; i < count; i++)
            {
                try { RefreshBuffers(targets[i], previous[i], next[i], isAttached); }
                catch (Exception ex) { (errors ??= []).Add(ex); }
            }
            if (errors != null)
                throw new AggregateException(errors);
        }

        private static void WriteCpu(MeshObject geometry, MeshData previous, MeshData next)
        {
            if (!previous.Indices.AsSpan().SequenceEqual(next.Indices))
                geometry.IndexArray = (ushort[])next.Indices.Clone();
            if (!SameVertices(previous.Vertices, next.Vertices))
                geometry.VertexArray = (VertexPositionNormalTextureCustom[])next.Vertices.Clone();
        }

        private static void RefreshBuffers(Target target, MeshData previous, MeshData next, Func<Rmv2MeshNode, bool> isAttached)
        {
            var geometry = target.Geometry;
            var attached = ReferenceEquals(target.Mesh.Geometry, geometry) && isAttached(target.Mesh);
            if (!SameVertices(previous.Vertices, next.Vertices))
            {
                if (attached)
                    geometry.RebuildVertexBuffer();
                else
                    geometry.BuildBoundingBox();
            }
            if (attached && !previous.Indices.AsSpan().SequenceEqual(next.Indices))
                geometry.RebuildIndexBuffer();
        }

        private static bool SameVertices(ReadOnlySpan<VertexPositionNormalTextureCustom> left,
            ReadOnlySpan<VertexPositionNormalTextureCustom> right) =>
            MemoryMarshal.AsBytes(left).SequenceEqual(MemoryMarshal.AsBytes(right));

        private static Vector3 Normalize(Vector3 vector) => vector == Vector3.Zero ? vector : Vector3.Normalize(vector);

        private static bool Finite(Vector3 vector) =>
            float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);

        private static bool TryInvert(Matrix matrix, out Matrix inverse)
        {
            inverse = default;
            var determinant = matrix.Determinant();
            if (!float.IsFinite(determinant) || determinant == 0)
                return false;
            inverse = Matrix.Invert(matrix);
            return float.IsFinite(inverse.Determinant());
        }

        private readonly record struct VertexTransform(int Index, Matrix Forward, Matrix Inverse);
        private sealed record Target(Rmv2MeshNode Mesh, MeshObject Geometry, MeshData Baseline, VertexTransform[] Vertices);
        private sealed record MeshData(VertexPositionNormalTextureCustom[] Vertices, ushort[] Indices)
        {
            internal static MeshData Capture(MeshObject geometry) =>
                new((VertexPositionNormalTextureCustom[])geometry.VertexArray.Clone(), (ushort[])geometry.IndexArray.Clone());

            internal bool SameAs(MeshData other) =>
                SameVertices(Vertices, other.Vertices) && Indices.AsSpan().SequenceEqual(other.Indices);
        }

        private enum VertexField { Position, Normal, Tangent, BiNormal }

        private readonly record struct VertexChange(int Index, VertexField Field, Vector3 Before, Vector3 After)
        {
            internal static bool SameValue(in Vector3 left, in Vector3 right) =>
                MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in left, 1))
                    .SequenceEqual(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(in right, 1)));

            internal Vector3 Read(in VertexPositionNormalTextureCustom vertex) => Field switch
            {
                VertexField.Position => vertex.Position3(),
                VertexField.Normal => vertex.Normal,
                VertexField.Tangent => vertex.Tangent,
                _ => vertex.BiNormal,
            };

            internal void Write(ref VertexPositionNormalTextureCustom vertex, Vector3 value)
            {
                switch (Field)
                {
                    case VertexField.Position: vertex.Position = new Vector4(value, vertex.Position.W); break;
                    case VertexField.Normal: vertex.Normal = value; break;
                    case VertexField.Tangent: vertex.Tangent = value; break;
                    case VertexField.BiNormal: vertex.BiNormal = value; break;
                }
            }
        }

        private sealed record WindingChange(ushort[] Before, ushort[] After);

        private sealed record TargetChange(Rmv2MeshNode Mesh, KitbashTopologySignature Topology,
            VertexChange[] Vertices, WindingChange? Winding)
        {
            internal static TargetChange? Create(Target target, MeshData after)
            {
                var before = target.Baseline;
                var changes = new List<VertexChange>();
                foreach (var (index, _, _) in target.Vertices)
                {
                    var original = before.Vertices[index];
                    var result = after.Vertices[index];
                    Add(index, VertexField.Position, original.Position3(), result.Position3());
                    Add(index, VertexField.Normal, original.Normal, result.Normal);
                    Add(index, VertexField.Tangent, original.Tangent, result.Tangent);
                    Add(index, VertexField.BiNormal, original.BiNormal, result.BiNormal);
                }

                var winding = before.Indices.AsSpan().SequenceEqual(after.Indices) ? null : new WindingChange(before.Indices, after.Indices);
                if (changes.Count == 0 && winding == null)
                    return null;

                var topology = KitbashTopologySignature.Capture(before.Vertices.Length, before.Indices);
                return new(target.Mesh, topology, changes.ToArray(), winding);

                void Add(int index, VertexField field, Vector3 original, Vector3 result)
                {
                    if (!VertexChange.SameValue(original, result))
                        changes.Add(new(index, field, original, result));
                }
            }

            // Compares the topology only. Undoing a native gizmo drag applies the inverse matrix, which leaves rounding
            // errors, and undoing Delete Faces or Create Static Mesh puts a clone of the geometry back.
            internal bool Matches(bool undo, Func<Rmv2MeshNode, bool> isAttached)
            {
                if (!isAttached(Mesh) || Mesh.Geometry is not { } geometry || geometry.VertexCount() != Topology.VertexCount)
                    return false;

                var indices = geometry.IndexArray.AsSpan();
                return Winding is { } winding
                    ? indices.SequenceEqual(undo ? winding.After : winding.Before)
                    : KitbashTopologySignature.Capture(geometry.VertexCount(), indices) == Topology;
            }

            /// <summary>Returns the values it replaced, for Revert.</summary>
            internal Vector3[] Write(bool undo)
            {
                var vertices = Mesh.Geometry.VertexArray;
                var replaced = new Vector3[Vertices.Length];
                for (var i = 0; i < Vertices.Length; i++)
                {
                    var change = Vertices[i];
                    ref var vertex = ref vertices[change.Index];
                    replaced[i] = change.Read(vertex);
                    change.Write(ref vertex, undo ? change.Before : change.After);
                }
                WriteWinding(undo);
                return replaced;
            }

            internal void Revert(bool undo, Vector3[] replaced)
            {
                for (var i = 0; i < Vertices.Length; i++)
                    Vertices[i].Write(ref Mesh.Geometry.VertexArray[Vertices[i].Index], replaced[i]);
                WriteWinding(!undo);
            }

            private void WriteWinding(bool undo)
            {
                if (Winding is { } winding)
                    (undo ? winding.Before : winding.After).AsSpan().CopyTo(Mesh.Geometry.IndexArray);
            }

            internal void Refresh()
            {
                if (Vertices.Length != 0)
                    Mesh.Geometry.RebuildVertexBuffer();
                if (Winding != null)
                    Mesh.Geometry.RebuildIndexBuffer();
            }

            internal void RecoverBuffers(List<Exception> errors)
            {
                var geometry = Mesh.Geometry;
                if (Vertices.Length != 0)
                {
                    try { geometry.RebuildVertexBuffer(); }
                    catch (Exception error)
                    {
                        errors.Add(error);
                        try { geometry.BuildBoundingBox(); }
                        catch (Exception boundsError) { errors.Add(boundsError); }
                    }
                }
                if (Winding != null)
                {
                    try { geometry.RebuildIndexBuffer(); }
                    catch (Exception error) { errors.Add(error); }
                }
            }
        }

        private sealed class TransformCommand(string hint, TargetChange[] targets,
            Func<Rmv2MeshNode, bool> isAttached) : IRedoableCommand
        {
            public string HintText => hint;
            public bool IsMutation => true;
            public void Execute() => Redo();
            public void Undo() => Restore(undo: true);
            public void Redo() => Restore(undo: false);

            private void Restore(bool undo)
            {
                foreach (var target in targets)
                    if (!target.Matches(undo, isAttached))
                        throw new CommandHistoryMismatchException(
                            $"'{hint}' no longer matches the mesh '{target.Mesh.Name}', so it was removed from the history.");

                var replaced = targets.Select(target => target.Write(undo)).ToArray();

                var refreshed = 0;
                try
                {
                    for (; refreshed < targets.Length; refreshed++)
                        targets[refreshed].Refresh();
                }
                catch (Exception failure)
                {
                    for (var i = 0; i < targets.Length; i++)
                        targets[i].Revert(undo, replaced[i]);

                    List<Exception> errors = [failure];
                    for (var i = 0; i <= refreshed; i++)
                        targets[i].RecoverBuffers(errors);
                    if (errors.Count > 1)
                        throw new AggregateException("Could not recover the Kitbash transform buffers.", errors);
                    throw;
                }
            }
        }
    }
}
