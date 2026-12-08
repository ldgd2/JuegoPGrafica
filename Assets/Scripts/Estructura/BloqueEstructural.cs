using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum TipoBloque
{
    Muro,
    Losa,
    Fachada,
    Columna
}

/// <summary>
/// Un pedazo del edificio (trozo de muro, de losa o de fachada) que puede agrietarse y romperse.
/// - Recibe daño de golpes (tubo), objetos lanzados, escombros, explosiones y del fuego cercano.
/// - Se oscurece y suelta polvo/pedacitos a medida que se daña.
/// - Al romperse se desprende en trozos con física (que a su vez pueden herir y ser recogidos/lanzados).
/// - Avisa a <see cref="EdificioDestructible"/> para que revise si lo de arriba se quedó sin apoyo (derrumbe en cadena).
/// </summary>
public class BloqueEstructural : MonoBehaviour, IDanable
{
    public TipoBloque Tipo { get; private set; }
    public Vector3Int Celda { get; private set; }
    public Bounds Limites { get; private set; }

    /// <summary>Pieza sobre la que se apoya (fachada nueva). Si se rompe, esta también cae.</summary>
    public BloqueEstructural Apoyo { get; set; }
    /// <summary>Pieza base de la fachada: se sostiene mientras exista la losa en la que está apoyada.</summary>
    public bool Anclado { get; set; }

    float vidaMaxima = 200f;
    float vida = 200f;
    bool roto;
    float ultimoPolvo;
    float ultimoPedacito;
    float ultimoSonido;

    Renderer rend;
    MaterialPropertyBlock mpb;
    Color colorBase = Color.white;

    public float VidaActual => vida;
    public float VidaMaxima => vidaMaxima;
    public bool EstaVivo => !roto;
    public float PorcentajeVida => vidaMaxima > 0f ? vida / vidaMaxima : 0f;

    public void Configurar(TipoBloque tipo, Vector3Int celda, Bounds limites, float vidaInicial)
    {
        Tipo = tipo;
        Celda = celda;
        Limites = limites;
        vidaMaxima = vida = Mathf.Max(1f, vidaInicial);
        rend = GetComponent<Renderer>();
        mpb = new MaterialPropertyBlock();
        if (rend != null && rend.sharedMaterial != null)
        {
            Material m = rend.sharedMaterial;
            if (m.HasProperty("_BaseColor")) colorBase = m.GetColor("_BaseColor");
            else if (m.HasProperty("_Color")) colorBase = m.color;
        }
    }

    public void RecibirDano(InfoDano info)
    {
        if (roto || info.Cantidad <= 0f)
        {
            return;
        }

        float factor;
        switch (info.Tipo)
        {
            case TipoDano.Contundente: factor = Tipo == TipoBloque.Losa ? 0.35f : 1f; break;
            case TipoDano.Derrumbe: factor = Tipo == TipoBloque.Losa ? 0.6f : 1f; break;
            case TipoDano.Fuego: factor = 0.8f; break;
            case TipoDano.Generico: factor = 1f; break;
            default: factor = 0f; break;
        }
        if (factor <= 0f)
        {
            return;
        }

        vida -= info.Cantidad * factor;
        Vector3 punto = info.PuntoImpacto != Vector3.zero ? info.PuntoImpacto : Limites.center;

        ActualizarAspectoDano();

        if (info.Tipo != TipoDano.Fuego)
        {
            if (Time.time - ultimoPolvo > 0.25f)
            {
                ultimoPolvo = Time.time;
                EfectosEstructura.Polvo(punto, 0.6f + (1f - PorcentajeVida));
            }
            if (Time.time - ultimoSonido > 0.4f && info.Cantidad > 8f)
            {
                ultimoSonido = Time.time;
                EfectosEstructura.SonidoGolpe(punto, 0.5f);
            }
            // Pedacitos que saltan con cada golpe fuerte.
            if (info.Cantidad > 15f)
            {
                EdificioDestructible.CrearEscombro(punto - info.DireccionImpacto.normalized * 0.2f,
                    Random.Range(0.12f, 0.3f), colorBase * 0.85f, rend != null ? rend.sharedMaterial : null,
                    -info.DireccionImpacto * 2f + Random.insideUnitSphere * 1.5f, hiere: false);
            }
        }

        if (vida <= 0f)
        {
            Romper(info.DireccionImpacto);
        }
    }

    /// <summary>El fuego no "prende" el concreto: lo debilita poco a poco (lo maneja <see cref="EdificioDestructible"/>).</summary>
    public void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f) { }

    void Update()
    {
        // Un bloque muy dañado se va desmoronando solo (polvo y pedacitos que caen).
        if (roto || PorcentajeVida > 0.45f)
        {
            return;
        }

        if (Time.time - ultimoPedacito > Random.Range(2.5f, 6f))
        {
            ultimoPedacito = Time.time;
            Vector3 p = new Vector3(
                Random.Range(Limites.min.x, Limites.max.x),
                Limites.min.y + Limites.size.y * Random.Range(0.1f, 0.9f),
                Random.Range(Limites.min.z, Limites.max.z));
            EdificioDestructible.CrearEscombro(p, Random.Range(0.1f, 0.22f), colorBase * 0.8f,
                rend != null ? rend.sharedMaterial : null, Vector3.zero, hiere: false);
            EfectosEstructura.Polvo(p, 0.4f);
        }
    }

    void ActualizarAspectoDano()
    {
        if (rend == null)
        {
            return;
        }
        float dano = 1f - Mathf.Clamp01(PorcentajeVida);
        Color c = Color.Lerp(colorBase, colorBase * 0.35f + new Color(0.05f, 0.04f, 0.03f), dano * 0.9f);
        c.a = colorBase.a;
        rend.GetPropertyBlock(mpb);
        mpb.SetColor("_BaseColor", c);
        mpb.SetColor("_Color", c);
        rend.SetPropertyBlock(mpb);
    }

    /// <summary>Rompe el bloque: se desprende en trozos con física y avisa del posible derrumbe en cadena.</summary>
    public void Romper(Vector3 direccion = default)
    {
        if (roto)
        {
            return;
        }
        roto = true;
        vida = 0f;

        Bounds b = Limites;
        Material mat = rend != null ? rend.sharedMaterial : null;

        // Trozos proporcionales al tamaño del bloque.
        float volumen = Mathf.Max(0.05f, b.size.x * b.size.y * b.size.z);
        int cantidad = Mathf.Clamp(Mathf.RoundToInt(volumen * 1.6f), 3, Tipo == TipoBloque.Losa ? 12 : 9);
        float lado = Mathf.Clamp(Mathf.Pow(volumen / cantidad, 1f / 3f), 0.25f, 1.25f);
        for (int i = 0; i < cantidad; i++)
        {
            Vector3 p = new Vector3(
                Random.Range(b.min.x, b.max.x),
                Random.Range(b.min.y, b.max.y),
                Random.Range(b.min.z, b.max.z));
            float tam = lado * Random.Range(0.6f, 1.15f);
            Vector3 impulso = direccion.normalized * Random.Range(1f, 4f) + Random.insideUnitSphere * 1.2f;
            EdificioDestructible.CrearEscombro(p, tam, colorBase * Random.Range(0.75f, 1f), mat, impulso, hiere: true);
        }

        EfectosEstructura.Polvo(b.center, 2.2f + volumen * 0.15f);
        EfectosEstructura.SonidoDerrumbe(b.center, Mathf.Clamp01(0.4f + volumen * 0.05f));

        // Si se rompe una losa, la gente que estaba parada encima cae.
        if (Tipo == TipoBloque.Losa)
        {
            DerribarPersonasEncima(b);
        }

        EdificioDestructible.Instancia?.NotificarBloqueRoto(this);
        Destroy(gameObject);
    }

    void DerribarPersonasEncima(Bounds b)
    {
        Bounds zona = b;
        zona.Expand(new Vector3(0.2f, 0f, 0.2f));
        zona.max += Vector3.up * 2.2f;
        foreach (Collider c in Physics.OverlapBox(zona.center, zona.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
        {
            SaludNPC npc = c.GetComponentInParent<SaludNPC>();
            if (npc != null && npc.EstaVivo)
            {
                // Cae con el piso: el daño depende de la altura de la caída (CaidaNPC).
                CaidaNPC caida = npc.GetComponent<CaidaNPC>();
                if (caida == null) caida = npc.gameObject.AddComponent<CaidaNPC>();
                caida.Caer(Vector3.down * 1.5f);
                npc.RecibirDano(new InfoDano(12f, TipoDano.Derrumbe, gameObject, true));
            }
        }
    }
}

/// <summary>Efectos de polvo y sonidos de estructura, creados por código (sin prefabs).</summary>
public static class EfectosEstructura
{
    static AudioClip crujido;
    static AudioClip derrumbe;
    static Material materialPolvo;
    static int polvosActivos;

    public static void SonidoGolpe(Vector3 p, float volumen)
    {
        if (crujido == null) crujido = SonidosSintetizados.Crujido();
        AudioSource.PlayClipAtPoint(crujido, p, volumen);
    }

    public static void SonidoDerrumbe(Vector3 p, float volumen)
    {
        if (derrumbe == null) derrumbe = SonidosSintetizados.Retumbo(1.4f);
        AudioSource.PlayClipAtPoint(derrumbe, p, volumen);
    }

    public static void Polvo(Vector3 posicion, float intensidad)
    {
        if (polvosActivos > 40)
        {
            return;
        }

        GameObject go = new GameObject("Polvo");
        go.transform.position = posicion;
        ParticleSystem ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.5f;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.6f * intensidad);
        main.startSize = new ParticleSystem.MinMaxCurve(0.4f * intensidad, 1.4f * intensidad);
        main.startColor = new Color(0.55f, 0.52f, 0.48f, 0.55f);
        main.gravityModifier = 0.05f;
        main.maxParticles = 60;
        main.stopAction = ParticleSystemStopAction.Destroy;

        var emision = ps.emission;
        emision.rateOverTime = 0f;
        emision.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Clamp(8 * intensidad, 4, 50)) });

        var forma = ps.shape;
        forma.shapeType = ParticleSystemShapeType.Sphere;
        forma.radius = 0.3f * intensidad;

        var color = ps.colorOverLifetime;
        color.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0.6f, 0f), new GradientAlphaKey(0f, 1f) });
        color.color = g;

        var tam = ps.sizeOverLifetime;
        tam.enabled = true;
        tam.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));

        ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
        if (materialPolvo == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit");
            if (s != null)
            {
                materialPolvo = new Material(s);
                materialPolvo.SetFloat("_Surface", 1f);
                materialPolvo.SetFloat("_Blend", 0f);
                materialPolvo.SetOverrideTag("RenderType", "Transparent");
                materialPolvo.renderQueue = 3000;
                materialPolvo.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                materialPolvo.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                materialPolvo.SetInt("_ZWrite", 0);
                materialPolvo.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                Texture2D tex = CrearTexturaPolvo();
                materialPolvo.SetTexture("_BaseMap", tex);
                materialPolvo.mainTexture = tex;
            }
        }
        if (materialPolvo != null) pr.sharedMaterial = materialPolvo;

        polvosActivos++;
        ps.Play();
        Object.Destroy(go, 4.5f);
        ContadorPolvo contador = go.AddComponent<ContadorPolvo>();
        contador.alDestruir = () => polvosActivos--;
    }

    static Texture2D CrearTexturaPolvo()
    {
        const int n = 64;
        Texture2D t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float dx = (x - n / 2f) / (n / 2f), dy = (y - n / 2f) / (n / 2f);
            float d = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - d);
            a = a * a * (0.7f + 0.3f * Mathf.PerlinNoise(x * 0.15f, y * 0.15f));
            t.SetPixel(x, y, new Color(1f, 1f, 1f, a));
        }
        t.Apply();
        return t;
    }

    class ContadorPolvo : MonoBehaviour
    {
        public System.Action alDestruir;
        void OnDestroy() => alDestruir?.Invoke();
    }
}
