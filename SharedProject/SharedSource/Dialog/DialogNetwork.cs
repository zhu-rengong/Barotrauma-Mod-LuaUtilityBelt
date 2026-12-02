namespace LuaUtilityBelt;

public enum DialogNetHeader
{
    Request,
    Response,
    Cancel
}

[NetworkSerialize]
public readonly struct DialogRequestData : INetSerializableStruct
{
    [NetworkSerialize(MinValueInt = 1, MaxValueInt = DialogServer.MaxId)]
    public readonly int Id;

    [NetworkSerialize]
    public readonly string Text;

    [NetworkSerialize(ArrayMaxSize = DialogServer.MaxOptions)]
    public readonly string[] Options;

    [NetworkSerialize]
    public readonly string Sprite;

    [NetworkSerialize]
    public readonly bool FadeToBlack;

    public DialogRequestData(int id, string text, string[] options, string sprite, bool fadeToBlack)
    {
        Id = id;
        Text = text;
        Options = options;
        Sprite = sprite;
        FadeToBlack = fadeToBlack;
    }
}

[NetworkSerialize]
public readonly struct DialogCancelData : INetSerializableStruct
{
    [NetworkSerialize(MinValueInt = 1, MaxValueInt = DialogServer.MaxId)]
    public readonly int Id;

    public DialogCancelData(int id)
    {
        Id = id;
    }
}

[NetworkSerialize]
public readonly struct DialogResponseData : INetSerializableStruct
{
    [NetworkSerialize(MinValueInt = 1, MaxValueInt = DialogServer.MaxId)]
    public readonly int Id;

    [NetworkSerialize(MinValueInt = DialogServer.ClosedOption, MaxValueInt = DialogServer.MaxOptions - 1)]
    public readonly int Option;

    public DialogResponseData(int id, int option)
    {
        Id = id;
        Option = option;
    }
}
