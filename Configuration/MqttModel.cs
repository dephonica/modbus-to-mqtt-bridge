
using Newtonsoft.Json;

namespace M2mBridge.Configuration;

internal class MqttModel
{
    public string? Host { get; set; }
    public int? Port { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? ClientId { get; set; }
    public string? OnDisconnectTopic { get; set; }

    [JsonIgnore] public MqttConnector? MqttConnector { get; set; }

    public void Initialize()
    {
        MqttConnector = new MqttConnector(this);
    }
}