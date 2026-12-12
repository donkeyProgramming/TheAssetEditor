using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.Plugins;
using Shared.Core.ToolCreation;

namespace AssetEditor.Services
{
    /// <summary>Adds the plugins to the exception report: those whose code is in the stack traces, the current
    /// editor's, and every loaded plugin that doesn't come with AssetEditor, so a report shows whose code to look at.</summary>
    public class PluginExceptionInfoProvider(PluginCatalog catalog, IEditorManager editorManager) : IExceptionInformationProvider
    {
        public void HydrateExcetion(ExceptionInformation exceptionInformation)
        {
            var loaded = catalog.Plugins.Where(x => x.Status == PluginStatus.Loaded).ToList();

            exceptionInformation.FolderPlugins = loaded.Where(x => x.Source == PluginSource.Folder).Select(ToInfo).ToList();

            if (exceptionInformation.Exception != null)
                exceptionInformation.PluginsInStackTrace = FindInStackTraces(exceptionInformation.Exception, loaded).Select(ToInfo).ToList();

            try
            {
                var editors = editorManager.GetAllEditors();
                var current = editorManager.GetCurrentEditor();
                if (current >= 0 && current < editors.Count)
                {
                    var viewModelType = editors[current].GetType();
                    var owner = loaded.FirstOrDefault(x => x.Editors.Any(e => e.ViewModel == viewModelType));
                    exceptionInformation.CurrentEditorPlugin = owner == null ? null : ToInfo(owner);
                }
            }
            catch (Exception)
            {
                // The editor info provider reports a broken editor manager; the rest of the plugin info still helps
            }
        }

        /// <summary>The plugins that own a frame of the exception or of any exception inside it, innermost exception
        /// first and, within one, from where it was thrown outwards.</summary>
        public static IReadOnlyList<PluginRecord> FindInStackTraces(Exception exception, IReadOnlyList<PluginRecord> loaded)
        {
            var found = new List<PluginRecord>();
            foreach (var e in Unroll(exception).Reverse())
            {
                foreach (var frame in new StackTrace(e, false).GetFrames())
                {
                    var assembly = frame.GetMethod()?.DeclaringType?.Assembly;
                    if (assembly == null)
                        continue;

                    var owner = loaded.FirstOrDefault(x => Owns(x, assembly));
                    if (owner != null && found.Contains(owner) == false)
                        found.Add(owner);
                }
            }
            return found;
        }

        static IEnumerable<Exception> Unroll(Exception exception)
        {
            yield return exception;
            var inner = exception is AggregateException aggregate ? aggregate.InnerExceptions : (IEnumerable<Exception>)(exception.InnerException == null ? [] : [exception.InnerException]);
            foreach (var child in inner)
            {
                foreach (var e in Unroll(child))
                    yield return e;
            }
        }

        // Its plugin class's assembly, or any assembly loaded from its folder, such as a package only it uses
        static bool Owns(PluginRecord plugin, Assembly assembly)
        {
            if (plugin.Assembly == assembly)
                return true;
            if (plugin.Folder == null || string.IsNullOrEmpty(assembly.Location))
                return false;

            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(plugin.Folder)) + Path.DirectorySeparatorChar;
            return Path.GetFullPath(assembly.Location).StartsWith(folder, StringComparison.OrdinalIgnoreCase);
        }

        static ExceptionPluginInfo ToInfo(PluginRecord plugin) =>
            new(plugin.Id, plugin.Name, plugin.Version, plugin.Source == PluginSource.BuiltIn, plugin.Folder, plugin.BuiltForVersion);
    }
}
