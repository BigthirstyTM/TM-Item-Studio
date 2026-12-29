namespace TM_Item_Studio.Models;

// GBX.NET 2.5.3 retains tag order and duplicate keys instead of using a dictionary.
internal static class ItemVariantTags
{
    public static bool TryGetValue(this List<KeyValuePair<string, string>> tags, string key, out string value)
    {
        foreach (var pair in tags)
            if (pair.Key == key) { value = pair.Value; return true; }
        value = default!;
        return false;
    }

    public static string? GetValueOrDefault(this List<KeyValuePair<string, string>> tags, string key)
        => tags.TryGetValue(key, out var value) ? value : null;

    public static bool ContainsKey(this List<KeyValuePair<string, string>> tags, string key)
        => tags.Any(pair => pair.Key == key);

    public static void SetTag(this List<KeyValuePair<string, string>> tags, string key, string value)
    {
        var found = false;
        for (var i = 0; i < tags.Count; i++)
            if (tags[i].Key == key) { tags[i] = new(key, value); found = true; }
        if (!found) tags.Add(new(key, value));
    }

    public static void RemoveTag(this List<KeyValuePair<string, string>> tags, string key)
        => tags.RemoveAll(pair => pair.Key == key);
}
