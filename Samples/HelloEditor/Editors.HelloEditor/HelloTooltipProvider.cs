using System.IO;
using System.Text;
using Shared.Core.PackFiles.Models;
using Shared.Ui.BaseDialogs.PackFileTree;

namespace Editors.HelloEditor
{
    /// <summary>The pack tree's tooltip for a .hello file: its first line. Registered in HelloPlugin.ConfigureServices.
    /// The tree asks each time the mouse rests on a file, so this reads only the start of it.</summary>
    public class HelloTooltipProvider : IPackFileTooltipProvider
    {
        const int MaxLength = 200;

        public bool CanDescribe(string fullPath) => fullPath.EndsWith(".hello", StringComparison.OrdinalIgnoreCase);

        public object? GetTooltip(PackFile file, string fullPath)
        {
            var bytes = file.DataSource.PeekData(MaxLength * 4);
            using var reader = new StringReader(Encoding.UTF8.GetString(bytes));
            var firstLine = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(firstLine))
                return null;
            return firstLine.Length > MaxLength ? firstLine[..MaxLength] + "…" : firstLine;
        }
    }
}
