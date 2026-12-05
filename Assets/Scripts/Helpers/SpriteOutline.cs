using UnityEngine;

// Attaches 8 offset solid-silhouette SpriteRenderers behind a target SpriteRenderer
// to render a crisp 1-art-pixel outline that never clips on tight 16x16 sprite edges
// and never bleeds into neighbouring spritesheet frames.
public class SpriteOutline : MonoBehaviour
{
    const string ShaderName = "Bunker/SpriteSilhouetteOutline";
    const string ChildPrefix = "Outline";
    const float DefaultPixelsPerUnit = 16f;

    static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
    static readonly Vector2[] Directions =
    {
        new Vector2( 1f,  0f),
        new Vector2(-1f,  0f),
        new Vector2( 0f,  1f),
        new Vector2( 0f, -1f),
        new Vector2( 1f,  1f),
        new Vector2(-1f,  1f),
        new Vector2( 1f, -1f),
        new Vector2(-1f, -1f),
    };

    static Material sharedMaterial;

    [SerializeField] Color outlineColor = Color.white;
    [SerializeField, Min(0f)] float outlineWidth = 1f;

    SpriteRenderer source;
    SpriteRenderer[] outlines;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        if (sharedMaterial == null) return;
        if (Application.isPlaying)
            Destroy(sharedMaterial);
        else
            DestroyImmediate(sharedMaterial);
        sharedMaterial = null;
    }

    static Material GetSharedMaterial()
    {
        if (sharedMaterial != null) return sharedMaterial;

        var shader = Shader.Find(ShaderName);
        if (shader == null) return null;

        sharedMaterial = new Material(shader)
        {
            hideFlags = HideFlags.HideAndDontSave
        };
        // Zero UV dilation: each child renders the exact sprite silhouette at a 1-pixel world offset
        sharedMaterial.SetFloat(OutlineWidthId, 0f);
        return sharedMaterial;
    }

    public static SpriteOutline Ensure(GameObject target, Color? color = null, float outlineWidth = 1f)
    {
        if (target == null) return null;

        var primary = FindPrimarySpriteRenderer(target);
        if (primary == null) return null;

        if (!primary.TryGetComponent<SpriteOutline>(out var component))
            component = primary.gameObject.AddComponent<SpriteOutline>();

        component.Configure(color ?? Color.white, outlineWidth);
        return component;
    }

    static SpriteRenderer FindPrimarySpriteRenderer(GameObject target)
    {
        if (target.TryGetComponent<SpriteRenderer>(out var rootRenderer))
            return rootRenderer;

        foreach (var candidate in target.GetComponentsInChildren<SpriteRenderer>(true))
        {
            if (candidate == null) continue;
            if (candidate.gameObject.name.StartsWith(ChildPrefix)) continue;
            if (candidate.GetComponentInParent<WorldLifeBar>(true) != null) continue;
            if (candidate.GetComponentInParent<PixelSmoke>(true) != null) continue;
            return candidate;
        }

        return null;
    }

    void Awake()
    {
        EnsureInitialized();
        Sync();
    }

    void OnEnable()
    {
        EnsureInitialized();
        Sync();
    }

    void OnDisable()
    {
        if (outlines == null) return;
        for (int i = 0; i < outlines.Length; i++)
        {
            if (outlines[i] != null)
                outlines[i].enabled = false;
        }
    }

    void LateUpdate()
    {
        Sync();
    }

    public void Configure(Color color, float width)
    {
        outlineColor = color;
        outlineWidth = Mathf.Max(0f, width);
        EnsureInitialized();
        ApplyStyle();
        Sync();
    }

    void EnsureInitialized()
    {
        if (source == null)
            source = GetComponent<SpriteRenderer>();
        if (source == null) return;

        if (outlines == null || outlines.Length != Directions.Length)
            outlines = new SpriteRenderer[Directions.Length];

        var mat = GetSharedMaterial();
        for (int i = 0; i < Directions.Length; i++)
        {
            if (outlines[i] == null)
            {
                string childName = $"{ChildPrefix}_{i}";
                var existing = transform.Find(childName);
                GameObject childGo;
                if (existing != null)
                {
                    childGo = existing.gameObject;
                    outlines[i] = childGo.GetComponent<SpriteRenderer>();
                    if (outlines[i] == null)
                        outlines[i] = childGo.AddComponent<SpriteRenderer>();
                }
                else
                {
                    childGo = new GameObject(childName, typeof(SpriteRenderer));
                    childGo.transform.SetParent(transform, false);
                    outlines[i] = childGo.GetComponent<SpriteRenderer>();
                }

                childGo.transform.localRotation = Quaternion.identity;
                childGo.transform.localScale = Vector3.one;
            }

            if (mat != null && outlines[i].sharedMaterial != mat)
                outlines[i].sharedMaterial = mat;
        }

        ApplyStyle();
    }

    void ApplyStyle()
    {
        if (outlines == null) return;
        for (int i = 0; i < outlines.Length; i++)
        {
            if (outlines[i] != null)
                outlines[i].color = outlineColor;
        }
    }

    void Sync()
    {
        if (source == null || outlines == null) return;

        Sprite sprite = source.sprite;
        bool visible = source.enabled && sprite != null && outlineWidth > 0f;
        float ppu = sprite != null && sprite.pixelsPerUnit > 0f ? sprite.pixelsPerUnit : DefaultPixelsPerUnit;
        float step = outlineWidth / ppu;

        for (int i = 0; i < outlines.Length; i++)
        {
            var r = outlines[i];
            if (r == null) continue;

            r.enabled = visible;
            if (!visible) continue;

            r.sprite = sprite;
            r.flipX = source.flipX;
            r.flipY = source.flipY;
            r.sortingLayerID = source.sortingLayerID;
            r.sortingOrder = source.sortingOrder - 1;
            Vector2 dir = Directions[i];
            r.transform.localPosition = new Vector3(dir.x * step, dir.y * step, 0f);
        }
    }
}
