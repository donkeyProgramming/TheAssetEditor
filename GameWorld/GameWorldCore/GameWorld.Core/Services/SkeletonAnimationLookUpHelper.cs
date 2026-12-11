using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using Serilog;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Events;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.GameFormats.Animation;

namespace GameWorld.Core.Services
{
    public interface ISkeletonAnimationLookUpHelper
    {
        void Dispose();
        AnimationReference? FindAnimationRefFromPackFile(PackFile animation);
        ObservableCollection<string> GetAllSkeletonFileNames();
        ObservableCollection<AnimationReference> GetAnimationsForSkeleton(string skeletonName);
        AnimationFile? GetSkeletonFileFromName(string skeletonName);
    }

    // The index is kept in plain collections guarded by _threadLock and changed only by the initial load and by one
    // serial queue of updates, so a Removed and an Added event (MoveFile) can't overtake each other.
    // An update applies only the differences, so the AnimationReferences of unchanged files, and any selection made
    // from them, survive a save.
    // The ObservableCollections handed out are views of that index. They are created on request and only changed on
    // the UI thread, because WPF controls bind to them.
    public class SkeletonAnimationLookUpHelper : IDisposable, ISkeletonAnimationLookUpHelper
    {
        private readonly ILogger _logger = Logging.Create<SkeletonAnimationLookUpHelper>();
        private readonly object _threadLock = new object();

        private readonly IPackFileService _packFileService;
        private readonly IGlobalEventHub _globalEventHub;
        private readonly System.Windows.Threading.Dispatcher? _uiDispatcher;
        private readonly Task _initialIndexTask;
        private Task _pendingUpdates;
        private volatile bool _isDisposed;

        private readonly Dictionary<string, List<AnimationReference>> _skeletonNameToAnimations = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<string>> _skeletonNameToSkeletonPaths = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<IPackFileContainer, ContainerIndex> _containers = [];
        private readonly List<string> _skeletonFileNames = [];

        class ContainerIndex
        {
            public Dictionary<string, (string SkeletonName, AnimationReference Reference)> Animations { get; } = new(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> SkeletonPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
        }

        // Views handed out to callers, see the class comment
        private readonly Dictionary<string, ObservableCollection<AnimationReference>> _animationViews = new(StringComparer.OrdinalIgnoreCase);
        private ObservableCollection<string>? _skeletonFileNamesView;

        // Empty .anim files are skipped separately, see FileDiscovered
        private static readonly HashSet<string> BrokenFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "rigidmodels\\buildings\\roman_aqueduct_straight\\roman_aqueduct_straight_piece01_destruct01_anim.anim",
        };

        public SkeletonAnimationLookUpHelper(IPackFileService packFileService, IGlobalEventHub globalEventHub)
        {
            _packFileService = packFileService;
            _globalEventHub = globalEventHub;
            _uiDispatcher = System.Windows.Application.Current?.Dispatcher;

            // Initialize in background so startup is not blocked. Queued updates run after it.
            _initialIndexTask = Task.Run(LoadAllContainersInBackground);
            _pendingUpdates = _initialIndexTask;

            // Anything that can add, rename or replace animations re-indexes the container. Renames and saves raise FilesUpdated.
            // Renamed covers a file that is no longer an .anim, which FilesUpdated can't tell.
            _globalEventHub.Register<PackFileContainerAddedEvent>(this, x => QueueContainerRefresh(x.Container));
            _globalEventHub.Register<PackFileContainerFilesAddedEvent>(this, x => QueueContainerRefresh(x.Container));
            _globalEventHub.Register<PackFileContainerFilesUpdatedEvent>(this, OnFilesUpdated);
            _globalEventHub.Register<PackFileContainerFileRenamedEvent>(this, OnFileRenamed);
            _globalEventHub.Register<PackFileContainerFolderRenamedEvent>(this, x => QueueContainerRefresh(x.Container));
            _globalEventHub.Register<PackFileContainerReloadedEvent>(this, x => QueueContainerRefresh(x.Container));

            // Removals drop only what was removed; the rest of the container stays indexed
            _globalEventHub.Register<PackFileContainerRemovedEvent>(this, x => QueueRemove(x.Container, _ => true));
            _globalEventHub.Register<PackFileContainerFilesRemovedEvent>(this, OnFilesRemoved);
            _globalEventHub.Register<PackFileContainerFolderRemovedEvent>(this, OnFolderRemoved);
        }

        public void Dispose()
        {
            _isDisposed = true;
            _globalEventHub.UnRegister(this);
        }

        // Takes the container's file list now, on the publishing thread, which is the thread that changes it.
        // Only reading and parsing the files happens in the background.
        void QueueContainerRefresh(IPackFileContainer packFileContainer)
        {
            var animationFiles = FindAnimationFiles(packFileContainer);
            Enqueue(() =>
            {
                var discovered = DiscoverFromPackFileContainer(packFileContainer, animationFiles);
                ReplaceContainerInIndex(packFileContainer, discovered);
            });
        }

        void OnFilesUpdated(PackFileContainerFilesUpdatedEvent e)
        {
            if (e.ChangedFiles.Any(x => IsAnimation(x.Name)))
                QueueContainerRefresh(e.Container);
        }

        void OnFileRenamed(PackFileContainerFileRenamedEvent e)
        {
            if (IsAnimation(e.OldPath) && IsAnimation(e.NewPath) == false)
                QueueContainerRefresh(e.Container);
        }

        static bool IsAnimation(string path) => path.EndsWith(".anim", StringComparison.OrdinalIgnoreCase);

        // Published before the files are removed, so their paths still resolve
        void OnFilesRemoved(PackFileContainerFilesRemovedEvent e)
        {
            var removedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var allResolved = true;
            foreach (var file in e.RemovedFiles)
            {
                var path = e.Container.GetFullPath(file);
                if (path == null)
                    allResolved = false;
                else
                    removedPaths.Add(path);
            }

            QueueRemove(e.Container, removedPaths.Contains);
            if (allResolved == false)
                QueueContainerRefresh(e.Container);
        }

        void OnFolderRemoved(PackFileContainerFolderRemovedEvent e)
        {
            if (string.IsNullOrEmpty(e.Folder))
            {
                QueueRemove(e.Container, _ => true);
                return;
            }

            var prefix = e.Folder.TrimEnd('\\', '/') + "\\";
            QueueRemove(e.Container, path => path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }

        void QueueRemove(IPackFileContainer packFileContainer, Func<string, bool> isRemoved)
        {
            Enqueue(() =>
            {
                var viewChanges = new List<Action>();
                lock (_threadLock)
                    RemoveFromIndex(packFileContainer, (path, _) => isRemoved(path), isRemoved, viewChanges);
                ApplyToViews(viewChanges);
            });
        }

        void LoadAllContainersInBackground()
        {
            var stopwatch = Stopwatch.StartNew();
            var containers = _packFileService.GetAllPackfileContainers();
            foreach (var container in containers)
            {
                if (_isDisposed)
                    return;

                // One pack that can't be read mustn't stop the rest being indexed, or every lookup that waits for
                // this load from rethrowing its error
                try
                {
                    var discovered = DiscoverFromPackFileContainer(container, FindAnimationFiles(container));
                    ReplaceContainerInIndex(container, discovered);
                }
                catch (Exception e)
                {
                    _logger.Here().Error($"Skeleton animation lookup skipped [{container.Name}]: indexing it failed\n{e}");
                }
            }

            stopwatch.Stop();
            _logger.Here().Information(
                "Skeleton animation initial load completed in {ElapsedMs}ms for {ContainerCount} containers",
                stopwatch.ElapsedMilliseconds,
                containers.Count);
        }

        // Done once the initial load and every container update queued so far have finished
        internal Task WhenUpdatesDone()
        {
            lock (_threadLock)
                return Task.WhenAll(_initialIndexTask, _pendingUpdates);
        }

        void Enqueue(Action update)
        {
            lock (_threadLock)
            {
                _pendingUpdates = _pendingUpdates.ContinueWith(_ =>
                {
                    try
                    {
                        if (_isDisposed)
                            return;
                        update();
                    }
                    catch (Exception e)
                    {
                        _logger.Here().Error("Skeleton animation lookup update failed\n" + e);
                    }
                }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            }
        }

        // Runs view changes on the UI thread, in order. Posted, not waited for: the UI thread may itself be waiting
        // for the initial load. Without a UI thread (tests, tools) they run here.
        void ApplyToViews(List<Action> viewChanges)
        {
            if (viewChanges.Count == 0)
                return;

            void Apply()
            {
                foreach (var change in viewChanges)
                    change();
            }

            if (_uiDispatcher == null || _uiDispatcher.CheckAccess())
                Apply();
            else if (_uiDispatcher.HasShutdownStarted == false)
                _uiDispatcher.BeginInvoke(Apply);
        }

        void WaitForInitialLoad(string callerName = "Unknown")
        {
            if (_initialIndexTask.IsCompleted)
                return;

            var stopwatch = Stopwatch.StartNew();
            _initialIndexTask.GetAwaiter().GetResult();
            stopwatch.Stop();

            _logger.Here().Information(
                "Skeleton animation lookup waited {ElapsedMs}ms in {CallerName}",
                stopwatch.ElapsedMilliseconds,
                callerName);
        }

        List<(string FileName, PackFile Pack)> FindAnimationFiles(IPackFileContainer packFileContainer)
        {
            return PackFileServiceUtility.FindAllWithExtentionIncludePaths(_packFileService, ".anim", packFileContainer);
        }

        void ReplaceContainerInIndex(IPackFileContainer packFileContainer, (List<string> SkeletonFileNames, Dictionary<string, List<AnimationReference>> AnimationsBySkeletonName) discovered)
        {
            var animationSkeletonNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (skeletonName, references) in discovered.AnimationsBySkeletonName)
            {
                foreach (var reference in references)
                    animationSkeletonNames[reference.AnimationFile] = skeletonName;
            }
            var discoveredSkeletonPaths = new HashSet<string>(discovered.SkeletonFileNames, StringComparer.OrdinalIgnoreCase);

            var viewChanges = new List<Action>();
            lock (_threadLock)
            {
                RemoveFromIndex(
                    packFileContainer,
                    (path, skeletonName) => animationSkeletonNames.TryGetValue(path, out var newName) == false
                        || string.Equals(newName, skeletonName, StringComparison.OrdinalIgnoreCase) == false,
                    path => discoveredSkeletonPaths.Contains(path) == false,
                    viewChanges);

                if (_containers.TryGetValue(packFileContainer, out var container) == false)
                    _containers[packFileContainer] = container = new ContainerIndex();

                var skeletonView = _skeletonFileNamesView;
                foreach (var skeletonPath in discovered.SkeletonFileNames)
                {
                    if (container.SkeletonPaths.Add(skeletonPath) == false)
                        continue;

                    _skeletonFileNames.Add(skeletonPath);
                    if (skeletonView != null)
                        viewChanges.Add(() => skeletonView.Add(skeletonPath));

                    var skeletonLookupName = Path.GetFileNameWithoutExtension(skeletonPath);
                    if (_skeletonNameToSkeletonPaths.ContainsKey(skeletonLookupName) == false)
                        _skeletonNameToSkeletonPaths[skeletonLookupName] = [];
                    _skeletonNameToSkeletonPaths[skeletonLookupName].Add(skeletonPath);
                }

                foreach (var (skeletonName, references) in discovered.AnimationsBySkeletonName)
                {
                    if (_skeletonNameToAnimations.ContainsKey(skeletonName) == false)
                        _skeletonNameToAnimations[skeletonName] = [];
                    _animationViews.TryGetValue(skeletonName, out var animationView);

                    foreach (var reference in references)
                    {
                        if (container.Animations.TryAdd(reference.AnimationFile, (skeletonName, reference)) == false)
                            continue;

                        _skeletonNameToAnimations[skeletonName].Add(reference);
                        if (animationView != null)
                            viewChanges.Add(() => animationView.Add(reference));
                    }
                }
            }

            ApplyToViews(viewChanges);
        }

        (List<string> SkeletonFileNames, Dictionary<string, List<AnimationReference>> AnimationsBySkeletonName) DiscoverFromPackFileContainer(IPackFileContainer packFileContainer, List<(string FileName, PackFile Pack)> allAnimations)
        {
            var stopwatch = Stopwatch.StartNew();
            var skeletonFileNameList = new ConcurrentBag<string>();
            var animationList = new ConcurrentDictionary<string, ConcurrentBag<AnimationReference>>(StringComparer.OrdinalIgnoreCase);
            var emptyFiles = new ConcurrentBag<string>();


            // Split animations in to two categories.
            // One for packfiles which are saved to disk, and one for in memory. 
            // Disk is the slow version, so we handle them specially 
            var allAnimsInSavedPackedFiles = new List<(string FullPath, PackedFileSource DataSource)>();
            var allAnimsOtherFiles = new List<(string FullPath, IDataSource DataSource)>();
            for (var i = 0; i < allAnimations.Count; i++)
            {
                var currentAnimFile = allAnimations[i].Pack.DataSource as PackedFileSource;
                if (currentAnimFile != null)
                    allAnimsInSavedPackedFiles.Add((allAnimations[i].FileName, currentAnimFile));
                else
                    allAnimsOtherFiles.Add((allAnimations[i].FileName, allAnimations[i].Pack.DataSource));
            }

            // Handle packfile which are stored in a saved file.
            // This is done for performance reasons. Opening all the animations files from disk is very slow
            // creating stream which is reused goes a lot faster!
            // https://www.jacksondunstan.com/articles/3568
            var groupedAnims = allAnimsInSavedPackedFiles
                .GroupBy(x => x.DataSource.Parent.FilePath)
                .ToList();

            Parallel.ForEach(groupedAnims, group =>
            {
                using var stream = new FileStream(group.Key, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                
                foreach (var file in group)
                {
                    var bytes = file.DataSource.ReadData(stream);
                    if (bytes.Length > 100)
                        Array.Resize(ref bytes, 100);

                    FileDiscovered(bytes, packFileContainer, file.FullPath, skeletonFileNameList, animationList, emptyFiles);
                }
            });

            // Handle all in memory files 
            Parallel.ForEach(allAnimsOtherFiles, animation =>
            {
                FileDiscovered(animation.DataSource.PeekData(100), packFileContainer, animation.FullPath, skeletonFileNameList, animationList, emptyFiles);
            });

            var resultAnimations = animationList.ToDictionary(
                x => x.Key,
                x => x.Value.ToList(),
                StringComparer.OrdinalIgnoreCase);

            if (!emptyFiles.IsEmpty)
                _logger.Here().Information("Skipped {EmptyFileCount} empty animation files in [{ContainerName}]: {EmptyFiles}", emptyFiles.Count, packFileContainer.Name, string.Join(", ", emptyFiles.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)));

            stopwatch.Stop();
            _logger.Here().Information(
                "Skeleton animation container discovery completed in {ElapsedMs}ms for [{ContainerName}] with {AnimationCount} animation refs and {SkeletonCount} skeleton files",
                stopwatch.ElapsedMilliseconds,
                packFileContainer.Name,
                resultAnimations.Values.Sum(x => x.Count),
                skeletonFileNameList.Count);

            return (skeletonFileNameList.ToList(), resultAnimations);
        }

        void FileDiscovered(
            byte[] byteChunk,
            IPackFileContainer container,
            string fullPath,
            ConcurrentBag<string> skeletonFileNameList,
            ConcurrentDictionary<string, ConcurrentBag<AnimationReference>> animationList,
            ConcurrentBag<string> emptyFiles)
        {
            if (byteChunk.Length == 0)
            {
                emptyFiles.Add(fullPath);
                return;
            }

            if (BrokenFiles.Contains(fullPath))
            {
                _logger.Here().Warning("Skipping loading of known broken file - " + fullPath);
                return;
            }

            try
            {
                var animationSkeletonName = AnimationFile.GetAnimationName(byteChunk);
                var animationReference = new AnimationReference(fullPath, container);
                animationList.GetOrAdd(animationSkeletonName, _ => []).Add(animationReference);

                if (fullPath.Contains("animations\\skeletons", StringComparison.OrdinalIgnoreCase)
                    || fullPath.Contains("tech", StringComparison.OrdinalIgnoreCase))
                    skeletonFileNameList.Add(fullPath);
            }
            catch (Exception e)
            {
                _logger.Here().Error("Parsing failed for " + fullPath + "\n" + e.ToString());
            }
        }

        // Call with _threadLock held. isAnimationRemoved gets the animation's path and skeleton name.
        void RemoveFromIndex(IPackFileContainer packFileContainer, Func<string, string, bool> isAnimationRemoved, Func<string, bool> isSkeletonRemoved, List<Action> viewChanges)
        {
            if (_containers.TryGetValue(packFileContainer, out var container) == false)
                return;

            var removedAnimations = container.Animations.Where(x => isAnimationRemoved(x.Key, x.Value.SkeletonName)).ToList();
            foreach (var skeletonGroup in removedAnimations.GroupBy(x => x.Value.SkeletonName, x => x.Value.Reference, StringComparer.OrdinalIgnoreCase))
            {
                // All of a skeleton's references at once: unloading the game packs removes tens of thousands
                var references = skeletonGroup.ToHashSet();
                if (_skeletonNameToAnimations.TryGetValue(skeletonGroup.Key, out var entries))
                    entries.RemoveAll(references.Contains);
                if (_animationViews.TryGetValue(skeletonGroup.Key, out var animationView))
                {
                    foreach (var reference in references)
                        viewChanges.Add(() => animationView.Remove(reference));
                }
            }
            foreach (var animation in removedAnimations)
                container.Animations.Remove(animation.Key);

            var skeletonView = _skeletonFileNamesView;
            foreach (var skeletonPath in container.SkeletonPaths.Where(isSkeletonRemoved).ToList())
            {
                // Once, not all: another pack can have the same path
                _skeletonFileNames.Remove(skeletonPath);
                if (skeletonView != null)
                    viewChanges.Add(() => skeletonView.Remove(skeletonPath));

                var skeletonLookupName = Path.GetFileNameWithoutExtension(skeletonPath);
                if (_skeletonNameToSkeletonPaths.TryGetValue(skeletonLookupName, out var mappedPaths))
                {
                    mappedPaths.Remove(skeletonPath);
                    if (mappedPaths.Count == 0)
                        _skeletonNameToSkeletonPaths.Remove(skeletonLookupName);
                }

                container.SkeletonPaths.Remove(skeletonPath);
            }

            if (container.Animations.Count == 0 && container.SkeletonPaths.Count == 0)
                _containers.Remove(packFileContainer);
        }

        public ObservableCollection<AnimationReference> GetAnimationsForSkeleton(string skeletonName)
        {
            lock (_threadLock)
            {
                if (_skeletonNameToAnimations.ContainsKey(skeletonName))
                    return GetOrCreateAnimationView(skeletonName);
            }

            WaitForInitialLoad(nameof(GetAnimationsForSkeleton));

            lock (_threadLock)
                return GetOrCreateAnimationView(skeletonName);
        }

        // Call with _threadLock held. A view made now already holds every change made to the index so far; later
        // changes reach it through ApplyToViews.
        ObservableCollection<AnimationReference> GetOrCreateAnimationView(string skeletonName)
        {
            if (_animationViews.TryGetValue(skeletonName, out var view))
                return view;

            view = _skeletonNameToAnimations.TryGetValue(skeletonName, out var animations) ? new(animations) : [];
            _animationViews[skeletonName] = view;
            return view;
        }

        public ObservableCollection<string> GetAllSkeletonFileNames()
        {
            WaitForInitialLoad(nameof(GetAllSkeletonFileNames));
            lock (_threadLock)
                return _skeletonFileNamesView ??= new ObservableCollection<string>(_skeletonFileNames);
        }

        public AnimationFile? GetSkeletonFileFromName(string skeletonName)
        {
            WaitForInitialLoad(nameof(GetSkeletonFileFromName));

            lock (_threadLock)
            {
                var lookUpFullName = Path.GetFileNameWithoutExtension(skeletonName);
                if (_skeletonNameToSkeletonPaths.TryGetValue(lookUpFullName, out var skeletonPaths))
                {
                    foreach (var name in skeletonPaths)
                    {
                        var fullName = Path.GetFileNameWithoutExtension(name);
                        var file = _packFileService.FindFile(name);
                        if (file != null && fullName == lookUpFullName)
                        {
                            // Make sure its not a tech skeleton
                            if (_packFileService.GetFullPath(file).Contains("tech", StringComparison.OrdinalIgnoreCase) == false && 
                                _packFileService.GetFullPath(file).Contains("reference_poses", StringComparison.OrdinalIgnoreCase ) == false)
                                return AnimationFile.Create(file);
                        }
                    }
                }

                // Try loading from path as a backup in case loading failed. Looking at you wh3...
                var path = $"animations\\skeletons\\{skeletonName}.anim";
                var animationFile = _packFileService.FindFile(path);
                if (animationFile != null)
                    return AnimationFile.Create(animationFile);
                return null;
            }
        }

        public AnimationReference? FindAnimationRefFromPackFile(PackFile animation)
        {
            WaitForInitialLoad(nameof(FindAnimationRefFromPackFile));

            lock (_threadLock)
            {
                var fullPath = _packFileService.GetFullPath(animation);
                var container = _packFileService.GetPackFileContainer(animation);
                if (container != null)
                {
                    if (_containers.TryGetValue(container, out var containerIndex) && containerIndex.Animations.TryGetValue(fullPath, out var indexed))
                        return indexed.Reference;
                    return new AnimationReference(fullPath, container);
                }
                return null;
            }
        }
    }

    // Delete this piece of shit
    public class AnimationReference
    {
        public AnimationReference(string animationFile, IPackFileContainer container)
        {
            AnimationFile = animationFile;
            Container = container;
        }
        public string AnimationFile { get; set; }
        public IPackFileContainer Container { get; set; }

        public override string ToString()
        {
            return $"[{Container?.Name}] {AnimationFile}";
        }
    }
}
