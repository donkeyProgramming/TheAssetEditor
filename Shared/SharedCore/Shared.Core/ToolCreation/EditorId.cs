namespace Shared.Core.ToolCreation
{
    /// <summary>Which editor: the id an editor registers under, and what opening one asks for. Each plugin exposes
    /// its editors' ids as static fields. Built-in editors use their old <see cref="EditorEnums"/> names, so the
    /// MenuBar.Tools.&lt;id&gt; language keys didn't change.</summary>
    public readonly record struct EditorId
    {
        public EditorId(string value)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            Value = value;
        }

        public string Value { get; }

        public override string ToString() => Value ?? string.Empty;

        // Lets branches that still pass EditorEnums compile, with a warning. The pragma is for the parameter type,
        // which the compiler reports even though the operator is obsolete itself.
#pragma warning disable CS0618
        [Obsolete("Use the EditorId fields on the editor's plugin class, such as KitbasherPlugin.KitbashEditor. EditorEnums will be removed after one release.")]
        public static implicit operator EditorId(EditorEnums editor) => new(editor.ToString());
#pragma warning restore CS0618
    }
}
