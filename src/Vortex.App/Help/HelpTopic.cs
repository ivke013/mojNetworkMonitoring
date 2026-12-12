namespace Vortex.App.Help;

public sealed class HelpField
{
    public required string Name { get; init; }
    public required string Text { get; init; }
}

public sealed class HelpTopic
{
    public required string Title { get; init; }
    public required string About { get; init; }
    public required string Purpose { get; init; }
    public required string Shows { get; init; }
    public required IReadOnlyList<HelpField> Fields { get; init; }

    public HelpField? Find(string name) =>
        Fields.FirstOrDefault(field => string.Equals(field.Name, name, StringComparison.Ordinal));
}
