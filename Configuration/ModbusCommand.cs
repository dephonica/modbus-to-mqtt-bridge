using System.Text.Json.Serialization;
using despLogging;

namespace M2mBridge.Configuration;

internal delegate void DlgModbusResponseParsed(byte[] variables);

internal class ModbusCommand
{
    public byte[] CommandBytes { get; set; }

    private readonly List<int> _variablePositions = new();
    private readonly byte[] _variableValues = Array.Empty<byte>();

    [JsonIgnore] public byte DeviceId { get; set; }
    [JsonIgnore] public long ReponseTimeoutTicks { get; set; }

    public event DlgModbusResponseParsed? ResponseParsed;

    public ModbusCommand(string fromString)
    {
        var formattedString = fromString.Replace(" ", "").ToUpper();

        if (formattedString.Length < 1)
        {
            throw new Exception("Invalid Modbus command string: empty string as command specified");
        }

        if (formattedString.Length % 2 != 0)
        {
            throw new Exception("Invalid Modbus command string: non-even characters count");
        }

        CommandBytes = StringToByteArray(formattedString);

        if (_variablePositions.Count == 0)
        {
            var crcPosition = CommandBytes.Length - 2;
            var crc16 = ModbusRtuCrc(CommandBytes, crcPosition);
            CommandBytes[crcPosition] = (byte)(crc16 & 0xFF);
            CommandBytes[crcPosition + 1] = (byte)(crc16 >> 8);
        }
        else
        {
            _variableValues = new byte[_variablePositions.Count];
        }

        DeviceId = CommandBytes[0];
    }

    public bool ParseResponse(byte[] responseBytes)
    {
        if (responseBytes.Length < 4)
        {
            $"Unable to parse device response: too short ({responseBytes.Length} bytes)"._Log();
            return false;
        }

        var crcPosition = CommandBytes.Length - 2;
        var responseCrc = ModbusRtuCrc(responseBytes, crcPosition);

        if (responseBytes[crcPosition] != (byte)(responseCrc & 0xff) ||
            responseBytes[crcPosition + 1] != (byte)(responseCrc >> 8))
        {
            "Unable to parse device response: crc error"._Log();
            return false;
        }

        var variableIndex = 0;

        foreach (var variablePosition in _variablePositions)
        {
            _variableValues[variableIndex++] = responseBytes[variablePosition];
        }

        ResponseParsed?.Invoke(_variableValues);

        return true;
    }

    public byte[] StringToByteArray(string hex)
    {
        static int GetHexValue(char cHex)
        {
            var val = (int)cHex;
            return val - (val < 58 ? 48 : 55);
        }

        if (hex.Length % 2 == 1)
        {
            throw new Exception("The binary key cannot have an odd number of digits");
        }

        var commandBytesCount = hex.Length / 2;

        var result = new byte[2 + commandBytesCount];

        for (var i = 0; i < hex.Length; i += 2)
        {
            var nibble1 = hex[i];
            var nibble2 = hex[i + 1];

            if (nibble1 == 'X' &&
                nibble2 == 'X')
            {
                nibble1 = '0';
                nibble2 = '0';
                _variablePositions.Add(i / 2);
            }

            result[i / 2] = (byte)((GetHexValue(nibble1) << 4) + GetHexValue(nibble2));
        }

        return result;
    }

    public static ushort ModbusRtuCrc(byte[] buf, int len)
    {
        ushort crc = 0xFFFF;

        for (var pos = 0; pos < len; pos++)
        {
            crc ^= buf[pos]; // XOR byte into least sig. byte of crc

            for (var i = 8; i != 0; i--) // Loop over each bit
            {
                if ((crc & 0x0001) != 0) // If the LSB is set
                {
                    crc >>= 1; // Shift right and XOR 0xA001
                    crc ^= 0xA001;
                }
                else // Else LSB is not set
                {
                    crc >>= 1; // Just shift right
                }
            }
        }

        // Note, this number has low and high bytes swapped, so use it accordingly (or swap bytes)
        return crc;
    }
}