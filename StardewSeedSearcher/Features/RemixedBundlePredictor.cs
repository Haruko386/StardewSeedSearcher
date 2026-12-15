using StardewSeedSearcher.Core;
using StardewSeedSearcher.Data;

namespace StardewSeedSearcher.Features;

public sealed record RemixedBundleCondition(string RoomId, string BundleId, string[]? ItemIds);

internal sealed class RemixedBundlePredictor : ISearchFeature
{
    private readonly Dictionary<(int Room, string Bundle), HashSet<string>> _conditions;
    private readonly int _lastRoom;

    private RemixedBundlePredictor(Dictionary<(int Room, string Bundle), HashSet<string>> conditions)
    {
        _conditions = conditions;
        _lastRoom = conditions.Keys.Max(key => key.Room);
    }

    public string Name => "混合献祭";
    public bool IsEnabled { get; set; } = true;

    public static bool TryCreate(IEnumerable<RemixedBundleCondition?> conditions, out RemixedBundlePredictor? predictor)
    {
        predictor = null;
        var filters = new Dictionary<(int Room, string Bundle), HashSet<string>>();
        var rooms = RemixedBundleData.Instance.Rooms;
        foreach (var condition in conditions)
        {
            if (condition is null)
                return false;

            int roomIndex = Array.FindIndex(rooms, room => room.Id == condition.RoomId);
            if (roomIndex < 0)
                return false;

            var bundle = rooms[roomIndex].Definitions.FirstOrDefault(bundle => bundle.Id == condition.BundleId);
            if (bundle is null)
                return false;

            var possibleItems = bundle.ItemSlots.SelectMany(slot => slot.Choices).Select(item => item.Id).ToHashSet();
            if (condition.ItemIds is { } itemIds && !itemIds.All(possibleItems.Contains))
                return false;

            var key = (roomIndex, bundle.Id);
            if (!filters.TryGetValue(key, out var selectedItems))
                filters[key] = selectedItems = new HashSet<string>(StringComparer.Ordinal);
            selectedItems.UnionWith(condition.ItemIds ?? []);
        }

        if (filters.Count > 0)
            predictor = new RemixedBundlePredictor(filters);
        return true;
    }

    public int EstimateCost(bool useLegacyRandom) => 10 * (_lastRoom + 1);

    public bool Check(int gameID, bool useLegacyRandom)
    {
        int remaining = _conditions.Count;
        foreach (var bundle in Generate(gameID, useLegacyRandom))
        {
            if (!_conditions.TryGetValue((bundle.Room, bundle.Definition.Id), out var requiredItems))
                continue;

            foreach (string id in requiredItems)
            {
                if (!bundle.Items.Exists(item => item.Id == id))
                    return false;
            }

            if (--remaining == 0)
                return true;
        }

        return false;
    }

    public object[] GetDetails(int gameID, bool useLegacyRandom)
    {
        var catalog = RemixedBundleData.Instance;
        return Generate(gameID, useLegacyRandom)
            .Where(bundle => _conditions.ContainsKey((bundle.Room, bundle.Definition.Id)))
            .Select(bundle => new
            {
                room = catalog.Rooms[bundle.Room].Name,
                slot = bundle.Key,
                name = bundle.Definition.Name,
                required = bundle.Definition.Required < 0 ? bundle.Items.Count : bundle.Definition.Required,
                items = bundle.Items.Select(item => new
                {
                    id = item.Id, name = catalog.ItemNames[item.Id], quantity = item.Quantity, quality = item.Quality
                }).ToArray()
            }).ToArray();
    }

    private IEnumerable<GeneratedBundle> Generate(int gameID, bool useLegacyRandom)
    {
        // 游戏以存档 ID × 9 创建随机序列，所有房间共用这条序列。
        int bundleSeed = (int)((long)gameID * 9 % int.MaxValue);
        var random = new Random(HashHelper.GetRandomSeed(bundleSeed, 0, 0, 0, 0, useLegacyRandom));
        var rooms = RemixedBundleData.Instance.Rooms;
        for (int roomIndex = 0; roomIndex <= _lastRoom; roomIndex++)
        {
            var room = rooms[roomIndex];
            foreach (var definition in SelectRoomBundles(room, random))
            {
                yield return new GeneratedBundle(
                    roomIndex, room.Keys[definition.Slot], definition.Bundle, RollItems(definition.Bundle, random));
            }
        }
    }

    private static List<(int Slot, RemixedBundleDefinition Bundle)> SelectRoomBundles(RemixedBundleRoom room, Random random)
    {
        var selected = new List<(int Slot, RemixedBundleDefinition Bundle)>(room.Keys.Length);
        var filledSlots = new bool[room.Keys.Length];
        if (room.Sets.Length > 0)
        {
            int setIndex = room.FixedBundles ? 0 : random.Next(room.Sets.Length);
            foreach (var bundle in room.Sets[setIndex])
            {
                selected.Add((bundle.Slot, bundle));
                filledSlots[bundle.Slot] = true;
            }
        }

        var pool = room.Pool.ToList();
        var candidates = new List<int>(pool.Count);
        for (int slot = 0; slot < filledSlots.Length; slot++)
        {
            if (filledSlots[slot])
                continue;

            candidates.Clear();
            for (int index = 0; index < pool.Count; index++)
            {
                if (pool[index].Slot == slot)
                    candidates.Add(index);
            }
            if (candidates.Count == 0)
            {
                for (int index = 0; index < pool.Count; index++)
                {
                    if (pool[index].Slot == -1)
                        candidates.Add(index);
                }
            }
            if (candidates.Count == 0)
                continue;

            int chosen = candidates[random.Next(candidates.Count)];
            selected.Add((slot, pool[chosen]));
            pool.RemoveAt(chosen);
        }

        // 按选择顺序抽取包内物品，保留游戏的随机数调用顺序。
        return selected;
    }

    private static List<RemixedBundleItem> RollItems(RemixedBundleDefinition bundle, Random random)
    {
        // 游戏从右向左解析随机选项，包括只有一个选项的标签。
        var items = bundle.ItemSlots.Select(slot => slot.Choices[0]).ToList();
        for (int index = bundle.ItemSlots.Length - 1; index >= 0; index--)
        {
            var slot = bundle.ItemSlots[index];
            if (slot.Random)
                items[index] = slot.Choices[random.Next(slot.Choices.Length)];
        }
        while (bundle.Pick >= 0 && items.Count > bundle.Pick)
            items.RemoveAt(random.Next(items.Count));

        return items;
    }

    private sealed record GeneratedBundle(
        int Room, int Key, RemixedBundleDefinition Definition, List<RemixedBundleItem> Items);
}
