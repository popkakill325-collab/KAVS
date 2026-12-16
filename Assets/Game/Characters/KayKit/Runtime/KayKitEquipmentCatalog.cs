using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class KayKitEquipmentCatalogFile
{
    public int schemaVersion;
    public string pack;
    public KayKitEquipmentItem[] items;
}

[Serializable]
public sealed class KayKitEquipmentItem
{
    public string id;
    public string displayName;
    public string model;
    public string category;
    public string subtype;
    public string handMode;
    public string profile;
    public string[] attack;
    public string[] block;
    public string[] aim;
    public string[] draw;
    public string[] reload;
    public string[] fire;
    public string[] use;
    public string[] throwActions;
    public string[] toolAction;
    public string notes;
}

/// <summary>
/// Read-only runtime lookup for stable KayKit item IDs and their matching animation clips.
/// </summary>
public static class KayKitEquipmentCatalog
{
    private const string ResourceName = "KayKitEquipmentCatalog";
    private static Dictionary<string, KayKitEquipmentItem> byId;

    private static void EnsureLoaded()
    {
        if (byId != null) return;

        byId = new Dictionary<string, KayKitEquipmentItem>(StringComparer.OrdinalIgnoreCase);
        TextAsset json = Resources.Load<TextAsset>(ResourceName);
        if (json == null)
        {
            Debug.LogError($"Missing Resources/{ResourceName}.json");
            return;
        }

        KayKitEquipmentCatalogFile catalog =
            JsonUtility.FromJson<KayKitEquipmentCatalogFile>(json.text);
        if (catalog == null || catalog.items == null) return;

        foreach (KayKitEquipmentItem item in catalog.items)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.id)) continue;
            if (!byId.ContainsKey(item.id)) byId.Add(item.id, item);
            else Debug.LogWarning($"Duplicate KayKit equipment ID: {item.id}");
        }
    }

    public static bool TryGet(string itemId, out KayKitEquipmentItem item)
    {
        EnsureLoaded();
        if (byId != null && byId.TryGetValue(itemId ?? string.Empty, out item)) return true;
        item = null;
        return false;
    }

    public static string[] GetAnimations(string itemId, string action)
    {
        if (!TryGet(itemId, out KayKitEquipmentItem item)) return Array.Empty<string>();

        switch ((action ?? string.Empty).Trim().ToLowerInvariant())
        {
            case "attack": return item.attack ?? Array.Empty<string>();
            case "block": return item.block ?? Array.Empty<string>();
            case "aim": return item.aim ?? Array.Empty<string>();
            case "draw": return item.draw ?? Array.Empty<string>();
            case "reload": return item.reload ?? Array.Empty<string>();
            case "fire": return item.fire ?? Array.Empty<string>();
            case "use": return item.use ?? Array.Empty<string>();
            case "throw": return item.throwActions ?? Array.Empty<string>();
            case "tool": return item.toolAction ?? Array.Empty<string>();
            default: return Array.Empty<string>();
        }
    }
}
