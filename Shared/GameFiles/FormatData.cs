using System.Text;

namespace Shared.GameFormats
{
    // The format data files in this assembly's Resources folder
    internal static class FormatData
    {
        /// <param name="path">Relative to Resources, with dots: "AnimationSlots.TroyAnimationSlots.txt". Case-sensitive.</param>
        public static byte[] LoadBytes(string path)
        {
            var name = "Shared.GameFormats.Resources." + path;
            using var stream = typeof(FormatData).Assembly.GetManifestResourceStream(name)
                ?? throw new InvalidOperationException($"Embedded resource '{name}' doesn't exist");
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        }

        /// <summary>The file's lines, without the empty ones</summary>
        public static string[] LoadLines(string path)
        {
            using var reader = new StreamReader(new MemoryStream(LoadBytes(path)), Encoding.UTF8);
            return reader.ReadToEnd().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
