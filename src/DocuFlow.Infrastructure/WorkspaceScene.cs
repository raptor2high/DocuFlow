namespace DocuFlow.Infrastructure;

public sealed record WorkspaceScene(Guid Id, string Name, DockPin[] Items)
{
    public WorkspaceScene? Normalize()
    {
        string? name = Name?.Trim();
        if (Id == Guid.Empty || string.IsNullOrWhiteSpace(name) || name.Length > 80) return null;

        var items = new List<DockPin>();
        foreach (var item in (Items ?? []).Select(item => item?.Normalize(allowGroup: false)).OfType<DockPin>())
            if (!items.Any(saved => saved.Id == item.Id || saved.SameTarget(item)))
                items.Add(item);
        if (items.Count == 0) return null;
        return Name == name && Items is not null && Items.SequenceEqual(items) ? this : this with { Name = name, Items = items.ToArray() };
    }

    public bool HasSameItems(WorkspaceScene other) => Id == other.Id && Name == other.Name && Items.SequenceEqual(other.Items);
}
