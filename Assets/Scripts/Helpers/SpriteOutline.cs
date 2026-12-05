using UnityEngine;

// Attaches a dilated silhouette SpriteRenderer behind a target SpriteRenderer
// to render a crisp pixel-art outline using Bunker/SpriteSilhouetteOutline.
public class SpriteOutline : MonoBehaviour
{
    const string ShaderName = "Bunker/SpriteSilhouetteOutline";
    const string ChildName = "Outline";

    static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");
    static Material sharedMaterial;

    [SerializeField] Color outlineColor = Color.white;
    [SerializeField, Min(0f)] float outlineWidth = 1f;

    SpriteRenderer source;
    SpriteRenderer outline;
    MaterialPropertyBlock propertyBlock;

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
        sharedMaterial.SetFloat(OutlineWidthId, 1f);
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
            if (candidate.gameObject.name == ChildName) continue;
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
        if (outline != null)
            outline.enabled = false;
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

        if (outline == null)
        {
            var existing = transform.Find(ChildName);
            GameObject childGo;
            if (existing != null)
            {
                childGo = existing.gameObject;
                outline = childGo.GetComponent<SpriteRenderer>();
                if (outline == null)
                    outline = childGo.AddComponent<SpriteRenderer>();
            }
            else
            {
                childGo = new GameObject(ChildName, typeof(SpriteRenderer));
                childGo.transform.SetParent(transform, false);
                outline = childGo.GetComponent<SpriteRenderer>();
            }

            childGo.transform.localPosition = Vector3.zero;
            childGo.transform.localRotation = Quaternion.identity;
            childGo.transform.localScale = Vector3.one;
        }

        var mat = GetSharedMaterial();
        if (mat != null && outline.sharedMaterial != mat)
            outline.sharedMaterial = mat;

        ApplyStyle();
    }

    void ApplyStyle()
    {
        if (outline == null) return;

        outline.color = outlineColor;

        if (!Mathf.Approximately(outlineWidth, 1f))
        {
            propertyBlock ??= new MaterialPropertyBlock();
            outline.GetPropertyBlock(propertyBlock);
            propertyBlock.SetFloat(OutlineWidthId, outlineWidth);
            outline.SetPropertyBlock(propertyBlock);
        }
        else if (propertyBlock != null)
        {
            outline.SetPropertyBlock(null);
            propertyBlock = null;
        }
    }

    void Sync()
    {
        if (source == null || outline == null) return;

        outline.sprite = source.sprite;
        outline.flipX = source.flipX;
        outline.flipY = source.flipY;
        outline.sortingLayerID = source.sortingLayerID;
        outline.sortingOrder = source.sortingOrder - 1;
        outline.enabled = source.enabled && source.sprite != null;
    }
}
