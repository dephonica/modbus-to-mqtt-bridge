using System.Text.Json.Serialization;

namespace M2mBridge.Configuration;

internal class ToModbusModel
{
    public string? ListenTopic { get; set; }
    public Dictionary<string, string>? Mapping { get; set; }
    public int? ResponseTimeoutMultiplier { get; set; }

    [JsonIgnore] public Dictionary<string, ModbusCommand> ModbusCommands { get; set; } = new();

    public void Initialize()
    {
        if (Mapping == null)
        {
            return;
        }

        foreach (var commandString in Mapping)
        {
            ModbusCommands[commandString.Key] = new ModbusCommand(commandString.Value);
        }
    }
}