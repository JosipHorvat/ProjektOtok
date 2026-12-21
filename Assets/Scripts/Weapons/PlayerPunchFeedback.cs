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
    private readonly SpriteRenderer[] streaks = new SpriteRenderer[8];
    private Sprite streakSprite;
    private Vector3 origin;
    private float burstStart, burstSize, direction;
    private int activeCount;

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
        ClearBurst();
    }

    private void OnDestroy()
    {
        if (streakSprite) Destroy(streakSprite);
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
        if (impacts != null && impacts.Length >= n && impacts[n - 1])
            sound.PlayOneShot(impacts[n - 1], volume);

        if (!streakSprite) CreateBurst();
        origin = melee.ContactPoint;
        origin.z = transform.position.z;
        direction = melee.AttackDirection.x;
        burstStart = Time.time;
        burstSize = .68f + .21f * n;
        activeCount = 2 + n * 2;
    }

    private void CreateBurst()
    {
        // Reuse a single white quad and the player's sprite sorting layer.
        var white = Texture2D.whiteTexture;
        streakSprite = Sprite.Create(white, new Rect(0, 0, white.width, white.height),
            new Vector2(.5f, .5f), white.width, 0, SpriteMeshType.FullRect);
        var body = GetComponentInChildren<SpriteRenderer>();
        for (int i = 0; i < streaks.Length; i++)
        {
            var ray = new GameObject("Punch impact").AddComponent<SpriteRenderer>();
            ray.transform.SetParent(transform, false);
            ray.sprite = streakSprite;
            if (body) ray.sortingLayerID = body.sortingLayerID;
            ray.sortingOrder = 100;
            ray.enabled = false;
            streaks[i] = ray;
        }
    }

    private void LateUpdate()
    {
        if (activeCount == 0) return;
        float t = (Time.time - burstStart) / .125f;
        if (t >= 1f) { ClearBurst(); return; }

        float fade = 1f - t;
        for (int i = 0; i < activeCount; i++)
        {
            var ray = streaks[i];
            float angle = (i * 137.5f + 32f) * Mathf.Deg2Rad;
            var axis = new Vector3(direction * Mathf.Cos(angle), Mathf.Sin(angle), 0);
            float length = (i % 2 == 0 ? .19f : .115f) * burstSize;
            ray.transform.position = origin + axis * (length * (.55f + 1.65f * (1f - fade * fade)));
            ray.transform.right = axis;
            ray.transform.localScale = new Vector3(length * fade, .027f * burstSize * fade, 1f);
            ray.color = new Color(1f, .77f + fade * .21f, .43f + fade * .38f, fade);
            ray.enabled = true;
        }
    }

    private void ClearBurst()
    {
        for (int i = 0; i < activeCount; i++)
            if (streaks[i]) streaks[i].enabled = false;
        activeCount = 0;
    }
}

