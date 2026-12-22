using UnityEngine;
using UnityEngine.Audio;

[DisallowMultipleComponent, RequireComponent(typeof(PlayerMeleeAttackController))]
public sealed class PlayerPunchFeedback : MonoBehaviour
{
    [SerializeField] private AudioMixerGroup effects;
    [SerializeField] private AudioClip swing;
    [SerializeField] private AudioClip[] impacts;
    [SerializeField, Range(0, 1)] private float volume = .8f;

    private PlayerMeleeAttackController melee;
    private AudioSource sound;
    private bool swung;

    private void Awake()
    {
        melee = GetComponent<PlayerMeleeAttackController>();
        sound = gameObject.AddComponent<AudioSource>();
        sound.playOnAwake = false;
        sound.outputAudioMixerGroup = effects;
        sound.spatialBlend = 0f;
    }

    private void OnEnable()
    {
        melee.AttackAnimationStarted += Prepare;
        melee.DamageApplied += Impact;
    }

    private void OnDisable()
    {
        melee.AttackAnimationStarted -= Prepare;
        melee.DamageApplied -= Impact;
    }

    private void Prepare(string _) => swung = false;

    private void Update()
    {
        if (swung || !melee.IsPunching || melee.AttackPhase < -.54f) return;
        swung = true;
        if (swing) sound.PlayOneShot(swing, volume * (.28f + .065f * melee.PunchNumber));
    }

    private void Impact(bool hit)
    {
        if (!hit || !melee.IsPunching) return;
        int n = melee.PunchNumber;
        if (impacts != null && n > 0 && impacts.Length >= n && impacts[n - 1])
            sound.PlayOneShot(impacts[n - 1], volume);
    }
}
