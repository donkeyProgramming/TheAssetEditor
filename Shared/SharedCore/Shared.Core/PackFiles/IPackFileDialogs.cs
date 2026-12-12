using Shared.Core.PackFiles.Models;

namespace Shared.Core.PackFiles
{
    /// <summary>The dialogs that browse the loaded packs. The ones that don't are IStandardDialogs.</summary>
    public interface IPackFileDialogs
    {
        SaveDialogResult DisplaySaveDialog(IPackFileService pfs, List<string> extensions);
        BrowseDialogResultFile DisplayBrowseDialog(List<string> extensions);

        /// <summary>Only shows files whose pack path also passes <paramref name="pathFilter"/>. The
        /// extension match alone is a substring match, so ".dat" also shows ".data" files.</summary>
        BrowseDialogResultFile DisplayBrowseDialog(List<string> extensions, Func<string, bool>? pathFilter);
        BrowseDialogResultFolder DisplayBrowseFolderDialog();
    }

    public record SaveDialogResult(bool Result, PackFile? SelectedPackFile, string? SelectedFilePath);
    public record BrowseDialogResultFile(bool Result, PackFile File);
    public record BrowseDialogResultFolder(bool Result, string Folder);
}
