using Barotrauma.Extensions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace LuaUtilityBelt;

static class DialogUi
{
    private static readonly Vector2 DialogRelativeSize = new(0.3f, 0.33f);
    private static readonly Point DialogMinSize = new(512, 256);

    private static readonly HashSet<GUIMessageBox> fading = [];

    private static Panel? current;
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
        CloseAll();
        initialized = false;
    }

    [NetworkHandler<DialogNetHeader>(DialogNetHeader.Request)]
    public static void OnRequest(DialogRequestData data)
    {
        int id = data.Id;
        Show(data.Text, data.Options, data.Sprite, data.FadeToBlack,
            option => PluginServices.Network.Send(DialogNetHeader.Response, new DialogResponseData(id, option)));
    }

    public static void Show(string? text, string[]? options, string? sprite, bool fadeToBlack, Action<int> reply)
    {
        SupersedeCurrent();

        if (Screen.Selected is not GameScreen)
        {
            reply(DialogServer.ClosedOption);
            return;
        }

        string body = text ?? string.Empty;
        string[] optionLabels = options ?? [];
        bool isDismissOnly = optionLabels.Length == 0;
        if (isDismissOnly)
        {
            optionLabels = [TextManager.Get("Close").Fallback("Close").Value];
        }

        Sprite? eventSprite = EventSet.GetEventSprite(sprite ?? string.Empty);

        var messageBox = new GUIMessageBox(string.Empty, string.Empty, Array.Empty<LocalizedString>(),
            relativeSize: DialogRelativeSize, minSize: DialogMinSize,
            type: GUIMessageBox.Type.InGame, backgroundIcon: eventSprite);
        messageBox.InnerFrame.ClearChildren();
        messageBox.AutoClose = false;
        GUIStyle.Apply(messageBox.InnerFrame, "DialogBox");

        int padding = GUI.IntScale(16);

        var listBox = new GUIListBox(new RectTransform(messageBox.InnerFrame.Rect.Size - new Point(padding * 2), messageBox.InnerFrame.RectTransform, Anchor.Center), style: null)
        {
            KeepSpaceForScrollBar = true,
            HoverCursor = CursorState.Default
        };

        var panel = new Panel(messageBox, fadeToBlack, reply);
        (List<GUIButton> buttons, GUITextBlock textBlock) = CreateConversation(listBox, body, optionLabels, isDismissOnly);
        for (int i = 0; i < buttons.Count; i++)
        {
            int result = isDismissOnly ? DialogServer.ClosedOption : i;
            buttons[i].UserData = result;
            buttons[i].OnClicked += (_, userData) =>
            {
                panel.Consume(userData is int value ? value : 0, textBlock, buttons);
                return true;
            };
        }

        RecalculateLastMessage(listBox);

        messageBox.InnerFrame.RectTransform.MinSize = new Point(0, Math.Max(listBox.RectTransform.MinSize.Y + padding * 2, (int)(100 * GUI.yScale)));

        var shadow = new GUIFrame(new RectTransform(messageBox.InnerFrame.Rect.Size + new Point(padding * 4), messageBox.InnerFrame.RectTransform, Anchor.Center), style: "OuterGlow")
        {
            Color = Color.Black * 0.7f
        };
        shadow.SetAsFirstChild();

        current = panel;
        SyncFadeToBlack();
    }

    public static void CloseAll()
    {
        if (current is { } panel)
        {
            current = null;
            panel.CloseSilently();
        }

        foreach (GUIMessageBox box in fading)
        {
            box.Close();
        }
        fading.Clear();
        SyncFadeToBlack();
    }

    private static void OnRoundEnded(GameSession session) => CloseAll();

    private static void OnAddToGUIUpdateList(GameMode mode)
    {
        if (current is { Finished: false, MessageBox: { Closed: false } messageBox })
        {
            messageBox.AddToGUIUpdateList();
        }

        foreach (GUIMessageBox box in fading)
        {
            if (!box.Closed) { box.AddToGUIUpdateList(); }
        }
    }

    private static void OnPreUpdate(float deltaTime)
    {
        if (current is { Finished: false, MessageBox.Closed: true } panel)
        {
            current = null;
            panel.DisableInput();
            panel.Finish(DialogServer.ClosedOption);
        }

        SyncFadeToBlack();
    }

    private static void SupersedeCurrent()
    {
        current?.CloseWithResult(DialogServer.ClosedOption);
    }

    private static void SyncFadeToBlack()
    {
        if ((Screen.Selected as GameScreen ?? GameMain.GameScreen) is { } gameScreen)
        {
            gameScreen.ForceFadeToBlack = current?.FadeToBlack == true;
        }
    }

    private static (List<GUIButton> Buttons, GUITextBlock TextBlock) CreateConversation(GUIListBox parentBox, string text, string[] options, bool isDismissOnly)
    {
        var content = new GUILayoutGroup(new RectTransform(Vector2.One, parentBox.Content.RectTransform), childAnchor: Anchor.TopLeft, isHorizontal: true)
        {
            Stretch = true,
            CanBeFocused = true,
            AlwaysOverrideCursor = true
        };

        var textContent = new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0f), content.RectTransform), childAnchor: Anchor.TopCenter)
        {
            AbsoluteSpacing = GUI.IntScale(5)
        };

        LocalizedString translatedText = TextManager.ParseInputTypes(text.Replace("\\n", "\n", StringComparison.Ordinal));
        var textBlock = new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.0f), textContent.RectTransform), RichString.Rich(translatedText), wrap: true)
        {
            AlwaysOverrideCursor = true
        };

        List<GUIButton> buttons = [];
        foreach (string option in options)
        {
            LocalizedString optionText = TextManager.Get(option).Fallback(option);
            var button = new GUIButton(new RectTransform(new Vector2(0.9f, 0.01f), textContent.RectTransform), optionText, style: "ListBoxElement");
            button.TextBlock.TextAlignment = Alignment.CenterLeft;
            button.TextColor = button.HoverTextColor = isDismissOnly ? GUIStyle.TextColorDim : GUIStyle.Green;
            button.TextBlock.Wrap = true;
            buttons.Add(button);
        }

        content.Recalculate();
        textContent.Recalculate();
        textBlock.CalculateHeightFromText();
        textBlock.RectTransform.MinSize = new Point(0, textBlock.Rect.Height);

        foreach (GUIButton button in buttons)
        {
            button.TextBlock.SetTextPos();
            button.TextBlock.CalculateHeightFromText();
            button.RectTransform.MinSize = new Point(0, (int)(button.TextBlock.Rect.Height * 1.2f));
        }

        textContent.RectTransform.MinSize = new Point(0, textContent.Children.Sum(c => c.Rect.Height + textContent.AbsoluteSpacing) + GUI.IntScale(16));
        content.RectTransform.MinSize = textContent.RectTransform.MinSize;

        textBlock.CalculateHeightFromText();
        textBlock.TextAlignment = Alignment.TopLeft;

        return (buttons, textBlock);
    }

    private static void RecalculateLastMessage(GUIListBox conversationList)
    {
        if (conversationList.Content.Children.LastOrDefault() is not GUILayoutGroup lastElement) { return; }

        if (lastElement.GetChild<GUILayoutGroup>() is { } textLayout)
        {
            if (lastElement.Rect.Size.Y < textLayout.Rect.Size.Y)
            {
                lastElement.RectTransform.MinSize = textLayout.Rect.Size;
            }

            int textHeight = textLayout.Children.Sum(c => c.Rect.Height);
            textLayout.RectTransform.MaxSize = new Point(lastElement.RectTransform.MaxSize.X, textHeight);
            textLayout.Recalculate();
        }

        int sumHeight = lastElement.Children.Sum(c => c.Rect.Height);
        lastElement.RectTransform.MaxSize = new Point(lastElement.RectTransform.MaxSize.X, sumHeight);
        lastElement.Recalculate();
        conversationList.RecalculateChildren();
        conversationList.UpdateScrollBarSize();
    }

    private sealed class Panel(GUIMessageBox messageBox, bool fadeToBlack, Action<int> reply)
    {
        private const float ConsumeDelay = 0.6f;

        public GUIMessageBox MessageBox { get; } = messageBox;

        public bool FadeToBlack { get; } = fadeToBlack;

        public bool Finished { get; private set; }

        public void CloseWithResult(int result)
        {
            if (Finished) { return; }
            DisableInput();
            MessageBox.Close();
            Finish(result);
        }

        public void Consume(int result, GUITextBlock textBlock, List<GUIButton> buttons)
        {
            if (Finished) { return; }
            DimConsumed(textBlock, buttons, result);
            DisableInput();
            Finish(result);
            fading.Add(MessageBox);
            CoroutineManager.Invoke(() =>
            {
                fading.Remove(MessageBox);
                MessageBox.Close();
            }, ConsumeDelay);
        }

        private static void DimConsumed(GUITextBlock textBlock, List<GUIButton> buttons, int selected)
        {
            textBlock.OverrideTextColor(Color.DarkGray * 0.8f);
            foreach (GUIButton button in buttons)
            {
                if (button.UserData is int index && index == selected)
                {
                    button.Selected = true;
                }
                else
                {
                    button.TextBlock.OverrideTextColor(Color.DarkGray * 0.8f);
                }
            }
        }

        public void DisableInput()
        {
            MessageBox.CanBeFocused = false;
            foreach (GUIComponent child in MessageBox.GetAllChildren())
            {
                child.CanBeFocused = false;
            }
        }

        public void Finish(int result)
        {
            if (Finished) { return; }
            Finished = true;
            if (ReferenceEquals(current, this))
            {
                current = null;
                SyncFadeToBlack();
            }
            reply(result);
        }

        public void CloseSilently()
        {
            if (Finished) { return; }
            DisableInput();
            MessageBox.Close();
            Finished = true;
            if (ReferenceEquals(current, this)) { current = null; }
        }
    }
}
