using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Agarrar, alzar, lanzar y arrastrar objetos físicos con [F] / [Clic Der.].
/// La fuerza depende del cuerpo que controlas: estatura (más grande = más fuerte), la habilidad
/// "Fuerza" y lo herido que estás. Con eso se decide, según el peso del objeto:
/// - Ligero: lo alzas y lo puedes lanzar (sillas, escombros chicos).
/// - Medio: lo alzas pero no lo puedes lanzar (pupitres, si no eres fuerte).
/// - Pesado: solo lo arrastras por el piso (mesas, estantes). Las mesas nunca se lanzan.
/// - Demasiado pesado: necesitas ayuda (ordénale a alguien con Fuerza).
/// </summary>
public class ManipuladorObjetosFisicos : MonoBehaviour
{
    public enum Modo { Nada, Alzar, Arrastrar }

    [SerializeField] float alcanceAgarre = 2.6f;
    [SerializeField] float distanciaSostener = 1.4f;
    [SerializeField] float fuerzaLanzamiento = 16f;
    [SerializeField] float fuerzaSeguimiento = 18f;
    [SerializeField] float distanciaMaximaAntesDeSoltar = 2.6f;
    [Tooltip("Kg que alza una persona promedio de 1.70 m sin la habilidad Fuerza.")]
    [SerializeField] float fuerzaBaseKg = 20f;

    Transform camara;
    ObjetoLanzable sostenido;
    ObjetoLanzable apuntado;
    Modo modo;
    bool gravedadOriginal;
    RigidbodyConstraints restriccionesOriginales;
    CollisionDetectionMode deteccionOriginal;
    MotorMovimiento motor;
    ModificadorVelocidadCarga cargaLigera, cargaPesada, cargaArrastre, cargaActual;
    SaludBase salud;

    public bool SosteniendoObjeto => sostenido != null;
    public Modo ModoActual => modo;
    public ObjetoLanzable Sostenido => sostenido;

    /// <summary>Texto de ayuda contextual para el HUD (null si no hay nada que mostrar).</summary>
    public string TextoAyuda { get; private set; }

    /// <summary>Kg que puedes alzar con este cuerpo.</summary>
    public float FuerzaKg
    {
        get
        {
            IdentidadPersona id = GetComponent<IdentidadPersona>();
            float estatura = id != null ? id.Estatura : 1.70f;
            float f = fuerzaBaseKg * Mathf.Pow(Mathf.Clamp(estatura, 1.4f, 2.1f) / 1.70f, 3f);
            if (id != null && id.Tiene(Habilidad.Fuerza)) f *= 1.8f;
            if (salud != null) f *= Mathf.Lerp(0.55f, 1f, salud.PorcentajeVida);
            return f;
        }
    }

    public float LimiteLanzar => FuerzaKg * 0.6f;
    public float LimiteArrastrar => FuerzaKg * 3.2f;

    void Awake()
    {
        ControladorPrimeraPersona fp = GetComponent<ControladorPrimeraPersona>();
        camara = fp != null && fp.Camara != null ? fp.Camara : (Camera.main != null ? Camera.main.transform : null);
        motor = GetComponent<MotorMovimiento>();
        salud = GetComponent<SaludBase>();
        cargaLigera = new ModificadorVelocidadCarga(0.85f, permiteSprint: false);
        cargaPesada = new ModificadorVelocidadCarga(0.62f, permiteSprint: false);
        cargaArrastre = new ModificadorVelocidadCarga(0.45f, permiteSprint: false);
    }

    static bool PuedeLanzarse(ObjetoLanzable o)
    {
        MuebleFisico m = o.GetComponent<MuebleFisico>();
        return m == null || m.Lanzable;
    }

    void Update()
    {
        TextoAyuda = null;
        if (camara == null || Cursor.lockState != CursorLockMode.Locked)
        {
            return;
        }

        bool pulsoF = Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame;
        bool pulsoLanzar = Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;

        if (sostenido != null)
        {
            apuntado = null;
            float masa = sostenido.Cuerpo != null ? sostenido.Cuerpo.mass : 0f;
            bool lanzable = modo == Modo.Alzar && PuedeLanzarse(sostenido) && masa <= LimiteLanzar;
            if (modo == Modo.Arrastrar)
                TextoAyuda = $"Arrastras {sostenido.NombreObjeto} ({masa:0} kg)   [F] Soltar";
            else if (lanzable)
                TextoAyuda = $"Llevas {sostenido.NombreObjeto} ({masa:0} kg)   [Clic Der.] Lanzar   [F] Soltar";
            else
                TextoAyuda = $"Llevas {sostenido.NombreObjeto} ({masa:0} kg), muy pesado para lanzarlo   [F] Soltar";

            if (pulsoLanzar && lanzable) Lanzar();
            else if (pulsoF) Soltar(Vector3.zero);
            return;
        }

        apuntado = BuscarObjetoApuntado();
        if (apuntado == null) return;

        float m = apuntado.Cuerpo.mass;
        Modo posible = m <= FuerzaKg ? Modo.Alzar : m <= LimiteArrastrar ? Modo.Arrastrar : Modo.Nada;
        if (posible == Modo.Alzar && !PuedeLanzarse(apuntado) && apuntado.GetComponent<MuebleFisico>() is MuebleFisico mf &&
            mf.Tipo == TipoMueble.Mesa)
        {
            posible = Modo.Arrastrar; // una mesa se arrastra, no se carga en brazos
        }

        switch (posible)
        {
            case Modo.Alzar:
                TextoAyuda = $"[F] Alzar {apuntado.NombreObjeto} ({m:0} kg){(PuedeLanzarse(apuntado) && m <= LimiteLanzar ? "" : " — no podrás lanzarlo")}";
                break;
            case Modo.Arrastrar:
                TextoAyuda = $"[F] Arrastrar {apuntado.NombreObjeto} ({m:0} kg)";
                break;
            default:
                TextoAyuda = $"{Mayus(apuntado.NombreObjeto)} demasiado pesado ({m:0} kg). Tu fuerza: {FuerzaKg:0} kg — pide ayuda a alguien fuerte [V]";
                break;
        }

        if (pulsoF && posible != Modo.Nada)
        {
            Agarrar(apuntado, posible);
        }
    }

    static string Mayus(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpper(s[0]) + s.Substring(1);

    void FixedUpdate()
    {
        if (sostenido == null)
        {
            return;
        }

        Rigidbody rb = sostenido.Cuerpo;
        if (rb == null)
        {
            sostenido = null;
            modo = Modo.Nada;
            return;
        }

        if (modo == Modo.Arrastrar)
        {
            // Se arrastra por el piso delante del jugador (sin levantarlo).
            Vector3 frente = Vector3.ProjectOnPlane(camara.forward, Vector3.up).normalized;
            Bounds b = sostenido.GetComponent<Collider>() != null ? sostenido.GetComponent<Collider>().bounds : new Bounds(rb.position, Vector3.one);
            float separacion = 0.55f + Mathf.Max(b.extents.x, b.extents.z);
            Vector3 objetivo = transform.position + frente * separacion;
            Vector3 delta = objetivo - b.center;
            delta.y = 0f;
            if (delta.magnitude > distanciaMaximaAntesDeSoltar + 0.6f)
            {
                Soltar(Vector3.zero);
                return;
            }
            // Cuanto más pesado respecto de tu fuerza, más lento lo mueves.
            float soltura = Mathf.Clamp(LimiteArrastrar / Mathf.Max(1f, rb.mass), 1f, 3f);
            Vector3 vel = Vector3.ClampMagnitude(delta * 6f, 1.2f * soltura);
            rb.linearVelocity = new Vector3(vel.x, rb.linearVelocity.y, vel.z);
            rb.angularVelocity = new Vector3(0f, rb.angularVelocity.y * 0.8f, 0f);
            return;
        }

        Vector3 punto = camara.position + camara.forward * distanciaSostener;
        Vector3 d = punto - rb.worldCenterOfMass;

        // Si el objeto quedó atorado detrás de una pared, se suelta.
        if (d.magnitude > distanciaMaximaAntesDeSoltar)
        {
            Soltar(Vector3.zero);
            return;
        }

        // Los objetos pesados siguen más lento a la mano.
        float agilidad = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(1f - rb.mass / Mathf.Max(1f, FuerzaKg)));
        rb.linearVelocity = d * fuerzaSeguimiento * agilidad;
        rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, Vector3.zero, 0.3f);
    }

    ObjetoLanzable BuscarObjetoApuntado()
    {
        Ray rayo = new Ray(camara.position, camara.forward);
        if (!Physics.SphereCast(rayo, 0.15f, out RaycastHit hit, alcanceAgarre, ~0, QueryTriggerInteraction.Ignore))
        {
            return null;
        }

        Rigidbody rb = hit.rigidbody;
        if (rb == null || rb.isKinematic || rb.transform.IsChildOf(transform))
        {
            return null;
        }

        // No agarramos personas ni cuerpos.
        if (rb.GetComponentInParent<NPCBase>() != null || rb.GetComponent<CuerpoSaqueable>() != null)
        {
            return null;
        }

        ObjetoLanzable lanzable = rb.GetComponent<ObjetoLanzable>();
        if (lanzable == null)
        {
            lanzable = rb.gameObject.AddComponent<ObjetoLanzable>();
        }
        return lanzable;
    }

    void Agarrar(ObjetoLanzable objeto, Modo comoAgarrar)
    {
        sostenido = objeto;
        modo = comoAgarrar;
        sostenido.EnManos = true;
        Rigidbody rb = sostenido.Cuerpo;
        rb.WakeUp();
        gravedadOriginal = rb.useGravity;
        restriccionesOriginales = rb.constraints;
        deteccionOriginal = rb.collisionDetectionMode;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        if (modo == Modo.Arrastrar)
        {
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            cargaActual = cargaArrastre;
        }
        else
        {
            rb.useGravity = false;
            cargaActual = rb.mass > FuerzaKg * 0.6f ? cargaPesada : cargaLigera;
        }

        IgnorarColision(sostenido, true);
        if (motor != null) motor.AgregarModificador(cargaActual);
    }

    void Lanzar()
    {
        Vector3 impulso = camara.forward * fuerzaLanzamiento;
        ObjetoLanzable lanzado = sostenido;
        float fuerza = FuerzaKg;
        Soltar(Vector3.zero);
        if (lanzado != null && lanzado.Cuerpo != null)
        {
            lanzado.MarcarLanzado();
            lanzado.Cuerpo.linearVelocity = Vector3.zero;
            // Objetos pesados (respecto de tu fuerza) vuelan menos, pero pegan más fuerte.
            float factorMasa = Mathf.Clamp(fuerza * 0.3f / Mathf.Max(0.5f, lanzado.Cuerpo.mass), 0.35f, 1.6f);
            lanzado.Cuerpo.AddForce(impulso * factorMasa, ForceMode.VelocityChange);
            lanzado.Cuerpo.AddTorque(Random.insideUnitSphere * 2f, ForceMode.VelocityChange);
        }
    }

    void Soltar(Vector3 velocidad)
    {
        if (sostenido == null)
        {
            return;
        }

        Rigidbody rb = sostenido.Cuerpo;
        if (rb != null)
        {
            rb.useGravity = modo == Modo.Arrastrar ? true : gravedadOriginal;
            rb.constraints = restriccionesOriginales;
            rb.linearVelocity = velocidad;
            rb.interpolation = RigidbodyInterpolation.None;
            StartCoroutine(RestaurarDeteccion(rb, deteccionOriginal));
        }

        // Reactivamos la colisión un instante después para que no empuje al jugador al soltarlo.
        ObjetoLanzable soltado = sostenido;
        sostenido.EnManos = false;
        sostenido = null;
        modo = Modo.Nada;
        StartCoroutine(ReactivarColisionLuego(soltado));

        if (motor != null && cargaActual != null) motor.QuitarModificador(cargaActual);
        cargaActual = null;
    }

    System.Collections.IEnumerator RestaurarDeteccion(Rigidbody rb, CollisionDetectionMode original)
    {
        yield return new WaitForSeconds(3f);
        if (rb != null && rb.GetComponent<ObjetoLanzable>() is ObjetoLanzable o && !o.EnManos) rb.collisionDetectionMode = original;
    }

    System.Collections.IEnumerator ReactivarColisionLuego(ObjetoLanzable objeto)
    {
        yield return new WaitForSeconds(0.25f);
        if (objeto != null)
        {
            IgnorarColision(objeto, false);
        }
    }

    void IgnorarColision(ObjetoLanzable objeto, bool ignorar)
    {
        if (objeto == null) return;
        Collider jugadorCol = GetComponent<Collider>();
        if (jugadorCol == null) return;
        foreach (Collider c in objeto.GetComponentsInChildren<Collider>())
        {
            Physics.IgnoreCollision(c, jugadorCol, ignorar);
        }
    }

    void OnDisable()
    {
        Soltar(Vector3.zero);
    }
}
