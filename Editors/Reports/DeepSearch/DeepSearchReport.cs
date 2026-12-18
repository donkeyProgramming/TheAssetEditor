using System.Text;
using Shared.Core.Events;
using Shared.Core.Games;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.PackFiles.Models.FileSources;
using Shared.Core.PackFiles.Utility;
using Shared.Core.Services;
using Shared.Ui.BaseDialogs;

namespace Editors.Reports.DeepSearch
{
    public class DeepSearchCommand(DeepSearchReport deepSearchReport, IStandardDialogs standardDialogs, LocalizationManager localizationManager) : IAeCommand
    {
        public void Execute()
        {
            var window = new TextInputWindow("Deep search - Output in console", "");
            if (window.ShowDialog() == true)
            {
                if (string.IsNullOrWhiteSpace(window.TextValue))
                {
                    standardDialogs.ShowDialogBox(localizationManager.Get("DeepSearch.NoText"), localizationManager.Get("Dialog.ErrorTitle"));
                    return;
                }
                deepSearchReport.DeepSearch(window.TextValue, false);
            }
        }
    }

    public class DeepSearchReport
    {
        private readonly ILogger _logger = Logging.Create<DeepSearchReport>();
        private readonly IPackFileService _packFileService;
        private readonly IPackFileContainerLoader _loader;

        public DeepSearchReport(IPackFileService packFileService, IPackFileContainerLoader loader)
        {
            _packFileService = packFileService;
            _loader = loader;
        }

        public List<string> DeepSearch(string searchStr, bool caseSensetive)
        {
            _logger.Here().Information($"Searching for : '{searchStr}'");
            var packFiles = _packFileService.GetActiveGamePackFileContainers().ToList();

            var filesWithResult = new List<KeyValuePair<string, string>>();
            // The game's packs are loaded as one, so each is read from disk. Projects and other packs are searched as they are
            // loaded, with their unsaved changes.
            var files = packFiles.Where(x => x.IsCaPackFile).SelectMany(x => x.GetAllFiles().Values.Select(file => file.DataSource))
                .OfType<PackedFileSource>().Select(x => x.Parent.FilePath).Distinct().ToList();
            foreach (var container in packFiles.Where(x => x.IsCaPackFile == false))
                SearchLoadedFiles(container, searchStr, filesWithResult);

            var indexLock = new object();
            var currentPackFileIndex = 0;

            Parallel.For(0, files.Count,
              index =>
              {
                  var currentIndex = 0;

                  lock (indexLock)
                  {
                      currentIndex = currentPackFileIndex;
                      currentPackFileIndex++;
                  }

                  var packFilePath = files[currentIndex];
                  if (packFilePath.Contains("audio", StringComparison.InvariantCultureIgnoreCase))
                  {
                      _logger.Here().Information($"Skipping audio file {currentIndex}/{files.Count}");
                  }
                  else
                  {
                      using (var fileStram = File.OpenRead(packFilePath))
                      {
                          using (var reader = new BinaryReader(fileStram, Encoding.ASCII))
                          {
                              var pfc = _loader.CreateFromPackFile(PackFileContainerType.Normal, packFilePath, true);

                              _logger.Here().Information($"Searching through packfile {currentIndex}/{files.Count} -  {packFilePath} {pfc.GetFileCount()} files");

                              foreach (var packFile in pfc.GetAllFiles().Values)
                              {
                                  var pf = packFile;
                                  var ds = pf.DataSource as PackedFileSource;
                                  var bytes = ds.ReadData(fileStram);
                                  var str = Encoding.ASCII.GetString(bytes);

                                  if (str.Contains(searchStr, StringComparison.InvariantCultureIgnoreCase))
                                  {
                                      var fillPathFile = pfc.GetFullPath(packFile);
                                      _logger.Here().Information($"Found result in '{fillPathFile}' in '{packFilePath}'");

                                      lock (filesWithResult)
                                      {
                                          filesWithResult.Add(new KeyValuePair<string, string>(fillPathFile, packFilePath));
                                      }
                                  }
                              }
                          }
                      }
                  }
              });

            _logger.Here().Information($"[{filesWithResult.Count}] Result for '{searchStr}'_________________:");
            foreach (var item in filesWithResult)
                _logger.Here().Information($"\t\t'{item.Key}' in '{item.Value}'");

            return filesWithResult.Select(x => x.Value).ToList();
        }

        private void SearchLoadedFiles(IPackFileContainer container, string searchStr, List<KeyValuePair<string, string>> filesWithResult)
        {
            var containerPath = container.SystemFilePath ?? container.Name;
            var files = container.GetAllFiles();
            _logger.Here().Information($"Searching through {containerPath} {files.Count} files");

            Parallel.ForEach(files, file =>
            {
                byte[] bytes;
                try
                {
                    bytes = file.Value.DataSource.ReadData();
                }
                catch (Exception e)
                {
                    // Such as a project's file another program just deleted: search the rest
                    _logger.Here().Warning(e, $"Skipping '{file.Key}' in '{containerPath}', which can't be read");
                    return;
                }

                if (Encoding.ASCII.GetString(bytes).Contains(searchStr, StringComparison.InvariantCultureIgnoreCase) == false)
                    return;

                _logger.Here().Information($"Found result in '{file.Key}' in '{containerPath}'");
                lock (filesWithResult)
                {
                    filesWithResult.Add(new KeyValuePair<string, string>(file.Key, containerPath));
                }
            });
        }
    }
}
