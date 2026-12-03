using System.Diagnostics;
using CommunityToolkit.Diagnostics;
using Shared.Core.Events;
using Shared.Core.PackFiles;
using Shared.Core.PackFiles.Models;
using Shared.Core.ToolCreation;

namespace Shared.Core.Commands
{
    public class OpenEditorCommand : IAeCommand
    {
        private readonly IEditorManager _editorCreator;
        private readonly IPackFileService _packFileService;

        public OpenEditorCommand(IEditorManager editorCreator, IPackFileService packFileService)
        {
            _packFileService = packFileService;
            _editorCreator = editorCreator;
        }

        public IEditorInterface Execute(PackFile file, EditorEnums? preferredEditor = null)
        {
            var editor = _editorCreator.CreateFromFile(file, preferredEditor);
            return editor;
        }

        public T Execute<T>(PackFile file, EditorEnums? preferredEditor = null) 
            where T: class, IEditorInterface
        {
            var editor = _editorCreator.CreateFromFile(file, preferredEditor);
            var typed =  editor as T;
            Guard.IsNotNull(typed, "Editor is not of the expected type. Expected: " + typeof(T).Name + ", Actual: " + editor.GetType().Name);   
            return typed;
        }

        public IEditorInterface Execute(string file, EditorEnums? preferredEditor = null)
        {
            var packFile = _packFileService.FindFile(file);
            Debug.Assert(packFile != null, "File not found: " + file);
            
            return Execute(packFile, preferredEditor);
        }

        public IEditorInterface Execute(EditorEnums editorEnum)
        {
            var editor = _editorCreator.Create(editorEnum);
            return editor;
        }

        public void ExecuteAsWindow(string fileName, int width, int heigh)
        {
            var file = _packFileService.FindFile(fileName);
            Guard.IsNotNull(file, "File not found: " + fileName);
            var window = _editorCreator.CreateWindow(file);

            window.Width = width;
            window.Height = heigh;
            window.ShowDialog();
        }

       //public void ExecuteAsWindow(EditorEnums preferredEditor,  int width, int heigh)
       //{
       //    var window = _editorCreator.CreateWindow(null, preferredEditor);
       //    window.Width = width;
       //    window.Height = heigh;
       //    window.ShowDialog();
       //}

        void IAeCommand.Execute() => throw new NotSupportedException("Use the overloads with parameters instead.");
    }
}
