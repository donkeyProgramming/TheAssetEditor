using System.Text;
using Editors.Shared.Core.Editors.TextEditor;
using Shared.ByteParsing;
using Shared.GameFormats.Animation;

namespace Editors.AnimationFragmentEditor.AnimationFilePreviewEditor
{
    public class InvMatrixToTextConverter : IReadOnlyTextConverter
    {
        public string GetText(byte[] bytes)
        {
            var animFile = AnimInvMatrixFile.Create(new ByteChunk(bytes));

            var output = new StringBuilder();

            output.AppendLine($"Version:{animFile.Version}");
            output.AppendLine($"NumBones:{animFile.MatrixList.Length}");

            for (int i = 0; i < animFile.MatrixList.Length; i++)
            {
                output.AppendLine($"\t {i}");

                var m = animFile.MatrixList[i];
                output.AppendLine($"\t\t [{FloatToString(m.M11)}], [{FloatToString(m.M12)}], [{FloatToString(m.M13)}], [{FloatToString(m.M14)}]");
                output.AppendLine($"\t\t [{FloatToString(m.M21)}], [{FloatToString(m.M22)}], [{FloatToString(m.M23)}], [{FloatToString(m.M24)}]");
                output.AppendLine($"\t\t [{FloatToString(m.M31)}], [{FloatToString(m.M32)}], [{FloatToString(m.M33)}], [{FloatToString(m.M34)}]");
                output.AppendLine($"\t\t [{FloatToString(m.M41)}], [{FloatToString(m.M42)}], [{FloatToString(m.M43)}], [{FloatToString(m.M44)}]");
            }

            return output.ToString();
        }

        string FloatToString(float value)
        {
            return string.Format("{0,12:0.00000000}", value);
        }

        public bool ShouldShowLineNumbers() => true;
        public string GetSyntaxType() => "JSON";
    }
}
