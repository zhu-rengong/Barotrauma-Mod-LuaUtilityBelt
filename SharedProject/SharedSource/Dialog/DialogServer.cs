using Barotrauma.Networking;

namespace LuaUtilityBelt;

public static class DialogServer
{
    public const int ClosedOption = -1;

    private const int MaxId = ushort.MaxValue;

    private static readonly Dictionary<int, PendingDialog> pending = [];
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
        text ??= "";
        options ??= [];
        sprite ??= "";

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

        if (!TryNextId(out int localId)) { return 0; }

        pending[localId] = new PendingDialog(null, options.Length);
        if (!DialogUi.Show(text, options, sprite, fadeToBlack, option => Complete(localId, option, null)))
        {
            pending.Remove(localId);
            return 0;
        }

        return localId;
#else
        if (client?.Connection is null) { return 0; }

        if (!TryNextId(out int id)) { return 0; }

        pending[id] = new PendingDialog(client, options.Length);
        PluginServices.Network.SendToClient(client, DialogNetHeader.Request, new DialogRequestData(id, text, options, sprite, fadeToBlack));
        return id;
#endif
    }

#if SERVER
    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Response)]
    public static void OnResponse(DialogResponseData data, Client client)
    {
        if (!pending.TryGetValue(data.Id, out PendingDialog entry)) { return; }

        if (entry.Client != client)
        {
            DebugConsole.AddWarning($"Discarded dialog response {data.Id} because it was sent by {Utils.ClientLogName(client)} instead of {DescribeOwner(entry.Client)}.");
            return;
        }

        Complete(data.Id, data.Option, client);
    }
#endif

    private static void Complete(int id, int option, Client? client)
    {
        if (!pending.Remove(id, out PendingDialog entry)) { return; }

        if (option != ClosedOption && (option < 0 || option >= entry.OptionCount))
        {
            DebugConsole.AddWarning($"Dialog response {id} reported an out of range option ({option}, options: {entry.OptionCount}). Reporting the dialog as dismissed.");
            option = ClosedOption;
        }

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
        foreach ((int id, PendingDialog entry) in pending)
        {
            if (entry.Client == client) { owned.Add(id); }
        }

        foreach (int id in owned)
        {
            Complete(id, ClosedOption, client);
        }
    }
#endif

    private static bool TryNextId(out int id)
    {
        for (int attempt = 0; attempt <= MaxId; attempt++)
        {
            lastId = lastId >= MaxId ? 1 : lastId + 1;
            if (!pending.ContainsKey(lastId))
            {
                id = lastId;
                return true;
            }
        }

        DebugConsole.ThrowError("Failed to allocate an id for a dialog prompt: all ids are in use.");
        id = 0;
        return false;
    }

#if SERVER
    private static string DescribeOwner(Client? client)
        => client is null ? "[local]" : Utils.ClientLogName(client);
#endif

    private readonly record struct PendingDialog(Client? Client, int OptionCount);
}
