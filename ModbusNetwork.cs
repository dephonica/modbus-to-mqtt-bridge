using System.Diagnostics;
using System.IO.Ports;
using despLogging;
using despThreading.Base;
using M2mBridge.Configuration;

namespace M2mBridge;

internal class ModbusNetwork : DespThread
{
    private readonly ModbusModel _model;

    private readonly SerialPort _modbusPort;

    private readonly object _lock = new();

    private long _commandSentOn, _nextDeviceTimeout;
    private long _averageResponseTime;
    private int _waitingReplyFromDeviceId = -1;
    private ModbusCommand? _expectedModbusReply;

    private readonly Queue<FromModbusModel> _outputQueue = new();
    private readonly Queue<ModbusCommand> _commandQueue = new();

    public ModbusNetwork(ModbusModel modbus)
    {
        _model = modbus;

        var parity = modbus.Parity?.ToLower() switch
        {
            "e" => Parity.Even,
            "o" => Parity.Odd,
            "m" => Parity.Mark,
            _ => Parity.None
        };

        var stopbits = modbus.Stopbits switch
        {
            1 => StopBits.One,
            2 => StopBits.Two,
            _ => StopBits.None
        };

        _modbusPort = new SerialPort(modbus.Device, modbus.Baudrate, parity, _model.Bits, stopbits);
        _modbusPort.DataReceived += ModbusPortOnDataReceived;
        _modbusPort.Open();
    }

    public new void Stop()
    {
        base.Stop();

        _modbusPort.Close();
    }

    private void UpdateOutputQueue(long currentTimestamp)
    {
        foreach (var fromModelItem in _model.FromModbus)
        {
            if (fromModelItem.IsDisabled ||
                fromModelItem.NextPollTimestamp > currentTimestamp)
            {
                continue;
            }

            if (fromModelItem.IsSent == false)
            {
                fromModelItem.OverrunCounter++;
                continue;
            }

            fromModelItem.NextPollTimestamp =
                currentTimestamp + fromModelItem.PollIntervalMs.MillisecondsToHrTicks();

            var deviceId = fromModelItem.ModbusCommand?.CommandBytes[0] ?? -1;
            if (deviceId < 1)
            {
                $"Invalid device ID specified for model {fromModelItem}, model disabled"._Log();
                fromModelItem.IsDisabled = true;
                continue;
            }

            fromModelItem.IsSent = false;
            _outputQueue.Enqueue(fromModelItem);
        }
    }

    protected override void Go()
    {
        while (!IsTerminated)
        {
            try
            {
                Thread.Sleep(1);

                var currentTimestamp = Stopwatch.GetTimestamp();
                
                lock (_lock)
                {
                    UpdateOutputQueue(currentTimestamp);

                    if (currentTimestamp < _nextDeviceTimeout &&
                        _waitingReplyFromDeviceId != -1)
                    {
                        // Still waiting for a response from the device
                        continue;
                    }

                    if (_waitingReplyFromDeviceId >= 0)
                    {
                        $"Timeout receive reply from device {_waitingReplyFromDeviceId}"._Log();

                        var responseTime = (currentTimestamp - _commandSentOn).HrTicksToMilliseconds();
                        _averageResponseTime = (_averageResponseTime + responseTime) / 2;
                    }

                    if (_commandQueue.Count > 0)
                    {
                        var command = _commandQueue.Dequeue();
                        SendCommand(command);
                    } else if (_outputQueue.Count > 0)
                    {
                        // Send next poll request from the queue
                        var fromModelItem = _outputQueue.Dequeue();
                        fromModelItem.IsSent = true;
                        SendPollRequests(fromModelItem);
                    }
                }
            }
            catch (Exception ex)
            {
                $"Exception in Modbus network thread for device {_model.Device}: {ex}"._Log();
            }
        }
    }

    private void SendCommand(ModbusCommand command)
    {
        _commandSentOn = Stopwatch.GetTimestamp();
        _nextDeviceTimeout = Stopwatch.GetTimestamp() + command.ReponseTimeoutTicks;
        _waitingReplyFromDeviceId = command.DeviceId;

        _modbusPort.DiscardInBuffer();

        _expectedModbusReply = command;
        if ((_expectedModbusReply?.CommandBytes.Length ?? 0) == 0)
        {
            "Invalid response bytes count expected: 0"._Log();
            return;
        }

        _modbusPort.ReceivedBytesThreshold = _expectedModbusReply?.CommandBytes.Length ?? 0;
        _modbusPort.Write(command.CommandBytes, 0, command.CommandBytes.Length);

        Thread.Sleep((int)(_averageResponseTime / 2));
    }

    private void SendPollRequests(FromModbusModel fromModbusModel)
    {
        _commandSentOn = Stopwatch.GetTimestamp();
        _nextDeviceTimeout = Stopwatch.GetTimestamp() + fromModbusModel.ModbusCommand?.ReponseTimeoutTicks ?? 0;
        _waitingReplyFromDeviceId = fromModbusModel.ModbusCommand?.DeviceId ?? -1;

        _modbusPort.DiscardInBuffer();

        _expectedModbusReply = fromModbusModel.ModbusResponse;
        if ((_expectedModbusReply?.CommandBytes.Length ?? 0) == 0)
        {
            "Invalid response bytes count expected: 0"._Log();
            return;
        }

        _modbusPort.ReceivedBytesThreshold = _expectedModbusReply?.CommandBytes.Length ?? 0;
        _modbusPort.Write(fromModbusModel.ModbusCommand?.CommandBytes, 0, fromModbusModel.ModbusCommand?.CommandBytes.Length ?? 0);

        Thread.Sleep((int)(_averageResponseTime / 2));
    }

    private const int MaxModbusResponseBytes = 256;
    private readonly byte[] _modbusResponseBuffer = new byte[MaxModbusResponseBytes];

    private void ModbusPortOnDataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        lock (_lock)
        {
            var expectedResponseBytesCount = _expectedModbusReply?.CommandBytes.Length ?? 0;

            if (_modbusPort.BytesToRead != expectedResponseBytesCount)
            {
                $"Invalid bytes received: {_modbusPort.BytesToRead} while expected {expectedResponseBytesCount}"._Log();
                _modbusPort.DiscardInBuffer();
                _waitingReplyFromDeviceId = -1;
                return;
            }

            _modbusPort.Read(_modbusResponseBuffer, 0, _modbusPort.BytesToRead);

            var currentTimestamp = Stopwatch.GetTimestamp();
            var responseTime = (currentTimestamp - _commandSentOn).HrTicksToMilliseconds();
            _averageResponseTime = (_averageResponseTime + responseTime) / 2;

            $"Command response time: {responseTime} msec"._Log();

            var isParsedOk = _expectedModbusReply?.ParseResponse(_modbusResponseBuffer);
            if (isParsedOk == false)
            {
                "Failed to parse modbus response"._Log();
            }

            // Add dead time before the next request
            _waitingReplyFromDeviceId = -2;
            _nextDeviceTimeout = currentTimestamp + _model.DeadTimeMilliseconds.MillisecondsToHrTicks();
        }
    }

    public void QueueCommandToSend(ModbusCommand commandToSend)
    {
        lock (_lock)
        {
            _commandQueue.Enqueue(commandToSend);
        }
    }
}
