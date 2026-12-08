using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Detecta mediante Raycast desde la cámara en primera persona cualquier <see cref="IInteractuable"/>
/// cercano, muestra su indicación en pantalla y dispara su acción al presionar [E].
/// </summary>
public class InteractorJugador : MonoBehaviour
{
    [Header("Detección")]
    [SerializeField] Transform camara;
    [SerializeField] float distanciaInteraccion = 3.0f;
    [SerializeField] float radioEsferaDeteccion = 0.18f;
    [SerializeField] LayerMask capasInteractuables = ~0;
    [SerializeField] InputActionReference accionInteractuar;

    IInteractuable actual;

    public IInteractuable InteractuableActual => actual;
    public ControladorPrimeraPersona Controlador { get; private set; }
    public ControladorExtintor ExtintorJugador { get; private set; }

    void Awake()
    {
        Controlador = GetComponent<ControladorPrimeraPersona>();
        ExtintorJugador = GetComponent<ControladorExtintor>();

        if (camara == null)
        {
            if (Controlador != null && Controlador.Camara != null)
            {
                camara = Controlador.Camara;
            }
            else if (Camera.main != null)
            {
                camara = Camera.main.transform;
            }
        }
    }

    void OnEnable()
    {
        accionInteractuar?.action?.Enable();
    }

    void Update()
    {
        DetectarInteractuable();

        if (actual == null)
        {
            return;
        }

        if (actual is IInteractuableConEsfuerzo conEsfuerzo && conEsfuerzo.RequiereMantenerInteraccion)
        {
            if (EstaManteniendoInteraccion() && conEsfuerzo.PuedeInteractuar(this))
            {
                conEsfuerzo.AplicarEsfuerzoContinuo(this, Time.deltaTime);
                DetectarInteractuable();
            }
            else
            {
                conEsfuerzo.CancelarEsfuerzo();
            }
            return;
        }

        if (FuePulsadaInteraccion() && actual.PuedeInteractuar(this))
        {
            actual.Interactuar(this);
            // Refresca el texto inmediatamente después de interactuar.
            DetectarInteractuable();
        }
    }

    void DetectarInteractuable()
    {
        if (camara == null && Camera.main != null)
        {
            camara = Camera.main.transform;
        }

        if (camara == null)
        {
            LimpiarActual();
            return;
        }

        Ray rayo = new Ray(camara.position, camara.forward);
        IInteractuable encontrado = null;

        // Primero intentamos un Raycast preciso y luego un SphereCast ligero para facilitar apuntar a personas u objetos pequeños.
        if (Physics.Raycast(rayo, out RaycastHit impacto, distanciaInteraccion, capasInteractuables, QueryTriggerInteraction.Collide))
        {
            encontrado = BuscarInteractuableEnJerarquia(impacto.collider);
        }

        if (encontrado == null &&
            Physics.SphereCast(rayo, radioEsferaDeteccion, out RaycastHit impactoEsfera, distanciaInteraccion, capasInteractuables, QueryTriggerInteraction.Collide))
        {
            encontrado = BuscarInteractuableEnJerarquia(impactoEsfera.collider);
        }

        actual = encontrado;

        GestorIndicaciones hud = GestorIndicaciones.ObtenerOCrear();
        if (actual != null)
        {
            string texto = actual.ObtenerTextoIndicacion(this);
            hud.EstablecerPromptInteraccion(texto);
        }
        else
        {
            hud.EstablecerPromptInteraccion(string.Empty);
        }
    }

    IInteractuable BuscarInteractuableEnJerarquia(Collider col)
    {
        if (col == null || col.transform.IsChildOf(transform) || col.transform == transform)
        {
            return null;
        }

        // Si hay varios (ej. un NPC muerto con su cuerpo saqueable), se prefiere el que sí se puede usar.
        IInteractuable[] candidatos = col.GetComponentsInParent<IInteractuable>();
        IInteractuable primero = null;
        foreach (IInteractuable c in candidatos)
        {
            if (c == null) continue;
            if (primero == null) primero = c;
            if (c.PuedeInteractuar(this)) return c;
        }
        return primero;
    }

    bool FuePulsadaInteraccion()
    {
        if (accionInteractuar != null && accionInteractuar.action != null && accionInteractuar.action.WasPressedThisFrame())
        {
            return true;
        }

        return Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame;
    }

    bool EstaManteniendoInteraccion()
    {
        if (accionInteractuar != null && accionInteractuar.action != null && accionInteractuar.action.IsPressed())
        {
            return true;
        }

        return Keyboard.current != null && Keyboard.current.eKey.isPressed;
    }

    void LimpiarActual()
    {
        actual = null;
        if (GestorIndicaciones.Instancia != null)
        {
            GestorIndicaciones.Instancia.EstablecerPromptInteraccion(string.Empty);
        }
    }

    public ControladorExtintor ObtenerOCrearControladorExtintor()
    {
        if (ExtintorJugador == null)
        {
            ExtintorJugador = GetComponent<ControladorExtintor>();
            if (ExtintorJugador == null)
            {
                ExtintorJugador = gameObject.AddComponent<ControladorExtintor>();
            }
        }
        return ExtintorJugador;
    }
}
