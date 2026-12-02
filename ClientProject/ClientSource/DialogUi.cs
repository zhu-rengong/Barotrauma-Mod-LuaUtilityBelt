namespace LuaUtilityBelt;

static class DialogUi
{
    private const double RevealTime = 0.6;

    private static readonly List<Dialog> closing = [];

    private static Dialog? current;
    private static GameScreen? fadedScreen;
    private static bool fadeOwned;

    public static void Init()
    {
        PluginServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        PluginServices.Hooks.RegisterHook<PluginGameModeAddToGUIUpdateListDelegate>(OnAddToGUIUpdateList);
        PluginServices.Hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    public static void Dispose() => ReleaseAll(notify: false);

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Request)]
    public static void OnRequest(DialogRequestData data)
    {
        if (data.Id < 1) { return; }

        if (!Show(data.Id, data.Text, data.Options, data.Sprite, data.FadeToBlack, option => SendResponse(data.Id, option)))
        {
            SendResponse(data.Id, DialogServer.ClosedOption);
        }
    }

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Cancel)]
    public static void OnCancel(DialogCancelData data) => Cancel(data.Id);

    public static bool Show(int id, string text, string[] options, string sprite, bool fadeToBlack, Action<int> reply)
    {
        if (Screen.Selected is not GameScreen || GameMain.GameSession?.GameMode is null) { return false; }
        if (GUI.InputBlockingMenuOpen || ConversationAction.IsDialogOpen) { return false; }

        DismissCurrent();

        var dialog = new Dialog(id, DialogView.Create(text, options, sprite), fadeToBlack, reply);
        dialog.View.Bind((button, option) => Choose(dialog, button, option));

        current = dialog;
        SyncFade();
        return true;
    }

    public static bool Cancel(int id)
    {
        if (current is not { } dialog || dialog.Id != id) { return false; }

        current = null;
        Retire(dialog, 0.0);
        SyncFade();
        return true;
    }

    private static void SendResponse(int id, int option)
        => PluginServices.Network.Send(DialogNetHeader.Response, new DialogResponseData(id, option));

    private static void OnRoundEnded(GameSession session) => ReleaseAll(notify: false);

    private static void OnAddToGUIUpdateList(GameMode mode)
    {
        current?.View.AddToGUIUpdateList();

        foreach (Dialog dialog in closing)
        {
            if (dialog.View.Removed) { continue; }

            dialog.View.AddToGUIUpdateList();
        }
    }

    private static void OnPreUpdate(float deltaTime)
    {
        if (current is null && closing.Count == 0) { return; }

        if (Screen.Selected is not GameScreen || GUI.DisableHUD || ConversationAction.IsDialogOpen)
        {
            ReleaseAll(notify: true);
            return;
        }

        if (current is { View.Closed: true })
        {
            DismissCurrent();
        }

        for (int i = closing.Count - 1; i >= 0; i--)
        {
            Dialog dialog = closing[i];
            dialog.CloseIfDue();

            if (!dialog.View.Removed) { continue; }

            dialog.View.Detach();
            closing.RemoveAt(i);
        }
    }

    private static void Choose(Dialog dialog, GUIButton button, int option)
    {
        if (!ReferenceEquals(current, dialog)) { return; }

        current = null;
        dialog.View.Dim(button);
        dialog.Reply(option);
        Retire(dialog, RevealTime);
        SyncFade();
    }

    private static void DismissCurrent()
    {
        if (current is not { } dialog) { return; }

        current = null;
        dialog.Reply(DialogServer.ClosedOption);
        Retire(dialog, 0.0);
        SyncFade();
    }

    private static void Retire(Dialog dialog, double delay)
    {
        dialog.View.DisableInput();
        dialog.CloseAfter(delay);
        closing.Add(dialog);
    }

    private static void ReleaseAll(bool notify)
    {
        if (current is { } dialog)
        {
            current = null;

            if (notify)
            {
                dialog.Reply(DialogServer.ClosedOption);
            }

            dialog.View.Detach();
        }

        foreach (Dialog retired in closing)
        {
            retired.View.Detach();
        }

        closing.Clear();
        SyncFade();
    }

    private static void SyncFade()
    {
        GameScreen? target = current is { FadeToBlack: true } ? Screen.Selected as GameScreen : null;

        if (target == fadedScreen) { return; }

        if (fadeOwned)
        {
            fadedScreen!.ForceFadeToBlack = false;
        }

        fadedScreen = target;
        fadeOwned = target is { ForceFadeToBlack: false };

        if (fadeOwned)
        {
            target!.ForceFadeToBlack = true;
        }
    }

    private sealed class Dialog(int id, DialogView view, bool fadeToBlack, Action<int> reply)
    {
        private double? closeAt;

        public int Id { get; } = id;

        public DialogView View { get; } = view;

        public bool FadeToBlack { get; } = fadeToBlack;

        public void Reply(int option) => reply(option);

        public void CloseAfter(double delay)
        {
            if (delay <= 0.0)
            {
                View.Close();
                return;
            }

            closeAt = Timing.TotalTime + delay;
        }

        public void CloseIfDue()
        {
            if (closeAt is not { } at || Timing.TotalTime < at) { return; }

            closeAt = null;
            View.Close();
        }
    }
}
