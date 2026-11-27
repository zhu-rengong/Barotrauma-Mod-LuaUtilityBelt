using Barotrauma.Items.Components;
using Barotrauma.Networking;

namespace LuaUtilityBelt;

static class Utils
{
    public static ItemComponent? GetComponent(Item item, string name, int lidx = 1)
    {
        int i = 0;
        foreach (var itemComponent in item.Components)
        {
            if (string.Equals(itemComponent.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                if (++i == lidx)
                {
                    return itemComponent;
                }
            }
        }
        return null;
    }

    public static bool TrySetValue(SerializableProperty serializableProperty, object parentObject, string value) =>
        serializableProperty.TrySetValue(parentObject, value);

    public static bool IsEditable(SerializableProperty serializableProperty) =>
        serializableProperty.Attributes.OfType<Editable>().Any();

    public static object? SelectDynValueWeightedRandom(IList<object> objects, IList<float> weights) =>
        ToolBox.SelectWeightedRandom(objects, weights, Rand.RandSync.Unsynced);

    public static void Equip(Character character, Item item, List<InvSlotType>? allowedSlots = null)
    {
        var inventory = character.Inventory;
        if (inventory == null) { return; }

        allowedSlots ??= (
            item.GetComponents<Pickable>().Count() > 1
                ? (
                    item.GetComponent<Holdable>()?.AllowedSlots
                    ?? item.GetComponent<Wearable>()?.AllowedSlots
                    ?? item.GetComponent<Pickable>().AllowedSlots
                ).ToList()
                : item.AllowedSlots.ToList()
        );

        allowedSlots.Remove(InvSlotType.Any);
        inventory.TryPutItem(item, null, allowedSlots);
    }

    public static string ClientLogName(Client client, string? name = null) =>
        NetworkMember.ClientLogName(client, name);
}
