using System.IO;
using System.Text;
using Shared.Core.PackFiles;

namespace Editors.Shared.Core.Editors.TextEditor
{
    public class DefaultTextConverter : ITextConverter
    {
        /// <summary>The text files the Text Editor opens: it's registered for these, and its Open dialog lists them.
        /// An editor for one kind of file (.anim, .bone_inv_trans_mats) opens only that kind.</summary>
        public static IReadOnlyList<string> Extensions { get; } = [".xml", ".json", ".txt", ".csv", ".wsmodel", ".xml.material", ".anm.meta.xml", ".bmd.xml", ".bnk.xml", ".aproj", ".twui.xml"];

        public string GetText(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes, 0, bytes.Length))
            {
                using (var reader = new StreamReader(stream, Encoding.ASCII))
                    return reader.ReadToEnd();
            }
        }

        public bool ShouldShowLineNumbers() => true;
        public string GetSyntaxType() => "XML";
        public bool CanSaveOnError() => true;

        public byte[] ToBytes(string text, string fileName, IPackFileService pfs, out ITextConverter.SaveError error)
        {
            error = null;
            return Encoding.ASCII.GetBytes(text);
        }
    }
}
