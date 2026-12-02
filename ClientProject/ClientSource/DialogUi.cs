namespace LuaUtilityBelt;

static class DialogUi
{
    private static readonly List<Dialog> closing = [];

    private static Dialog? current;
    private static GameScreen? fadeScreen;
    private static bool fadeApplied;
    private static bool initialized;

    public static void Init()
    {
        if (initialized) { return; }

        initialized = true;
        PluginServices.Hooks.RegisterHook<PluginRoundEndedDelegate>(OnRoundEnded);
        PluginServices.Hooks.RegisterHook<PluginGameModeAddToGUIUpdateListDelegate>(OnAddToGUIUpdateList);
        PluginServices.Hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    public static void Dispose()
    {
        ReleaseAll(notify: false);
        initialized = false;
    }

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Request)]
    public static void OnRequest(DialogRequestData data)
    {
        int id = data.Id;
        if (id < 1) { return; }

        DialogServer.Normalize(data.Text, data.Options, out string text, out string[] options);

        bool shown = Show(id, text, options, data.Sprite ?? string.Empty, data.FadeToBlack,
            option => SendResponse(id, option));

        if (!shown)
        {
            SendResponse(id, DialogServer.ClosedOption);
        }
    }

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Cancel)]
    public static void OnCancel(DialogCancelData data) => Cancel(data.Id);

    public static bool Show(int id, string text, string[] options, string sprite, bool fadeToBlack, Action<int> reply)
    {
        if (Screen.Selected is not GameScreen) { return false; }
        if (GameMain.GameSession?.GameMode is null) { return false; }
        if (GUI.InputBlockingMenuOpen || ConversationAction.IsDialogOpen) { return false; }

        Dismiss(DialogServer.ClosedOption);

        DialogView view = DialogView.Create(text, options, sprite);
        var dialog = new Dialog(id, view, fadeToBlack, reply);

        for (int i = 0; i < view.Buttons.Count; i++)
        {
            int option = view.IsDismissOnly ? DialogServer.ClosedOption : i;
            view.Buttons[i].UserData = option;
            view.Buttons[i].OnClicked += (_, _) =>
            {
                Accept(dialog, option);
                return true;
            };
        }

        current = dialog;
        SyncFadeToBlack();
        return true;
    }

    public static void Cancel(int id)
    {
        if (current is not { } dialog || dialog.Id != id) { return; }

        Dismiss(null);
    }

    private static void SendResponse(int id, int option)
        => PluginServices.Network.Send(DialogNetHeader.Response, new DialogResponseData(id, option));

    private static void OnRoundEnded(GameSession session) => ReleaseAll();

    private static void OnAddToGUIUpdateList(GameMode mode)
    {
        current?.View.MessageBox.AddToGUIUpdateList();

        foreach (Dialog dialog in closing)
        {
            if (dialog.View.Removed) { continue; }

            dialog.View.MessageBox.AddToGUIUpdateList();
        }
    }

    private static void OnPreUpdate(float deltaTime)
    {
        if (current is null && closing.Count == 0) { return; }

        if (Screen.Selected is not GameScreen || GUI.DisableHUD || ConversationAction.IsDialogOpen)
        {
            ReleaseAll();
            return;
        }

        if (current is { View.MessageBox.Closed: true } active)
        {
            current = null;
            active.View.DisableInput();
            closing.Add(active);
            active.Reply(DialogServer.ClosedOption);
            SyncFadeToBlack();
        }

        for (int i = closing.Count - 1; i >= 0; i--)
        {
            Dialog dialog = closing[i];

            if (!dialog.CloseRequested && Timing.TotalTime >= dialog.CloseAt)
            {
                dialog.CloseNow();
            }

            bool expired = Timing.TotalTime >= dialog.CloseAt + Dialog.LingerTimeout;
            if (!dialog.View.Removed && !expired) { continue; }

            dialog.View.Detach();
            closing.RemoveAt(i);
        }
    }

    private static void Accept(Dialog dialog, int option)
    {
        if (!dialog.AwaitingReply) { return; }

        dialog.View.Dim(option);
        dialog.View.DisableInput();
        closing.Add(dialog);

        if (ReferenceEquals(current, dialog))
        {
            current = null;
            SyncFadeToBlack();
        }

        dialog.Reply(option);
        dialog.ScheduleClose(Dialog.ConsumeDelay);
    }

    private static void Dismiss(int? option)
    {
        if (current is not { } dialog) { return; }

        current = null;
        dialog.View.DisableInput();
        closing.Add(dialog);

        if (option is { } selected)
        {
            dialog.Reply(selected);
            dialog.CloseNow();
        }
        else
        {
            dialog.Dismiss();
        }

        SyncFadeToBlack();
    }

    private static void ReleaseAll(bool notify = true)
    {
        Dismiss(notify ? DialogServer.ClosedOption : null);

        foreach (Dialog dialog in closing)
        {
            dialog.View.Detach();
        }

        closing.Clear();
        SyncFadeToBlack();
    }

    private static void SyncFadeToBlack()
    {
        if (current is not { FadeToBlack: true } || Screen.Selected is not GameScreen gameScreen)
        {
            ReleaseFade();
            return;
        }

        if (fadeScreen == gameScreen) { return; }

        ReleaseFade();

        fadeScreen = gameScreen;
        fadeApplied = !gameScreen.ForceFadeToBlack;
        gameScreen.ForceFadeToBlack = true;
    }

    private static void ReleaseFade()
    {
        if (fadeScreen is not { } gameScreen) { return; }

        if (fadeApplied)
        {
            gameScreen.ForceFadeToBlack = false;
        }

        fadeScreen = null;
        fadeApplied = false;
    }

    private sealed class Dialog(int id, DialogView view, bool fadeToBlack, Action<int> reply)
    {
        public const double ConsumeDelay = 0.6;

        public const double LingerTimeout = 5.0;

        private Action<int>? pendingReply = reply;

        public int Id { get; } = id;

        public DialogView View { get; } = view;

        public bool FadeToBlack { get; } = fadeToBlack;

        public bool AwaitingReply => pendingReply is not null;

        public bool CloseRequested { get; private set; }

        public double CloseAt { get; private set; }

        public bool Reply(int option)
        {
            if (pendingReply is not { } callback) { return false; }

            pendingReply = null;
            callback(option);
            return true;
        }

        public void ScheduleClose(double delay)
        {
            CloseAt = Timing.TotalTime + delay;
        }

        public void CloseNow()
        {
            CloseRequested = true;
            CloseAt = Timing.TotalTime;
            View.Close();
        }

        public void Dismiss()
        {
            pendingReply = null;
            CloseNow();
        }
    }
}
