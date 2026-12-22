using Shared.Core.Events;
using Shared.Core.PackFiles.Models;

namespace Shared.Core.PackFiles.Events
{
    // All but the ones marked "before" are raised after the change.

    // AE saved one file. A FilesUpdated event for it comes first.
    public record PackFileSavedEvent(PackFile File);
    public record PackFileContainerSavedEvent(IPackFileContainer Container);
    public record PackFileLookUpEvent(string FileName, IPackFileContainer? Container, bool Found);

    public abstract record PackFileContainerManipulationEvent();
    public record PackFileContainerAddedEvent(IPackFileContainer Container) : PackFileContainerManipulationEvent;
    public record PackFileContainerRemovedEvent(IPackFileContainer Container) : PackFileContainerManipulationEvent;
    public record PackFileContainerSetAsMainEditableEvent(IPackFileContainer? Container);
    public record PackFileContainerFilesUpdatedEvent(IPackFileContainer Container, List<PackFile> ChangedFiles) : PackFileContainerManipulationEvent;
    public record PackFileContainerFilesAddedEvent(IPackFileContainer Container, List<PackFile> AddedFiles) : PackFileContainerManipulationEvent
    {
        /// <summary>The files that were at the path of an added one, and are no longer in the pack, with the one that
        /// took their place.</summary>
        public IReadOnlyDictionary<PackFile, PackFile> ReplacedFiles { get; init; } = new Dictionary<PackFile, PackFile>();
    }
    // The files are gone, so RemovedPaths has the path each one had, in the same order
    public record PackFileContainerFilesRemovedEvent(IPackFileContainer Container, List<PackFile> RemovedFiles, List<string> RemovedPaths, FileRemovalReason Reason = FileRemovalReason.Deleted) : PackFileContainerManipulationEvent;
    // Moved: the same PackFile comes back in a FilesAdded event. RemovedOnDisk: by another program, in a folder project.
    public enum FileRemovalReason { Deleted, Moved, RemovedOnDisk }
    // One file got a new name in the same folder. A FilesUpdated event for the file follows it.
    public record PackFileContainerFileRenamedEvent(IPackFileContainer Container, PackFile File, string OldPath, string NewPath) : PackFileContainerManipulationEvent;
    // Only the file trees have an empty folder, so the container hasn't changed
    public record PackFileContainerFolderAddedEvent(IPackFileContainer Container, string Folder);
    // RemovedFiles are the files that were in it
    public record PackFileContainerFolderRemovedEvent(IPackFileContainer Container, string Folder, List<PackFile> RemovedFiles) : PackFileContainerManipulationEvent;
    public record PackFileContainerFolderRenamedEvent(IPackFileContainer Container, string OldNodePath, string NewNodePath) : PackFileContainerManipulationEvent;

    // Another program changed these files of a folder project on disk. AE's own saves don't raise it.
    public record PackFileContainerFilesChangedOnDiskEvent(IPackFileContainer Container, List<PackFile> ChangedFiles) : PackFileContainerManipulationEvent;

    // The container has a new name, given by its file on disk
    public record PackFileContainerRenamedEvent(IPackFileContainer Container);

    // The pack was re-read after another program saved it. UnsavedFiles are the AE edits kept on top of the new version.
    public record PackFileContainerReloadedEvent(IPackFileContainer Container, List<PackFile> UnsavedFiles) : PackFileContainerManipulationEvent;

    // Asks whether a pack may be closed; set AllowClose to false to keep it open. Only a question: something else may
    // still refuse, so do nothing about the pack until PackFileContainerRemovingEvent. A subscriber that throws keeps it
    // open, and the exception reaches whoever asked to close it.
    public class BeforePackFileContainerRemovedEvent(IPackFileContainer container) : IQuestionEvent
    {
        public IPackFileContainer Container { get; } = container;
        public bool AllowClose { get; set; } = true;
    }

    // Before: nothing refused and the pack closes next, but its files still resolve. PackFileContainerRemovedEvent
    // follows once it is gone.
    public record PackFileContainerRemovingEvent(IPackFileContainer Container);
}
