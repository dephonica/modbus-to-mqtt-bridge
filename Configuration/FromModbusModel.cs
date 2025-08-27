using System.Text.Json.Serialization;
using despLogging;
using Newtonsoft.Json.Converters;

namespace M2mBridge.Configuration;

internal delegate void DlgPostMessage(string topic, string message);

internal class FromModbusModel
{
    public int PollIntervalMs { get; set; }
    public string? Command { get; set; }
    public string? ExpectedReply { get; set; }
    public int? ResponseTimeoutMultiplier { get; set; }

    [JsonConverter(typeof(StringEnumConverter))]
    public MappingTypes MappingType { get; set; }
    public Dictionary<string, BitmapItem> Bitmap { get; set; } = new();

    public bool UpdatesOnly { get; set; } = true;

    [JsonIgnore] public bool IsDisabled { get; set; }
    [JsonIgnore] public bool IsSent { get; set; } = true;
    [JsonIgnore] public long OverrunCounter { get; set; }
    [JsonIgnore] public long NextPollTimestamp { get; set; }
    [JsonIgnore] public ModbusCommand? ModbusCommand { get; set; }
    [JsonIgnore] public ModbusCommand? ModbusResponse { get; set; }

    public event DlgPostMessage? PostMessage;

    private byte[] _bitmapStates = Array.Empty<byte>();

    public void Initialize()
    {
        if (Command == null)
        {
            "Unable to initialize from modbus model: no command specified"._Log();
            IsDisabled = true;
            return;
        }

        if (ExpectedReply == null)
        {
            "Unable to initialize from modbus model: no expected response specified"._Log();
            IsDisabled = true;
            return;
        }

        ModbusCommand = new ModbusCommand(Command ?? "");
        ModbusResponse = new ModbusCommand(ExpectedReply ?? "");

        ModbusResponse.ResponseParsed += OnResponseParsed;

        switch (MappingType)
        {
            case MappingTypes.Bitmap:
                InitializeBitmapParsing();
                break;
            case MappingTypes.None:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void InitializeBitmapParsing()
    {
        _bitmapStates = new byte[Bitmap.Count];
        if (_bitmapStates.Length == 0)
        {
            $"Bitmap parsing specified but no bitmap defined for command {Command}. Polling disabled."._Log();
            IsDisabled = true;
            return;
        }

        foreach (var (bitmapKey, bitmapValue) in Bitmap)
        {
            if (bitmapKey.Any(c => char.IsDigit(c) == false))
            {
                $"Invalid bit index '{bitmapKey}' specified in bitmap parsing specification for command {Command}. Polling disabled."._Log();
                IsDisabled = true;
                return;
            }

            if (string.IsNullOrEmpty(bitmapValue.ToTopic))
            {
                $"No topic name specified in bitmap parsing specification for command {Command}. Polling disabled."._Log();
                IsDisabled = true;
                return;
            }

            if (string.IsNullOrEmpty(bitmapValue.Zero))
            {
                $"No zero value specified in bitmap parsing specification for command {Command}. Polling disabled."._Log();
                IsDisabled = true;
                return;
            }

            if (string.IsNullOrEmpty(bitmapValue.One))
            {
                $"No one value specified in bitmap parsing specification for command {Command}. Polling disabled."._Log();
                IsDisabled = true;
                return;
            }
        }
    }

    private void OnResponseParsed(byte[] variables)
    {
        switch (MappingType)
        {
            case MappingTypes.Bitmap:
                ParseResponseBitmap(variables);
                break;
            case MappingTypes.None:
                break;
            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    private void ParseResponseBitmap(IReadOnlyList<byte> variables)
    {
        var bitmapItemIndex = 0;

        foreach (var bitmapItem in Bitmap)
        {
            var bitIndex = int.Parse(bitmapItem.Key);
            var byteIndex = bitIndex / 8;
            var bitInByte = bitIndex % 8;

            var bitValue = (byte)((variables[byteIndex] >> bitInByte) & 0x01);

            if (bitValue != _bitmapStates[bitmapItemIndex] ||
                UpdatesOnly == false)
            {
                _bitmapStates[bitmapItemIndex] = bitValue;

                PostMessage?.Invoke(bitmapItem.Value.ToTopic ?? "(invalid)",
                    bitValue == 0
                        ? bitmapItem.Value.Zero ?? "(invalid)"
                        : bitmapItem.Value.One ?? "(invalid)");
            }

            bitmapItemIndex++;
        }
    }
}