using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// La linterna del jugador: [L] la enciende o apaga. Ilumina hacia donde miras, gasta batería y parpadea
/// cuando se está acabando. Si mueres, se te cae junto al cuerpo. Otra linterna recarga la batería.
/// </summary>
public class LinternaJugador : MonoBehaviour
{
    public bool Tiene { get; private set; }
    public bool Encendida { get; private set; }
    public float Bateria { get; private set; } = 1f;

    const float Duracion = 420f;   // segundos de luz con batería llena
    const float IntensidadFoco = 32f, IntensidadHalo = 1.1f;
    Light foco, halo;
    SaludJugador salud;
    float avisoHasta;
    float proximoParpadeo;

    System.Collections.IEnumerator Start()
    {
        salud = GetComponent<SaludJugador>();
        if (salud != null) salud.AlMorirEntidad += _ => Soltar();
        // De noche, una cerca de donde empiezas (cuando la historia ya te puso en el aula del parcial)
        yield return new WaitForSeconds(1.5f);
        if (HoraDelDia.EsDeNoche || HoraDelDia.EsAtardecer)
        {
            Vector3 cerca = transform.position + transform.right * 1.0f + transform.forward * 1.3f + Vector3.up * 1.2f;
            if (Physics.Raycast(cerca, Vector3.down, out RaycastHit h, 3f, ~0, QueryTriggerInteraction.Ignore))
                LinternaItem.Crear(h.point + Vector3.up * 0.08f, Random.Range(0.55f, 0.9f), false);
        }
    }

    public void Recoger(float bateria)
    {
        bool nueva = !Tiene;
        Tiene = true;
        Bateria = Mathf.Max(Bateria * (nueva ? 0f : 1f), bateria);
        avisoHasta = Time.time + 4f;
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            nueva ? "Tienes una linterna. [L] para encenderla o apagarla." : $"Cambiaste las pilas: linterna al {Mathf.RoundToInt(Bateria * 100f)} %.",
            TipoIndicacion.Informativa, 4f);
        if (nueva && (HoraDelDia.EsDeNoche || HoraDelDia.EsAtardecer)) Encender(true);
    }

    void Soltar()
    {
        if (!Tiene) return;
        Encender(false);
        Tiene = false;
        LinternaItem.Crear(transform.position + transform.forward * 0.4f + Vector3.up * 0.3f, Bateria, false);
        Bateria = 1f;
    }

    void Encender(bool si)
    {
        if (si && (!Tiene || Bateria <= 0f)) si = false;
        Encendida = si;
        AsegurarLuz();
        if (foco != null) foco.enabled = si;
        if (halo != null) halo.enabled = si;
        SonidosSintetizadosClick();
    }

    void SonidosSintetizadosClick()
    {
        Camera cam = Camera.main;
        if (cam != null) AudioSource.PlayClipAtPoint(ClipClick(), cam.transform.position, 0.35f);
    }

    static AudioClip click;
    static AudioClip ClipClick()
    {
        if (click != null) return click;
        int n = 1400;
        float[] d = new float[n];
        for (int i = 0; i < n; i++) d[i] = (Random.value * 2f - 1f) * Mathf.Exp(-i / 120f) * 0.8f;
        click = AudioClip.Create("ClickLinterna", n, 1, 44100, false);
        click.SetData(d, 0);
        return click;
    }

    void AsegurarLuz()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        if (foco == null || foco.transform.parent != cam.transform)
        {
            if (foco != null) Destroy(foco.gameObject);
            foco = new GameObject("Linterna_Foco").AddComponent<Light>();
            foco.transform.SetParent(cam.transform, false);
            foco.transform.localPosition = new Vector3(0.22f, -0.2f, 0.25f);
            foco.transform.localRotation = Quaternion.Euler(1.5f, -1.5f, 0f);
            foco.type = LightType.Spot;
            foco.spotAngle = 62f;
            foco.innerSpotAngle = 26f;
            foco.range = 42f;
            foco.intensity = IntensidadFoco;
            foco.color = new Color(1f, 0.95f, 0.84f);
            foco.shadows = LightShadows.Soft;
            foco.shadowStrength = 0.85f;
            foco.enabled = false;

            // Un poco de luz rebotada alrededor, para no ver solo un círculo
            halo = new GameObject("Linterna_Halo").AddComponent<Light>();
            halo.transform.SetParent(foco.transform, false);
            halo.transform.localPosition = new Vector3(0f, 0f, 1.2f);
            halo.type = LightType.Point;
            halo.range = 5.5f;
            halo.intensity = IntensidadHalo;
            halo.color = foco.color;
            halo.shadows = LightShadows.None;
            halo.enabled = false;
        }
    }

    void Update()
    {
        Keyboard k = Keyboard.current;
        bool vivo = salud == null || salud.EstaVivo;
        if (k != null && k.lKey.wasPressedThisFrame && vivo && !CamaraMuertes.Activa)
        {
            if (!Tiene) GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("No tienes linterna. Busca una (brillan un poco en la oscuridad).", TipoIndicacion.Advertencia, 3f);
            else if (Bateria <= 0f) GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("La linterna no tiene batería. Busca otra para cambiarle las pilas.", TipoIndicacion.Advertencia, 3f);
            else Encender(!Encendida);
        }

        if (!Encendida || foco == null) return;
        if (CamaraMuertes.Activa || !vivo) { foco.enabled = false; halo.enabled = false; return; }

        Bateria = Mathf.Max(0f, Bateria - Time.deltaTime / Duracion);
        float base_ = Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(Bateria / 0.25f));
        float parpadeo = 1f;
        if (Bateria < 0.15f && Time.time > proximoParpadeo)
        {
            parpadeo = Random.value < 0.5f ? 0.05f : 0.5f;
            if (Random.value < 0.15f) proximoParpadeo = Time.time + Random.Range(0.1f, 1.2f);
        }
        foco.enabled = true;
        halo.enabled = true;
        foco.intensity = IntensidadFoco * base_ * parpadeo;
        halo.intensity = IntensidadHalo * base_ * parpadeo;
        if (Bateria <= 0f)
        {
            Encender(false);
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion("Se acabó la batería de la linterna.", TipoIndicacion.Advertencia, 3f);
        }
    }
}

/// <summary>Linterna tirada en el edificio: [E] para recogerla (o cambiarle las pilas a la tuya).</summary>
public class LinternaItem : ObjetoInteractuableBase
{
    float bateria = 1f;
    Light brillo;

    void Awake()
    {
        verboAccion = "Recoger";
        nombreObjeto = "linterna";
        usoUnico = true;
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        LinternaJugador l = interactor.GetComponent<LinternaJugador>();
        if (l == null) l = interactor.gameObject.AddComponent<LinternaJugador>();
        l.Recoger(bateria);
        Destroy(gameObject);
    }

    void Update()
    {
        // Un brillo tenue que late para encontrarla a oscuras
        if (brillo != null) brillo.intensity = 0.25f + Mathf.PingPong(Time.time * 0.6f, 0.25f);
    }

    public static LinternaItem Crear(Vector3 pos, float bateria, bool encendidaEnElPiso)
    {
        GameObject go = new GameObject("Linterna");
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        Material cuerpo = Mat(new Color(0.12f, 0.12f, 0.13f), 0.6f, 0.55f);
        Material goma = Mat(new Color(0.85f, 0.55f, 0.08f), 0f, 0.3f);
        Material lente = Mat(new Color(1f, 0.97f, 0.85f), 0f, 0.95f);
        lente.EnableKeyword("_EMISSION");
        lente.SetColor("_EmissionColor", new Color(1f, 0.92f, 0.7f) * 1.6f);

        // Modelo real (acostado); si no está, una de piezas simples
        GameObject modelo = ModelosReales.Crear("Linterna", pos, go.transform.rotation, 0.15f, go.transform);
        if (modelo != null)
        {
            modelo.transform.rotation = go.transform.rotation * Quaternion.Euler(90f, 0f, 0f);
            Bounds bm = ModelosReales.Limites(modelo);
            modelo.transform.position += pos - bm.center;
        }
        else
        {
            Pieza(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0f), new Vector3(0.045f, 0.09f, 0.045f), cuerpo);
            Pieza(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.115f), new Vector3(0.065f, 0.03f, 0.065f), goma);
            Pieza(go.transform, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.147f), new Vector3(0.056f, 0.004f, 0.056f), lente);
            Pieza(go.transform, PrimitiveType.Cube, new Vector3(0f, 0.025f, -0.02f), new Vector3(0.018f, 0.012f, 0.03f), goma);
        }

        BoxCollider bc = go.AddComponent<BoxCollider>();
        bc.center = new Vector3(0f, 0f, 0.03f);
        bc.size = new Vector3(0.14f, 0.14f, 0.3f);   // un poco más grande para apuntarle fácil
        Rigidbody rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.4f;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        LinternaItem item = go.AddComponent<LinternaItem>();
        item.bateria = bateria;

        Light l = new GameObject("Brillo").AddComponent<Light>();
        l.transform.SetParent(go.transform, false);
        l.transform.localPosition = new Vector3(0f, 0.05f, 0.2f);
        l.type = LightType.Point;
        l.range = 1.3f;
        l.color = new Color(1f, 0.9f, 0.65f);
        l.shadows = LightShadows.None;
        item.brillo = l;

        if (encendidaEnElPiso)
        {
            // Quedó encendida: un haz por el piso
            Light haz = new GameObject("Haz").AddComponent<Light>();
            haz.transform.SetParent(go.transform, false);
            haz.transform.localPosition = new Vector3(0f, 0f, 0.16f);
            haz.type = LightType.Spot;
            haz.spotAngle = 48f;
            haz.range = 9f;
            haz.intensity = 3.5f;
            haz.color = new Color(1f, 0.95f, 0.84f);
            haz.shadows = LightShadows.None;
        }
        return item;
    }

    static void Pieza(Transform padre, PrimitiveType tipo, Vector3 pos, Vector3 escala, Material m)
    {
        GameObject p = GameObject.CreatePrimitive(tipo);
        Destroy(p.GetComponent<Collider>());
        p.transform.SetParent(padre, false);
        p.transform.localPosition = pos;
        p.transform.localRotation = tipo == PrimitiveType.Cylinder ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
        p.transform.localScale = escala;
        p.GetComponent<Renderer>().sharedMaterial = m;
    }

    static readonly Dictionary<Color, Material> cache = new Dictionary<Color, Material>();
    static Material Mat(Color c, float metal, float liso)
    {
        if (cache.TryGetValue(c, out Material m) && m != null) return m;
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        m = new Material(s != null ? s : Shader.Find("Standard")) { color = c };
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Smoothness", liso);
        cache[c] = m;
        return m;
    }

    // ─────────────────────────────── Reparto ───────────────────────────────

    /// <summary>
    /// De noche hay varias por piso (escritorios de docentes, pasillos, escaleras). De día solo en los lugares
    /// oscuros: aulas y depósitos interiores sin ventanas y las escaleras.
    /// </summary>
    public static int Repartir(Transform jugador)
    {
        if (!CoordenadasFICCT.Listo) return 0;
        bool oscuro = HoraDelDia.EsDeNoche || HoraDelDia.EsAtardecer;
        List<(Vector2 p, int piso)> candidatos = new List<(Vector2, int)>();

        DatosAmbientacion datos = AmbientacionFICCT.Datos;
        if (datos != null && datos.aulas != null)
        {
            foreach (AulaAmb a in datos.aulas)
            {
                if (a.min == null || a.max == null || a.min.Length < 2) continue;
                // De día: auditorio, laboratorios, dirección (con cortinas o sin ventanas) y alguna aula
                bool interior = a.nombre == null || !a.nombre.StartsWith("Aula") || Random.value < 0.25f;
                if (!oscuro && !interior) continue;
                Vector2 c = new Vector2(Random.Range(a.min[0] + 0.8f, a.max[0] - 0.8f), Random.Range(a.min[1] + 0.8f, a.max[1] - 0.8f));
                candidatos.Add((c, Mathf.Clamp(a.piso, 1, 4)));
            }
        }
        // Descansos de las escaleras (oscuras siempre)
        for (int p = 1; p <= 4; p++)
        {
            candidatos.Add((new Vector2(Random.Range(-24f, -6f), Random.Range(-43f, -29f)), p));
            candidatos.Add((new Vector2(Random.Range(17f, 25f), Random.Range(20f, 33f)), p));
        }
        if (oscuro && datos != null && datos.puntos != null)
            foreach (PuntoAmb pt in datos.puntos)
                if ((pt.tipo == "interes" || pt.tipo == "charla") && pt.p != null && pt.p.Length >= 2 && Random.value < 0.35f)
                    candidatos.Add((new Vector2(pt.p[0], pt.p[1]), Mathf.Clamp(pt.piso, 1, 4)));

        // Mezcla y reparte
        for (int i = candidatos.Count - 1; i > 0; i--) { int j = Random.Range(0, i + 1); (candidatos[i], candidatos[j]) = (candidatos[j], candidatos[i]); }
        int porPiso = oscuro ? 4 : 2;
        int[] cuenta = new int[5];
        int total = 0;
        foreach (var (p, piso) in candidatos)
        {
            if (cuenta[piso] >= porPiso) continue;
            if (Colocar(p, piso, oscuro && Random.value < 0.3f)) { cuenta[piso]++; total++; }
        }

        return total;
    }

    static bool Colocar(Vector2 p, int piso, bool encendida)
    {
        float[] z = { CoordenadasFICCT.PisoP1, CoordenadasFICCT.PisoP2, CoordenadasFICCT.PisoP3, CoordenadasFICCT.PisoP4 };
        Vector3 arriba = CoordenadasFICCT.B(p.x, p.y, z[piso - 1] + 2.6f);
        if (!Physics.Raycast(arriba, Vector3.down, out RaycastHit h, 3.2f * CoordenadasFICCT.Escala + 1f, ~0, QueryTriggerInteraction.Ignore)) return false;
        if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) return false;
        if (h.normal.y < 0.7f) return false;
        Crear(h.point + Vector3.up * 0.08f, Random.Range(0.35f, 1f), encendida);
        return true;
    }
}
