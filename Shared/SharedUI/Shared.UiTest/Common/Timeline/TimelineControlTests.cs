using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Shared.Ui.Common.Timeline;

namespace Shared.UiTest.Common.Timeline
{
    [Apartment(ApartmentState.STA)]
    public class TimelineControlTests
    {
        class Item : ITimelineItem, INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler? PropertyChanged;
            public double Start { get; set; }
            public double? End { get; set; } = 1;
            public int Lane { get; set; }
            public string Tooltip => "item";
            public System.Windows.Media.Color Colour => System.Windows.Media.Colors.Gray;
            public bool IsSelected { get; set; }
            public void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Start)));
        }

        static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        // Shows a timeline bound to items, then takes it out of the window, as re-ordering a tab does to its view
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference ShowThenRemove(Panel host, ObservableCollection<Item> items)
        {
            var timeline = new TimelineControl { ItemsSource = items, Duration = 2 };
            host.Children.Add(timeline);
            Pump();
            host.Children.Remove(timeline);
            Pump();
            return new WeakReference(timeline);
        }

        [Test]
        public void ARemovedTimelineIsNotKeptAliveByItsItems()
        {
            var items = new ObservableCollection<Item> { new() };
            var host = new StackPanel();
            var window = new Window { Left = -10000, Top = -10000, Width = 300, Height = 200, Content = host, ShowActivated = false };
            window.Show();
            try
            {
                var removed = ShowThenRemove(host, items);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                Assert.That(removed.IsAlive, Is.False, "the items' events still hold the old timeline");
            }
            finally
            {
                window.Close();
            }
        }

        [Test]
        public void ATimelinePutBackFollowsItsItemsAgain()
        {
            var items = new ObservableCollection<Item> { new() };
            var host = new StackPanel();
            var window = new Window { Left = -10000, Top = -10000, Width = 300, Height = 200, Content = host, ShowActivated = false };
            window.Show();
            try
            {
                var timeline = new TimelineControl { ItemsSource = items, Duration = 2 };
                host.Children.Add(timeline);
                Pump();
                host.Children.Remove(timeline);
                Pump();
                host.Children.Add(timeline);
                Pump();
                var heightWithOneItem = timeline.DesiredSize.Height;

                items.Add(new Item { Lane = 1, Start = 0.5 });
                Pump();
                Assert.That(timeline.DesiredSize.Height, Is.GreaterThan(heightWithOneItem), "a second row shows up");
            }
            finally
            {
                window.Close();
            }
        }
    }
}
