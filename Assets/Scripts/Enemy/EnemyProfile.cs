using UnityEngine;

[CreateAssetMenu(menuName = "Otok/Enemy profile")]
public sealed class EnemyProfile : ScriptableObject
{
    [Min(1)] public float health = 100;
    [Min(1)] public float stability = 35;
    [Min(0)] public float walkSpeed = 1.25f;
    [Min(0)] public float chaseSpeed = 2.7f;
    [Range(0, 1)] public float hearing = 1;
    [Min(.1f)] public float investigationSeconds = 5;
    [Min(0)] public float spacing = .68f;
    [Min(1)] public int simultaneousAttackers = 2;
    [Min(0)] public float attackDamage = 25;
    [Min(.1f)] public float cooldown = 1.45f;
    public AnimationClip[] attacks;
    [Header("Last pickaxe throw")]
    public AnimationClip throwClip;
    [Range(0, 1)] public float throwHealthFraction = .45f;
    [Min(1)] public float minimumThrowRange = 2.8f;
    [Min(1)] public float maximumThrowRange = 6f;
    [Min(0)] public float throwDamage = 22f;
}
