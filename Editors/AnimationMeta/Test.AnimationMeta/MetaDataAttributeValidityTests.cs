using Editors.AnimationMeta.Presentation;
using Microsoft.Xna.Framework;
using Shared.ByteParsing;
using Shared.Core.Events;

namespace Test.AnimationMeta
{
    /// <summary>A field announces a change in its validity, which SuperView answers with a full rebuild, only when it is
    /// edited, not while a tag's fields are built.</summary>
    public class MetaDataAttributeValidityTests
    {
        class Tag
        {
            public string Name { get; set; } = "prop";
            public int Count { get; set; } = 3;
            public Vector3 Position { get; set; } = new(1, 2, 3);
            public Vector4 Orientation { get; set; } = new(0, 0, 0, 1);
        }

        class RecordingEventHub : IEventHub
        {
            public int AttributeChanges { get; private set; }
            public void Publish<T>(T e)
            {
                if (e is MetaDataAttributeChangedEvent)
                    AttributeChanges++;
            }
            public void PublishGlobalEvent<T>(T e) { }
            public void Register<T>(object owner, Action<T> action) { }
            public void UnRegister(object owner) { }
        }

        [Test]
        public void BuildingFields_PublishesNothing()
        {
            var hub = new RecordingEventHub();
            var tag = new Tag();

            var name = new AttributeViewModel("Name", "", ByteParsers.String, tag.Name, tag, typeof(Tag).GetProperty(nameof(Tag.Name))!, hub);
            var position = new VectorAttributeViewModel("Position", "", ByteParsers.Vector3, tag.Position, tag, typeof(Tag).GetProperty(nameof(Tag.Position))!, hub);
            var orientation = new OrientationAttributeViewModel("Orientation", "", ByteParsers.Vector4, tag.Orientation, tag, typeof(Tag).GetProperty(nameof(Tag.Orientation))!, hub);

            Assert.That(hub.AttributeChanges, Is.Zero);
            Assert.That((name.IsValid, position.IsValid, orientation.IsValid), Is.EqualTo((true, true, true)));
            Assert.That(tag.Position, Is.EqualTo(new Vector3(1, 2, 3)));
        }

        [Test]
        public void EditingAFieldInvalidAndBack_PublishesEachFlip()
        {
            var hub = new RecordingEventHub();
            var tag = new Tag();
            var count = new AttributeViewModel("Count", "", ByteParsers.Int32, tag.Count.ToString(), tag, typeof(Tag).GetProperty(nameof(Tag.Count))!, hub);

            count.ValueAsString = "not a number";
            Assert.That((count.IsValid, hub.AttributeChanges, tag.Count), Is.EqualTo((false, 1, 3)));

            // Valid again: the flip, then the new value itself
            count.ValueAsString = "5";
            Assert.That((count.IsValid, tag.Count), Is.EqualTo((true, 5)));
            Assert.That(hub.AttributeChanges, Is.GreaterThan(1));
        }
    }
}
