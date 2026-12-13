namespace Shared.Core.Games
{
    /// <summary>A pack or project belongs to another game than the active one. Nothing is wrong with it or with AE: the
    /// message tells the user which game to select, and is shown without the rest of an error report.</summary>
    public class GameMismatchException(string message) : InvalidOperationException(message);
}
