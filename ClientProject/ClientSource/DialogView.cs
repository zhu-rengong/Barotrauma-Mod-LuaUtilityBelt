using Microsoft.Xna.Framework;

namespace LuaUtilityBelt;

sealed class DialogView(GUIMessageBox messageBox, GUITextBlock textBlock, List<GUIButton> buttons, bool isDismissOnly)
{
    private static readonly Vector2 RelativeSize = new(0.3f, 0.33f);
    private static readonly Point MinSize = new(512, 256);
    private static readonly Color DimmedColor = Color.DarkGray * 0.8f;

    public GUIMessageBox MessageBox { get; } = messageBox;

    public GUITextBlock TextBlock { get; } = textBlock;

    public List<GUIButton> Buttons { get; } = buttons;

    public bool IsDismissOnly { get; } = isDismissOnly;

    public bool Removed => MessageBox.RectTransform.Parent is null;

    public static DialogView Create(string text, string[] options, string sprite)
    {
        bool isDismissOnly = options.Length == 0;
        LocalizedString[] labels = isDismissOnly
            ? [TextManager.Get("Close")]
            : [.. options.Select(static o => TextManager.Get(o).Fallback(o))];

        var messageBox = new GUIMessageBox(string.Empty, string.Empty, Array.Empty<LocalizedString>(),
            relativeSize: RelativeSize, minSize: MinSize,
            type: GUIMessageBox.Type.InGame, backgroundIcon: EventSet.GetEventSprite(sprite));
        messageBox.InnerFrame.ClearChildren();
        messageBox.AutoClose = false;
        GUIStyle.Apply(messageBox.InnerFrame, "DialogBox");

        int padding = GUI.IntScale(16);

        var listBox = new GUIListBox(new RectTransform(messageBox.InnerFrame.Rect.Size - new Point(padding * 2), messageBox.InnerFrame.RectTransform, Anchor.Center), style: null)
        {
            KeepSpaceForScrollBar = true,
            HoverCursor = CursorState.Default
        };

        (List<GUIButton> buttons, GUITextBlock textBlock) = CreateConversation(listBox, text, labels, isDismissOnly);

        RecalculateLastMessage(listBox);

        messageBox.InnerFrame.RectTransform.MinSize = new Point(0, Math.Max(listBox.RectTransform.MinSize.Y + padding * 2, (int)(100 * GUI.yScale)));

        var shadow = new GUIFrame(new RectTransform(messageBox.InnerFrame.Rect.Size + new Point(padding * 4), messageBox.InnerFrame.RectTransform, Anchor.Center), style: "OuterGlow")
        {
            Color = Color.Black * 0.7f
        };
        shadow.SetAsFirstChild();

        return new DialogView(messageBox, textBlock, buttons, isDismissOnly);
    }

    public void Dim(int selected)
    {
        TextBlock.OverrideTextColor(DimmedColor);

        foreach (GUIButton button in Buttons)
        {
            if (button.UserData is int option && option == selected)
            {
                button.ExternalHighlight = true;
            }
            else
            {
                button.TextBlock.OverrideTextColor(DimmedColor);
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

    public void Close() => MessageBox.Close();

    public void Detach()
    {
        foreach (GUIButton button in Buttons)
        {
            button.OnClicked = null;
            button.UserData = null;
        }

        MessageBox.Close();
        MessageBox.RemoveFromGUIUpdateList();
        GUIMessageBox.MessageBoxes.Remove(MessageBox);

        if (MessageBox.RectTransform.Parent is not null)
        {
            MessageBox.RectTransform.Parent = null;
        }
    }

    private static (List<GUIButton> Buttons, GUITextBlock TextBlock) CreateConversation(GUIListBox parentBox, string text, LocalizedString[] labels, bool isDismissOnly)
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
        foreach (LocalizedString label in labels)
        {
            var button = new GUIButton(new RectTransform(new Vector2(0.9f, 0.01f), textContent.RectTransform), label, style: "ListBoxElement");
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
}
