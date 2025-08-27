using despLogging;
using MQTTnet.Client;
using MQTTnet.Diagnostics;
using MQTTnet.Protocol;
using MQTTnet;
using Newtonsoft.Json.Linq;
using System.Text;
using M2mBridge.Configuration;
using Newtonsoft.Json;

namespace M2mBridge;

internal delegate void DlgOnReceived(string topic, string message);

internal class MqttConnector
{
    public static TimeSpan ReconnectTimeSpan = TimeSpan.FromSeconds(5);

    private readonly IMqttClient _mqttClient;

    private readonly List<string> _subscriptions = new();

    public event DlgOnReceived? OnReceived;

    public MqttConnector(MqttModel mqttModel)
    {
        if (string.IsNullOrEmpty(mqttModel.ClientId))
        {
            mqttModel.ClientId = Guid.NewGuid().ToString("N");
        }

        var mqttFactory = new MqttFactory(new MqttNetEventLogger());

        if (_mqttClient != null)
        {
            throw new Exception("Unable to initialize MQTT Network plugin twice - already initialized");
        }

        _mqttClient = mqttFactory.CreateMqttClient();

        Console.WriteLine($"MQTT Username: {mqttModel.ClientId}");

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer(mqttModel.Host, mqttModel.Port)
            .WithProtocolVersion(MQTTnet.Formatter.MqttProtocolVersion.V311)
            .WithTlsOptions(new MqttClientTlsOptions
            {
                CertificateValidationHandler = _ => true
            })
            .WithCredentials(mqttModel.Username, mqttModel.Password)
            .WithCleanSession(false)
            .WithWillTopic(mqttModel.OnDisconnectTopic)
            .WithWillPayload(Encoding.UTF8.GetBytes(
                new JObject { ["DisconnectionEvent"] = new JObject { ["type"] = "abnormal" } }.ToString(
                    Formatting.None)))
            .WithWillQualityOfServiceLevel(MqttQualityOfServiceLevel.ExactlyOnce)
            .Build();

        _mqttClient.ConnectedAsync += async _ =>
        {
            $"MQTT Connected to server: {mqttModel.Host} with username {mqttModel.Username}"._Log();
            await SubscribeTopics();
        };

        _mqttClient.DisconnectedAsync += async _ =>
        {
            "MQTT client was disconnected from server"._Log();
            await Task.Delay(ReconnectTimeSpan);

            try
            {
                await _mqttClient.ConnectAsync(options, CancellationToken.None);
            }
            catch
            {
                "Failed to reconnect MQTT client"._Log();
            }
        };

        _mqttClient.ApplicationMessageReceivedAsync += OnReceivedMessage;

        try
        {
            _mqttClient.ConnectAsync(options, CancellationToken.None).Wait();
        }
        catch
        {
            "MQTT client connecting failed"._Log();
        }
    }

    private async Task SubscribeTopics()
    {
        List<string> subscriptions;

        lock (_subscriptions)
        {
            subscriptions = _subscriptions;
        }

        foreach (var topic in subscriptions)
        {
            await SubscribeTopicInternal(topic);
        }
    }

    private async Task SubscribeTopicInternal(string topicName)
    {
        await _mqttClient.SubscribeAsync(
            new MqttTopicFilterBuilder()
                .WithTopic(topicName)
                .WithExactlyOnceQoS()
                .Build());
    }

    public async Task SubscribeTopic(string topicName)
    {
        lock (_subscriptions)
        {
            _subscriptions.Add(topicName);
        }

        if (_mqttClient.IsConnected)
        {
            await SubscribeTopicInternal(topicName);
        }
    }

    private async Task OnReceivedMessage(MqttApplicationMessageReceivedEventArgs arg)
    {
        try
        {
            var payloadBytes = arg.ApplicationMessage.PayloadSegment.Array ?? Array.Empty<byte>();
            if (payloadBytes.Length < 1)
            {
                $"Invalid payload length: {payloadBytes.Length}"._Log();
                return;
            }
                
            OnReceived?.Invoke(arg.ApplicationMessage.Topic, Encoding.UTF8.GetString(payloadBytes));
        }
        catch (Exception ex)
        {
            $"Unable to handle incoming message: {ex.Message}"._Log();
        }

        await Task.CompletedTask;
    }

    public void PostMessage(string topic, string message)
    {
        $"Post message {message} to topic {topic}"._LogDebug();

        var mqttMessageToSend = new MqttApplicationMessage
        {
            QualityOfServiceLevel = MqttQualityOfServiceLevel.ExactlyOnce,
            Topic = topic,
            PayloadSegment = new ArraySegment<byte>(Encoding.UTF8.GetBytes(message))
        };

        try
        {
            _mqttClient.PublishAsync(mqttMessageToSend);
        }
        catch (Exception ex)
        {
            $"Failed to send message to topic {topic}: {ex.Message}"._Log();
        }
    }
}
