using Barotrauma.Networking;

namespace LuaUtilityBelt;

public static class DialogServer
{
    public const int ClosedOption = -1;

    internal const int MaxOptions = 64;

    internal const int MaxId = ushort.MaxValue;

    private const int MaxQueuedResults = 256;

    private const double ResponseTimeout = 180.0;

    private const double SweepInterval = 1.0;

    private const double WarningInterval = 5.0;

    private static readonly Dictionary<int, PendingDialog> pending = [];
    private static readonly Queue<DialogResult> results = [];
    private static int lastId;

    private static double lastSweepTime;

    private static double lastWarningTime = double.NegativeInfinity;

    public static void Init()
    {
        PluginServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        PluginServices.Hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
#if SERVER
        PluginServices.Hooks.RegisterHook<PluginClientDisconnectedDelegate>(OnClientDisconnected);
#endif
    }

    public static DialogResult? Poll()
        => results.Count > 0 ? results.Dequeue() : null;

    public static int Show(Client? client, string? text, string[]? options, string? sprite, bool fadeToBlack)
    {
#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            WarnThrottled("Dialog prompts are requested on a multiplayer client, where only the server can show them. The request was ignored.");
            return 0;
        }
#else
        if (client is null)
        {
            Warn("A dialog prompt was requested without a client, so there is nobody to show it to.");
            return 0;
        }

        if (client.Connection is not { Status: NetworkConnectionStatus.Connected })
        {
            Warn($"A dialog prompt was requested for {client.Name}, who is not connected.");
            return 0;
        }

        if (GameMain.Server is not { } server || !server.ConnectedClients.Contains(client))
        {
            Warn($"A dialog prompt was requested for {client.Name}, who is not a connected client of this server.");
            return 0;
        }
#endif

        Normalize(text, options, out string normalizedText, out string[] normalizedOptions);
        string normalizedSprite = sprite ?? string.Empty;

        if (!TryNextId(out int id)) { return 0; }

#if CLIENT
        pending[id] = new PendingDialog(null, normalizedOptions.Length, Timing.TotalTime + ResponseTimeout);

        if (!DialogUi.Show(id, normalizedText, normalizedOptions, normalizedSprite, fadeToBlack, option => Complete(id, option, null)))
        {
            pending.Remove(id);
            return 0;
        }
#else
        pending[id] = new PendingDialog(client, normalizedOptions.Length, Timing.TotalTime + ResponseTimeout);
        PluginServices.Network.SendToClient(client, DialogNetHeader.Request, new DialogRequestData(id, normalizedText, normalizedOptions, normalizedSprite, fadeToBlack));
#endif

        return id;
    }

    public static bool Cancel(int id)
    {
        if (!pending.Remove(id, out PendingDialog entry)) { return false; }

#if CLIENT
        DialogUi.Cancel(id);
#else
        if (entry.Client is { } client)
        {
            PluginServices.Network.SendToClient(client, DialogNetHeader.Cancel, new DialogCancelData(id));
        }
#endif

        Emit(id, entry, ClosedOption, entry.Client);
        return true;
    }

    internal static void Normalize(string? text, string[]? options,
        out string normalizedText, out string[] normalizedOptions)
    {
        normalizedText = text ?? string.Empty;

        if (options is null || options.Length <= MaxOptions)
        {
            normalizedOptions = options ?? [];
            return;
        }

        WarnThrottled($"A dialog prompt was created with {options.Length} options, only the first {MaxOptions} are used.");
        normalizedOptions = options[..MaxOptions];
    }

#if SERVER
    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Response)]
    public static void OnResponse(DialogResponseData data, Client client)
    {
        if (!pending.TryGetValue(data.Id, out PendingDialog entry)) { return; }

        if (entry.Client != client)
        {
            WarnThrottled($"Discarded dialog response {data.Id} because it was sent by {client.Name} instead of {DescribeOwner(entry.Client)}.");
            return;
        }

        Complete(data.Id, data.Option, client);
    }
#endif

    private static void Complete(int id, int option, Client? client)
    {
        if (!pending.Remove(id, out PendingDialog entry)) { return; }

        Emit(id, entry, option, client);
    }

    private static void Emit(int id, PendingDialog entry, int option, Client? client)
    {
        if (option != ClosedOption && (option < 0 || option >= entry.OptionCount))
        {
            Warn($"Dialog response {id} reported an out of range option ({option}, options: {entry.OptionCount}). Reporting the dialog as dismissed.");
            option = ClosedOption;
        }

        if (results.Count >= MaxQueuedResults)
        {
            results.Dequeue();
            WarnThrottled($"More than {MaxQueuedResults} dialog results are waiting to be polled, the oldest one was dropped.");
        }

        results.Enqueue(new DialogResult(id, option, client));
    }

    private static void OnRoundEnded(GameSession session)
    {
        pending.Clear();
        results.Clear();
    }

    private static void OnPreUpdate(float deltaTime)
    {
        if (pending.Count == 0) { return; }
        if (Timing.TotalTime < lastSweepTime + SweepInterval) { return; }

        lastSweepTime = Timing.TotalTime;

        List<int> expired = [];
        foreach ((int id, PendingDialog entry) in pending)
        {
            if (Timing.TotalTime >= entry.Deadline) { expired.Add(id); }
        }

        foreach (int id in expired)
        {
            Cancel(id);
        }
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

    private static string DescribeOwner(Client? client)
        => client?.Name ?? "[local]";
#endif

    private static void Warn(string message) => DebugConsole.AddWarning(message);

    private static void WarnThrottled(string message)
    {
        if (Timing.TotalTime < lastWarningTime + WarningInterval) { return; }

        lastWarningTime = Timing.TotalTime;
        DebugConsole.AddWarning(message);
    }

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

    private readonly record struct PendingDialog(Client? Client, int OptionCount, double Deadline);
}
