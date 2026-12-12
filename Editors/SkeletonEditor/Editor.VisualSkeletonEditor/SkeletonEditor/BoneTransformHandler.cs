using Editors.Shared.Core.Common.ReferenceModel;
using GameWorld.Core.Animation;
using Microsoft.Xna.Framework;
using Shared.Core.Misc;

namespace Editor.VisualSkeletonEditor.SkeletonEditor
{
    class BoneTransformHandler
    {
        public static void Translate(SkeletonBoneNode _selectedBone, GameSkeleton Skeleton, Vector3 translationValue, Vector3 rotation, bool ShowBonesAsWorldTransform)
        {
            if (_selectedBone == null)
                return;

            var boneIndex = _selectedBone.BoneIndex;

            var quaternionValue = MathUtil.EulerDegreesToQuaternion(rotation);

            if (ShowBonesAsWorldTransform)
            {
                var parentIndex = Skeleton.GetParentBoneIndex(boneIndex);
                if (parentIndex != -1)
                {
                    var parentTransform = Skeleton.GetWorldTransform(parentIndex);

                    var rotationWorld = MathUtil.EulerDegreesToQuaternion(rotation);
                    var translationWorld = translationValue;
                    var currentMatrixWorld = Matrix.CreateFromQuaternion(rotationWorld) * Matrix.CreateTranslation(translationWorld);

                    var localSpaceMatrix = currentMatrixWorld * Matrix.Invert(parentTransform);
                    localSpaceMatrix.Decompose(out _, out quaternionValue, out translationValue);
                }
            }

            Skeleton.Translation[boneIndex] = translationValue;
            Skeleton.Rotation[boneIndex] = quaternionValue;
            Skeleton.RebuildSkeletonMatrix();
        }

        // The 3D view draws the skeleton through the scene object's offset (a Z mirror for tech skeletons): a bone is shown
        // at its world transform times the offset. These turn a change made in the view into the bone's local transform,
        // so the bone's children move with it, as they do when its values are typed in.

        /// <summary>Where <paramref name="boneIndex"/> is drawn.</summary>
        public static Vector3 GetDisplayPosition(GameSkeleton skeleton, int boneIndex, Matrix offset) =>
            (skeleton.GetWorldTransform(boneIndex) * offset).Translation;

        /// <summary>
        /// The frame a gizmo's handles lie in, in the view: the bone's own axes, its parent's (the axes its local translation
        /// is stored in) or the skeleton's. A mirroring offset can't be shown as a rotation, so the frame is conjugated by it:
        /// the X and Y handles then lie along the drawn axes and the Z handle points the other way.
        /// </summary>
        public static Quaternion GetDisplayFrame(GameSkeleton skeleton, int boneIndex, Matrix offset, BoneGizmoFrame frame)
        {
            var frameIndex = frame switch
            {
                BoneGizmoFrame.Bone => boneIndex,
                BoneGizmoFrame.Parent => skeleton.GetParentBoneIndex(boneIndex),
                _ => -1,
            };

            var rotation = frameIndex == -1 ? Matrix.Identity : RotationOf(skeleton.GetWorldTransform(frameIndex));
            var linear = LinearPart(offset);
            var displayFrame = Matrix.Invert(linear) * rotation * linear;
            var q = Quaternion.CreateFromRotationMatrix(displayFrame);
            q.Normalize();
            return q;
        }

        /// <summary>Moves the bone by <paramref name="displayDelta"/> as the view shows it.</summary>
        public static void MoveInDisplaySpace(GameSkeleton skeleton, int boneIndex, Matrix offset, Vector3 displayDelta)
        {
            var worldDelta = Vector3.TransformNormal(displayDelta, Matrix.Invert(LinearPart(offset)));
            var parentIndex = skeleton.GetParentBoneIndex(boneIndex);
            var localDelta = parentIndex == -1 ? worldDelta : Vector3.TransformNormal(worldDelta, Matrix.Invert(skeleton.GetWorldTransform(parentIndex)));

            skeleton.Translation[boneIndex] += localDelta;
            skeleton.RebuildSkeletonMatrix();
        }

        /// <summary>Turns the bone about its own position by <paramref name="displayDelta"/>, a rotation as the view shows it.</summary>
        public static void TurnInDisplaySpace(GameSkeleton skeleton, int boneIndex, Matrix offset, Matrix displayDelta)
        {
            // Shown as world * offset, so turning what is shown by R turns the world rotation by offset * R * offset^-1
            var linear = LinearPart(offset);
            var worldDelta = linear * RotationOf(displayDelta) * Matrix.Invert(linear);

            // world rotation = local * parent, so local' = local * parent * delta * parent^-1
            var parentIndex = skeleton.GetParentBoneIndex(boneIndex);
            var parentRotation = parentIndex == -1 ? Matrix.Identity : RotationOf(skeleton.GetWorldTransform(parentIndex));
            var local = Matrix.CreateFromQuaternion(skeleton.Rotation[boneIndex]);
            var newLocal = local * parentRotation * worldDelta * Matrix.Invert(parentRotation);

            var q = Quaternion.CreateFromRotationMatrix(newLocal);
            q.Normalize();
            skeleton.Rotation[boneIndex] = q;
            skeleton.RebuildSkeletonMatrix();
        }

        static Matrix RotationOf(Matrix m)
        {
            m.Decompose(out _, out var rotation, out _);
            return Matrix.CreateFromQuaternion(rotation);
        }

        static Matrix LinearPart(Matrix m)
        {
            m.Translation = Vector3.Zero;
            return m;
        }

        public static void Scale(SkeletonBoneNode _selectedBone, GameSkeleton Skeleton, float boneScale)
        {
            if (_selectedBone == null)
                return;

            var boneIndex = _selectedBone.BoneIndex;
            Skeleton.Scale[boneIndex] = boneScale;
            Skeleton.RebuildSkeletonMatrix();
        }
    }
}
