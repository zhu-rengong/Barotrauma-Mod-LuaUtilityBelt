using Barotrauma.Networking;

namespace LuaUtilityBelt;

public sealed class DialogResult(int id, int option, Client? client)
{
    public int Id { get; } = id;

    public int Option { get; } = option;

    public Client? Client { get; } = client;
}
