using UnityEngine;
using UnityEngine.Audio;

[DisallowMultipleComponent, RequireComponent(typeof(PlayerRagdoll2D))]
public sealed class PlayerKnockdownSFX : MonoBehaviour
{
    [SerializeField] private AudioMixerGroup effects;
    [SerializeField] private AudioClip[] hits, falls, rises;
    [SerializeField, Range(0f, 1f)] private float hitVolume = 0.82f;
    [SerializeField, Range(0f, 1f)] private float fallVolume = 0.86f;
    [SerializeField, Range(0f, 1f)] private float riseVolume = 0.54f;

    private PlayerRagdoll2D ragdoll;
    private PlayerHealth health;
    private AudioSource source;
    private int lastHit = -1, lastFall = -1, lastRise = -1;
    private readonly System.Random random = new System.Random();

    private void Awake()
    {
        ragdoll = GetComponent<PlayerRagdoll2D>();
        health = GetComponent<PlayerHealth>();
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = effects;
    }

    private void OnEnable()
    {
        ragdoll.KnockdownStarted += OnHit;
        if (health) health.Damaged += OnDamage;
        ragdoll.KnockdownLanded += OnFall;
        ragdoll.RiseStarted += OnRise;
    }

    private void OnDisable()
    {
        ragdoll.KnockdownStarted -= OnHit;
        if (health) health.Damaged -= OnDamage;
        ragdoll.KnockdownLanded -= OnFall;
        ragdoll.RiseStarted -= OnRise;
    }

    private void OnDamage(float damage, Vector2 point, Vector2 direction)
    {
        if (ragdoll.IsKnockdownActive) return;
        bool lethal = health.CurrentHealth <= 0f;
        float weight = Mathf.Clamp01(damage / (health.MaximumHealth * .25f));
        source.pitch = lethal ? .78f : Mathf.Lerp(1.08f, .92f, weight);
        Play(hits, ref lastHit, hitVolume * (lethal ? 1f : Mathf.Lerp(.38f, .8f, weight)));
    }

    private void OnHit(Transform _)
    {
        source.pitch = 1f;
        Play(hits, ref lastHit, hitVolume);
    }

    private void OnFall()
    {
        source.pitch = ragdoll.IsFatalFall ? .83f : 1f;
        Play(falls, ref lastFall, fallVolume);
    }
    private void OnRise() => Play(rises, ref lastRise, riseVolume);

    private void Play(AudioClip[] clips, ref int last, float volume)
    {
        if (clips == null || clips.Length == 0) return;
        bool skip = clips.Length > 1 && last >= 0 && last < clips.Length;
        int next = random.Next(skip ? clips.Length - 1 : clips.Length);
        if (skip && next >= last) next++;
        if (clips[next] == null) return;
        source.PlayOneShot(clips[next], volume);
        last = next;
    }
}
