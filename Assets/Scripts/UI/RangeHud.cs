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
    private readonly List<(InputAction action, Action<InputAction.CallbackContext> run)> keys = new();
    private readonly List<(Shooter shooter, Label status)> rows = new();
    private AppControls controls;
    private VisualElement root;
    private bool isQuitting;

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

        hub.ConnectionChanged += Render;
        hub.ZeroFinished += ShowZeroResult;
        shooters.Changed += RenderTrackers;
        RenderTrackers();
        Render();
    }

    private void OnDisable()
    {
        hub.ConnectionChanged -= Render;
        hub.ZeroFinished -= ShowZeroResult;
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
        foreach (var (shooter, status) in rows) status.text = Status(shooter);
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
        Show("Hud", !hidden);
        Show("QuitDialog", isQuitting);
        Show("LightControls", IsOutdoor);
        Show("TargetBar", IsOutdoor);
        Mark("Indoor", !IsOutdoor);
        Mark("Outdoor", IsOutdoor);
        Mark("TrueSize", view.TrueSize);
        Mark("Crosshairs", shooters.ShowCrosshairs);
        Mark("ZeroTarget", shooters.ShowZeroTarget);

        var status = root.Q<Label>("TrackersStatus");
        status.text = hub.IsConnected ? "No trackers connected. Turn on a tracker."
            : hub.NeedsCalibration ? "This screen is not calibrated. Calibrate it in Odyssey."
            : "Not connected to Odyssey. Open Odyssey on this computer.";
        Show("TrackersStatus", shooters.All.Count == 0);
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

    private void RenderTrackers()
    {
        var list = root.Q("Trackers");
        list.Clear();
        rows.Clear();
        foreach (var shooter in shooters.All.OrderBy(s => s.Slot))
        {
            var row = TrackerRow(shooter, out var status);
            list.Add(row);
            rows.Add((shooter, status));
        }
        Render();
    }

    private VisualElement TrackerRow(Shooter shooter, out Label status)
    {
        var number = Text($"{shooter.Slot + 1}", "tracker-number");
        number.style.backgroundColor = shooter.Color;
        var header = Row("tracker-header", number, Text(shooter.Device.Name, "tracker-name"));
        status = Text(Status(shooter), "tracker-status");

        var zero = new Button(() => hub.Zero(shooter.Device)) { text = "Zero" };
        var reset = new Button(() => hub.ResetZero(shooter.Device)) { text = "Reset zero" };
        return Row("tracker", header, status, Row("tracker-buttons", zero, reset));
    }

    private string Status(Shooter shooter)
    {
        string state = shooter.IsTracked ? "Tracking" : "Not pointed at the screen";
        return zeroResults.TryGetValue(HubConnection.Id(shooter.Device), out var zero) && Time.unscaledTime < zero.until
            ? zero.text
            : state;
    }

    private void ShowZeroResult(ohc.uniffi.Device device, bool worked) =>
        zeroResults[HubConnection.Id(device)] = (
            worked ? "Zero updated" : "Zero failed. Aim at the screen and try again.",
            Time.unscaledTime + ZeroResultSeconds);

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
