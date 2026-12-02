using Barotrauma.Plugins;

namespace LuaUtilityBelt;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init()
    {
        PluginServices.Network.RegisterNetworkHeaders<DialogNetHeader>();
        PluginServices.Network.RegisterAllStaticHandlers();

        DialogServer.Init();

#if CLIENT
        DialogUi.Init();
#endif
    }

    public void OnContentLoaded() { }

    public void Dispose()
    {
#if CLIENT
        DialogUi.Dispose();
#endif
    }
}
