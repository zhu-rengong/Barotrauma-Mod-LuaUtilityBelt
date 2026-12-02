local DialogServer = require "utilbelt.csharpmodule.Shared.DialogServer"

local dialog = {}

---@type table<integer, fun(option:integer, client:Barotrauma.Networking.Client)>
local callbacks = {}

Hook.Add("think", "utilbelt.dialog", function()
    while true do
        local result = DialogServer.Poll()
        if result == nil then return end
        local callback = callbacks[result.Id]
        callbacks[result.Id] = nil
        if callback ~= nil then
            callback(result.Option, result.Client)
        end
    end
end)

Hook.Add("roundEnd", "utilbelt.dialog", function()
    callbacks = {}
end)

---@param msg string
---@param options string[]
---@param client? Barotrauma.Networking.Client
---@param callback? fun(option:integer, client:Barotrauma.Networking.Client)
---@param sprite? string
---@param fadeToBlack? boolean
function dialog.prompt(msg, options, client, callback, sprite, fadeToBlack)
    local id = DialogServer.Show(client, msg or "", options or {}, sprite or "", fadeToBlack == true)
    if id == 0 then return end
    if type(callback) == "function" then
        callbacks[id] = callback
    end
end

return dialog
