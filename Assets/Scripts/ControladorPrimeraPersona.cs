using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Controlador de primera persona que hereda de <see cref="MotorMovimiento"/>.
/// Comparte la lógica polimórfica de correr, estamina y modificadores situacionales con los NPCs,
/// añadiendo control de cámara, gravedad y postura agachada (para sobrevivir al humo).
/// Mantiene total compatibilidad con los campos serializados de Escenario.unity.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class ControladorPrimeraPersona : MotorMovimiento
{
    [Header("Referencias")]
    [SerializeField] Transform camara;
    [SerializeField] InputActionReference accionMover;
    [SerializeField] InputActionReference accionMirar;
    [SerializeField] InputActionReference accionCorrer;
    [SerializeField] InputActionReference accionAgacharse;

    [Header("Física y Postura")]
    [SerializeField] float gravedad = -20f;
    [SerializeField] float factorVelocidadAgachado = 0.55f;
    [SerializeField] float proporcionAlturaAgachado = 0.55f;
    [SerializeField] float velocidadTransicionAgachado = 10f;
    [SerializeField] bool alternarAgachadoConTeclaC = true;

    [Header("Escaleras, Salto y Suelo")]
    [Tooltip("Altura máxima de escalón que el jugador sube caminando (m).")]
    [SerializeField] float alturaMaximaEscalon = 0.45f;
    [Tooltip("Pendiente máxima (grados) de rampas/escaleras sin resbalar.")]
    [SerializeField] float pendienteMaxima = 55f;
    [Tooltip("Distancia máxima para 'pegar' al jugador al suelo al bajar escaleras.")]
    [SerializeField] float distanciaPegadoSuelo = 0.6f;
    [SerializeField] float alturaSalto = 1.0f;
    [Tooltip("Fuerza con la que el jugador empuja objetos sueltos al chocarlos.")]
    [SerializeField] float fuerzaEmpuje = 6f;

    [Header("Mirada")]
    [SerializeField] float sensibilidad = 0.12f;
    [SerializeField] float limiteVertical = 85f;

    CharacterController controlador;
    float velocidadVertical;
    bool enElAire;
    float alturaMaximaAire;

    [Header("Daño por caída")]
    [Tooltip("Metros de caída que se aguantan sin daño.")]
    [SerializeField] float caidaSegura = 3.2f;
    [Tooltip("Daño por cada metro por encima de la caída segura (100 = muerte).")]
    [SerializeField] float danoPorMetro = 19f;

    /// <summary>Mientras es true el ratón no gira la cámara (ej. ruleta de órdenes abierta).</summary>
    public bool BloquearMirada { get; set; }
    float giroVertical;

    float alturaOriginalControlador;
    Vector3 centroOriginalControlador;
    float alturaOriginalCamara;
    bool agachadoAlternado;

    ModificadorVelocidadAgachado modificadorAgachado;

    bool estabaEnSuelo;
    bool saltando;
    float intensidadSacudida;
    float tiempoSacudidaRestante;
    float duracionSacudida;

    public Transform Camara => camara;

    float alturaCamaraReferencia = float.NaN;

    /// <summary>Pone los ojos a la altura del cuerpo que se controla (referencia: 1.70 m).</summary>
    public void AjustarEstatura(float estatura)
    {
        if (camara == null) return;
        if (float.IsNaN(alturaCamaraReferencia)) alturaCamaraReferencia = alturaOriginalCamara;
        alturaOriginalCamara = alturaCamaraReferencia + Mathf.Clamp(estatura - 1.70f, -0.3f, 0.3f);
    }
    public override float VelocidadRealActual => controlador != null
        ? new Vector3(controlador.velocity.x, 0f, controlador.velocity.z).magnitude
        : 0f;

    protected override void Awake()
    {
        // Si el jugador no tiene SistemaEstamina en la escena, creamos uno por defecto para gestionar el sprint.
        if (sistemaEstamina == null)
        {
            sistemaEstamina = GetComponent<SistemaEstamina>();
            if (sistemaEstamina == null)
            {
                sistemaEstamina = gameObject.AddComponent<SistemaEstamina>();
            }
        }

        base.Awake();
        controlador = GetComponent<CharacterController>();

        if (camara == null && Camera.main != null)
        {
            camara = Camera.main.transform;
        }

        ConfigurarControladorParaEscaleras();

        alturaOriginalControlador = controlador.height;
        centroOriginalControlador = controlador.center;
        if (camara != null)
        {
            alturaOriginalCamara = camara.localPosition.y;
        }

        modificadorAgachado = new ModificadorVelocidadAgachado(factorVelocidadAgachado);
        AgregarModificador(modificadorAgachado);

        // Garantiza que el jugador tenga un InteractorJugador para usar la tecla E con NPCs, puertas, extintores y alarmas.
        if (GetComponent<InteractorJugador>() == null)
        {
            gameObject.AddComponent<InteractorJugador>();
        }
    }

    /// <summary>
    /// Ajusta el CharacterController para subir escalones reales del modelo FICCT (≈18 cm)
    /// y no "rebotar" al bajarlos.
    /// </summary>
    void ConfigurarControladorParaEscaleras()
    {
        controlador.stepOffset = Mathf.Min(alturaMaximaEscalon, controlador.height * 0.5f - 0.01f);
        controlador.slopeLimit = pendienteMaxima;
        controlador.minMoveDistance = 0f;
        if (controlador.skinWidth < 0.03f)
        {
            controlador.skinWidth = 0.04f;
        }
    }

    /// <summary>
    /// Sacude la cámara (derrumbes, explosiones, caída de escombros).
    /// </summary>
    public void AplicarSacudida(float intensidadGrados, float duracion)
    {
        if (intensidadGrados >= intensidadSacudida || tiempoSacudidaRestante <= 0f)
        {
            intensidadSacudida = intensidadGrados;
            duracionSacudida = Mathf.Max(0.05f, duracion);
            tiempoSacudidaRestante = duracionSacudida;
        }
    }

    void OnEnable()
    {
        accionMover?.action?.Enable();
        accionMirar?.action?.Enable();
        accionCorrer?.action?.Enable();
        accionAgacharse?.action?.Enable();

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void OnDisable()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void Update()
    {
        Mirar();
        ActualizarPosturaAgachado();
        Mover();
    }

    void Mirar()
    {
        if (camara == null)
        {
            return;
        }

        Vector2 raton = BloquearMirada ? Vector2.zero : LeerEntradaMirar() * sensibilidad;

        // El cuerpo gira a los lados y solo la cámara mira arriba y abajo.
        transform.Rotate(0f, raton.x, 0f);
        giroVertical = Mathf.Clamp(giroVertical - raton.y, -limiteVertical, limiteVertical);
        Vector2 sacudida = Vector2.zero;
        if (tiempoSacudidaRestante > 0f)
        {
            tiempoSacudidaRestante -= Time.deltaTime;
            float factor = Mathf.Clamp01(tiempoSacudidaRestante / duracionSacudida) * intensidadSacudida;
            sacudida = new Vector2(
                (Mathf.PerlinNoise(Time.time * 25f, 0f) - 0.5f) * 2f * factor,
                (Mathf.PerlinNoise(0f, Time.time * 25f) - 0.5f) * 2f * factor);
        }

        camara.localRotation = Quaternion.Euler(giroVertical + sacudida.x, sacudida.y, 0f);
    }

    void ActualizarPosturaAgachado()
    {
        bool mantenerCtrl = false;

        if (accionAgacharse != null && accionAgacharse.action != null)
        {
            mantenerCtrl = accionAgacharse.action.IsPressed();
        }

        if (Keyboard.current != null)
        {
            if (Keyboard.current.leftCtrlKey.isPressed || Keyboard.current.rightCtrlKey.isPressed)
            {
                mantenerCtrl = true;
            }

            if (alternarAgachadoConTeclaC && Keyboard.current.cKey.wasPressedThisFrame)
            {
                agachadoAlternado = !agachadoAlternado;
            }
        }

        bool deseaAgacharse = mantenerCtrl || agachadoAlternado;

        // Si intenta levantarse, comprobamos que no haya un obstáculo bajo encima de la cabeza.
        if (!deseaAgacharse && EstaAgachado && HayTechoBajo())
        {
            deseaAgacharse = true;
        }

        EstablecerAgachado(deseaAgacharse);

        float factorAltura = EstaAgachado ? proporcionAlturaAgachado : 1f;
        float alturaObjetivo = alturaOriginalControlador * factorAltura;
        controlador.height = Mathf.Lerp(controlador.height, alturaObjetivo, Time.deltaTime * velocidadTransicionAgachado);

        float diferenciaAltura = alturaOriginalControlador - controlador.height;
        controlador.center = centroOriginalControlador - Vector3.up * (diferenciaAltura * 0.5f);

        if (camara != null)
        {
            Vector3 posCam = camara.localPosition;
            float yCamObjetivo = alturaOriginalCamara - diferenciaAltura * 0.85f;
            posCam.y = Mathf.Lerp(posCam.y, yCamObjetivo, Time.deltaTime * velocidadTransicionAgachado);
            camara.localPosition = posCam;
        }
    }

    bool HayTechoBajo()
    {
        float radio = controlador.radius * 0.85f;
        Vector3 origen = transform.position + Vector3.up * (controlador.radius + 0.05f);
        float distanciaArriba = alturaOriginalControlador - controlador.radius * 2f;
        return Physics.SphereCast(origen, radio, Vector3.up, out _, Mathf.Max(0.1f, distanciaArriba), ~0, QueryTriggerInteraction.Ignore);
    }

    void Mover()
    {
        Vector2 entrada = LeerEntradaMovimiento();
        bool deseaCorrer = LeerEntradaCorrer();
        EstablecerIntencionCorrer(deseaCorrer);

        bool hayEntradaMovimiento = entrada.sqrMagnitude > 0.01f;
        float velocidadFinal = EvaluarVelocidadYCorrer(hayEntradaMovimiento, Time.deltaTime);

        Vector3 direccion = transform.right * entrada.x + transform.forward * entrada.y;
        if (direccion.sqrMagnitude > 1f)
        {
            direccion.Normalize();
        }

        Vector3 movimiento = direccion * velocidadFinal;

        bool enSuelo = controlador.isGrounded;
        if (enSuelo && velocidadVertical < 0f)
        {
            velocidadVertical = -2f;
            saltando = false;
        }

        if (enSuelo && !EstaAgachado && LeerSalto())
        {
            velocidadVertical = Mathf.Sqrt(alturaSalto * -2f * gravedad);
            saltando = true;
        }

        velocidadVertical += gravedad * Time.deltaTime;
        movimiento.y = velocidadVertical;

        CollisionFlags banderas = controlador.Move(movimiento * Time.deltaTime);

        // Ayuda para escalones: si choca de frente con algo bajo (un peldaño), lo sube.
        if (hayEntradaMovimiento && (banderas & CollisionFlags.Sides) != 0 && (enSuelo || estabaEnSuelo) && !saltando)
        {
            IntentarSubirEscalon(direccion);
        }

        // Al bajar escaleras el CharacterController "vuela" entre peldaños: lo pegamos al suelo.
        if (!controlador.isGrounded && estabaEnSuelo && !saltando && velocidadVertical <= 0f)
        {
            PegarAlSuelo();
        }

        estabaEnSuelo = controlador.isGrounded;
        RevisarCaida();
    }

    /// <summary>Mide la altura de cada caída y al aterrizar aplica daño (puede ser mortal).</summary>
    void RevisarCaida()
    {
        float y = transform.position.y;
        if (!controlador.isGrounded)
        {
            if (!enElAire)
            {
                enElAire = true;
                alturaMaximaAire = y;
            }
            alturaMaximaAire = Mathf.Max(alturaMaximaAire, y);
            return;
        }

        if (!enElAire)
        {
            return;
        }
        enElAire = false;

        float caida = alturaMaximaAire - y;
        if (caida <= caidaSegura)
        {
            return;
        }

        float dano = (caida - caidaSegura) * danoPorMetro;
        AplicarSacudida(Mathf.Clamp(caida * 1.2f, 3f, 14f), 0.5f);
        SaludJugador s = GetComponent<SaludJugador>();
        if (s != null && s.EstaVivo)
        {
            dano = Caidas.Dano(caida, dano, s.VidaActual);
            if (dano > 0f) s.RecibirDano(new InfoDano(dano, TipoDano.Caida, null, true) { AlturaCaida = caida });
        }
    }

    void IntentarSubirEscalon(Vector3 direccion)
    {
        if (direccion.sqrMagnitude < 0.01f)
        {
            return;
        }

        direccion.y = 0f;
        direccion.Normalize();

        Vector3 pie = transform.position + controlador.center - Vector3.up * (controlador.height * 0.5f);
        float alcance = controlador.radius + 0.25f;

        // Rayo bajo: debe chocar con el peldaño. Rayo alto: debe estar libre.
        bool bajoBloqueado = Physics.Raycast(pie + Vector3.up * 0.05f, direccion, alcance, ~0, QueryTriggerInteraction.Ignore);
        bool altoLibre = !Physics.Raycast(pie + Vector3.up * (alturaMaximaEscalon + 0.05f), direccion, alcance, ~0, QueryTriggerInteraction.Ignore);
        if (!bajoBloqueado || !altoLibre)
        {
            return;
        }

        // Busca la altura exacta del peldaño desde arriba.
        Vector3 origenArriba = pie + direccion * alcance + Vector3.up * (alturaMaximaEscalon + 0.1f);
        if (Physics.Raycast(origenArriba, Vector3.down, out RaycastHit hit, alturaMaximaEscalon + 0.1f, ~0, QueryTriggerInteraction.Ignore))
        {
            float subir = hit.point.y - pie.y;
            if (subir > 0.01f && subir <= alturaMaximaEscalon && Vector3.Angle(hit.normal, Vector3.up) <= pendienteMaxima)
            {
                controlador.Move(Vector3.up * (subir + 0.02f));
                controlador.Move(direccion * 0.08f);
            }
        }
    }

    void PegarAlSuelo()
    {
        Vector3 origen = transform.position + controlador.center;
        float distancia = controlador.height * 0.5f - controlador.radius + distanciaPegadoSuelo;
        if (Physics.SphereCast(origen, controlador.radius * 0.9f, Vector3.down, out RaycastHit hit, distancia, ~0, QueryTriggerInteraction.Ignore))
        {
            float bajar = hit.distance - (controlador.height * 0.5f - controlador.radius) + 0.01f;
            if (bajar > 0.001f && bajar <= distanciaPegadoSuelo && Vector3.Angle(hit.normal, Vector3.up) <= pendienteMaxima)
            {
                controlador.Move(Vector3.down * bajar);
                velocidadVertical = -2f;
            }
        }
    }

    /// <summary>
    /// El CharacterController no empuja nada por sí solo: aquí se le da "físicas" al jugador.
    /// - Empuja sillas, cajas, escombros y cualquier Rigidbody suelto.
    /// - Abre las puertas normales al caminar contra ellas (como empujarlas).
    /// - Avisa cuando una puerta está trabada y cómo romperla.
    /// </summary>
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (hit.collider == null)
        {
            return;
        }

        // Puertas: solo si choca de frente/lateral, no si está parado encima.
        if (hit.moveDirection.y > -0.5f)
        {
            PuertaCortafuego puerta = hit.collider.GetComponentInParent<PuertaCortafuego>();
            if (puerta != null)
            {
                puerta.AbrirPorEmpuje(transform.position);
                return;
            }

            PuertaAtascada atascada = hit.collider.GetComponentInParent<PuertaAtascada>();
            if (atascada != null)
            {
                atascada.NotificarEmpujon();
                return;
            }
        }

        Rigidbody rb = hit.rigidbody;
        if (rb == null || rb.isKinematic)
        {
            return;
        }

        // No empujamos hacia abajo (si nos paramos sobre algo) y limitamos por masa.
        if (hit.moveDirection.y < -0.3f)
        {
            return;
        }

        Vector3 direccion = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
        float velocidad = Mathf.Max(1.5f, VelocidadRealActual);
        float factorMasa = Mathf.Clamp(8f / Mathf.Max(0.5f, rb.mass), 0.15f, 2f);
        rb.AddForceAtPosition(direccion * velocidad * factorMasa * fuerzaEmpuje, hit.point, ForceMode.Acceleration);
    }

    bool LeerSalto()
    {
        return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
    }

    Vector2 LeerEntradaMovimiento()
    {
        if (accionMover != null && accionMover.action != null)
        {
            return accionMover.action.ReadValue<Vector2>();
        }

        if (Keyboard.current == null)
        {
            return Vector2.zero;
        }

        float x = 0f;
        float y = 0f;
        if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) x -= 1f;
        if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) x += 1f;
        if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) y -= 1f;
        if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) y += 1f;
        return Vector2.ClampMagnitude(new Vector2(x, y), 1f);
    }

    Vector2 LeerEntradaMirar()
    {
        if (accionMirar != null && accionMirar.action != null)
        {
            return accionMirar.action.ReadValue<Vector2>();
        }

        return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
    }

    bool LeerEntradaCorrer()
    {
        if (accionCorrer != null && accionCorrer.action != null && accionCorrer.action.IsPressed())
        {
            return true;
        }

        return Keyboard.current != null && Keyboard.current.leftShiftKey.isPressed;
    }

    public override void Detener()
    {
        EstablecerIntencionCorrer(false);
        velocidadVertical = 0f;
    }

    /// <summary>
    /// CharacterController impide mover al jugador directamente: se apaga, se mueve y se enciende.
    /// </summary>
    public void Teletransportar(Vector3 posicion)
    {
        if (controlador != null)
        {
            controlador.enabled = false;
            transform.position = posicion;
            controlador.enabled = true;
        }
        else
        {
            transform.position = posicion;
        }
        velocidadVertical = 0f;
        enElAire = false;
    }
}
