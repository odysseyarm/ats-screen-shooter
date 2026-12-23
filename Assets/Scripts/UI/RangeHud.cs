using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using ohc = OdysseyArm.HubClient;

/// <summary>
/// The on-screen controls. Every button has a key, and both run the same command. After each
/// command <see cref="Render"/> redraws the state from the objects that own it.
/// </summary>
[RequireComponent(typeof(UIDocument))]
public class RangeHud : MonoBehaviour
{
    private const string IndoorScene = "IndoorRange";
    private const string OutdoorScene = "OutdoorRange";
    private const float ZeroResultSeconds = 5f;

    // Static so that the choice survives switching ranges.
    private static bool hidden;

    [SerializeField] private HubConnection hub;
    [SerializeField] private Shooters shooters;
    [SerializeField] private BulletHoles bulletHoles;
    [SerializeField] private WindowCamera view;

    [Header("Outdoor range only")]
    [SerializeField] private RangeLighting lighting;
    [SerializeField] private TargetModes targets;
    [SerializeField] private QualificationTarget qualification;

    private readonly Dictionary<string, (string text, float until)> zeroResults = new();
    // Trackers with a zero that this game set and Odyssey has not saved. Static so that it survives switching ranges.
    private static readonly HashSet<string> unsavedZeros = new();
    // The request a result is still due for: true for Zero, false for Undo zero.
    private readonly Dictionary<string, bool> zeroRequests = new();
    private readonly List<(InputAction action, Action<InputAction.CallbackContext> run)> keys = new();
    private readonly List<(Shooter shooter, Label status, Button zero, Button save)> rows = new();
    private AppControls controls;
    private VisualElement root;
    private bool isQuitting;
    private bool isChangingScreen;

    private void OnEnable()
    {
        root = GetComponent<UIDocument>().rootVisualElement;
        controls = new AppControls();

        Bind(controls.Range.ToggleControls, () => hidden = !hidden, "Hide");
        Bind(controls.Range.ClearHoles, bulletHoles.Clear, "ClearHoles");
        Bind(controls.Range.ToggleCrosshairs, () => shooters.ShowCrosshairs = !shooters.ShowCrosshairs, "Crosshairs");
        Bind(controls.Range.ToggleZeroTarget, () => shooters.ShowZeroTarget = !shooters.ShowZeroTarget, "ZeroTarget");
        Bind(controls.Range.FireTestShot, shooters.FireTestShot);
        Bind(controls.Range.ToggleTrueSize, () => view.TrueSize = !view.TrueSize, "TrueSize");
        Bind(controls.Range.SwitchRange, () => SceneManager.LoadScene(IsOutdoor ? IndoorScene : OutdoorScene));
        Bind(controls.Range.ToggleQuitDialog, () => isQuitting = !isQuitting, "CancelQuit");
        Bind(controls.Range.ConfirmQuit, () => { if (isQuitting) Quit(); }, "ConfirmQuit");
        Click("Indoor", () => { if (IsOutdoor) SceneManager.LoadScene(IndoorScene); });
        Click("Outdoor", () => { if (!IsOutdoor) SceneManager.LoadScene(OutdoorScene); });
        Click("ChangeScreen", () => isChangingScreen = true);

        if (IsOutdoor)
        {
            Bind(controls.Range.ToggleNight, () => lighting.SetNight(!lighting.IsNight));
            Click("Day", () => lighting.SetNight(false));
            Click("Night", () => lighting.SetNight(true));

            Bind(controls.Range.ToggleTargets, () => targets.Select(
                targets.Current == TargetMode.Reactive ? TargetMode.Qualification : TargetMode.Reactive));
            Click("Qualification", () => targets.Select(TargetMode.Qualification));
            Click("Reactive", () => targets.Select(TargetMode.Reactive));

            Bind(controls.Range.SetDistance3Yards, () => qualification.Yards = 3f, "Yards3");
            Bind(controls.Range.SetDistance7Yards, () => qualification.Yards = 7f, "Yards7");
            Bind(controls.Range.SetDistance15Yards, () => qualification.Yards = 15f, "Yards15");
            Bind(controls.Range.ToggleMatchDistance,
                () => qualification.MatchesShooterDistance = !qualification.MatchesShooterDistance, "MatchDistance");
        }

        hub.StatusChanged += RenderScreens;
        hub.StatusChanged += ForgetUnsavedZeros;
        hub.ZeroFinished += ShowZeroResult;
        hub.SaveZeroFinished += ShowSaveResult;
        shooters.Changed += RenderTrackers;
        RenderTrackers();
        RenderScreens();
    }

    private void OnDisable()
    {
        hub.StatusChanged -= RenderScreens;
        hub.StatusChanged -= ForgetUnsavedZeros;
        hub.ZeroFinished -= ShowZeroResult;
        hub.SaveZeroFinished -= ShowSaveResult;
        shooters.Changed -= RenderTrackers;
        foreach (var (action, run) in keys)
        {
            action.performed -= run;
            action.Disable();
        }
        keys.Clear();
        controls.Dispose();
    }

    private void Update()
    {
        foreach (var (shooter, status, zero, save) in rows)
        {
            status.text = Status(shooter);
            zero.SetEnabled(shooter.IsTracked);
            save.SetEnabled(unsavedZeros.Contains(HubConnection.Id(shooter.Device)));
        }
        // It needs the distance of a tracker, and True size already does what it does.
        if (IsOutdoor) root.Q("MatchDistance").SetEnabled(!view.TrueSize && shooters.Viewer != null);
    }

    private bool IsOutdoor => lighting != null;

    private void Bind(InputAction action, Action command, string button = null)
    {
        void Run(InputAction.CallbackContext _) => Execute(command);
        action.performed += Run;
        action.Enable();
        keys.Add((action, Run));
        if (button != null) Click(button, command);
    }

    private void Click(string button, Action command) =>
        root.Q<Button>(button).clicked += () => Execute(command);

    private void Execute(Action command)
    {
        command();
        Render();
    }

    private void Render()
    {
        bool isChoosing = hub.NeedsChoice || (isChangingScreen && hub.Screens.Count > 1);
        shooters.AcceptsShots = !isChoosing;
        // Disabled controls cannot take the keyboard focus from behind the question.
        root.Q("Hud").SetEnabled(!isChoosing);
        Show("ScreenDialog", isChoosing);
        Show("ChangeScreen", hub.Screens.Count > 1);
        root.Q<Label>("ScreenName").text = hub.ChosenScreen is { } chosen ? ScreenName(chosen.Id) : "Screen";
        if (isChoosing) FocusScreenButton();
        Show("Hud", !hidden);
        Show("QuitDialog", isQuitting);
        Show("LightControls", IsOutdoor);
        Show("TargetBar", IsOutdoor);
        Mark("Indoor", !IsOutdoor);
        Mark("Outdoor", IsOutdoor);
        Mark("TrueSize", view.TrueSize);
        Mark("Crosshairs", shooters.ShowCrosshairs);
        Mark("ZeroTarget", shooters.ShowZeroTarget);

        var uncalibrated = hub.RequestedScreen is { } id ? ScreenName(id) : "This screen";
        root.Q<Label>("ConnectionStatus").text =
            !hub.IsConnected ? "Not connected to Odyssey. Open Odyssey on this computer."
            : hub.NeedsCalibration ? $"{uncalibrated} is not calibrated. Calibrate it in Odyssey."
            : "Connected to Odyssey";
        root.Q("ConnectionDot").EnableInClassList("is-warning", !hub.IsConnected || hub.NeedsCalibration);
        Show("NoTrackers", hub.IsConnected && shooters.All.Count == 0);
        Show("ZeroHint", shooters.All.Count > 0);

        if (!IsOutdoor) return;
        Mark("Day", !lighting.IsNight);
        Mark("Night", lighting.IsNight);
        Mark("Qualification", targets.Current == TargetMode.Qualification);
        Mark("Reactive", targets.Current == TargetMode.Reactive);
        Show("DistanceControls", targets.Current == TargetMode.Qualification);
        Mark("Yards3", qualification.Yards == 3f);
        Mark("Yards7", qualification.Yards == 7f);
        Mark("Yards15", qualification.Yards == 15f);
        Mark("MatchDistance", qualification.MatchesShooterDistance);
    }

    private void Show(string element, bool visible) => root.Q(element).EnableInClassList("is-hidden", !visible);

    private void Mark(string button, bool on) => root.Q(button).EnableInClassList("is-on", on);

    // The labels of Odyssey Desktop, whose screen 1 has id 0.
    private static string ScreenName(byte id) => $"Screen {id + 1}";

    private void RenderScreens()
    {
        var list = root.Q("Screens");
        list.Clear();
        foreach (var screen in hub.Screens)
        {
            byte id = screen.Id;
            list.Add(new Button(() => Execute(() =>
            {
                isChangingScreen = false;
                hub.PickScreen(id);
            })) { text = ScreenName(id) });
        }
        Render();
    }

    private void FocusScreenButton()
    {
        var list = root.Q("Screens");
        // Later, because a button cannot take the focus before its dialog is shown.
        list.schedule.Execute(() =>
        {
            if (root.focusController.focusedElement is not VisualElement focused || !list.Contains(focused))
                list.Children().FirstOrDefault()?.Focus();
        });
    }

    private void RenderTrackers()
    {
        var list = root.Q("Trackers");
        list.Clear();
        rows.Clear();
        foreach (var shooter in shooters.All.OrderBy(s => s.Slot)) list.Add(TrackerRow(shooter));
        Render();
    }

    private VisualElement TrackerRow(Shooter shooter)
    {
        var number = Text($"{shooter.Slot + 1}", "tracker-number");
        number.style.backgroundColor = shooter.Color;
        var name = TrackerName(shooter.Device.Name, shooter.Device.ProductId, shooter.Device.Uuid);
        var header = Row("tracker-header", number, Text(name, "tracker-name"));
        var status = Text(Status(shooter), "tracker-status");

        string id = HubConnection.Id(shooter.Device);
        // The hub zeroes against whatever screen the tracker is aimed at.
        var zero = new Button(() =>
        {
            if (!shooter.IsTracked) return;
            zeroRequests[id] = true;
            hub.Zero(shooter.Device, shooter.Latest);
        }) { text = "Zero" };
        zero.SetEnabled(shooter.IsTracked);
        var save = new Button(() => hub.SaveZero(shooter.Device)) { text = "Save zero" };
        save.SetEnabled(unsavedZeros.Contains(id));
        var undo = new Button(() =>
        {
            zeroRequests[id] = false;
            hub.ResetZero(shooter.Device);
        }) { text = "Undo zero" };
        rows.Add((shooter, status, zero, save));
        return Row("tracker", header, status, Row("tracker-buttons", zero, save, undo));
    }

    /// <summary>The name of a tracker, or what Odyssey Desktop calls one without a name.</summary>
    public static string TrackerName(string name, ushort? productId, byte[] address)
    {
        if (!string.IsNullOrWhiteSpace(name)) return name;
        string product = productId switch
        {
            0x520F => "ATS VM",
            0x5210 => "ATS Lite",
            0x5211 => "ATS Lite1",
            _ => "Unknown",
        };
        return $"{product} · {address[4]:X2}{address[5]:X2}";
    }

    private string Status(Shooter shooter)
    {
        string state = shooter.IsTracked ? "Tracking" : "Not pointed at the screen";
        return zeroResults.TryGetValue(HubConnection.Id(shooter.Device), out var zero) && Time.unscaledTime < zero.until
            ? zero.text
            : state;
    }

    private void ShowZeroResult(ohc.uniffi.Device device, bool worked)
    {
        string id = HubConnection.Id(device);
        bool? isZero = zeroRequests.Remove(id, out var requested) ? requested : null;
        Report(id, ZeroOutcome(unsavedZeros, id, isZero, worked));
    }

    /// <summary>
    /// Records in <paramref name="unsaved"/> the end of a zero request and words it for the player.
    /// <paramref name="isZero"/> is true for Zero, false for Undo zero, and null when this game asked
    /// for neither.
    /// </summary>
    public static string ZeroOutcome(ISet<string> unsaved, string id, bool? isZero, bool worked)
    {
        if (!worked) return "Zero failed. Aim at the screen and try again.";
        if (isZero == false) unsaved.Remove(id);
        if (isZero != true) return "Zero updated";
        unsaved.Add(id);
        return "Zero updated. To keep it, select Save zero.";
    }

    private void ShowSaveResult(ohc.uniffi.Device device, bool worked)
    {
        string id = HubConnection.Id(device);
        if (worked) unsavedZeros.Remove(id);
        Report(id, worked ? "Zero saved." : "Couldn't save the zero. Select Save zero to try again.");
    }

    // Odyssey Desktop drops a zero that is not saved when it closes.
    private void ForgetUnsavedZeros()
    {
        if (hub.IsConnected) return;
        unsavedZeros.Clear();
        zeroRequests.Clear();
    }

    private void Report(string id, string text) => zeroResults[id] = (text, Time.unscaledTime + ZeroResultSeconds);

    private static VisualElement Row(string style, params VisualElement[] children)
    {
        var row = new VisualElement();
        row.AddToClassList(style);
        foreach (var child in children) row.Add(child);
        return row;
    }

    private static Label Text(string text, string style)
    {
        var label = new Label(text);
        label.AddToClassList(style);
        return label;
    }

    private static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
