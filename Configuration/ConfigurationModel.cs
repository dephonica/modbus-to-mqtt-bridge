using despLogging;
using Newtonsoft.Json.Linq;

namespace M2mBridge.Configuration;

internal class ConfigurationModel : IDisposable
{
    public bool IsLoggerEnabled = false;
    public bool IsDebugEnabled = false;

    public MqttModel? Mqtt { get; set; }
    public ModbusModel[] Modbus { get; set; } = Array.Empty<ModbusModel>();

    public static ConfigurationModel? Initialize()
    {
        var configurationFileName = GetConfigurationFileName();
        if (string.IsNullOrEmpty(configurationFileName))
        {
            return null;
        }

        var configuration = JObject.Parse(File.ReadAllText(configurationFileName)).ToObject<ConfigurationModel>();
        if (configuration == null)
        {
            "Unable to initialize configuration model: failed to parse configuration file"._Log();
            return null;
        }

        if (configuration.Mqtt == null)
        {
            "Unable to initialize configuration model: no MQTT connection details specified"._Log();
            return null;
        }

        // Logger configuration
        LoggerSettings.IsOutputToConsole = true;
        LoggerSettings.IsLoggingEnabled = configuration.IsLoggerEnabled;
        LoggerSettings.IsDebugLogEnabled = configuration.IsDebugEnabled;

        configuration.Mqtt.Initialize();

        if (configuration.Mqtt.MqttConnector == null)
        {
            "Unable to initialize configuration model: failed to instantiate MQTT connector"._Log();
            return null;
        }

        if (configuration.Modbus.Any() == false)
        {
            "Unable to initialize configuration model: modbus networks are not defined"._Log();
            return null;
        }

        configuration.Mqtt.MqttConnector.OnReceived += configuration.OnMqttMessageReceived;

        foreach (var modbusNetwork in configuration.Modbus)
        {
            modbusNetwork.Initialize(configuration.Mqtt.MqttConnector);
        }

        return configuration;
    }

    private static string? GetConfigurationFileName()
    {
        var configurationName = "m2mbridge.config.json";
        var configurationName1 = Path.Combine("/etc/yam2mg/", configurationName);
        var configurationName2 = Path.Combine("~/.config/yam2mg/", configurationName);

        if (File.Exists(configurationName1))
        {
            configurationName = configurationName1;
        }
        else if (File.Exists(configurationName2))
        {
            configurationName = configurationName2;
        }

        if (File.Exists(configurationName))
        {
            return configurationName;
        }

        $"Unable to find configuration file '{configurationName}'"._Log();
        return null;
    }

    public void Dispose()
    {
        foreach (var modbusNetwork in Modbus)
        {
            modbusNetwork.Instance?.Stop();
            modbusNetwork.Instance?.Dispose();
        }
    }

    private void OnMqttMessageReceived(string topic, string message)
    {
        foreach (var modbusNetwork in Modbus)
        {
            foreach (var toModbus in modbusNetwork.ToModbus)
            {
                if (toModbus.ListenTopic != topic)
                {
                    continue;
                }

                if (toModbus.ModbusCommands.ContainsKey(message) == false)
                {
                    $"Unable to parse incoming MQTT command: no mapping defined for '{message}' in network {modbusNetwork.Name}"
                        ._Log();
                    continue;
                }

                modbusNetwork.Instance?.QueueCommandToSend(toModbus.ModbusCommands[message]);
            }
        }
    }
}
