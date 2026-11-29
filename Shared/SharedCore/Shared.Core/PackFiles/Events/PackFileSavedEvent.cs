using Shared.Core.PackFiles.Models;

namespace Shared.Core.PackFiles.Events
{
    public record PackFileSavedEvent(PackFile File);
    public record PackFileContainerSavedEvent(IPackFileContainer Container);
    public record PackFileLookUpEvent(string FileName, IPackFileContainer? Container, bool Found);

    public abstract record PackFileContainerManipulationEvent();
    public record PackFileContainerAddedEvent(IPackFileContainer Container) : PackFileContainerManipulationEvent;
    public record PackFileContainerRemovedEvent(IPackFileContainer Container) : PackFileContainerManipulationEvent;
    public record PackFileContainerSetAsMainEditableEvent(IPackFileContainer? Container);
    public record PackFileContainerFilesUpdatedEvent(IPackFileContainer Container, List<PackFile> ChangedFiles) : PackFileContainerManipulationEvent;
    public record PackFileContainerFilesAddedEvent(IPackFileContainer Container, List<PackFile> AddedFiles) : PackFileContainerManipulationEvent;
    public record PackFileContainerFilesRemovedEvent(IPackFileContainer Container, List<PackFile> RemovedFiles) : PackFileContainerManipulationEvent;
    public record PackFileContainerFolderRemovedEvent(IPackFileContainer Container, string Folder) : PackFileContainerManipulationEvent;
    public record PackFileContainerFolderRenamedEvent(IPackFileContainer Container, string OldNodePath, string NewNodePath) : PackFileContainerManipulationEvent;

    // Another program changed these files of a folder project on disk. AE's own saves don't raise it.
    public record PackFileContainerFilesChangedOnDiskEvent(IPackFileContainer Container, List<PackFile> ChangedFiles) : PackFileContainerManipulationEvent;

    // The pack was re-read after another program saved it. UnsavedFiles are the AE edits kept on top of the new version.
    public record PackFileContainerReloadedEvent(IPackFileContainer Container, List<PackFile> UnsavedFiles) : PackFileContainerManipulationEvent;

    public class BeforePackFileContainerRemovedEvent(IPackFileContainer removed)
    {
        public IPackFileContainer Removed { get; internal set; } = removed;
        public bool AllowClose { get; set; } = true;
    }
}
