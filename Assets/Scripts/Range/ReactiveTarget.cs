using System.Collections;
using UnityEngine;

/// <summary>A steel target that stands up, and falls when it has been hit enough.</summary>
[RequireComponent(typeof(Animator))]
public class ReactiveTarget : MonoBehaviour
{
    private enum State { Down, Enemy, Friendly }

    private static readonly int StandUpTrigger = Animator.StringToHash("StandUp");
    private static readonly int KnockDownTrigger = Animator.StringToHash("KnockDown");

    [SerializeField, Tooltip("How long a target that was shot keeps its color while it falls")]
    private float colorChangeDelay = 0.5f;
    [SerializeField] private Collider targetCollider;
    [SerializeField] private Renderer targetRenderer;

    [Header("Day materials")]
    [SerializeField] private Material enemyMaterialDay;
    [SerializeField] private Material friendlyMaterialDay;
    [SerializeField] private Material inactiveMaterialDay;

    [Header("Night materials")]
    [SerializeField] private Material enemyMaterialNight;
    [SerializeField] private Material friendlyMaterialNight;
    [SerializeField] private Material inactiveMaterialNight;

    private Animator animator;
    private RangeLighting lighting;
    private State state;
    private int hitsLeft;

    public bool IsUp => state != State.Down;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        lighting = FindAnyObjectByType<RangeLighting>();
    }

    private void OnEnable()
    {
        lighting.Changed += SetMaterial;
        targetCollider.enabled = IsUp;
        SetMaterial();
    }

    private void OnDisable() => lighting.Changed -= SetMaterial;

    public void StandUp(bool friendly, int hitsToDown)
    {
        StopAllCoroutines();
        hitsLeft = hitsToDown;
        Set(friendly ? State.Friendly : State.Enemy, StandUpTrigger, KnockDownTrigger);
        SetMaterial();
    }

    public void LieDown()
    {
        if (!IsUp) return;
        Set(State.Down, KnockDownTrigger, StandUpTrigger);
        SetMaterial();
    }

    public void Hit()
    {
        if (!IsUp || --hitsLeft > 0) return;
        Set(State.Down, KnockDownTrigger, StandUpTrigger);
        StartCoroutine(SetMaterialAfterFall());
    }

    private void Set(State next, int trigger, int opposite)
    {
        state = next;
        targetCollider.enabled = IsUp;
        animator.ResetTrigger(opposite);
        animator.SetTrigger(trigger);
    }

    private IEnumerator SetMaterialAfterFall()
    {
        yield return new WaitForSeconds(colorChangeDelay);
        SetMaterial();
    }

    private void SetMaterial() => targetRenderer.sharedMaterial = (state, lighting.IsNight) switch
    {
        (State.Enemy, false) => enemyMaterialDay,
        (State.Enemy, true) => enemyMaterialNight,
        (State.Friendly, false) => friendlyMaterialDay,
        (State.Friendly, true) => friendlyMaterialNight,
        (_, false) => inactiveMaterialDay,
        (_, true) => inactiveMaterialNight,
    };
}
