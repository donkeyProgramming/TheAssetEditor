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

        static readonly Encoding s_utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        // The encoding of the file last read, which is saved the same way. Each editor has its own converter.
        Encoding _encoding = s_utf8;

        public string GetText(byte[] bytes)
        {
            try
            {
                // A byte order mark wins over UTF-8
                using var reader = new StreamReader(new MemoryStream(bytes), s_utf8);
                var text = reader.ReadToEnd();
                _encoding = reader.CurrentEncoding;
                return text;
            }
            catch (DecoderFallbackException)
            {
                // Some older encoding. Latin-1 has a character for every byte, so what isn't edited is saved as it was.
                _encoding = Encoding.Latin1;
                return _encoding.GetString(bytes);
            }
        }

        public bool ShouldShowLineNumbers() => true;
        public string GetSyntaxType() => "XML";
        public bool CanSaveOnError() => true;

        public byte[] ToBytes(string text, string fileName, IPackFileService pfs, out ITextConverter.SaveError error)
        {
            error = null;
            if (_encoding == Encoding.Latin1 && text.Any(x => x > byte.MaxValue))
                _encoding = s_utf8;
            return [.. _encoding.GetPreamble(), .. _encoding.GetBytes(text)];
        }
    }
}
