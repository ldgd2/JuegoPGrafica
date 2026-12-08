using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Hace que una puerta normal (<see cref="PuertaCortafuego"/>) pueda destruirse:
/// - a golpes con el tubo de acero (<see cref="HerramientaContundente"/>),
/// - lanzándole objetos pesados (<see cref="ObjetoLanzable"/>: sillas, escombros, bloques),
/// - o quemándose lentamente si queda dentro de un fuego.
/// Al romperse, la hoja se arranca de las bisagras, cae con física y suelta astillas;
/// la puerta caída también se puede agarrar y lanzar.
/// </summary>
public class PuertaRompible : MonoBehaviour, IDanable
{
    [SerializeField] float vidaMaxima = 170f;
    [Tooltip("Multiplicador del daño de fuego (las puertas arden despacio).")]
    [SerializeField] float factorDanoFuego = 0.35f;
    [SerializeField] float masaPuertaCaida = 22f;
    [SerializeField] int cantidadAstillas = 10;
    [SerializeField] Color colorAstillas = new Color(0.50f, 0.33f, 0.18f);

    float vida;
    bool rota;
    float tiempoSacudida;
    Vector3 posLocalOriginal;
    float tiempoArdiendo;
    float danoQuemadura = 6f;
    Renderer[] renderers;
    MaterialPropertyBlock mpb;

    public float VidaActual => vida;
    public float VidaMaxima => vidaMaxima;
    public bool EstaVivo => !rota;

    void Awake()
    {
        vida = vidaMaxima;
        posLocalOriginal = transform.localPosition;
        renderers = GetComponentsInChildren<Renderer>();
        mpb = new MaterialPropertyBlock();
    }

    void Update()
    {
        if (rota)
        {
            return;
        }

        if (tiempoSacudida > 0f)
        {
            tiempoSacudida -= Time.deltaTime;
            transform.localPosition = tiempoSacudida > 0f
                ? posLocalOriginal + Random.insideUnitSphere * 0.02f
                : posLocalOriginal;
        }

        if (tiempoArdiendo > 0f)
        {
            tiempoArdiendo -= Time.deltaTime;
            AplicarDano(danoQuemadura * Time.deltaTime, Vector3.zero, Vector3.zero, sacudir: false);
        }
    }

    public void RecibirDano(InfoDano info)
    {
        if (rota)
        {
            return;
        }

        float cantidad = info.Cantidad;
        switch (info.Tipo)
        {
            case TipoDano.Contundente:
            case TipoDano.Derrumbe:
                break;
            case TipoDano.Fuego:
                cantidad *= factorDanoFuego;
                break;
            default:
                return; // El humo o la asfixia no rompen puertas.
        }

        AplicarDano(cantidad, info.PuntoImpacto, info.DireccionImpacto, sacudir: info.Tipo != TipoDano.Fuego);

        if (!rota && info.Tipo == TipoDano.Contundente)
        {
            int pct = Mathf.RoundToInt(vida / vidaMaxima * 100f);
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"¡La puerta está cediendo! ({pct}% de resistencia)",
                TipoIndicacion.Informativa,
                1.6f);
        }
    }

    public void Prender(float duracion = -1f, float danoQuemaduraPorSegundo = -1f)
    {
        tiempoArdiendo = Mathf.Max(tiempoArdiendo, duracion > 0f ? duracion : 8f);
        if (danoQuemaduraPorSegundo > 0f)
        {
            danoQuemadura = danoQuemaduraPorSegundo * factorDanoFuego;
        }
    }

    void AplicarDano(float cantidad, Vector3 punto, Vector3 direccion, bool sacudir)
    {
        vida -= cantidad;
        if (sacudir)
        {
            tiempoSacudida = 0.2f;
        }
        Oscurecer();

        if (vida <= 0f)
        {
            Romper(punto, direccion);
        }
    }

    void Oscurecer()
    {
        // La hoja se ve más astillada/quemada a medida que pierde resistencia.
        float t = 1f - Mathf.Clamp01(vida / vidaMaxima);
        Color c = Color.Lerp(Color.white, new Color(0.25f, 0.2f, 0.17f), t * 0.75f);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            renderers[i].GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            renderers[i].SetPropertyBlock(mpb);
        }
    }

    void Romper(Vector3 punto, Vector3 direccion)
    {
        rota = true;
        vida = 0f;
        transform.localPosition = posLocalOriginal;

        if (direccion == Vector3.zero)
        {
            direccion = transform.forward;
        }

        // La puerta deja de ser interactuable/abrible.
        PuertaCortafuego cortafuego = GetComponent<PuertaCortafuego>();
        if (cortafuego != null) Destroy(cortafuego);

        NavMeshObstacle obstaculo = GetComponent<NavMeshObstacle>();
        if (obstaculo != null) obstaculo.enabled = false;

        GenerarAstillas(punto == Vector3.zero ? transform.position : punto, direccion);

        // Se arranca de la bisagra y cae con física.
        transform.SetParent(null, true);
        Collider col = GetComponent<Collider>();
        if (col == null)
        {
            col = gameObject.AddComponent<BoxCollider>();
        }
        col.enabled = true;

        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.mass = masaPuertaCaida;
        rb.AddForce(direccion.normalized * 4f + Vector3.up * 1.5f, ForceMode.VelocityChange);
        rb.AddTorque(Random.insideUnitSphere * 2f, ForceMode.VelocityChange);

        ObjetoLanzable lanzable = GetComponent<ObjetoLanzable>();
        if (lanzable == null) lanzable = gameObject.AddComponent<ObjetoLanzable>();
        lanzable.Configurar("puerta arrancada", 1.0f, hiereJugador: false);

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Derribaste la puerta! El paso quedó libre.",
            TipoIndicacion.MisionCumplida,
            3f);

        // Ya no recibe daño: quitamos este componente.
        Destroy(this);
    }

    void GenerarAstillas(Vector3 centro, Vector3 direccion)
    {
        for (int i = 0; i < cantidadAstillas; i++)
        {
            GameObject a = GameObject.CreatePrimitive(PrimitiveType.Cube);
            a.name = "Astilla_Puerta";
            a.transform.position = centro + Random.insideUnitSphere * 0.4f;
            a.transform.rotation = Random.rotation;
            a.transform.localScale = new Vector3(Random.Range(0.03f, 0.07f), Random.Range(0.15f, 0.4f), 0.03f);
            ObjetoLanzable.Pintar(a, colorAstillas);
            Rigidbody rb = a.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            rb.AddForce((direccion.normalized + Random.insideUnitSphere * 0.7f) * Random.Range(2f, 5f), ForceMode.VelocityChange);
            Destroy(a, 5f);
        }
    }
}
