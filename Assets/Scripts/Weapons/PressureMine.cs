using UnityEngine;

[RequireComponent(typeof(CircleCollider2D))]
public sealed class PressureMine : MonoBehaviour
{
    [SerializeField, Min(.1f)] private float armDelay = 1.15f;
    [SerializeField, Min(.1f)] private float radius = .8f;
    private float age;
    private bool armed, spent;
    private SpriteRenderer art;

    private void Awake()
    {
        art = GetComponent<SpriteRenderer>();
        BlastVisual.Prepare(true);
        art.color = new Color(.6f,.63f,.59f);
    }

    private void FixedUpdate()
    {
        if (spent) return;
        age += Time.fixedDeltaTime;
        if (armed)
        {
            art.color = Color.Lerp(Color.white,new Color(1f,.47f,.29f),
                Mathf.Pow(Mathf.Max(0,Mathf.Cos((age-armDelay)*7f)),12f));
            return;
        }
        float t = Mathf.Clamp01(age / armDelay);
        float blink = .5f + .5f * Mathf.Cos(t * t * Mathf.PI * 8);
        art.color = Color.Lerp(new Color(.54f,.56f,.54f),new Color(1,.76f,.34f),blink*t);
        if (age < armDelay) return;
        armed = true;
        // A stationary actor may already be standing on the plate when it arms.
        var plate = GetComponent<CircleCollider2D>();
        foreach (var hit in Physics2D.OverlapCircleAll(plate.bounds.center,plate.bounds.extents.x))
        {
            if (plate.IsTouching(hit)) CheckStep(hit);
            if (spent) break;
        }
    }

    private void OnTriggerEnter2D(Collider2D other) => CheckStep(other);
    private void OnTriggerStay2D(Collider2D other) => CheckStep(other);

    private void CheckStep(Collider2D other)
    {
        if (!armed || spent || other.isTrigger) return;
        var enemy = other.GetComponent<EnemyHealth>();
        var player = other.GetComponent<PlayerHealth>();
        if ((!enemy || enemy.IsDead) && (!player || player.IsDead || player.IsInvulnerable)) return;
        if (player && player.TryGetComponent<PlayerRagdoll2D>(out var rag) && rag.IsKnockdownActive) return;
        if (enemy && enemy.TryGetComponent<EnemyPatrolMovement>(out var movement) && movement.IsKnockedDown) return;

        // Only a foot crossing the plate counts. Side contact and hands are ignored.
        Vector2 foot = other.ClosestPoint(transform.position);
        Vector2 local = transform.InverseTransformPoint(foot);
        if (Mathf.Abs(local.x) > .17f || local.y < -.07f || local.y > .14f ||
            other.bounds.min.y < transform.position.y - .19f) return;
        if (other.attachedRigidbody && other.attachedRigidbody.linearVelocity.y > 1f &&
            Vector2.Dot(other.attachedRigidbody.linearVelocity,transform.up) > 1f) return;

        spent = true;
        GetComponent<CircleCollider2D>().enabled = false;
        Vector2 center = transform.position;
        Vector2 source = center + (Vector2)transform.up * .09f;
        int cover = LayerMask.GetMask("Ground","Wall");
        var struck = new System.Collections.Generic.HashSet<GameObject>();
        EnemyPatrolStateMachine.ReportNoise(gameObject, center, 25f);
        foreach (var collider in Physics2D.OverlapCircleAll(center,radius))
        {
            if (collider.isTrigger || struck.Contains(collider.gameObject)) continue;
            var targetEnemy = collider.GetComponent<EnemyHealth>();
            var targetPlayer = collider.GetComponent<PlayerHealth>();
            if (!targetEnemy && !targetPlayer) continue;
            Vector2 point = collider.ClosestPoint(center);
            if (collider != other && Physics2D.Linecast(source,point + Vector2.up*.03f,cover)) continue;
            struck.Add(collider.gameObject);
            Strike(collider,targetEnemy,targetPlayer,point);
        }
        StartCoroutine(BlastVisual.Show(art,radius,true));
    }

    private void Strike(Collider2D other, EnemyHealth enemy, PlayerHealth player, Vector2 foot)
    {
        if (enemy && enemy.IsDead || player && (player.IsDead || player.IsInvulnerable)) return;
        float offset = other.bounds.center.x - transform.position.x;
        float side = Mathf.Abs(offset) > .035f ? Mathf.Sign(offset) :
            (other.attachedRigidbody && Mathf.Abs(other.attachedRigidbody.linearVelocity.x) > .1f
                ? Mathf.Sign(other.attachedRigidbody.linearVelocity.x) : -Mathf.Sign(other.transform.right.x));
        Vector2 direction = new Vector2(.64f * side, .77f);
        if (enemy) StrikeLegs(enemy,foot,direction);
        else
        {
            var hit = LegHit(CharacterHitRegion.LeftLeg,foot,direction,player.CurrentHealth,player.MaximumHealth);
            player.ReceiveBlastDamage(hit.FinalDamage,foot,direction,5.5f);
            if (!player.IsDead && player.TryGetComponent<PlayerDeathHandler>(out var receiver))
                receiver.TryKnockdown(foot,direction,5.5f);
        }
    }

    private static CombatHitData LegHit(CharacterHitRegion region, Vector2 point, Vector2 direction,
        float health, float maxHealth) => new CombatHitData(40f,1f,1f,2f,region,point,direction,health,maxHealth);

    private static void StrikeLegs(EnemyHealth enemy, Vector2 point, Vector2 direction)
    {
        var left = LegHit(CharacterHitRegion.LeftLeg,point,direction,enemy.CurrentHealth,enemy.MaximumHealth);
        if (enemy.TryGetComponent<EnemyLegDismemberment2D>(out var legs))
        {
            legs.ReceiveHitRegionDamage(left);
            legs.ReceiveHitRegionDamage(LegHit(CharacterHitRegion.RightLeg,point,direction,
                enemy.CurrentHealth,enemy.MaximumHealth));
        }
        // Health is charged once. Losing both legs starts the existing death sequence.
        enemy.ReceiveDamage(left,.7f);
        if (!enemy.IsDead && (!enemy.TryGetComponent<EnemyLimbCondition2D>(out var limbs) || limbs.RemainingLegCount > 0)
            && enemy.TryGetComponent<EnemyPatrolMovement>(out var patrol))
            patrol.TryKnockdown(point,direction,5.5f);
    }
}
