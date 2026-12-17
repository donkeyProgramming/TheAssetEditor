using System.Xml.Serialization;
using Shared.Core.PackFiles;

namespace Editors.Shared.Core.Editors.TextEditor
{
    /// <summary>For files that are shown as text but can't be written from it.</summary>
    public interface IReadOnlyTextConverter
    {
        /// <summary>The file as text. Throws if it can't be read; the editor tells the user.</summary>
        string GetText(byte[] bytes);
        bool ShouldShowLineNumbers();
        string GetSyntaxType();
    }

    public interface ITextConverter : IReadOnlyTextConverter
    {
        public class SaveError
        {
            public string Text { get; set; }
            public int ErrorLineNumber { get; set; } = 1;
            public int ErrorPosition { get; set; } = 0;
            public int ErrorLength { get; set; } = 0;
        }

        bool CanSaveOnError();
        byte[] ToBytes(string text, string filePath, IPackFileService pfs, out SaveError error);


        public static ITextConverter.SaveError GenerateError(string wholeText, int lastIndex, string errorMessage)
        {
            var array = wholeText.ToCharArray();
            var lineNumber = 1;
            for (var strIndex = 0; strIndex < lastIndex; strIndex++)
            {
                if (array[strIndex] == '\n')
                    lineNumber++;
            }

            return new ITextConverter.SaveError() { ErrorLength = 40, ErrorPosition = 0, ErrorLineNumber = lineNumber, Text = errorMessage };
        }
    }


    public class XmlSerializationErrorHandler
    {
        public ITextConverter.SaveError Error { get; set; } = null;

        public XmlDeserializationEvents EventHandler { get; set; } = new XmlDeserializationEvents();

        public XmlSerializationErrorHandler()
        {
            var item = new XmlDeserializationEvents();
            item.OnUnknownElement = (x, e) => Error = new ITextConverter.SaveError()
            {
                Text = "Unsuported xml element : " + e.Element.LocalName + $" at line {e.LineNumber} and position {e.LinePosition}",
                ErrorLineNumber = e.LineNumber,
                ErrorPosition = e.LinePosition - e.Element.LocalName.Length,
                ErrorLength = e.Element.LocalName.Length
            };

            item.OnUnknownAttribute = (x, e) => Error = new ITextConverter.SaveError()
            {
                Text = "Unsuported xml attribute : " + e.Attr.LocalName + $" at line {e.LineNumber} and position {e.LinePosition}",
                ErrorLineNumber = e.LineNumber,
                ErrorPosition = e.LinePosition - e.Attr.LocalName.Length,
                ErrorLength = e.Attr.LocalName.Length
            };

            item.OnUnknownNode = (x, e) => Error = new ITextConverter.SaveError()
            {
                Text = "Unsuported xml node : " + e.LocalName + $" at line {e.LineNumber} and position {e.LinePosition}",
                ErrorLineNumber = e.LineNumber,
                ErrorPosition = e.LinePosition - e.LocalName.Length,
                ErrorLength = e.LocalName.Length
            };

            EventHandler = item;
        }
    }
}
