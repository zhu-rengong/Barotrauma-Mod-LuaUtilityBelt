using Barotrauma.Networking;

namespace LuaUtilityBelt;

public static class DialogServer
{
    public const int ClosedOption = -1;

    private const int MaxId = ushort.MaxValue;

    private static readonly Dictionary<int, (Client? Client, int OptionCount)> pending = [];
    private static readonly Queue<DialogResult> results = [];
    private static int lastId;

#if CLIENT
    private static bool warnedAboutMultiplayerPrompt;
#endif

    public static void Init()
    {
        PluginServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
#if SERVER
        PluginServices.Hooks.RegisterHook<PluginClientDisconnectedDelegate>(OnClientDisconnected);
#endif
    }

    public static DialogResult? Poll()
        => results.Count > 0 ? results.Dequeue() : null;

    public static int Show(Client? client, string text, string[] options, string sprite, bool fadeToBlack)
    {
        options ??= [];
        sprite ??= "";
        text ??= "";

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            if (!warnedAboutMultiplayerPrompt)
            {
                warnedAboutMultiplayerPrompt = true;
                DebugConsole.AddWarning("Dialog prompts are requested on a multiplayer client, where only the server can show them. The request was ignored.");
            }
            return 0;
        }

        if (Screen.Selected is not GameScreen) { return 0; }

        int localId = NextId();
        pending[localId] = (null, options.Length);
        int capturedId = localId;
        DialogUi.Show(text, options, sprite, fadeToBlack, option => Complete(capturedId, option, null));
        return localId;
#else
        if (client?.Connection is null) { return 0; }

        int id = NextId();
        pending[id] = (client, options.Length);
        PluginServices.Network.SendToClient(client, DialogNetHeader.Request, new DialogRequestData(id, text, options, sprite, fadeToBlack));
        return id;
#endif
    }

#if SERVER
    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Response)]
    public static void OnResponse(DialogResponseData data, Client client)
    {
        if (!pending.TryGetValue(data.Id, out (Client? Client, int OptionCount) entry)) { return; }

        if (entry.Client != client)
        {
            DebugConsole.AddWarning($"Discarded dialog response {data.Id} because it was sent by {ClientLogName(client)} instead of {ClientLogName(entry.Client)}.");
            return;
        }

        Complete(data.Id, data.Option, client);
    }
#endif

    private static void Complete(int id, int option, Client? client)
    {
        if (!pending.TryGetValue(id, out (Client? Client, int OptionCount) entry)) { return; }

        if (option != ClosedOption && (option < 0 || option >= entry.OptionCount))
        {
            DebugConsole.AddWarning($"Discarded dialog response {id} with an out of range option ({option}, options: {entry.OptionCount}).");
            return;
        }

        pending.Remove(id);
        results.Enqueue(new DialogResult(id, option, client));
    }

    private static void OnRoundEnded(GameSession session)
    {
        pending.Clear();
        results.Clear();
    }

#if SERVER
    private static void OnClientDisconnected(Client client)
    {
        List<int> owned = [];
        foreach ((int id, (Client? Client, int OptionCount) entry) in pending)
        {
            if (entry.Client == client) { owned.Add(id); }
        }

        foreach (int id in owned)
        {
            pending.Remove(id);
            results.Enqueue(new DialogResult(id, ClosedOption, client));
        }
    }
#endif

    private static int NextId()
    {
        for (int attempt = 0; attempt <= MaxId; attempt++)
        {
            lastId = lastId >= MaxId ? 1 : lastId + 1;
            if (!pending.ContainsKey(lastId)) { return lastId; }
        }

        DebugConsole.ThrowError("Failed to allocate an id for a dialog prompt: all ids are in use.");
        return 0;
    }

#if SERVER
    private static string ClientLogName(Client? client)
        => client is null ? "[null]" : NetworkMember.ClientLogName(client) ?? client.Name ?? "[unknown]";
#endif
}
