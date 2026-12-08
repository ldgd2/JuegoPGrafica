using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Modelos reales (Poly Haven, CC0) en Resources/Campus: autos, jacarandás, arbustos, farolas, bancas,
/// hidrantes, macetas y la linterna. Les pone sus texturas (Resources/Campus/Tex) con materiales URP.
/// </summary>
public static class ModelosReales
{
    static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
    static readonly Dictionary<string, Material> materiales = new Dictionary<string, Material>();

    public static bool Existe(string nombre) => Prefab(nombre) != null;

    static GameObject Prefab(string nombre)
    {
        if (!prefabs.TryGetValue(nombre, out GameObject p))
        {
            p = Resources.Load<GameObject>("Campus/" + nombre);
            prefabs[nombre] = p;
            if (p == null) Debug.LogWarning($"ModelosReales: falta Resources/Campus/{nombre}.fbx");
        }
        return p;
    }

    /// <summary>
    /// Crea el modelo apoyado en <paramref name="pos"/> (la base del modelo), girado y escalado para que mida
    /// <paramref name="alto"/> de alto (en unidades de Unity). Devuelve null si el modelo no está.
    /// </summary>
    public static GameObject Crear(string nombre, Vector3 pos, Quaternion rot, float alto, Transform padre = null)
    {
        GameObject p = Prefab(nombre);
        if (p == null) return null;
        GameObject go = Object.Instantiate(p, padre);
        go.name = nombre;
        go.transform.SetPositionAndRotation(pos, rot);
        go.transform.localScale = Vector3.one;
        foreach (Collider c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);

        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        foreach (Renderer r in rs)
        {
            Material[] ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++) ms[i] = Material(ms[i] != null ? ms[i].name : nombre);
            r.sharedMaterials = ms;
        }

        // Escala por la altura real del modelo (no depende de las unidades del FBX)
        Bounds b = Limites(go);
        if (b.size.y > 0.001f)
        {
            go.transform.localScale = Vector3.one * (alto / b.size.y);
            b = Limites(go);
            go.transform.position += pos - new Vector3(b.center.x, b.min.y, b.center.z);
        }
        return go;
    }

    public static Bounds Limites(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
        return b;
    }

    /// <summary>Material URP con la textura que corresponde al nombre del material del FBX.</summary>
    public static Material Material(string nombreFbx)
    {
        string baseNom = nombreFbx.Replace(" (Instance)", "");
        int punto = baseNom.IndexOf('.');
        if (punto > 0) baseNom = baseNom.Substring(0, punto);
        if (materiales.TryGetValue(baseNom, out Material m) && m != null) return m;

        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(s != null ? s : Shader.Find("Standard")) { name = baseNom };
        string n = baseNom.ToLowerInvariant();
        Texture2D tex = Resources.Load<Texture2D>("Campus/Tex/" + baseNom + "_diff_1k");
        if (tex != null) { m.SetTexture("_BaseMap", tex); m.mainTexture = tex; }
        m.SetColor("_BaseColor", Color.white);
        m.SetFloat("_Smoothness", 0.18f);
        m.SetFloat("_Metallic", 0f);

        if (n.Contains("glass"))
        {
            m.SetColor("_BaseColor", new Color(0.55f, 0.6f, 0.62f));
            m.SetFloat("_Smoothness", 0.92f);
        }
        if (n.Contains("bulb") || n.EndsWith("_light"))
        {
            m.SetColor("_BaseColor", new Color(1f, 0.95f, 0.85f));
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(1f, 0.85f, 0.6f) * (HoraDelDia.EsDeNoche || HoraDelDia.EsAtardecer ? 3f : 0.2f));
        }
        if (n.Contains("leaves") || n.Contains("shrub"))
        {
            // Hojas: las dos caras
            m.SetFloat("_Cull", 0f);
            m.doubleSidedGI = true;
        }
        materiales[baseNom] = m;
        return m;
    }

    /// <summary>Material de suelo con textura repetida (pasto, asfalto, vereda…).</summary>
    public static Material Suelo(string textura, Color tinte, float repetir)
    {
        Texture2D tex = Resources.Load<Texture2D>("Campus/Tex/" + textura + "_diff_1k");
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        Material m = new Material(s != null ? s : Shader.Find("Standard")) { name = textura };
        m.SetColor("_BaseColor", tinte);
        m.SetFloat("_Smoothness", 0.08f);
        if (tex != null)
        {
            tex.wrapMode = TextureWrapMode.Repeat;
            m.SetTexture("_BaseMap", tex);
            m.SetTextureScale("_BaseMap", new Vector2(repetir, repetir));
        }
        return m;
    }
}
