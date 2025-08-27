
using despLogging;
using Newtonsoft.Json;

namespace M2mBridge.Configuration;
internal class ModbusModel
{
    public string? Name { get; set; }
    public string? Device { get; set; }
    public int Baudrate { get; set; }
    public int Bits { get; set; }
    public string? Parity { get; set; }
    public int Stopbits { get; set; }

    public int DeadTimeMilliseconds { get; set; }
    public int ResponseTimeoutMultiplier { get; set; }

    public ToModbusModel[] ToModbus { get; set; } = Array.Empty<ToModbusModel>();
    public FromModbusModel[] FromModbus { get; set; } = Array.Empty<FromModbusModel>();

    [JsonIgnore] public ModbusNetwork? Instance { get; set; }

    public void Initialize(MqttConnector mqttConnector)
    {
        try
        {
            if (FromModbus.Any() == false && 
                ToModbus.Any() == false)
            {
                $"Modbus network {Name} ignored: no any polls or mappings specified"._Log();
                return;
            }

            Instance = new ModbusNetwork(this);

            foreach (var fromModbus in FromModbus)
            {
                fromModbus.Initialize();

                if (fromModbus.ModbusCommand == null)
                {
                    "Unable to initialize from modbus item: not command specified, model disabled."._Log();
                    fromModbus.IsDisabled = true;
                    continue;
                }

                var timeoutMultiplier =
                    fromModbus.ResponseTimeoutMultiplier ?? ResponseTimeoutMultiplier;
                var timeoutMilliseconds = fromModbus.ModbusCommand.CommandBytes.Length * 1000 /
                    (Baudrate / 8) * timeoutMultiplier;

                fromModbus.ModbusCommand.ReponseTimeoutTicks = timeoutMilliseconds.MillisecondsToHrTicks();
                fromModbus.PostMessage += mqttConnector.PostMessage;
            }

            foreach (var toModbus in ToModbus)
            {
                toModbus.Initialize();

                var timeoutMultiplier =
                    toModbus.ResponseTimeoutMultiplier ?? ResponseTimeoutMultiplier;

                foreach (var modbusCommand in toModbus.ModbusCommands)
                {
                    var timeoutMilliseconds = modbusCommand.Value.CommandBytes.Length * 1000 /
                        (Baudrate / 8) * timeoutMultiplier;

                    modbusCommand.Value.ReponseTimeoutTicks = timeoutMilliseconds.MillisecondsToHrTicks();
                }

                mqttConnector.SubscribeTopic(toModbus.ListenTopic ?? "(invalid)").Wait();
            }

            Instance.Start();
        }
        catch (Exception ex)
        {
            $"Unable to instantiate modbus network '{Name}' for device {Device}: {ex.Message}"._Log();
        }
    }
}