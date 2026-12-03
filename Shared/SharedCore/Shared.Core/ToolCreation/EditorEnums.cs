namespace Shared.Core.ToolCreation
{
    /// <summary>The old editor identities. Each value converts to the <see cref="EditorId"/> of the same name, so
    /// branches that still pass one compile.</summary>
    [Obsolete("Use the EditorId fields on the editor's plugin class, such as KitbasherPlugin.KitbashEditor. EditorEnums will be removed after one release.")]
    public enum EditorEnums
    {
        AnimationBatchExporter_Editor,
        Meta_Editor,
        XML_Editor,
        XML_CampaginBin_Edtior,
        XML_VariantMesh_Editor,
        XML_InvBoneEditor,
        XML_Anim_Editor,
        Kitbash_Editor,
        MountTool_Editor,
        VisualSkeletonEditor,
        SuperView_Editor,
        AnimationRetarget_Editor,
        Texture_Editor,
        AnimationKeyFrame_Editor,
        AnimationPack_Editor,
        AudioExplorer_Editor,
        Audio_Editor,
        Twui_Editor,
        BMD_Editor,
        Csc_Editor,
        Vfx_Editor,
        MusicDat_Editor,
        MusicProject_Editor,
        None,
    }
}
