using System.Text;
using System.Text.Json;
using System.Windows;
using Shared.Core.DependencyInjection;
using Shared.Core.ErrorHandling.Exceptions;
using Shared.Core.Events;
using Shared.Core.Services;
using Shared.Core.ToolCreation;
using Shared.Ui.Common;

namespace Shared.Ui.BaseDialogs.StandardDialog.ExceptionHandling
{
    public partial class CustomExceptionWindow : Window
    {
        private readonly ExceptionInformation _extendedExceptionInformation;
        private readonly IStandardDialogs _standardDialogs;
        private readonly IEventHub _eventHub;
        private readonly ScopeToken _scopeToken;
        private readonly IScopeRepository _scopeRepository;

        public CustomExceptionWindow(ExceptionInformation extendedExceptionInformation, IStandardDialogs standardDialogs, IEventHub eventHub, ScopeToken scopeToken, IScopeRepository scopeRepository)
        {
            InitializeComponent();

            // An error outside the editors, such as in the main window, has no editor to close
            if (scopeRepository.GetEditorFromToken(scopeToken) == null)
                ForceCloseButton.Visibility = Visibility.Collapsed;

            _extendedExceptionInformation = extendedExceptionInformation;
            _standardDialogs = standardDialogs;
            _eventHub = eventHub;
            _scopeToken = scopeToken;
            _scopeRepository = scopeRepository;
            var allMessages = extendedExceptionInformation.ExceptionInfo.Select(x => x.Message).ToList();

            ErrorTextHandle.Text = string.Empty; 
            if (string.IsNullOrWhiteSpace(extendedExceptionInformation.UserMessage) == false)
            {
                ErrorTextHandle.Text += "Information:\n";
                ErrorTextHandle.Text += extendedExceptionInformation.UserMessage + "\n\n";
            }

            // A plugin that doesn't come with AssetEditor in the stack trace is the first thing to report, and to whom
            var folderPluginsInTrace = extendedExceptionInformation.PluginsInStackTrace.Where(x => x.IsBuiltIn == false).ToList();
            if (folderPluginsInTrace.Count != 0)
                ErrorTextHandle.Text += $"In plugin: {string.Join(", ", folderPluginsInTrace.Select(x => $"{x.Name} {x.Version}"))}\n\n";

            ErrorTextHandle.Text += string.Join("\n", allMessages);

            var lastStackFrame = extendedExceptionInformation.ExceptionInfo.LastOrDefault();
            if (lastStackFrame != null && lastStackFrame.StackTrace.Length != 0)
            {
                ErrorTextHandle.Text += "\n\nStackTrace:\n";
                ErrorTextHandle.Text += string.Join("\n", lastStackFrame.StackTrace);
            }

            var editorName = "";
            if (string.IsNullOrWhiteSpace(extendedExceptionInformation.CurrentEditorName) == false)
            {
                editorName = extendedExceptionInformation.CurrentEditorName + " : ";
                if (editorName.Contains("ViewModel", StringComparison.InvariantCultureIgnoreCase))
                    editorName = editorName.Replace("ViewModel", "", StringComparison.InvariantCultureIgnoreCase);
            }
            Title = $"{editorName}Error - v{extendedExceptionInformation.AssetEditorVersion} {extendedExceptionInformation.CurrentGame}";

            var extraInfo = new StringBuilder();
            extraInfo.AppendLine("Packed Files:");
            foreach (var item in extendedExceptionInformation.ActivePackFiles)
                extraInfo.AppendLine($"\t'{item.Name}' @ '{item.SystemPath}' IsCa:{item.IsCa} IsMain:{item.IsMainEditable}");

            if (extendedExceptionInformation.PluginsInStackTrace.Count != 0)
            {
                extraInfo.AppendLine("Plugins in the stack trace:");
                foreach (var plugin in extendedExceptionInformation.PluginsInStackTrace)
                    extraInfo.AppendLine($"\t{plugin}");
            }
            if (extendedExceptionInformation.CurrentEditorPlugin != null)
                extraInfo.AppendLine($"Current editor's plugin: {extendedExceptionInformation.CurrentEditorPlugin}");
            if (extendedExceptionInformation.FolderPlugins.Count != 0)
            {
                extraInfo.AppendLine("Plugins not from AssetEditor:");
                foreach (var plugin in extendedExceptionInformation.FolderPlugins)
                    extraInfo.AppendLine($"\t{plugin}");
            }

            extraInfo.AppendLine($"Runtime: {extendedExceptionInformation.RunTimeInSeconds}");
            extraInfo.AppendLine($"OSVersion: {extendedExceptionInformation.OSVersion}");
            extraInfo.AppendLine($"Culture: {extendedExceptionInformation.Culture}");
            extraInfo.AppendLine($"Open editors: {extendedExceptionInformation.NumberOfOpenEditors}");
            extraInfo.AppendLine($"Total Created editors: {extendedExceptionInformation.NumberOfOpenedEditors}");
            if (extendedExceptionInformation.GraphicsResourceScopes.Count > 0)
            {
                var totalResources = extendedExceptionInformation.GraphicsResourceScopes.Sum(x => x.ResourceCount);
                extraInfo.AppendLine($"Graphics resources tracked: {totalResources} across {extendedExceptionInformation.GraphicsResourceScopes.Count} scope(s)");
                foreach (var scope in extendedExceptionInformation.GraphicsResourceScopes)
                {
                    var marker = scope.IsCurrentScope ? " [CURRENT]" : string.Empty;
                    extraInfo.AppendLine($"  {scope.ScopeOwner}{marker}: {scope.ResourceCount} resource(s)");
                }
            }
            if (string.IsNullOrWhiteSpace(extendedExceptionInformation.CurrentEditorGraphicsResourceInfoError) == false)
                extraInfo.AppendLine($"Graphics resource info error: {extendedExceptionInformation.CurrentEditorGraphicsResourceInfoError}");

            ExtraInfoHandle.Text = extraInfo.ToString();
        }

        private void CopyButtonPressed(object sender, RoutedEventArgs e)
        {
            var options = new JsonSerializerOptions()
            {
                WriteIndented = true,
            };
            var text = JsonSerializer.Serialize(_extendedExceptionInformation, options);
            Clipboard.SetText(text);
            MessageBox.Show(LocExtension.GetText("Dialog.Exception.Copied"), LocExtension.GetText("Dialog.Exception.Title"));
        }

        private void CloseButtonPressed(object sender, RoutedEventArgs e) => Close();

        private void ForceCloseButtonPressed(object sender, RoutedEventArgs e)
        {
            var result = _standardDialogs.ShowYesNoBox("Are you sure you want to attempt a force close of the current editor?" +
                "\nThis option should only be used with a softlock." +
                "\nTry to save afterwards and close AssetEditor as the applicationState mighe be unsable", "Warning");
            if (result == ShowMessageBoxResult.Cancel)
                return;

            var editorHandle = _scopeRepository.GetEditorFromToken(_scopeToken);
            if (editorHandle == null)
            {
                _standardDialogs.ShowDialogBox("Failed to get editor handle from scope token - force shutdown failed");
                return;
            }

            _eventHub.PublishGlobalEvent(new ForceShutdownEvent(editorHandle));
        }
    }
}
