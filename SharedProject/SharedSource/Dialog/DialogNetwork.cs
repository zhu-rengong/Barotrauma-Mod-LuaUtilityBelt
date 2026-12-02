namespace LuaUtilityBelt;

public enum DialogNetHeader
{
    Request,
    Response
}

[NetworkSerialize]
public readonly struct DialogRequestData : INetSerializableStruct
{
    [NetworkSerialize]
    public readonly int Id;

    [NetworkSerialize]
    public readonly string Text;

    [NetworkSerialize(ArrayMaxSize = ushort.MaxValue)]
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
public readonly struct DialogResponseData : INetSerializableStruct
{
    [NetworkSerialize]
    public readonly int Id;

    [NetworkSerialize]
    public readonly int Option;

    public DialogResponseData(int id, int option)
    {
        Id = id;
        Option = option;
    }
}
