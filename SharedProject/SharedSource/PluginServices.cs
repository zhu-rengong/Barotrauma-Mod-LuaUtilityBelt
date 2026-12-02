using Barotrauma.Plugins;

namespace LuaUtilityBelt;

static class PluginServices
{
    public static readonly ISimpleHookService Hooks = PluginServiceProvider.GetService<ISimpleHookService>();

    public static readonly IGameNetwork Network = PluginServiceProvider.GetService<IGameNetwork>();
}
