using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using UnityEngine;
using ohc = OdysseyArm.HubClient;

/// <summary>
/// Keeps a connection to the Odyssey hub and raises what it reports, all on the main thread.
/// </summary>
public class HubConnection : MonoBehaviour
{
    private const byte ScreenId = 0;
    private const uint GrpcNotFound = 5;
    private const uint GrpcFailedPrecondition = 9;

    // Bore 6.35 cm above the tracker: Odyssey Desktop's default sight offset.
    private static readonly ohc.uniffi.Vector3f32 SightOffset = new(0f, -0.0635f, 0f);
    private static readonly ohc.uniffi.Vector2f32 ScreenCenter = new(0.5f, 0.5f);

    public event Action<ohc.uniffi.ScreenInfo> ScreenLoaded;
    public event Action<ohc.uniffi.Device[]> DevicesChanged;
    public event Action<ohc.uniffi.Device, ohc.uniffi.TrackingEvent> Tracked;
    public event Action<ohc.uniffi.Device, uint> Fired;
    public event Action<ohc.uniffi.Device, ushort> ShotDelayChanged;
    public event Action<ohc.uniffi.Device, bool> ZeroFinished;
    public event Action ConnectionChanged;

    public bool IsConnected { get; private set; }
    /// <summary>The hub is reachable, but the screen has no usable calibration.</summary>
    public bool NeedsCalibration { get; private set; }

    private readonly CancellationTokenSource stop = new();
    private ohc.Client client;

    public static string Id(ohc.uniffi.Device device) => BitConverter.ToString(device.Uuid);

    private async void Start()
    {
        try
        {
            while (true)
            {
                await RunSession();
                await Awaitable.WaitForSecondsAsync(1f, stop.Token);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// One connection, from connecting until it is lost. It returns only when everything it
    /// started has ended, so nothing from it can reach the next one.
    /// </summary>
    private async Task RunSession()
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
        var hub = client = new ohc.Client();
        var work = new List<Task>();
        var needsCalibration = false;
        try
        {
            await hub.Connect();
            var screen = await hub.GetScreenInfoById(ScreenId);
            session.Token.ThrowIfCancellationRequested();
            ScreenLoaded?.Invoke(screen);
            SetStatus(true, false);

            var watched = new HashSet<string>();
            work.Add(Read<ohc.uniffi.Event>(hub.SubscribeEvents, Handle, session.Token));
            work.Add(Read<ohc.uniffi.Device[]>(hub.SubscribeDeviceList, devices =>
            {
                DevicesChanged?.Invoke(devices);
                work.RemoveAll(task => task.IsCompletedSuccessfully);
                foreach (var device in devices) work.Add(WatchShotDelay(hub, device, watched, session.Token));
            }, session.Token));
            await await Task.WhenAny(work.ToArray());
        }
        catch (ohc.uniffi.ClientException e)
        {
            // Until the session is connected, only the request for the screen can fail this way.
            needsCalibration = !IsConnected && IsCalibrationMissing(e);
            Debug.Log($"Odyssey hub unavailable, trying again: {Describe(e)}");
        }
        finally
        {
            session.Cancel();
            Release();
            if (!stop.IsCancellationRequested)
            {
                SetStatus(false, needsCalibration);
                DevicesChanged?.Invoke(Array.Empty<ohc.uniffi.Device>());
            }
            await Drain(work);
        }
    }

    private async Task Drain(IEnumerable<Task> work)
    {
        foreach (var task in work)
        {
            try
            {
                await task;
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Debug.LogException(e, this);
            }
        }
    }

    private void OnDestroy()
    {
        stop.Cancel();
        Release();
    }

    // A native call still pending at a domain reload calls into unloaded code and crashes the Editor.
    private void Release()
    {
        client?.Dispose();
        client = null;
    }

    public void Zero(ohc.uniffi.Device device) =>
        RequestZero(device, hub => hub.Zero(device, SightOffset, ScreenCenter));

    public void ResetZero(ohc.uniffi.Device device) =>
        RequestZero(device, hub => hub.ResetZero(device));

    private async void RequestZero(ohc.uniffi.Device device, Func<ohc.Client, Task> request)
    {
        if (!IsConnected) return;
        try
        {
            await request(client);
        }
        catch (ohc.uniffi.ClientException e)
        {
            Debug.LogWarning($"Could not zero {device.Name}: {Describe(e)}");
            if (!stop.IsCancellationRequested) ZeroFinished?.Invoke(device, false);
        }
    }

    private async Task Read<T>(
        Func<ChannelWriter<(T, ohc.uniffi.ClientException)>, Task> subscribe,
        Action<T> handle,
        CancellationToken token)
    {
        var channel = Channel.CreateUnbounded<(T, ohc.uniffi.ClientException)>();
        var subscription = subscribe(channel.Writer);
        try
        {
            await ReadAll(channel.Reader, handle, token);
        }
        finally
        {
            // Ends once the stream does, or when the session disposes its client.
            await subscription;
        }
    }

    private async Task ReadAll<T>(
        ChannelReader<(T, ohc.uniffi.ClientException)> reader, Action<T> handle, CancellationToken token)
    {
        await foreach (var (item, error) in reader.ReadAllAsync(token))
        {
            if (error != null)
            {
                Debug.Log($"Odyssey stream ended: {Describe(error)}");
                return;
            }
            try
            {
                handle(item);
            }
            catch (Exception e)
            {
                // One bad event must not end the stream.
                Debug.LogException(e, this);
            }
        }
    }

    private void Handle(ohc.uniffi.Event hubEvent)
    {
        if (hubEvent is not ohc.uniffi.Event.DeviceEvent { V1: var deviceEvent }) return;
        var device = deviceEvent.Device;
        switch (deviceEvent.Kind)
        {
            case ohc.uniffi.DeviceEventKind.TrackingEvent tracking:
                Tracked?.Invoke(device, tracking.V1);
                break;
            case ohc.uniffi.DeviceEventKind.ImpactEvent impact:
                Fired?.Invoke(device, impact.V1.Timestamp);
                break;
            case ohc.uniffi.DeviceEventKind.ZeroResult zero:
                ZeroFinished?.Invoke(device, zero.V1);
                break;
        }
    }

    private async Task WatchShotDelay(
        ohc.Client hub, ohc.uniffi.Device device, HashSet<string> watched, CancellationToken token)
    {
        try
        {
            var delay = await hub.GetShotDelay(device);
            token.ThrowIfCancellationRequested();
            ShotDelayChanged?.Invoke(device, delay);

            if (!watched.Add(Id(device))) return;
            try
            {
                await Read<ushort?>(
                    writer => hub.SubscribeShotDelay(device, writer),
                    changed => { if (changed is { } ms) ShotDelayChanged?.Invoke(device, ms); },
                    token);
            }
            finally
            {
                watched.Remove(Id(device));
            }
        }
        catch (ohc.uniffi.ClientException e)
        {
            if (!token.IsCancellationRequested)
                Debug.LogWarning($"Could not read the shot delay of {device.Name}: {Describe(e)}");
        }
    }

    private void SetStatus(bool connected, bool needsCalibration)
    {
        if (IsConnected == connected && NeedsCalibration == needsCalibration) return;
        IsConnected = connected;
        NeedsCalibration = needsCalibration;
        ConnectionChanged?.Invoke();
    }

    private static bool IsCalibrationMissing(ohc.uniffi.ClientException error) =>
        error is ohc.uniffi.ClientException.RpcFailure failure
        && failure.source.Code() is GrpcNotFound or GrpcFailedPrecondition;

    private static string Describe(ohc.uniffi.ClientException error) => error switch
    {
        ohc.uniffi.ClientException.ConnectionFailure failure => failure.source.Message(),
        ohc.uniffi.ClientException.RpcFailure failure => failure.source.Message(),
        _ => error.GetType().Name,
    };
}
