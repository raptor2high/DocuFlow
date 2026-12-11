namespace DocuFlow.Infrastructure;

public enum ScenePurpose { Custom, Gaming, Work, Study, Chill }

public sealed record WorkspaceScene(Guid Id, string Name, DockPin[] Items)
{
    public ScenePurpose Purpose { get; init; }
    public DockPin[] CloseApps { get; init; } = [];
    public bool BestPerformance { get; init; }
    public bool OpenGameBar { get; init; }

    public WorkspaceScene? Normalize()
    {
        string? name = Name?.Trim();
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 80) return null;

        var items = new List<DockPin>();
        foreach (var item in (Items ?? []).Select(item => item?.Normalize(allowGroup: false)).OfType<DockPin>())
            if (!items.Any(saved => saved.Id == item.Id || saved.SameTarget(item)))
                items.Add(item);
        var closeApps = (CloseApps ?? []).Select(item => item?.Normalize(allowGroup: false)).OfType<DockPin>()
            .Where(item => item.Kind == DockPinKind.App &&
                (item.Target.StartsWith(DockPin.AppFolder, StringComparison.OrdinalIgnoreCase) ||
                 Path.GetExtension(item.Target).Equals(".exe", StringComparison.OrdinalIgnoreCase)))
            .DistinctBy(item => item.Target, StringComparer.OrdinalIgnoreCase).ToArray();
        if (items.Count == 0 && closeApps.Length == 0 && !BestPerformance && !OpenGameBar) return null;
        var purpose = Enum.IsDefined(Purpose) ? Purpose : ScenePurpose.Custom;
        return Name == name && Items is not null && Items.SequenceEqual(items) &&
               CloseApps is not null && CloseApps.SequenceEqual(closeApps) && Purpose == purpose
            ? this : this with { Name = name, Items = items.ToArray(), CloseApps = closeApps, Purpose = purpose };
    }

    public bool HasSameItems(WorkspaceScene other) => Id == other.Id && Name == other.Name &&
        Items.SequenceEqual(other.Items) && CloseApps.SequenceEqual(other.CloseApps) &&
        BestPerformance == other.BestPerformance && OpenGameBar == other.OpenGameBar;
}
