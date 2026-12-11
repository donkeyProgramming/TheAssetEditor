using Shared.Core.Services;
using Shared.Core.Games;
using Shared.Core.PackFiles.Models;

namespace Editors.Shared.Core.ImportExport
{
    /// <summary>
    /// One choice in the Import window: a way to turn a file on disk into pack files. A plugin adds one by
    /// registering it as IImporterViewModel. <see cref="InputExtensions"/> fill the file picker's filter, and the
    /// window lists those whose <see cref="CanImportFile"/> isn't NotSupported for the picked file.
    /// </summary>
    public interface IImporterViewModel
    {
        public string DisplayName { get; }
        string OutputExtension { get; }
        string[] InputExtensions { get; }
        bool SupportsCancellation => false;

        /// <summary>
        /// Called once the input file is known, so the importer can fill in defaults from it.
        /// </summary>
        void Initialize(PackFile inputFile) { }

        /// <summary>
        /// Runs on a background thread. Progress and cancellation are optional for importers that don't support them.
        /// </summary>
        ImportResult Execute(PackFile importSource, string outputPath, IPackFileContainer packFileContainer, GameTypeEnum gameType, IProgress<TaskProgress>? progress, CancellationToken cancellationToken);

        public ImportSupportEnum CanImportFile(PackFile file);
    }
}
