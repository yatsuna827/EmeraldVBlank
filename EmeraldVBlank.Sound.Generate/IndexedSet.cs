namespace EmeraldVBlank.Sound.Generate;

sealed class IndexedSet<T>(Func<T, string> getKey)
{
    private readonly List<T> _items = [];
    private readonly Dictionary<string, int> _indexes = [];

    public IReadOnlyList<T> Items => _items;

    public int GetIndex(T item)
    {
        var key = getKey(item);
        if (_indexes.TryGetValue(key, out var index)) return index;

        _items.Add(item);
        return _indexes[key] = _items.Count - 1;
    }
}
