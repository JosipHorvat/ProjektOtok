using UnityEngine;

internal static class BlastVisual
{
    private static Sprite damageBands;
    private static Sprite wave, uniform;

    public static void Prepare(bool singleZone)
    {
        if (!wave) wave = MakeBlastSprite(true);
        if (singleZone)
        {
            if (!uniform) uniform = MakeBlastSprite(false,true);
        }
        else if (!damageBands) damageBands = MakeBlastSprite(false);
    }

    // Damage is continuous. These contours divide its radius into equal thirds.
    private static Sprite MakeBlastSprite(bool front, bool singleZone = false)
    {
        const int size = 384;
        const float half = size * .5f;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + .5f - half, y + .5f - half).magnitude / half;
            if (r >= 1f) continue;
            Color color;
            if (front)
            {
                float rim = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.83f,.99f,r));
                color = Color.Lerp(new Color(1f,.42f,.07f,.04f),new Color(1f,.91f,.64f,.95f),rim);
            }
            else
            {
                int zone = singleZone ? 0 : Mathf.Min(2,(int)(r * 3f));
                float edge = (singleZone ? 1f : (zone+1)/3f) - r;
                color = zone == 0 ? new Color(1f,.19f,.045f,.55f) :
                        zone == 1 ? new Color(1f,.055f,.025f,.36f) : new Color(.92f,.025f,.08f,.21f);
                color = Color.Lerp(color,new Color(1f,.78f,.34f,.9f),Mathf.Pow(1f-r,12f));
                // Dark keyline and warm inner rim stay legible on both bright and dark terrain.
                float stroke = Mathf.Clamp01((.032f-edge)*half);
                float highlight = Mathf.Clamp01((.012f-Mathf.Abs(edge-.017f))*half);
                color = Color.Lerp(color,new Color(.39f,.015f,.04f,.79f),stroke);
                color = Color.Lerp(color,Color.Lerp(new Color(1f,.91f,.55f,1f),
                    new Color(1f,.36f,.20f,1f),zone*.5f),highlight);
            }
            color.a *= Mathf.Clamp01((1f-r)*half);
            pixels[y * size + x] = color;
        }
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        var sprite = Sprite.Create(texture,new Rect(0,0,size,size),Vector2.one*.5f,half,0,SpriteMeshType.FullRect);
        sprite.name = front ? "Blast wave" : singleZone ? "Mine radius" : "Blast contours";
        return sprite;
    }

    public static System.Collections.IEnumerator Show(SpriteRenderer art, float radius, bool singleZone)
    {
        var transform = art.transform;
        var pulse = new GameObject("Pressure wave").AddComponent<SpriteRenderer>();
        pulse.transform.SetParent(transform,false);
        pulse.sprite = wave;
        pulse.sortingLayerID = art.sortingLayerID;
        art.sprite = singleZone ? uniform : damageBands;
        art.sortingOrder = 33;
        pulse.sortingOrder = 34;
        transform.rotation = Quaternion.identity;
        const float expand = .18f, holdUntil = .63f, duration = 1.05f;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            float growth = Mathf.Clamp01(t / expand);
            transform.localScale = Vector3.one * (radius * (1f - (1f-growth)*(1f-growth)));
            art.color = new Color(1,1,1,1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(holdUntil,duration,t)));
            pulse.transform.localScale = Vector3.one * Mathf.Lerp(.25f,1f,Mathf.Clamp01(t/.28f));
            pulse.color = new Color(1,1,1,1f-Mathf.InverseLerp(.23f,.42f,t));
            yield return null;
        }
        Object.Destroy(art.gameObject);
    }
}
