using Barotrauma.Networking;

namespace LuaUtilityBelt;

public static class DialogServer
{
    public const int ClosedOption = -1;

    internal const int MaxId = ushort.MaxValue;

    internal const int MaxOptions = 256;

    private const double ResponseTimeout = 180.0;

    private const double SweepInterval = 1.0;

#if SERVER
    private const double OwnershipWarningInterval = 5.0;

    private static double lastOwnershipWarningTime = double.NegativeInfinity;
#endif

    private static double lastSweepTime;

    private static readonly Dictionary<int, PendingDialog> pending = [];
    private static readonly Queue<DialogResult> results = [];
    private static int lastId;

#if CLIENT
    private static bool warnedAboutMultiplayerPrompt;
#endif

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
            if (!warnedAboutMultiplayerPrompt)
            {
                warnedAboutMultiplayerPrompt = true;
                DebugConsole.AddWarning("Dialog prompts are requested on a multiplayer client, where only the server can show them. The request was ignored.");
            }
            return 0;
        }
#else
        if (client?.Connection is not { Status: NetworkConnectionStatus.Connected }) { return 0; }
        if (GameMain.Server is not { } server || !server.ConnectedClients.Contains(client)) { return 0; }
#endif

        if (!TryNormalize(text, options, out string normalizedText, out string[] normalizedOptions))
        {
            DebugConsole.AddWarning($"Dialog prompt rejected: {(options?.Length ?? 0)} options exceed the limit of {MaxOptions}.");
            return 0;
        }

        string normalizedSprite = sprite ?? string.Empty;

#if CLIENT
        if (!TryNextId(out int localId)) { return 0; }

        pending[localId] = new PendingDialog(null, normalizedOptions.Length, Timing.TotalTime + ResponseTimeout);
        if (!DialogUi.Show(normalizedText, normalizedOptions, normalizedSprite, fadeToBlack, option => Complete(localId, option, null)))
        {
            pending.Remove(localId);
            return 0;
        }

        return localId;
#else
        if (!TryNextId(out int id)) { return 0; }

        pending[id] = new PendingDialog(client, normalizedOptions.Length, Timing.TotalTime + ResponseTimeout);
        PluginServices.Network.SendToClient(client, DialogNetHeader.Request, new DialogRequestData(id, normalizedText, normalizedOptions, normalizedSprite, fadeToBlack));
        return id;
#endif
    }

    internal static bool TryNormalize(string? text, string[]? options,
        out string normalizedText, out string[] normalizedOptions)
    {
        normalizedText = text ?? string.Empty;
        normalizedOptions = options ?? [];

        return normalizedOptions.Length <= MaxOptions;
    }

#if SERVER
    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Response)]
    public static void OnResponse(DialogResponseData data, Client client)
    {
        if (!pending.TryGetValue(data.Id, out PendingDialog entry)) { return; }

        if (entry.Client != client)
        {
            if (Timing.TotalTime >= lastOwnershipWarningTime + OwnershipWarningInterval)
            {
                lastOwnershipWarningTime = Timing.TotalTime;
                DebugConsole.AddWarning($"Discarded dialog response {data.Id} because it was sent by {Utils.ClientLogName(client)} instead of {DescribeOwner(entry.Client)}.");
            }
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
            if (!pending.Remove(id, out PendingDialog entry)) { continue; }
            Emit(id, entry, ClosedOption, entry.Client);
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
        => client is null ? "[local]" : Utils.ClientLogName(client);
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

    private readonly record struct PendingDialog(Client? Client, int OptionCount, double Deadline);
}
