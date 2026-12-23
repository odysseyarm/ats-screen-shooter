using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>Stands random reactive targets up while it is enabled.</summary>
public class ReactiveRange : MonoBehaviour
{
    [SerializeField, Range(0.1f, 10f), Tooltip("Seconds between chances for a target to stand up")]
    private float interval = 0.5f;
    [SerializeField, Range(0f, 1f)] private float standUpChance = 0.45f;
    [SerializeField, Range(0f, 1f)] private float friendlyChance = 0.2f;
    [SerializeField, Range(1, 10)] private int maxStanding = 4;
    [SerializeField, Tooltip("Seconds a friendly target stands, from shortest to longest")]
    private Vector2 friendlySeconds = new Vector2(2f, 5f);
    [SerializeField, Tooltip("Hits to down an enemy, from fewest to most")]
    private Vector2Int enemyHits = Vector2Int.one;

    private ReactiveTarget[] targets;

    private void Awake() => targets = GetComponentsInChildren<ReactiveTarget>();

    private void OnEnable() => StartCoroutine(Run());

    private void OnDisable()
    {
        StopAllCoroutines();
        foreach (var target in targets) target.LieDown();
    }

    private IEnumerator Run()
    {
        yield return new WaitForSeconds(1f);
        while (true)
        {
            var down = targets.Where(t => !t.IsUp).ToArray();
            if (targets.Length - down.Length < maxStanding && down.Length > 0 && Random.value < standUpChance)
                StandUp(down[Random.Range(0, down.Length)]);
            yield return new WaitForSeconds(interval);
        }
    }

    private void StandUp(ReactiveTarget target)
    {
        bool friendly = Random.value < friendlyChance;
        target.StandUp(friendly, friendly ? 1 : Random.Range(enemyHits.x, enemyHits.y + 1));
        if (friendly) StartCoroutine(LieDownLater(target));
    }

    private IEnumerator LieDownLater(ReactiveTarget friendly)
    {
        float until = Time.time + Random.Range(friendlySeconds.x, friendlySeconds.y);
        // Stops when it is shot, so that it does not end the next time the target stands up.
        while (friendly.IsUp && Time.time < until) yield return null;
        friendly.LieDown();
    }
}
