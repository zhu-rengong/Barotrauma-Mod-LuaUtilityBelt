using Barotrauma.Networking;

namespace LuaUtilityBelt;

public static class DialogServer
{
    public const int ClosedOption = -1;

    private const double ResponseTimeout = 180.0;

    private const double WarningInterval = 5.0;

    private static readonly Queue<DialogResult> results = [];

    private static int lastId;

    public static void Init()
    {
        PluginServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
#if SERVER
        PluginServices.Hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
        PluginServices.Hooks.RegisterHook<PluginClientDisconnectedDelegate>(OnClientDisconnected);
#endif
    }

    public static DialogResult? Poll() => results.Count > 0 ? results.Dequeue() : null;

    public static int Show(Client? client, string? text, string[]? options, string? sprite, bool fadeToBlack)
    {
        string prompt = text ?? string.Empty;
        string[] choices = options ?? [];
        string icon = sprite ?? string.Empty;

#if CLIENT
        if (!GameMain.IsSingleplayer)
        {
            Warn("A dialog was requested on a multiplayer client, where only the server can show dialogs, so the request was ignored.");
            return 0;
        }

        int localId = NextId();
        return DialogUi.Show(localId, prompt, choices, icon, fadeToBlack, option => Complete(localId, option)) ? localId : 0;
#else
        if (client is null)
        {
            Warn("A dialog was requested without a client, so there was nobody to show it to.");
            return 0;
        }

        if (GameMain.Server?.ConnectedClients.Contains(client) != true)
        {
            Warn($"A dialog was requested for {client.Name}, who is not connected to this server.");
            return 0;
        }

        int id = NextId();
        pending[id] = new PendingDialog(client, choices.Length, Timing.TotalTime + ResponseTimeout);
        PluginServices.Network.SendToClient(client, DialogNetHeader.Request, new DialogRequestData(id, prompt, choices, icon, fadeToBlack));
        return id;
#endif
    }

    public static bool Cancel(int id)
    {
#if CLIENT
        if (!DialogUi.Cancel(id)) { return false; }
#else
        if (!pending.TryGetValue(id, out PendingDialog entry)) { return false; }

        PluginServices.Network.SendToClient(entry.Client, DialogNetHeader.Cancel, new DialogCancelData(id));
#endif

        Complete(id, ClosedOption);
        return true;
    }

#if CLIENT
    private static void Complete(int id, int option) => results.Enqueue(new DialogResult(id, option, null));

    private static void OnRoundEnded(GameSession session) => results.Clear();
#else
    private static readonly Dictionary<int, PendingDialog> pending = [];

    private static double lastWarningTime = double.NegativeInfinity;

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Response)]
    public static void OnResponse(DialogResponseData data, Client client)
    {
        if (!pending.TryGetValue(data.Id, out PendingDialog entry)) { return; }

        if (entry.Client != client)
        {
            WarnThrottled($"Discarded dialog response {data.Id} because {client.Name} sent it instead of {entry.Client.Name}.");
            return;
        }

        Complete(data.Id, data.Option);
    }

    private static void Complete(int id, int option)
    {
        if (!pending.Remove(id, out PendingDialog entry)) { return; }

        if (option != ClosedOption && (option < 0 || option >= entry.OptionCount))
        {
            WarnThrottled($"Dialog {id} reported option {option}, but it only has {entry.OptionCount} options, so it was reported as dismissed.");
            option = ClosedOption;
        }

        results.Enqueue(new DialogResult(id, option, entry.Client));
    }

    private static void OnRoundEnded(GameSession session)
    {
        pending.Clear();
        results.Clear();
    }

    private static void OnPreUpdate(float deltaTime)
    {
        if (pending.Count == 0) { return; }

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

    private static void OnClientDisconnected(Client client)
    {
        List<int> owned = [];
        foreach ((int id, PendingDialog entry) in pending)
        {
            if (entry.Client == client) { owned.Add(id); }
        }

        foreach (int id in owned)
        {
            Complete(id, ClosedOption);
        }
    }

    private static void WarnThrottled(string message)
    {
        if (Timing.TotalTime < lastWarningTime + WarningInterval) { return; }

        lastWarningTime = Timing.TotalTime;
        Warn(message);
    }

    private readonly record struct PendingDialog(Client Client, int OptionCount, double Deadline);
#endif

    private static int NextId() => lastId = lastId == int.MaxValue ? 1 : lastId + 1;

    private static void Warn(string message) => DebugConsole.AddWarning(message);
}
