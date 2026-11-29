using System.ComponentModel;
using System.Windows.Threading;
using Shared.Ui.Common;

namespace Shared.UiTest.Common
{
    [Apartment(ApartmentState.STA)]
    public class FilterCollectionTests
    {
        record Slot(string Name);

        static readonly Slot Stand = new("STAND");
        static readonly Slot Run = new("RUN_1");
        static readonly Slot Walk = new("WALK_1");

        static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

        static FilterCollection<Slot> Slots(Func<Slot?, bool> allow)
        {
            var slots = new FilterCollection<Slot>([Stand, Run, Walk], null, x => allow(x))
            {
                SearchFilter = (x, rx) => rx.Match(x.Name).Success,
                KeepSelectionWhileFiltering = true,
                ItemText = x => x.Name,
            };
            return slots;
        }

        [Test]
        public void ARefusedPickIsAskedOnceAndTheBoxIsToldToShowTheKeptItem()
        {
            var asked = 0;
            var allow = true;
            var slots = Slots(_ => { asked++; return allow; });
            slots.SelectedItem = Stand;
            asked = 0;
            allow = false;

            var announced = new List<string?>();
            slots.PropertyChanged += (_, e) => announced.Add(e.PropertyName);

            // A ComboBox sends the pick, then re-sends it as its text re-filters the list
            slots.SelectedItem = Run;
            slots.Filter = "RUN_1";
            slots.SelectedItem = Run;
            slots.SelectedItem = Run;
            Assert.That(asked, Is.EqualTo(1));
            Assert.That(slots.SelectedItem, Is.SameAs(Stand));

            Pump();
            Assert.That(slots.Filter, Is.EqualTo("STAND"), "the box's text is the filter; it names the kept item again");
            Assert.That(slots.Values, Does.Contain(Stand));
            Assert.That(announced, Does.Contain(nameof(slots.SelectedItem)));

            // Once restored, a new pick of the same item asks again
            slots.SelectedItem = Run;
            Assert.That(asked, Is.EqualTo(2));
        }

        [Test]
        public void FilteringTheSelectedItemOutOfTheListKeepsItSelected()
        {
            foreach (var keep in new[] { true, false })
            {
                var slots = Slots(_ => true);
                slots.KeepSelectionWhileFiltering = keep;
                slots.SelectedItem = Stand;

                // A bound ComboBox unselects when its items no longer hold the selected one
                slots.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(slots.Values) && slots.Values.Contains(slots.SelectedItem!) == false)
                        slots.SelectedItem = null;
                };
                slots.Filter = "RUN";

                Assert.That(slots.Values, Is.EqualTo(new[] { Run }));
                if (keep)
                    Assert.That(slots.SelectedItem, Is.SameAs(Stand), "typing to search doesn't drop the pick");
                else
                    Assert.That(slots.SelectedItem, Is.Null, "other lists keep unselecting");

                slots.SelectedItem = null;
                Assert.That(slots.SelectedItem, Is.Null, "clearing it outside a filter still works");
            }
        }
    }
}
