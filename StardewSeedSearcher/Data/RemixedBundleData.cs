using System.Text.Json;

namespace StardewSeedSearcher.Data;

internal sealed record RemixedBundleItem(string Id, int Quantity, int Quality);
internal sealed record RemixedBundleItemSlot(bool Random, RemixedBundleItem[] Choices);
internal sealed record RemixedBundleDefinition(
    string Id, string Name, int Slot, int Pick, int Required, RemixedBundleItemSlot[] ItemSlots);

internal sealed record RemixedBundleRoom(
    string Id, string Name, int[] Keys, bool FixedBundles, RemixedBundleDefinition[][] Sets, RemixedBundleDefinition[] Pool)
{
    public IEnumerable<RemixedBundleDefinition> Definitions => Sets.SelectMany(set => set).Concat(Pool);
}

internal sealed record RemixedBundleData(RemixedBundleRoom[] Rooms, Dictionary<string, string> ItemNames)
{
    public static RemixedBundleData Instance { get; } = Load();

    private static RemixedBundleData Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Data", "RemixedBundles.json");
        using var stream = File.OpenRead(path);
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        return JsonSerializer.Deserialize<RemixedBundleData>(stream, options)
            ?? throw new InvalidDataException("无法读取混合献祭数据。");
    }

    public object GetCatalog() => Rooms.Select(room => new
    {
        id = room.Id,
        name = room.Name,
        bundles = room.Definitions.DistinctBy(bundle => bundle.Id).Select(bundle => new
        {
            id = bundle.Id,
            name = bundle.Name,
            items = bundle.ItemSlots.SelectMany(slot => slot.Choices).Select(item => item.Id).Distinct()
                .Select(id => new { id, name = ItemNames[id] })
        })
    });
}
