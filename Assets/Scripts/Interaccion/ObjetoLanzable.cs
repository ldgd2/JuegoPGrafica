using UnityEngine;

/// <summary>
/// Objeto físico suelto (silla, bloque de concreto, escombro, puerta arrancada...) que el jugador
/// puede agarrar con [F] y lanzar con [Clic Der.]. Si golpea con fuerza suficiente algo
/// <see cref="IDanable"/> (puertas, vidrios, ventanas, barricadas) le aplica daño contundente.
/// Si cae desde el techo y golpea al jugador, le hace daño por derrumbe.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ObjetoLanzable : MonoBehaviour
{
    [SerializeField] string nombreObjeto = "objeto";
    [Tooltip("Daño por cada (m/s × kg) del impacto.")]
    [SerializeField] float factorDano = 1.6f;
    [SerializeField] float velocidadMinimaDano = 3.5f;
    [SerializeField] float danoMaximoPorImpacto = 140f;
    [Tooltip("Si es true, un impacto fuerte contra el jugador (ej. caída desde el techo) le quita vida.")]
    [SerializeField] bool puedeHerirAlJugador = true;

    Rigidbody rb;
    float ultimoImpacto = -10f;
    bool puedeHerirNPC;

    public Rigidbody Cuerpo => rb;
    public string NombreObjeto => nombreObjeto;
    public bool LanzadoPorJugador { get; private set; }
    public bool EnManos { get; set; }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
    }

    public void Configurar(string nombre, float factor = 1.6f, bool hiereJugador = true)
    {
        nombreObjeto = nombre;
        factorDano = factor;
        puedeHerirAlJugador = hiereJugador;
    }

    /// <summary>
    /// Escombro del edificio: si cae con fuerza también hiere a los NPC (no así si lo lanzó el jugador o un ayudante).
    /// Los trozos chicos usan detección de colisión discreta para no cargar la física.
    /// </summary>
    public void ConfigurarComoEscombro(bool hiereNPC)
    {
        puedeHerirNPC = hiereNPC;
        if (rb != null)
        {
            float tam = transform.localScale.magnitude;
            rb.collisionDetectionMode = tam < 0.6f ? CollisionDetectionMode.Discrete : CollisionDetectionMode.ContinuousDynamic;
        }
    }

    public void MarcarLanzado()
    {
        LanzadoPorJugador = true;
        CancelInvoke(nameof(QuitarMarcaLanzado));
        Invoke(nameof(QuitarMarcaLanzado), 3f);
    }

    void QuitarMarcaLanzado()
    {
        LanzadoPorJugador = false;
    }

    void OnCollisionEnter(Collision col)
    {
        if (EnManos || Time.time - ultimoImpacto < 0.15f)
        {
            return;
        }

        float velocidad = col.relativeVelocity.magnitude;
        if (velocidad < velocidadMinimaDano)
        {
            return;
        }

        ultimoImpacto = Time.time;
        float dano = Mathf.Min(danoMaximoPorImpacto, velocidad * rb.mass * factorDano);

        Vector3 punto = col.contactCount > 0 ? col.GetContact(0).point : transform.position;
        Vector3 direccion = rb.linearVelocity.sqrMagnitude > 0.01f ? rb.linearVelocity.normalized : -col.relativeVelocity.normalized;

        // El jugador: solo le duele si el objeto NO lo lanzó él (escombros que caen).
        SaludJugador jugador = col.collider.GetComponentInParent<SaludJugador>();
        if (jugador != null)
        {
            if (puedeHerirAlJugador && !LanzadoPorJugador)
            {
                jugador.RecibirDano(new InfoDano(dano * 0.35f, TipoDano.Derrumbe, gameObject, false, punto, direccion));
                ControladorPrimeraPersona fp = jugador.GetComponent<ControladorPrimeraPersona>();
                if (fp != null) fp.AplicarSacudida(4f, 0.35f);
            }
            return;
        }

        // Los NPC no reciben daño de los objetos lanzados (evita "matar" personas por accidente),
        // pero SÍ de los escombros que se desprenden del edificio.
        SaludNPC npc = col.collider.GetComponentInParent<SaludNPC>();
        if (npc != null)
        {
            if (puedeHerirNPC && !LanzadoPorJugador && npc.EstaVivo)
            {
                npc.RecibirDano(new InfoDano(dano * 0.6f, TipoDano.Derrumbe, gameObject, false, punto, direccion));
            }
            return;
        }

        IDanable objetivo = col.collider.GetComponent<IDanable>() ?? col.collider.GetComponentInParent<IDanable>();
        if (objetivo != null && objetivo.EstaVivo)
        {
            objetivo.RecibirDano(new InfoDano(dano, TipoDano.Contundente, gameObject, false, punto, direccion));
        }
    }

    /// <summary>
    /// Crea un objeto lanzable a partir de primitivas (no necesita prefabs ni Resources).
    /// </summary>
    public static ObjetoLanzable CrearPrimitivo(
        string nombre, PrimitiveType forma, Vector3 posicion, Vector3 escala, Color color, float masa, Transform padre = null)
    {
        GameObject go = GameObject.CreatePrimitive(forma);
        go.name = nombre;
        if (padre != null) go.transform.SetParent(padre, true);
        go.transform.position = posicion;
        go.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
        go.transform.localScale = escala;

        Pintar(go, color);

        Rigidbody cuerpo = go.AddComponent<Rigidbody>();
        cuerpo.mass = masa;
        cuerpo.linearDamping = 0.05f;
        cuerpo.angularDamping = 0.2f;

        ObjetoLanzable lanzable = go.AddComponent<ObjetoLanzable>();
        lanzable.nombreObjeto = nombre;
        return lanzable;
    }

    /// <summary>
    /// Silla escolar hecha de cubos (asiento, respaldo y 4 patas) con un único BoxCollider compuesto.
    /// </summary>
    public static ObjetoLanzable CrearSilla(Vector3 posicion, Transform padre = null)
    {
        GameObject raiz = new GameObject("Silla");
        if (padre != null) raiz.transform.SetParent(padre, true);
        raiz.transform.position = posicion;
        raiz.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        Color madera = new Color(0.55f, 0.36f, 0.20f);
        Color metal = new Color(0.25f, 0.27f, 0.30f);

        CrearParte(raiz.transform, new Vector3(0f, 0.45f, 0f), new Vector3(0.44f, 0.04f, 0.42f), madera);
        CrearParte(raiz.transform, new Vector3(0f, 0.72f, -0.20f), new Vector3(0.44f, 0.50f, 0.04f), madera);
        for (int x = -1; x <= 1; x += 2)
        {
            for (int z = -1; z <= 1; z += 2)
            {
                CrearParte(raiz.transform, new Vector3(x * 0.19f, 0.22f, z * 0.18f), new Vector3(0.035f, 0.45f, 0.035f), metal);
            }
        }

        BoxCollider box = raiz.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.48f, 0f);
        box.size = new Vector3(0.46f, 0.96f, 0.46f);

        Rigidbody cuerpo = raiz.AddComponent<Rigidbody>();
        cuerpo.mass = 5f;
        cuerpo.angularDamping = 0.2f;

        ObjetoLanzable lanzable = raiz.AddComponent<ObjetoLanzable>();
        lanzable.nombreObjeto = "silla";
        lanzable.factorDano = 2.2f;
        return lanzable;
    }

    static void CrearParte(Transform padre, Vector3 posLocal, Vector3 escala, Color color)
    {
        GameObject parte = GameObject.CreatePrimitive(PrimitiveType.Cube);
        parte.transform.SetParent(padre, false);
        parte.transform.localPosition = posLocal;
        parte.transform.localScale = escala;
        Destroy(parte.GetComponent<Collider>());
        Pintar(parte, color);
    }

    public static void Pintar(GameObject go, Color color)
    {
        Renderer r = go.GetComponent<Renderer>();
        if (r == null) return;
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor("_BaseColor", color);
        mpb.SetColor("_Color", color);
        r.SetPropertyBlock(mpb);
    }
}
