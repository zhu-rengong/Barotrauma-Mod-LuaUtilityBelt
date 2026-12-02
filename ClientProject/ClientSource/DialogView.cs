using Microsoft.Xna.Framework;

namespace LuaUtilityBelt;

sealed class DialogView(GUIMessageBox messageBox, GUITextBlock textBlock, List<GUIButton> buttons, bool dismissOnly)
{
    private static readonly Vector2 RelativeSize = new(0.3f, 0.33f);
    private static readonly Point MinSize = new(512, 256);
    private static readonly Color DimmedColor = Color.DarkGray * 0.8f;

    public bool Closed => messageBox.Closed;

    public bool Removed => messageBox.RectTransform.Parent is null;

    public static DialogView Create(string text, string[] options, string sprite)
    {
        bool dismissOnly = options.Length == 0;
        LocalizedString[] labels = dismissOnly
            ? [TextManager.Get("Close")]
            : [.. options.Select(static option => TextManager.Get(option).Fallback(option))];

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

        (List<GUIButton> buttons, GUITextBlock textBlock) = BuildConversation(listBox, text, labels, dismissOnly);

        messageBox.InnerFrame.RectTransform.MinSize = new Point(0, Math.Max(listBox.RectTransform.MinSize.Y + padding * 2, (int)(100 * GUI.yScale)));

        var shadow = new GUIFrame(new RectTransform(messageBox.InnerFrame.Rect.Size + new Point(padding * 4), messageBox.InnerFrame.RectTransform, Anchor.Center), style: "OuterGlow")
        {
            Color = Color.Black * 0.7f
        };
        shadow.SetAsFirstChild();

        return new DialogView(messageBox, textBlock, buttons, dismissOnly);
    }

    public void Bind(Action<GUIButton, int> choose)
    {
        for (int i = 0; i < buttons.Count; i++)
        {
            int option = dismissOnly ? DialogServer.ClosedOption : i;
            GUIButton button = buttons[i];
            button.OnClicked = (_, _) =>
            {
                choose(button, option);
                return true;
            };
        }
    }

    public void AddToGUIUpdateList() => messageBox.AddToGUIUpdateList();

    public void Dim(GUIButton? selected)
    {
        textBlock.OverrideTextColor(DimmedColor);

        foreach (GUIButton button in buttons)
        {
            if (button == selected)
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
        foreach (GUIComponent child in messageBox.GetAllChildren())
        {
            child.CanBeFocused = false;
        }
    }

    public void Close() => messageBox.Close();

    public void Detach()
    {
        foreach (GUIButton button in buttons)
        {
            button.OnClicked = null;
        }

        messageBox.Close();
        messageBox.RemoveFromGUIUpdateList();
        GUIMessageBox.MessageBoxes.Remove(messageBox);
        messageBox.RectTransform.Parent = null;
    }

    private static (List<GUIButton> Buttons, GUITextBlock TextBlock) BuildConversation(GUIListBox listBox, string text, LocalizedString[] labels, bool dismissOnly)
    {
        var content = new GUILayoutGroup(new RectTransform(Vector2.One, listBox.Content.RectTransform), childAnchor: Anchor.TopLeft, isHorizontal: true)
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
        var textBlock = new GUITextBlock(new RectTransform(new Vector2(1.0f, 0f), textContent.RectTransform), RichString.Rich(translatedText), wrap: true)
        {
            AlwaysOverrideCursor = true
        };

        List<GUIButton> buttons = [];
        foreach (LocalizedString label in labels)
        {
            var button = new GUIButton(new RectTransform(new Vector2(1.0f, 0.01f), textContent.RectTransform), label, style: "ListBoxElement");
            button.TextBlock.TextAlignment = Alignment.CenterLeft;
            button.TextBlock.Wrap = true;
            button.TextColor = dismissOnly ? GUIStyle.TextColorDim : GUIStyle.Green;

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

        textContent.RectTransform.MinSize = new Point(0, textContent.Children.Sum(child => child.Rect.Height + textContent.AbsoluteSpacing) + GUI.IntScale(16));
        content.RectTransform.MinSize = textContent.RectTransform.MinSize;

        textBlock.CalculateHeightFromText();
        textBlock.TextAlignment = Alignment.TopLeft;

        if (content.Rect.Size.Y < textContent.Rect.Size.Y)
        {
            content.RectTransform.MinSize = textContent.Rect.Size;
        }

        textContent.RectTransform.MaxSize = new Point(content.RectTransform.MaxSize.X, textContent.Children.Sum(child => child.Rect.Height));
        textContent.Recalculate();
        content.RectTransform.MaxSize = new Point(content.RectTransform.MaxSize.X, content.Children.Sum(child => child.Rect.Height));
        content.Recalculate();
        listBox.RecalculateChildren();
        listBox.UpdateScrollBarSize();

        return (buttons, textBlock);
    }
}
