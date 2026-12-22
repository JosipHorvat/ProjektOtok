using UnityEngine;

// A single set of reusable renderers. Markers travel along the simulated path,
// so their spacing also conveys how much speed is lost on a bounce.
internal sealed class GrenadeArc
{
    private readonly GameObject root;
    private readonly LineRenderer outline, path, landing, landingBorder, impact;
    private readonly LineRenderer[] pulses = new LineRenderer[4];
    private readonly SpriteRenderer source;
    private Vector3[] samples = new Vector3[256];
    private static readonly Color Ink = new Color(.115f,.047f,.035f,.82f);
    private static readonly Color Gold = new Color(1f,.77f,.16f,1f);
    private static readonly Color Hot = new Color(1f,.24f,.08f,1f);

    public GrenadeArc(Transform owner, SpriteRenderer source)
    {
        this.source = source;
        root = new GameObject("Throw preview");
        root.transform.SetParent(owner, false);
        outline = Line("Outline", .079f, Ink, 34);
        path = Line("Trajectory", .043f, Gold, 35);
        path.startColor = new Color(1f,.98f,.7f);
        path.endWidth = .032f;
        outline.endWidth = .067f;
        for (int i = 0; i < pulses.Length; i++)
            pulses[i] = Line("Pulse", .083f, Color.white, 36);
        landingBorder = Line("Endpoint outline", .063f, Ink, 37);
        landing = Line("Endpoint", .032f, Gold, 38);
        impact = Line("Enemy contact", .049f, Hot, 39);
        Hide();
    }

    private LineRenderer Line(string label, float width, Color color, int order)
    {
        var line = new GameObject(label).AddComponent<LineRenderer>();
        line.transform.SetParent(root.transform, false);
        line.sharedMaterial = source.sharedMaterial;
        line.sortingLayerID = source.sortingLayerID;
        line.sortingOrder = order;
        line.useWorldSpace = true;
        line.numCapVertices = 5;
        line.numCornerVertices = 3;
        line.startWidth = line.endWidth = width;
        line.startColor = line.endColor = color;
        return line;
    }

    public void Hide()
    {
        if (root.activeSelf) root.SetActive(false);
    }

    public void Draw(Vector2 point, Vector2 speed, int ground, float fuse)
    {
        if (!root.activeSelf) root.SetActive(true);
        int steps = Mathf.CeilToInt(fuse / Time.fixedDeltaTime);
        if (samples.Length <= steps) samples = new Vector3[steps + 1];
        int count = 1;
        samples[0] = point;
        bool touched = false;
        float pulse = .5f + .5f * Mathf.Sin(Time.time * 9f);
        for (int i = 0; i < steps; i++)
        {
            if (GrenadeFlight.Step(ref point, ref speed, ground) && !touched)
            {
                Ring(impact, point, .115f + .028f * pulse);
                touched = true;
            }
            samples[count++] = point;
            if (speed == Vector2.zero) break;
        }
        impact.enabled = touched;
        path.endColor = touched ? Hot : Gold;
        outline.positionCount = path.positionCount = count;
        outline.SetPositions(samples);
        path.SetPositions(samples);
        for (int i = 0; i < pulses.Length; i++)
        {
            float t = Mathf.Repeat(Time.time * .65f + i / (float)pulses.Length, 1f) * (count - 1);
            int k = Mathf.Min((int)t, count - 2);
            Vector3 segment = samples[k+1] - samples[k];
            Vector3 center = samples[k] + segment * (t-k);
            var bead = pulses[i];
            bead.enabled = segment.sqrMagnitude > .0003f;
            Vector3 tail = segment.normalized * .027f;
            bead.SetPosition(0,center - tail);
            bead.SetPosition(1,center + tail);
        }
        float radius = .14f + pulse * .04f;
        Ring(landingBorder,point,radius);
        Ring(landing,point,radius);
    }

    private static void Ring(LineRenderer line, Vector2 center, float radius)
    {
        const int sides = 32;
        line.loop = true;
        line.positionCount = sides;
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            line.SetPosition(i,center + radius * new Vector2(Mathf.Cos(angle),Mathf.Sin(angle)));
        }
    }
}
