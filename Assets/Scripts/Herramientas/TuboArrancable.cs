using UnityEngine;

/// <summary>
/// Extensión polimórfica de <see cref="IInteractuable"/> para objetos que requieren aplicar fuerza
/// física sostenida manteniendo presionada la tecla [E] (ej. arrancar un tubo metálico de la pared).
/// </summary>
public interface IInteractuableConEsfuerzo : IInteractuable
{
    bool RequiereMantenerInteraccion { get; }
    float ProgresoEsfuerzo { get; }
    void AplicarEsfuerzoContinuo(InteractorJugador interactor, float deltaTime);
    void CancelarEsfuerzo();
}

/// <summary>
/// Tubo metálico industrial fijado con abrazaderas a la pared o columna del edificio.
/// El jugador debe mantener presionada [E] aplicando fuerza (el tubo vibra y cede poco a poco)
/// hasta arrancarlo y obtener la <see cref="HerramientaContundente"/> para romper vidrios y puertas trabadas.
/// </summary>
public class TuboArrancable : ObjetoInteractuableBase, IInteractuableConEsfuerzo
{
    [Header("Esfuerzo para Arrancar")]
    [SerializeField] float segundosDeFuerzaRequeridos = 1.65f;
    [SerializeField] float intensidadVibracion = 0.025f;
    [SerializeField] float anguloPalancaMaximo = 16f;
    [SerializeField] float decaimientoAlSoltar = 0.6f;

    Vector3 posLocalInicial;
    Quaternion rotLocalInicial;
    float progreso; // 0..1
    bool siendoForzado;

    public bool RequiereMantenerInteraccion => true;
    public float ProgresoEsfuerzo => progreso;

    void Reset()
    {
        verboAccion = "Arrancar con fuerza";
        nombreObjeto = "tubo metálico";
        usoUnico = true;
    }

    void Awake()
    {
        posLocalInicial = transform.localPosition;
        rotLocalInicial = transform.localRotation;
    }

    void Update()
    {
        if (yaUsado)
        {
            return;
        }

        if (!siendoForzado && progreso > 0f)
        {
            progreso = Mathf.Max(0f, progreso - decaimientoAlSoltar * Time.deltaTime);
            transform.localPosition = Vector3.Lerp(transform.localPosition, posLocalInicial, Time.deltaTime * 10f);
            transform.localRotation = Quaternion.Slerp(transform.localRotation, rotLocalInicial, Time.deltaTime * 10f);
        }

        siendoForzado = false;
    }

    protected override bool CondicionAdicionalInteraccion(InteractorJugador interactor)
    {
        if (interactor == null) return false;
        HerramientaContundente existente = interactor.GetComponent<HerramientaContundente>();
        return existente == null || !existente.EstaPoseida;
    }

    protected override string ObtenerTextoNoDisponible(InteractorJugador interactor)
    {
        if (yaUsado) return string.Empty;
        return "Ya llevas un tubo metálico equipado";
    }

    public override string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!PuedeInteractuar(interactor))
        {
            return ObtenerTextoNoDisponible(interactor);
        }

        if (progreso > 0.02f)
        {
            int pct = Mathf.Clamp(Mathf.RoundToInt(progreso * 100f), 1, 99);
            return $"[Mantén E] Haciendo fuerza para arrancar tubo... {pct}%";
        }

        return "[Mantén E] Arrancar tubo metálico con fuerza";
    }

    public void AplicarEsfuerzoContinuo(InteractorJugador interactor, float deltaTime)
    {
        if (!PuedeInteractuar(interactor))
        {
            return;
        }

        siendoForzado = true;

        // Hacer fuerza física consume ligeramente la estamina del jugador
        if (interactor.Controlador != null && interactor.Controlador.Estamina != null)
        {
            interactor.Controlador.Estamina.Consumir(deltaTime, 0.65f);
        }

        progreso += deltaTime / Mathf.Max(0.25f, segundosDeFuerzaRequeridos);

        // Vibración física y palanca progresiva mientras las abrazaderas ceden
        Vector3 temblor = Random.insideUnitSphere * (intensidadVibracion * (0.4f + progreso));
        transform.localPosition = posLocalInicial + temblor;
        transform.localRotation = rotLocalInicial * Quaternion.Euler(anguloPalancaMaximo * progreso, 0f, -anguloPalancaMaximo * 0.5f * progreso);

        if (progreso >= 1f)
        {
            progreso = 1f;
            Interactuar(interactor);
        }
    }

    public void CancelarEsfuerzo()
    {
        siendoForzado = false;
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        if (interactor == null)
        {
            return;
        }

        HerramientaContundente herramienta = interactor.GetComponent<HerramientaContundente>();
        if (herramienta == null)
        {
            herramienta = interactor.gameObject.AddComponent<HerramientaContundente>();
        }

        herramienta.AdquirirTubo();

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡Arrancaste el tubo metálico! Usa [Clic Izquierdo] para romper vidrios de puertas trabadas o ventanas. Cambia de herramienta con [1]/[2] o [Q].",
            TipoIndicacion.InstruccionControl,
            5.5f);

        gameObject.SetActive(false);
    }
}
