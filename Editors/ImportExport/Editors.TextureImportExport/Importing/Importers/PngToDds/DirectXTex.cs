using System.IO;
using DirectXTexNet;

namespace Editors.TextureImportExport.Importing.Importers.PngToDds
{
    /// <summary>DirectXTexNet's <see cref="TexHelper"/>, with its native half loaded from beside this assembly.
    /// <see cref="TexHelper.Instance"/> only looks under AppContext.BaseDirectory, the exe's folder, but this plugin's
    /// packages are in its own folder in AssetEditor's Plugins folder.</summary>
    public static class DirectXTex
    {
        const string ImplementationFile = "DirectXTexNetImpl.dll";

        public static TexHelper Helper
        {
            get
            {
                var path = ImplementationPath();
                if (path != null)
                    TexHelper.LoadInstanceFrom(path);   // does nothing once loaded
                return TexHelper.Instance;
            }
        }

        // Where the DirectXTexNet package puts it: runtimes\win-<arch>\native\, beside DirectXTexNet.dll. Null when it
        // isn't there, such as when DirectXTexNet.dll is inside a single-file exe; TexHelper.Instance then looks for
        // itself.
        static string? ImplementationPath()
        {
            var folder = Path.GetDirectoryName(typeof(TexHelper).Assembly.Location);
            if (string.IsNullOrEmpty(folder))
                return null;

            var path = Path.Combine(folder, "runtimes", Environment.Is64BitProcess ? "win-x64" : "win-x86", "native", ImplementationFile);
            return File.Exists(path) ? path : null;
        }
    }
}
