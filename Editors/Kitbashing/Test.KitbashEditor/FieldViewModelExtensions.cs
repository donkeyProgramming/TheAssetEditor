using Editors.KitbasherEditor.Core.SceneNodeEditor.Nodes.Mesh.Material.Sections;

namespace Test.KitbashEditor
{
    public static class FieldViewModelExtensions
    {
        /// <summary>The fields edited by a view model of type <typeparamref name="T"/> (vector, colour, texture).</summary>
        public static IEnumerable<EditorFieldViewModel> WithEditor<T>(this IEnumerable<FieldViewModel> fields)
            => fields.OfType<EditorFieldViewModel>().Where(x => x.Editor is T);

        public static IEnumerable<T> Editors<T>(this IEnumerable<FieldViewModel> fields)
            => fields.WithEditor<T>().Select(x => (T)x.Editor);
    }
}
