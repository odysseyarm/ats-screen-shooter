using UnityEngine;

public enum TargetMode
{
    Qualification,
    Reactive,
}

/// <summary>Shows one kind of target at a time.</summary>
public class TargetModes : MonoBehaviour
{
    [SerializeField] private GameObject qualification;
    [SerializeField] private GameObject reactive;
    [SerializeField] private BulletHoles bulletHoles;

    public TargetMode Current { get; private set; }

    private void Start() => Select(TargetMode.Qualification);

    public void Select(TargetMode mode)
    {
        bulletHoles.Clear();
        Current = mode;
        qualification.SetActive(mode == TargetMode.Qualification);
        reactive.SetActive(mode == TargetMode.Reactive);
    }
}
