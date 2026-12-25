using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Shared.Core.Misc;
using Shared.Core.Services;

namespace Shared.Ui.BaseDialogs.PackFileTree
{
    public class SearchFilter : NotifyPropertyChangedImpl, IDisposable
    {
        private readonly ObservableCollection<RootTreeNode> _rootNodes;
        private readonly IMessageDialogs? _messageDialogs;

        private CancellationTokenSource? _debounceCts;
        private readonly object _debounceLock = new();
        private const int DebounceMilliseconds = 250;
        private bool _useDebounce;

        string _filterText = "";
        public string FilterText
        {
            get => _filterText;
            set
            {
                SetAndNotify(ref _filterText, value);
                if (_useDebounce)
                    DebounceFilter();
                else
                    ApplyFilter(_filterText);
            }
        }

        public bool UseDebounce
        {
            get => _useDebounce;
            set => _useDebounce = value;
        }

        private bool _showFoldersOnly;
        public bool ShowFoldersOnly
        {
            get => _showFoldersOnly;
            set
            {
                SetAndNotify(ref _showFoldersOnly, value);
                ApplyFilter(FilterText);
            }
        }

        List<string>? _extensionFilter;

        // Narrows the extension match further by full path. The extension match is a substring
        // match on purpose (legacy .wem variants), so this is how a caller asks for something
        // stricter, or for one folder only.
        Func<string, bool>? _pathFilter;

        public int AutoExapandResultsAfterLimitedCount { get; set; } = 25;
        public bool HasActiveFilter => !string.IsNullOrWhiteSpace(FilterText) || ShowFoldersOnly || (_extensionFilter?.Count > 0) || _pathFilter != null;
        public Action? FilterCleared { get; set; }

        internal SearchFilter(ObservableCollection<RootTreeNode> nodes, IMessageDialogs? messageDialogs = null)
        {
            _rootNodes = nodes;
            _messageDialogs = messageDialogs;
        }

        private async void DebounceFilter()
        {
            CancellationToken token;
            lock (_debounceLock)
            {
                _debounceCts?.Cancel();
                _debounceCts?.Dispose();
                _debounceCts = new CancellationTokenSource();
                token = _debounceCts.Token;
            }

            try
            {
                await Task.Delay(DebounceMilliseconds, token);
                if (!token.IsCancellationRequested)
                    ApplyFilter(FilterText);
            }
            catch (TaskCanceledException)
            {
                // Debounce cancelled — next keystroke will restart
            }
        }

        void ApplyFilter(string text)
        {
            using var _ = _messageDialogs?.ShowWaitCursor();
            var rootNodes = _rootNodes.ToList();

            if (HasActiveFilter)
            {
                var textFilter = string.IsNullOrWhiteSpace(text) ? null : text;
                var hasSearchFilter = textFilter != null || (_extensionFilter?.Count > 0) || _pathFilter != null;

                if (hasSearchFilter)
                {
                    foreach (var rootNode in rootNodes)
                    {
                        foreach (var child in rootNode.Children)
                            ShowMatches(child, textFilter);
                    }
                }

                if (ShowFoldersOnly)
                {
                    foreach (var rootNode in rootNodes)
                        ApplyFoldersOnlyFilter(rootNode);
                }

                if (AutoExapandResultsAfterLimitedCount != -1)
                {
                    var visibleNodes = 0;
                    foreach (var item in rootNodes)
                        visibleNodes += CountVisibleNodes(item);

                    foreach (var item in rootNodes)
                        item.ExpandForFilter();

                    if (visibleNodes <= AutoExapandResultsAfterLimitedCount)
                    {
                        foreach (var item in rootNodes)
                            item.ExpandIfVisible(markAsFilterExpansion: true);
                    }
                }
            }
            else
            {
                foreach (var rootNode in rootNodes)
                    SetVisibilityRecursive(rootNode, true);

                foreach (var item in rootNodes)
                    item.AbsorbFilterExpansion();

                FilterCleared?.Invoke();
            }
        }

        public void Reapply()
        {
            ApplyFilter(FilterText);
        }

        public void SetExtensions(List<string> extentions, Func<string, bool>? pathFilter = null)
        {
            _extensionFilter = extentions;
            _pathFilter = pathFilter;
            ApplyFilter(FilterText);
        }

        // Shows the files that match and the folders that lead to them, and hides the rest
        private bool ShowMatches(TreeNode node, string? textFilter)
        {
            var isMatch = false;
            if (node.NodeType == NodeType.File)
                isMatch = IsMatch(node, textFilter);
            else
            {
                foreach (var child in node.Children)
                    isMatch |= ShowMatches(child, textFilter);
            }

            node.IsVisible = isMatch;
            return isMatch;
        }

        private bool IsMatch(TreeNode file, string? textFilter)
        {
            if (textFilter != null && !file.Name.Contains(textFilter, StringComparison.OrdinalIgnoreCase))
                return false;
            if (_extensionFilter?.Count > 0 && !_extensionFilter.Any(x => file.Name.Contains(x, StringComparison.OrdinalIgnoreCase)))
                return false;
            return _pathFilter == null || _pathFilter(file.GetFullPath());
        }

        private static void SetVisibilityRecursive(TreeNode node, bool visible)
        {
            if (node.IsVisible != visible)
                node.IsVisible = visible;

            foreach (var child in node.Children)
                SetVisibilityRecursive(child, visible);
        }

        private static void ApplyFoldersOnlyFilter(TreeNode node)
        {
            if (node.NodeType == NodeType.File)
            {
                node.IsVisible = false;
                return;
            }

            node.IsVisible = true;
            foreach (var child in node.Children)
                ApplyFoldersOnlyFilter(child);
        }

        private static int CountVisibleNodes(TreeNode node)
        {
            if (node.NodeType == NodeType.File && node.IsVisible)
                return 1;

            var count = 0;
            foreach (var child in node.Children)
                count += CountVisibleNodes(child);

            return count;
        }

        public void Dispose()
        {
            _debounceCts?.Cancel();
            _debounceCts?.Dispose();
            _debounceCts = null;
        }
    }
}
