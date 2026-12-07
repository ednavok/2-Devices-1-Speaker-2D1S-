using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Media.Audio;

namespace IPadAudioBridge
{
    public enum BridgeState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting
    }

    public sealed class AudioSourceDevice
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool IsEnabled { get; set; }

        public AudioSourceDevice(string id, string name, bool isEnabled)
        {
            Id = id;
            Name = string.IsNullOrWhiteSpace(name) ? "Unknown Bluetooth Device" : name;
            IsEnabled = isEnabled;
        }

        public override string ToString()
        {
            return Name;
        }
    }

    public sealed class AudioBridgeManager : IDisposable
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, AudioSourceDevice> _devices = new Dictionary<string, AudioSourceDevice>(StringComparer.OrdinalIgnoreCase);

        private DeviceWatcher _watcher;
        private AudioPlaybackConnection _activeConnection;
        private string _activeDeviceId;
        private string _activeDeviceName;
        private BridgeState _state = BridgeState.Disconnected;
        private bool _autoReconnectEnabled = true;
        private bool _manualDisconnectRequested;
        private bool _disposed;
        private CancellationTokenSource _reconnectCts;

        public event Action<IList<AudioSourceDevice>> DevicesChanged;
        public event Action<BridgeState, string, string> StateChanged;
        public event Action<string> LogMessage;

        public BridgeState State
        {
            get
            {
                lock (_sync)
                {
                    return _state;
                }
            }
        }

        public string ActiveDeviceId
        {
            get
            {
                lock (_sync)
                {
                    return _activeDeviceId;
                }
            }
        }

        public string ActiveDeviceName
        {
            get
            {
                lock (_sync)
                {
                    return _activeDeviceName;
                }
            }
        }

        public bool AutoReconnectEnabled
        {
            get
            {
                lock (_sync)
                {
                    return _autoReconnectEnabled;
                }
            }
            set
            {
                lock (_sync)
                {
                    _autoReconnectEnabled = value;
                    if (!value)
                    {
                        CancelReconnectLoopLocked();
                    }
                }
            }
        }

        public IList<AudioSourceDevice> GetDevicesSnapshot()
        {
            lock (_sync)
            {
                return _devices.Values
                    .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
            }
        }

        public void StartWatching()
        {
            lock (_sync)
            {
                if (_watcher != null || _disposed)
                {
                    return;
                }

                string selector = AudioPlaybackConnection.GetDeviceSelector();
                _watcher = DeviceInformation.CreateWatcher(selector);
                _watcher.Added += OnWatcherAdded;
                _watcher.Updated += OnWatcherUpdated;
                _watcher.Removed += OnWatcherRemoved;
                _watcher.EnumerationCompleted += OnWatcherEnumerationCompleted;
                _watcher.Start();
            }

            EmitLog("Watching for paired Bluetooth audio devices...");
        }

        public async Task RefreshDevicesAsync()
        {
            try
            {
                string selector = AudioPlaybackConnection.GetDeviceSelector();
                DeviceInformationCollection found = await ToTask(DeviceInformation.FindAllAsync(selector));

                lock (_sync)
                {
                    _devices.Clear();
                    foreach (DeviceInformation info in found)
                    {
                        _devices[info.Id] = new AudioSourceDevice(info.Id, info.Name, info.IsEnabled);
                    }
                }

                EmitDevicesChanged();
                EmitLog(string.Format("Found {0} paired Bluetooth audio device(s).", found.Count));
            }
            catch (Exception ex)
            {
                EmitLog("Could not scan Bluetooth devices: " + ex.Message);
            }
        }

        public async Task<bool> ConnectAsync(string deviceId, string deviceName, bool isRetry)
        {
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                return false;
            }

            AudioPlaybackConnection oldConnection = null;
            lock (_sync)
            {
                if (_disposed)
                {
                    return false;
                }

                if (!isRetry)
                {
                    _manualDisconnectRequested = false;
                    CancelReconnectLoopLocked();
                }

                oldConnection = _activeConnection;
                _activeConnection = null;
                _activeDeviceId = deviceId;
                _activeDeviceName = string.IsNullOrWhiteSpace(deviceName) ? "Bluetooth Device" : deviceName;
                _state = isRetry ? BridgeState.Reconnecting : BridgeState.Connecting;
            }

            DisposeConnectionSafely(oldConnection);
            EmitStateChanged(
                isRetry ? BridgeState.Reconnecting : BridgeState.Connecting,
                _activeDeviceName,
                isRetry
                    ? "Reconnecting to " + _activeDeviceName + "..."
                    : "Connecting to " + _activeDeviceName + "...");

            AudioPlaybackConnection connection = null;
            try
            {
                connection = AudioPlaybackConnection.TryCreateFromId(deviceId);
                if (connection == null)
                {
                    string msg = "Device unavailable. Make sure Bluetooth is on and the iPad is paired.";
                    EmitLog(msg);
                    HandleConnectFailure(deviceId, deviceName, msg, isRetry);
                    return false;
                }

                connection.StateChanged += OnConnectionStateChanged;

                lock (_sync)
                {
                    if (_disposed || _manualDisconnectRequested)
                    {
                        DisposeConnectionSafely(connection);
                        return false;
                    }
                    _activeConnection = connection;
                }

                // StartAsync registers Windows as an active A2DP sink for this device.
                await ToTask(connection.StartAsync());

                // OpenAsync initiates the Bluetooth A2DP audio link from PC to iPad.
                AudioPlaybackConnectionOpenResult result = await ToTask(connection.OpenAsync());

                bool cancelled;
                lock (_sync)
                {
                    cancelled = _disposed || _manualDisconnectRequested || !ReferenceEquals(_activeConnection, connection);
                }

                if (cancelled)
                {
                    DisposeConnectionSafely(connection);
                    return false;
                }

                if (result.Status == AudioPlaybackConnectionOpenResultStatus.Success)
                {
                    lock (_sync)
                    {
                        _state = BridgeState.Connected;
                    }

                    string okMsg = "Streaming audio from " + _activeDeviceName + " to your laptop output.";
                    EmitLog(okMsg);
                    EmitStateChanged(BridgeState.Connected, _activeDeviceName, okMsg);
                    return true;
                }

                string failureReason = DescribeOpenFailure(result);
                EmitLog("Connection failed (" + _activeDeviceName + "): " + failureReason);
                HandleConnectFailure(deviceId, deviceName, failureReason, isRetry);
                return false;
            }
            catch (Exception ex)
            {
                string errMsg = "Connection error: " + ex.Message;
                EmitLog(errMsg);
                HandleConnectFailure(deviceId, deviceName, errMsg, isRetry);
                return false;
            }
        }

        public void Disconnect()
        {
            AudioPlaybackConnection oldConnection;
            string prevName;

            lock (_sync)
            {
                _manualDisconnectRequested = true;
                CancelReconnectLoopLocked();
                oldConnection = _activeConnection;
                _activeConnection = null;
                prevName = _activeDeviceName;
                _state = BridgeState.Disconnected;
            }

            DisposeConnectionSafely(oldConnection);

            string msg = string.IsNullOrEmpty(prevName)
                ? "Disconnected."
                : "Disconnected from " + prevName + ".";
            EmitLog(msg);
            EmitStateChanged(BridgeState.Disconnected, string.Empty, msg);
        }

        private void HandleConnectFailure(string deviceId, string deviceName, string reason, bool wasRetry)
        {
            bool shouldReconnect;
            lock (_sync)
            {
                if (_disposed || _manualDisconnectRequested)
                {
                    return;
                }

                shouldReconnect = _autoReconnectEnabled;
                if (!shouldReconnect)
                {
                    _state = BridgeState.Disconnected;
                }
                else
                {
                    _state = BridgeState.Reconnecting;
                }
            }

            if (shouldReconnect)
            {
                if (!wasRetry)
                {
                    EmitStateChanged(BridgeState.Reconnecting, deviceName, reason + " Retrying automatically...");
                    StartReconnectLoop(deviceId, deviceName);
                }
                else
                {
                    EmitStateChanged(BridgeState.Reconnecting, deviceName, "Waiting for " + deviceName + "... (" + reason + ")");
                }
            }
            else
            {
                AudioPlaybackConnection oldConn;
                lock (_sync)
                {
                    oldConn = _activeConnection;
                    _activeConnection = null;
                }
                DisposeConnectionSafely(oldConn);
                EmitStateChanged(BridgeState.Disconnected, string.Empty, reason);
            }
        }

        private void OnConnectionStateChanged(AudioPlaybackConnection sender, object args)
        {
            AudioPlaybackConnectionState newState = sender.State;
            string deviceId;
            string deviceName;
            bool shouldAutoReconnect;

            lock (_sync)
            {
                if (_disposed || !ReferenceEquals(sender, _activeConnection))
                {
                    return;
                }

                deviceId = _activeDeviceId;
                deviceName = _activeDeviceName;

                if (newState == AudioPlaybackConnectionState.Opened)
                {
                    CancelReconnectLoopLocked();
                    _state = BridgeState.Connected;
                    shouldAutoReconnect = false;
                }
                else
                {
                    if (_manualDisconnectRequested)
                    {
                        _state = BridgeState.Disconnected;
                        shouldAutoReconnect = false;
                    }
                    else if (_autoReconnectEnabled)
                    {
                        _state = BridgeState.Reconnecting;
                        shouldAutoReconnect = true;
                    }
                    else
                    {
                        _state = BridgeState.Disconnected;
                        shouldAutoReconnect = false;
                    }
                }
            }

            if (newState == AudioPlaybackConnectionState.Opened)
            {
                string msg = "Streaming audio from " + deviceName + " to your laptop output.";
                EmitLog(msg);
                EmitStateChanged(BridgeState.Connected, deviceName, msg);
            }
            else if (shouldAutoReconnect)
            {
                string msg = deviceName + " disconnected. Auto-reconnecting...";
                EmitLog(msg);
                EmitStateChanged(BridgeState.Reconnecting, deviceName, msg);
                StartReconnectLoop(deviceId, deviceName);
            }
            else
            {
                string msg = deviceName + " disconnected.";
                EmitLog(msg);
                EmitStateChanged(BridgeState.Disconnected, string.Empty, msg);
            }
        }

        private void StartReconnectLoop(string deviceId, string deviceName)
        {
            CancellationToken token;
            lock (_sync)
            {
                if (_disposed || _manualDisconnectRequested || !_autoReconnectEnabled)
                {
                    return;
                }

                if (_reconnectCts != null)
                {
                    // Reconnect loop already running.
                    return;
                }

                _reconnectCts = new CancellationTokenSource();
                token = _reconnectCts.Token;
            }

            Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        await Task.Delay(5000, token).ConfigureAwait(false);
                        if (token.IsCancellationRequested)
                        {
                            break;
                        }

                        bool connected = await ConnectAsync(deviceId, deviceName, true).ConfigureAwait(false);
                        if (connected)
                        {
                            lock (_sync)
                            {
                                CancelReconnectLoopLocked();
                            }
                            break;
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    // Expected on cancel.
                }
                catch
                {
                    // Swallow unexpected background exceptions.
                }
            }, token);
        }

        private void CancelReconnectLoopLocked()
        {
            if (_reconnectCts != null)
            {
                try
                {
                    _reconnectCts.Cancel();
                    _reconnectCts.Dispose();
                }
                catch
                {
                }
                _reconnectCts = null;
            }
        }

        private void DisposeConnectionSafely(AudioPlaybackConnection connection)
        {
            if (connection == null)
            {
                return;
            }

            try
            {
                connection.StateChanged -= OnConnectionStateChanged;
            }
            catch
            {
            }

            try
            {
                connection.Dispose();
            }
            catch
            {
            }
        }

        private void OnWatcherAdded(DeviceWatcher sender, DeviceInformation args)
        {
            lock (_sync)
            {
                _devices[args.Id] = new AudioSourceDevice(args.Id, args.Name, args.IsEnabled);
            }
            EmitDevicesChanged();
        }

        private void OnWatcherUpdated(DeviceWatcher sender, DeviceInformationUpdate args)
        {
            bool changed = false;
            lock (_sync)
            {
                AudioSourceDevice existing;
                if (_devices.TryGetValue(args.Id, out existing))
                {
                    object enabledObj;
                    if (args.Properties != null && args.Properties.TryGetValue("System.Devices.InterfaceEnabled", out enabledObj) && enabledObj is bool)
                    {
                        existing.IsEnabled = (bool)enabledObj;
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                EmitDevicesChanged();
            }
        }

        private void OnWatcherRemoved(DeviceWatcher sender, DeviceInformationUpdate args)
        {
            bool removed;
            lock (_sync)
            {
                removed = _devices.Remove(args.Id);
            }
            if (removed)
            {
                EmitDevicesChanged();
            }
        }

        private void OnWatcherEnumerationCompleted(DeviceWatcher sender, object args)
        {
            EmitDevicesChanged();
        }

        private void EmitDevicesChanged()
        {
            Action<IList<AudioSourceDevice>> handler = DevicesChanged;
            if (handler != null)
            {
                handler(GetDevicesSnapshot());
            }
        }

        private void EmitStateChanged(BridgeState state, string deviceName, string detail)
        {
            Action<BridgeState, string, string> handler = StateChanged;
            if (handler != null)
            {
                handler(state, deviceName, detail);
            }
        }

        private void EmitLog(string message)
        {
            Action<string> handler = LogMessage;
            if (handler != null)
            {
                handler(message);
            }
        }

        private static Task ToTask(IAsyncAction action)
        {
            TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
            action.Completed = delegate(IAsyncAction info, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Completed)
                    {
                        info.GetResults();
                        tcs.TrySetResult(true);
                    }
                    else if (status == AsyncStatus.Canceled)
                    {
                        tcs.TrySetCanceled();
                    }
                    else
                    {
                        tcs.TrySetException(info.ErrorCode ?? new Exception("WinRT async action failed."));
                    }
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            };
            return tcs.Task;
        }

        private static Task<T> ToTask<T>(IAsyncOperation<T> operation)
        {
            TaskCompletionSource<T> tcs = new TaskCompletionSource<T>();
            operation.Completed = delegate(IAsyncOperation<T> info, AsyncStatus status)
            {
                try
                {
                    if (status == AsyncStatus.Completed)
                    {
                        tcs.TrySetResult(info.GetResults());
                    }
                    else if (status == AsyncStatus.Canceled)
                    {
                        tcs.TrySetCanceled();
                    }
                    else
                    {
                        tcs.TrySetException(info.ErrorCode ?? new Exception("WinRT async operation failed."));
                    }
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            };
            return tcs.Task;
        }

        private static string DescribeOpenFailure(AudioPlaybackConnectionOpenResult result)
        {
            if (result == null)
            {
                return "Unknown error.";
            }

            switch (result.Status)
            {
                case AudioPlaybackConnectionOpenResultStatus.RequestTimedOut:
                    return "Timed out. Make sure your iPad Bluetooth is on and nearby.";
                case AudioPlaybackConnectionOpenResultStatus.DeniedBySystem:
                    return "Denied by Windows. Check Bluetooth privacy/audio settings.";
                default:
                    if (result.ExtendedError != null && !string.IsNullOrEmpty(result.ExtendedError.Message))
                    {
                        return result.ExtendedError.Message;
                    }
                    return "Could not connect (ensure iPad is awake and Bluetooth is enabled).";
            }
        }

        public void Dispose()
        {
            AudioPlaybackConnection conn;
            DeviceWatcher watcher;

            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                _manualDisconnectRequested = true;
                CancelReconnectLoopLocked();
                conn = _activeConnection;
                _activeConnection = null;
                watcher = _watcher;
                _watcher = null;
            }

            DisposeConnectionSafely(conn);

            if (watcher != null)
            {
                try
                {
                    watcher.Added -= OnWatcherAdded;
                    watcher.Updated -= OnWatcherUpdated;
                    watcher.Removed -= OnWatcherRemoved;
                    watcher.EnumerationCompleted -= OnWatcherEnumerationCompleted;
                    if (watcher.Status == DeviceWatcherStatus.Started ||
                        watcher.Status == DeviceWatcherStatus.EnumerationCompleted)
                    {
                        watcher.Stop();
                    }
                }
                catch
                {
                }
            }
        }
    }
}
