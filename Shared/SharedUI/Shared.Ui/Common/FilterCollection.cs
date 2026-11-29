using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Shared.Core.Misc;

namespace Shared.Ui.Common
{
    public class FilterCollection<T> : NotifyPropertyChangedImpl where T : class
    {
        public event ValueChangedDelegate<T> SelectedItemChanged;
        public event BeforeValueChangedDelegate<T> BeforeSelectedItemChanged;

        public List<T> PossibleValues { get; set; }

        ObservableCollection<T> _values;
        public ObservableCollection<T> Values { get => _values; set => SetAndNotify(ref _values, value); }

        T _selectedItem;
        bool _isFiltering;
        bool _isRestoringAfterRejection;
        T? _rejectedItem;

        /// <summary>
        /// For an editable ComboBox whose text is the filter: a filter that hides the selected item leaves it selected.
        /// Otherwise the box unselects it, and typing to search drops what was picked.
        /// </summary>
        public bool KeepSelectionWhileFiltering { get; set; }

        /// <summary>The text such a box shows for an item (its DisplayMemberPath), put back after a refused pick.</summary>
        public Func<T, string>? ItemText { get; set; }

        public T? SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (value == null && _isFiltering && KeepSelectionWhileFiltering)
                    return;

                if (BeforeSelectedItemChanged != null)
                {
                    // A ComboBox re-sends a refused pick as its text re-filters the list; don't ask again
                    if (_isRestoringAfterRejection && ReferenceEquals(value, _rejectedItem))
                        return;

                    var res = BeforeSelectedItemChanged.Invoke(value);
                    if (res == false)
                    {
                        RestoreAfterRejection(value);
                        return;
                    }
                }
                SetAndNotify(ref _selectedItem, value, SelectedItemChanged);
            }
        }

        // A bound ComboBox already shows the refused item and ignores a change notification raised mid-selection.
        // Once it is done: replace the filter its text set, so the kept item is listed (and named) again, and have it read the kept item back.
        void RestoreAfterRejection(T? rejected)
        {
            _rejectedItem = rejected;
            if (_isRestoringAfterRejection)
                return;
            _isRestoringAfterRejection = true;

            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                try
                {
                    var keptText = _selectedItem != null && ItemText != null ? ItemText(_selectedItem) : "";
                    if (Filter != keptText)
                        Filter = keptText;
                    NotifyPropertyChanged(nameof(SelectedItem));
                    // Re-filtering made the box drop the refused item and blank its text; put the kept item's text back
                    if (Filter != keptText)
                        Filter = keptText;
                }
                finally
                {
                    _isRestoringAfterRejection = false;
                    _rejectedItem = null;
                }
            });
        }

        // Filter stuff
        string _filter;
        public string Filter { get => _filter; set { SetAndNotify(ref _filter, value); FilterChanged(_filter); } }


        bool _filterValid = true;
        public bool FilterValid { get => _filterValid; set => SetAndNotify(ref _filterValid, value); }


        public delegate bool FilterDelegate(T value, Regex regex);
        public delegate void FilterExtendedDelegate(FilterCollection<T> sender, Regex regex);

        public FilterDelegate SearchFilter { get; set; }

        // No regex is built (the delegates get null), so the SearchFilter must read Filter itself
        public bool IsPlainTextFilter { get; set; }
        public FilterExtendedDelegate SearchFilterExtended { get; set; }


        public FilterCollection(IEnumerable<T>? data, ValueChangedDelegate<T> valueChangedEvent = null, BeforeValueChangedDelegate<T> beforeValueChangeEvent = null)
        {
            UpdatePossibleValues(data);
            if (valueChangedEvent != null)
                SelectedItemChanged += valueChangedEvent;

            if (beforeValueChangeEvent != null)
                BeforeSelectedItemChanged += beforeValueChangeEvent;
        }

        public void UpdatePossibleValues(IEnumerable<T>? data, T? emptyItem = null)
        {
            if (data == null)
            {
                PossibleValues = new List<T>();
                Values = new ObservableCollection<T>();
            }
            else
            {
                // TODO fix this so it works. Index maybe?
                var selectedItem = SelectedItem;
                PossibleValues = new List<T>(data);
                if (emptyItem != null)
                    PossibleValues.Insert(0, emptyItem);

                Values = new ObservableCollection<T>(PossibleValues);
                SelectedItem = selectedItem;
            }
        }

        public void RefreshFilter()
        {
            FilterChanged(_filter);
        }

        void FilterChanged(string filterValue)
        {
            _isFiltering = true;
            try
            {
                if (filterValue == null)
                    filterValue = "";
                var rx = IsPlainTextFilter ? null : new Regex(filterValue, RegexOptions.Compiled | RegexOptions.IgnoreCase);

                if (SearchFilterExtended != null)
                {
                    SearchFilterExtended.Invoke(this, rx);
                    //Values = new ObservableCollection<T>(returnVals);
                }
                else
                {
                    var newValues = new List<T>(PossibleValues.Count);
                    foreach (var item in PossibleValues)
                    {
                        var addItem = false;
                        if (SearchFilter != null)
                            addItem = SearchFilter(item, rx);
                        else
                            addItem = rx.Match(item.ToString()).Success;

                        if (addItem)
                            newValues.Add(item);

                    }

                    Values = new ObservableCollection<T>(newValues);
                }

                FilterValid = true;
            }
            catch
            {
                FilterValid = false;
            }
            finally
            {
                _isFiltering = false;
            }
        }
    }
}
