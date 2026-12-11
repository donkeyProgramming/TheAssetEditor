using Shared.Core.ErrorHandling;

namespace Shared.Core.ToolCreation
{
    public interface IEditorDatabase
    {
        public void Register(EditorInfo editorInfo);

        /// <summary>False when no editor can open a file with this path</summary>
        bool HasEditorFor(string fullFileName);

        /// <summary>Creates the editor for a file: the preferred one if it can open it, else the only one that can, else
        /// the one the user picks. Null when there is none, or the user picks none.</summary>
        IEditorInterface? Create(string fullFileName, EditorId? preferredEditor = null);
        IEditorInterface Create(EditorId editor);

        void DestroyEditor(IEditorInterface instance);
        Type GetViewTypeFromViewModel(Type viewModelType);
        List<EditorInfo> GetEditorInfos();
    }

    public class EditorDatabase : IEditorDatabase
    {
        private readonly ILogger _logger = Logging.Create<EditorDatabase>();

        private readonly IScopeRepository _scopeRepository;
        private readonly IToolSelectorUiProvider _toolSelectorUiProvider;

        private readonly List<EditorInfo> _editors = [];

        public EditorDatabase(IScopeRepository scopeRepository, IToolSelectorUiProvider toolSelectorUiProvider)
        {
            _scopeRepository = scopeRepository;
            _toolSelectorUiProvider = toolSelectorUiProvider;
        }

        public void Register(EditorInfo editorInfo)
        {
            if (_editors.Any(x => x.Id == editorInfo.Id))
            {
                var errorMessage = $"Tool already registered - {editorInfo.Id}";
                _logger.Here().Error(errorMessage);
                throw new Exception(errorMessage);
            }

            _editors.Add(editorInfo);
        }

        public Type GetViewTypeFromViewModel(Type viewModelType)
        {
            _logger.Here().Information($"Getting view for ViewModel - {viewModelType}");
            
            var instance = _editors.First(x=>x.ViewModel ==  viewModelType);
            return instance.View;
        }

        public IEditorInterface Create(EditorId editor)
        {
            var editorInfo = _editors.First(x => x.Id == editor);
            return CreateEditorInternal(editorInfo.ViewModel);
        }

        public IEditorInterface? Create(string fullFileName, EditorId? preferredEditor = null)
        {
            var allEditors = GetAllPossibleEditors(fullFileName);

            if (allEditors.Count == 0)
            {
                _logger.Here().Warning($"Trying to open file {fullFileName}, but there are no valid tools for it.");
                return null;
            }

            var preferred = allEditors.FirstOrDefault(x => x.Id == preferredEditor);
            if (preferred == null && preferredEditor != null)
                _logger.Here().Warning($"The preferred editor {preferredEditor} can't open {fullFileName}");

            var selected = preferred ?? (allEditors.Count == 1 ? allEditors[0] : _toolSelectorUiProvider.CreateAndShow(allEditors));
            return selected == null ? null : CreateEditorInternal(selected.ViewModel);
        }

        public bool HasEditorFor(string fullFileName) => GetAllPossibleEditors(fullFileName).Count != 0;

        IEditorInterface CreateEditorInternal(Type editorType)
        {
            ApplicationStateRecorder.EditorOpened();
            var instance = _scopeRepository.CreateScope(editorType);
            return instance;
        }

        // The editors with the longest extension the name ends with, so "a.twui.xml" goes to the .twui.xml editors and not
        // the .xml ones, while dots elsewhere in the name don't matter. Highest priority first.
        List<EditorInfo> GetAllPossibleEditors(string fullFileName)
        {
            var matches = _editors
                .Where(x => x.FolderRules.Count == 0 || x.FolderRules.Any(rule => fullFileName.Contains(rule, StringComparison.OrdinalIgnoreCase)))
                .SelectMany(editor => editor.Extensions
                    .Where(x => fullFileName.EndsWith(x.Extension, StringComparison.OrdinalIgnoreCase))
                    .Select(x => (Editor: editor, x.Extension, x.Priority)))
                .ToList();
            if (matches.Count == 0)
                return [];

            var longest = matches.Max(x => x.Extension.Length);
            return matches
                .Where(x => x.Extension.Length == longest)
                .GroupBy(x => x.Editor)
                .OrderByDescending(x => x.Max(match => match.Priority))
                .Select(x => x.Key)
                .ToList();
        }

        public List<EditorInfo> GetEditorInfos() => _editors; 

        public void DestroyEditor(IEditorInterface instance) => _scopeRepository.RemoveScope(instance);
    }
}
