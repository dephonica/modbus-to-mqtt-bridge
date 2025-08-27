using despLogging;
using M2mBridge;
using M2mBridge.Configuration;

ConsoleHandler.Initialize();
LoggerSettings.IsOutputToConsole = true;
LoggerSettings.IsDebugLogEnabled = true;

using var configuration = ConfigurationModel.Initialize();
if (configuration != null)
{
    ConsoleHandler.WaitForCancel();
    "Shutting down Modbus2Mqtt bridge..."._Log();
}
