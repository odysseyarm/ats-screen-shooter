using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    private const byte ScreenCount = 6;
    private const string ScreenArgumentName = "--odyssey-screen";
    private const string ScreenSetting = "OdysseyScreen";
    private const float ScreenPollSeconds = 1f;
    private const uint GrpcNotFound = 5;
    private const uint GrpcFailedPrecondition = 9;
    private const uint GrpcUnimplemented = 12;

    // Bore 6.35 cm above the tracker: Odyssey Desktop's default sight offset.
    private static readonly ohc.uniffi.Vector3f32 SightOffset = new(0f, -0.0635f, 0f);
    private static readonly ohc.uniffi.Vector2f32 ScreenCenter = new(0.5f, 0.5f);

    // Static so that the argument, the player's later choice over it and the screen in play survive
    // switching ranges.
    private static byte? requestedScreen;
    private static byte? heldScreen;

    public event Action<ohc.uniffi.Device[]> DevicesChanged;
    public event Action<ohc.uniffi.Device, ohc.uniffi.TrackingEvent> Tracked;
    public event Action<ohc.uniffi.Device, uint> Fired;
    public event Action<ohc.uniffi.Device, ushort> ShotDelayChanged;
    public event Action<ohc.uniffi.Device, bool> ZeroFinished;
    public event Action<ohc.uniffi.Device, bool> SaveZeroFinished;
    /// <summary>Raised on a change of the connection, the calibrations or the chosen screen.</summary>
    public event Action StatusChanged;

    public bool IsConnected { get; private set; }
    /// <summary>Calibrated screens, by id. Empty without a connection.</summary>
    public IReadOnlyList<ohc.uniffi.ScreenInfo> Screens { get; private set; } = Array.Empty<ohc.uniffi.ScreenInfo>();
    /// <summary>The screen the game is on, or null while there is none to play on.</summary>
    public ohc.uniffi.ScreenInfo ChosenScreen { get; private set; }
    /// <summary>Screen id from the launch argument, until the player picks another.</summary>
    public byte? RequestedScreen => requestedScreen;
    public bool NeedsCalibration =>
        IsConnected && ChosenScreen == null && (requestedScreen != null || Screens.Count == 0);
    public bool NeedsChoice => ChosenScreen == null && requestedScreen == null && Screens.Count > 1;

    private readonly CancellationTokenSource stop = new();
    private ohc.Client client;

    public static string Id(ohc.uniffi.Device device) => BitConverter.ToString(device.Uuid);

    /// <summary>Reads <c>--odyssey-screen</c> from a command line. An invalid id is ignored.</summary>
    public static byte? ScreenArgument(string[] args)
    {
        int at = Array.IndexOf(args, ScreenArgumentName);
        if (at < 0) return null;
        if (at + 1 < args.Length
            && byte.TryParse(args[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && id < ScreenCount)
            return id;
        Debug.LogWarning($"Ignoring {ScreenArgumentName}: it takes a screen id from 0 to {ScreenCount - 1}");
        return null;
    }

    /// <summary>
    /// Picks the screen to play on: the requested one, else the one in play, else the saved one,
    /// else the only calibrated one. Returns null when the requested screen is not calibrated, or
    /// the player has to choose.
    /// </summary>
    public static byte? SelectScreen(byte? requested, byte? held, int saved, byte[] calibrated)
    {
        if (requested is { } wanted) return Array.IndexOf(calibrated, wanted) >= 0 ? wanted : null;
        if (held is { } current && Array.IndexOf(calibrated, current) >= 0) return current;
        foreach (var id in calibrated)
            if (id == saved) return id;
        return calibrated.Length == 1 ? calibrated[0] : null;
    }

    /// <summary>Switches to the screen the player chose, now and on later launches.</summary>
    public void PickScreen(byte id)
    {
        requestedScreen = null;
        heldScreen = id;
        PlayerPrefs.SetInt(ScreenSetting, id);
        PlayerPrefs.Save();
        SetStatus(IsConnected, Screens);
    }

    [RuntimeInitializeOnLoadMethod]
    private static void ReadArguments()
    {
        requestedScreen = ScreenArgument(Environment.GetCommandLineArgs());
        heldScreen = null;
    }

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
        try
        {
            await hub.Connect();
            var screens = await ReadScreens(hub);
            session.Token.ThrowIfCancellationRequested();
            SetStatus(true, screens);
            work.Add(WatchScreens(hub, session.Token));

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
            Debug.Log($"Odyssey hub unavailable, trying again: {Describe(e)}");
        }
        finally
        {
            session.Cancel();
            Release();
            if (!stop.IsCancellationRequested)
            {
                SetStatus(false, Array.Empty<ohc.uniffi.ScreenInfo>());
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

    /// <summary>
    /// Turns the aim of <paramref name="aimed"/> onto the center of the screen, keeping the sight
    /// offset. The result arrives as <see cref="ZeroFinished"/>.
    /// </summary>
    public void Zero(ohc.uniffi.Device device, ohc.uniffi.TrackingEvent aimed) =>
        RequestZero(device, async hub =>
        {
            try
            {
                await hub.Rezero(device, ScreenCenter, aimed);
            }
            // Fallback for users of old software. You don't need this in your own game.
            // Odyssey Desktop 0.7.5 and older have no Rezero, and their Zero replaces the sight offset.
            catch (ohc.uniffi.ClientException.RpcFailure failure) when (failure.source.Code() == GrpcUnimplemented)
            {
                await hub.Zero(device, SightOffset, ScreenCenter);
            }
        }, ZeroFailed);

    public void ResetZero(ohc.uniffi.Device device) =>
        RequestZero(device, hub => hub.ResetZero(device), ZeroFailed);

    public void SaveZero(ohc.uniffi.Device device) =>
        RequestZero(device, hub => hub.SaveZero(device), SaveZeroFailed);

    private void ZeroFailed(ohc.uniffi.Device device) => ZeroFinished?.Invoke(device, false);

    private void SaveZeroFailed(ohc.uniffi.Device device) => SaveZeroFinished?.Invoke(device, false);

    private async void RequestZero(
        ohc.uniffi.Device device, Func<ohc.Client, Task> request, Action<ohc.uniffi.Device> failed)
    {
        if (!IsConnected) return;
        try
        {
            await request(client);
        }
        catch (ohc.uniffi.ClientException e)
        {
            Debug.LogWarning($"Zero request for {device.Name} failed: {Describe(e)}");
            if (!stop.IsCancellationRequested) failed(device);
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
            case ohc.uniffi.DeviceEventKind.SaveZeroResult saved:
                SaveZeroFinished?.Invoke(device, saved.V1);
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

    private static async Task<ohc.uniffi.ScreenInfo[]> ReadScreens(ohc.Client hub)
    {
        var screens = new List<ohc.uniffi.ScreenInfo>();
        for (byte id = 0; id < ScreenCount; id++)
        {
            try
            {
                screens.Add(await hub.GetScreenInfoById(id));
            }
            catch (ohc.uniffi.ClientException e) when (IsCalibrationMissing(e)) { }
        }
        return screens.ToArray();
    }

    // The hub sends no event for a calibration that appears, changes or disappears.
    private async Task WatchScreens(ohc.Client hub, CancellationToken token)
    {
        try
        {
            while (true)
            {
                await Awaitable.WaitForSecondsAsync(ScreenPollSeconds, token);
                var screens = await ReadScreens(hub);
                token.ThrowIfCancellationRequested();
                SetStatus(true, screens);
            }
        }
        catch (ohc.uniffi.ClientException e)
        {
            Debug.Log($"Odyssey screens unavailable: {Describe(e)}");
        }
    }

    private void SetStatus(bool connected, IReadOnlyList<ohc.uniffi.ScreenInfo> screens)
    {
        var id = SelectScreen(
            requestedScreen, heldScreen, PlayerPrefs.GetInt(ScreenSetting, -1),
            screens.Select(s => s.Id).ToArray());
        heldScreen = id ?? heldScreen;
        var chosen = screens.FirstOrDefault(s => s.Id == id);
        if (IsConnected == connected && Equals(ChosenScreen, chosen) && Screens.SequenceEqual(screens)) return;
        IsConnected = connected;
        Screens = screens;
        ChosenScreen = chosen;
        StatusChanged?.Invoke();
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
