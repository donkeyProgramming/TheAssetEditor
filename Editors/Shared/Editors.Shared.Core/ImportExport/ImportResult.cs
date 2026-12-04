namespace Editors.Shared.Core.ImportExport;

/// <summary>
/// What an importer did, for the Import window to report. An importer that has more to say than the files it wrote,
/// its warnings and its errors, such as glTF's scaling and material notes, derives from this and returns them from
/// <see cref="Details"/>.
/// </summary>
public record ImportResult(
    bool Succeeded,
    IReadOnlyList<string> OutputPaths,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Errors,
    Exception? Exception = null)
{
    /// <summary>Extra sections shown after the files, warnings and errors.</summary>
    public virtual IReadOnlyList<ImportResultSection> Details => [];

    public static ImportResult Success(IReadOnlyList<string> outputPaths, IReadOnlyList<string>? warnings = null) =>
        new(true, outputPaths, warnings ?? [], []);

    public static ImportResult Failure(Exception exception) =>
        new(false, [], [], [exception.Message], exception);

    public static ImportResult Failure(IReadOnlyList<string> errors) =>
        new(false, [], [], errors);
}

/// <summary>A heading and its lines in the message the Import window shows when an import ends.</summary>
public sealed record ImportResultSection(string Heading, IReadOnlyList<string> Items);
