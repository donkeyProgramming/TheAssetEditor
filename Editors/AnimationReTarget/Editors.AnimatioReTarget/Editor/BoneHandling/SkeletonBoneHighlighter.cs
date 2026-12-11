using Editors.Shared.Core.Common;
using Editors.Shared.Core.Editors.BoneMapping;

namespace Editors.AnimatioReTarget.Editor.BoneHandling
{
    class SkeletonBoneHighlighter : ISkeletonBoneHighlighter
    {
        private readonly SceneObject _mesh;
        private readonly SceneObject _parent;
        public SkeletonBoneHighlighter(SceneObject mesh, SceneObject parent)
        {
            _mesh = mesh;
            _parent = parent;
        }

        public void SelectMeshSkeletonBone(int index) => _mesh.SelectedBoneIndex(index);
        public void SelectParentSkeletonBone(int index) => _parent.SelectedBoneIndex(index);
    }
}

