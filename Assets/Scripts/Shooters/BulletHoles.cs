using System.Collections.Generic;
using UnityEngine;

/// <summary>Turns shots into hits on whatever is behind that point of the screen.</summary>
public class BulletHoles : MonoBehaviour
{
    private const float SurfaceGap = 0.01f;
    private const float MissDistance = 100f;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

    [SerializeField] private Shooters shooters;
    [SerializeField] private Tracers tracers;
    [SerializeField] private GameObject bulletHole;
    [SerializeField, Tooltip("Reactive targets are far away, so their holes are drawn larger")]
    private float reactiveTargetScale = 2.5f;

    private readonly List<GameObject> holes = new();
    private MaterialPropertyBlock tint;

    private void Awake() => tint = new MaterialPropertyBlock();

    private void OnEnable() => shooters.Fired += Shoot;

    private void OnDisable() => shooters.Fired -= Shoot;

    public void Clear()
    {
        holes.ForEach(Destroy);
        holes.Clear();
    }

    private void Shoot(Shot shot)
    {
        var ray = Camera.main.ScreenPointToRay(OdysseySpace.ToPixels(shot.Aim));
        bool struck = Physics.Raycast(ray, out var hit);
        tracers.Fly(shot, struck ? hit.point : ray.GetPoint(MissDistance));
        if (!struck) return;

        // Holes are children of what they hit, so they move with it.
        var hole = Instantiate(
            bulletHole,
            hit.point + hit.normal * SurfaceGap,
            Quaternion.FromToRotation(Vector3.up, hit.normal));
        tint.SetColor(BaseColor, shot.Color);
        hole.GetComponent<Renderer>().SetPropertyBlock(tint);

        var reactiveTarget = hit.collider.GetComponentInParent<ReactiveTarget>();
        if (reactiveTarget != null) hole.transform.localScale *= reactiveTargetScale;
        hole.transform.SetParent(hit.collider.transform, true);
        holes.Add(hole);

        if (reactiveTarget != null) reactiveTarget.Hit();
    }
}
