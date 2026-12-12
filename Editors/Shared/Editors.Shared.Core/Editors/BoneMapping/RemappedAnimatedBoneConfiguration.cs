using System;
using System.Collections.ObjectModel;

namespace Editors.Shared.Core.Editors.BoneMapping
{
    [Serializable]
    public class RemappedAnimatedBoneConfiguration
    {
        public ObservableCollection<AnimatedBone> MeshBones { get; set; }
        public string MeshSkeletonName { get; set; }

        public ObservableCollection<AnimatedBone> ParentModelBones { get; set; }

        public string ParnetModelSkeletonName { get; set; }

        [System.Xml.Serialization.XmlIgnore]
        public ISkeletonBoneHighlighter SkeletonBoneHighlighter { get; set; }
    }

    /// <summary>Highlights bones in the 3D view while bones are picked in the mapping window.</summary>
    public interface ISkeletonBoneHighlighter
    {
        /// <summary>A bone of the skeleton being mapped (<see cref="RemappedAnimatedBoneConfiguration.MeshBones"/>).</summary>
        public void SelectMeshSkeletonBone(int index);

        /// <summary>A bone of the skeleton it is mapped onto (<see cref="RemappedAnimatedBoneConfiguration.ParentModelBones"/>).</summary>
        public void SelectParentSkeletonBone(int index);
    }
}
