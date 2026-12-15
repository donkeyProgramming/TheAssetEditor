namespace Shared.Core.Editors
{
    public class ScopedFileSavedEvent
    {
        public IEditor? FileOwner { get; set; }
        public required string NewPath { get;  set; }
    }
}
