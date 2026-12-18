using Moq;
using Shared.Core.Services;

namespace Shared.TestUtility
{
    public static class FileSystemTestHelper
    {
        // The real file system, but with a folder as the Recycle Bin: its items are named "0", "1" and so on
        public static Mock<IFileSystemAccess> CreateWithRecycleBin(string recycleBin)
        {
            var real = new FileSystemAccess();
            var fileSystem = new Mock<IFileSystemAccess>();
            fileSystem.Setup(x => x.FileExists(It.IsAny<string>())).Returns(real.FileExists);
            fileSystem.Setup(x => x.IsFileInUse(It.IsAny<string>())).Returns(real.IsFileInUse);
            fileSystem.Setup(x => x.FileReadAllBytes(It.IsAny<string>())).Returns(real.FileReadAllBytes);
            fileSystem.Setup(x => x.FileWriteAllBytes(It.IsAny<string>(), It.IsAny<byte[]>())).Callback(real.FileWriteAllBytes);
            fileSystem.Setup(x => x.FileMove(It.IsAny<string>(), It.IsAny<string>())).Callback(real.FileMove);
            fileSystem.Setup(x => x.FileMoveReplacing(It.IsAny<string>(), It.IsAny<string>())).Callback(real.FileMoveReplacing);
            fileSystem.Setup(x => x.DirectoryExists(It.IsAny<string>())).Returns(real.DirectoryExists);
            fileSystem.Setup(x => x.DirectoryCreateDirectory(It.IsAny<string>())).Callback(real.DirectoryCreateDirectory);
            fileSystem.Setup(x => x.DirectoryMove(It.IsAny<string>(), It.IsAny<string>())).Callback(real.DirectoryMove);
            fileSystem.Setup(x => x.DirectoryGetFiles(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<SearchOption>())).Returns(real.DirectoryGetFiles);

            var items = 0;
            fileSystem.Setup(x => x.MoveToRecycleBin(It.IsAny<string>())).Returns((string path) =>
            {
                var recycledPath = Path.Combine(recycleBin, (items++).ToString());
                Directory.Move(path, recycledPath);
                return new RecycledItem(recycledPath, path);
            });
            fileSystem.Setup(x => x.RestoreFromRecycleBin(It.IsAny<RecycledItem>())).Callback((RecycledItem item) => Directory.Move(item.Path, item.OriginalPath));
            return fileSystem;
        }
    }
}
