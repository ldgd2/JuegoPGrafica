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

    [Header("Mirada")]
    [SerializeField] float sensibilidad = 0.12f;
    [SerializeField] float limiteVertical = 85f;

    CharacterController controlador;
    float velocidadVertical;
    float giroVertical;

    float alturaOriginalControlador;
    Vector3 centroOriginalControlador;
    float alturaOriginalCamara;
    bool agachadoAlternado;

    ModificadorVelocidadAgachado modificadorAgachado;

    public Transform Camara => camara;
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

        Vector2 raton = LeerEntradaMirar() * sensibilidad;

        // El cuerpo gira a los lados y solo la cámara mira arriba y abajo.
        transform.Rotate(0f, raton.x, 0f);
        giroVertical = Mathf.Clamp(giroVertical - raton.y, -limiteVertical, limiteVertical);
        camara.localRotation = Quaternion.Euler(giroVertical, 0f, 0f);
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

        if (controlador.isGrounded && velocidadVertical < 0f)
        {
            velocidadVertical = -2f;
        }
        velocidadVertical += gravedad * Time.deltaTime;
        movimiento.y = velocidadVertical;

        controlador.Move(movimiento * Time.deltaTime);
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
    }
}
