namespace LuaUtilityBelt;

static class DialogUi
{
    private static readonly List<Dialog> closing = [];

    private static Dialog? current;
    private static bool fadeOwned;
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
        ReleaseAll();
        initialized = false;
    }

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Request)]
    public static void OnRequest(DialogRequestData data)
    {
        int id = data.Id;
        if (id < 1) { return; }

        if (!DialogServer.TryNormalize(data.Text, data.Options, data.Sprite,
            out string text, out string[] options, out string sprite))
        {
            SendResponse(id, DialogServer.ClosedOption);
            return;
        }

        bool shown = Show(text, options, sprite, data.FadeToBlack, option => SendResponse(id, option));

        if (!shown)
        {
            SendResponse(id, DialogServer.ClosedOption);
        }
    }

    private static void SendResponse(int id, int option)
        => PluginServices.Network.Send(DialogNetHeader.Response, new DialogResponseData(id, option));

    public static bool Show(string text, string[] options, string sprite, bool fadeToBlack, Action<int> reply)
    {
        if (Screen.Selected is not GameScreen) { return false; }

        DismissCurrent();

        DialogView view = DialogView.Create(text, options, sprite);
        var dialog = new Dialog(view, fadeToBlack, reply);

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

    public static void CloseAll()
    {
        if (current is { } active)
        {
            current = null;
            active.View.DisableInput();
            closing.Add(active);
            active.Dismiss();
        }

        foreach (Dialog dialog in closing)
        {
            dialog.Dismiss();
        }

        SyncFadeToBlack();
    }

    private static void ReleaseAll()
    {
        current?.View.DisableInput();
        current?.View.Detach();
        current = null;

        foreach (Dialog dialog in closing)
        {
            dialog.View.Detach();
        }

        closing.Clear();
        SyncFadeToBlack();
    }

    private static void OnRoundEnded(GameSession session) => CloseAll();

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

        if (Screen.Selected is not GameScreen)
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

    private static void DismissCurrent()
    {
        if (current is not { } dialog) { return; }

        current = null;
        dialog.View.DisableInput();
        closing.Add(dialog);
        dialog.Reply(DialogServer.ClosedOption);
        dialog.CloseNow();
        SyncFadeToBlack();
    }

    private static void SyncFadeToBlack()
    {
        if ((Screen.Selected as GameScreen ?? GameMain.GameScreen) is not { } gameScreen) { return; }

        if (current is { FadeToBlack: true })
        {
            gameScreen.ForceFadeToBlack = true;
            fadeOwned = true;
        }
        else if (fadeOwned)
        {
            gameScreen.ForceFadeToBlack = false;
            fadeOwned = false;
        }
    }

    private sealed class Dialog(DialogView view, bool fadeToBlack, Action<int> reply)
    {
        public const double ConsumeDelay = 0.6;

        public const double LingerTimeout = 5.0;

        private Action<int>? pendingReply = reply;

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
