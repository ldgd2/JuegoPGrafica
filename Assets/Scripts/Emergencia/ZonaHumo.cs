using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Zona volumétrica de humo que crece con corrutinas, aplica daño continuo por inhalación
/// (mitigado polimórficamente en <see cref="SaludJugador"/> cuando el jugador va agachado)
/// y añade <see cref="ModificadorVelocidadHumo"/> a quienes la atraviesan.
/// Puede frenarse cerrando una <see cref="PuertaCortafuego"/> asociada.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ZonaHumo : PeligroAmbientalBase
{
    [Header("Daño e Intensidad de Humo")]
    [SerializeField] float danoHumoPorSegundo = 14f;
    [SerializeField] ParticleSystem particulasHumo;
    [SerializeField] bool activarAlIniciarEmergencia = true;

    [Header("Expansión con Corrutina")]
    [SerializeField] bool expandirConTiempo = true;
    [SerializeField] float escalaInicialHumo = 0.5f;
    [SerializeField] float escalaMaximaHumo = 2.2f;
    [SerializeField] float segundosExpansionCompleta = 25f;

    [Header("Puerta de Contención (Opcional)")]
    [Tooltip("Si esta puerta cortafuego se cierra, el humo deja de crecer y reduce su intensidad.")]
    [SerializeField] PuertaCortafuego puertaContencion;

    readonly Dictionary<MotorMovimiento, ModificadorVelocidadHumo> motoresAfectados =
        new Dictionary<MotorMovimiento, ModificadorVelocidadHumo>();

    Vector3 escalaBase;
    float nivelExpansion;
    Coroutine corrutinaExpansion;

    /// <summary>Configura una zona de humo creada por código.</summary>
    public void Configurar(float danoPorSegundo, bool expandir, bool activarConEmergencia = true)
    {
        danoHumoPorSegundo = danoPorSegundo;
        expandirConTiempo = expandir;
        activarAlIniciarEmergencia = activarConEmergencia;
    }

    void Awake()
    {
        escalaBase = transform.localScale;
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    void OnEnable()
    {
        if (activarAlIniciarEmergencia)
        {
            GestorEmergencia.AlIniciarEmergenciaGlobal += ActivarZonaHumo;
        }
    }

    protected override void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= ActivarZonaHumo;
        LimpiarModificadoresVelocidad();
        base.OnDisable();
    }

    void Start()
    {
        if (activarAlIniciarEmergencia && GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada)
        {
            ActivarZonaHumo();
        }
    }

    public void ActivarZonaHumo()
    {
        if (EstaActivo)
        {
            return;
        }

        EstaActivo = true;
        if (particulasHumo != null && !particulasHumo.isPlaying)
        {
            particulasHumo.Play();
        }

        if (expandirConTiempo)
        {
            if (corrutinaExpansion != null) StopCoroutine(corrutinaExpansion);
            corrutinaExpansion = StartCoroutine(ExpandirHumoCorrutina());
        }
    }

    IEnumerator ExpandirHumoCorrutina()
    {
        nivelExpansion = 0f;
        transform.localScale = escalaBase * escalaInicialHumo;

        while (EstaActivo && nivelExpansion < 1f)
        {
            bool puertaCerrada = puertaContencion != null && puertaContencion.EstaCerrada;
            float velocidadAvance = puertaCerrada ? 0.12f : 1f;

            nivelExpansion = Mathf.Clamp01(nivelExpansion + (Time.deltaTime / Mathf.Max(1f, segundosExpansionCompleta)) * velocidadAvance);
            float factorEscala = Mathf.Lerp(escalaInicialHumo, escalaMaximaHumo, nivelExpansion);
            transform.localScale = escalaBase * factorEscala;

            foreach (var par in motoresAfectados)
            {
                if (par.Value != null)
                {
                    par.Value.ActualizarIntensidad(Mathf.Lerp(0.4f, 1f, nivelExpansion));
                }
            }

            yield return null;
        }
    }

    protected override void AlEntrarObjetivo(Collider col, IDanable objetivo)
    {
        MotorMovimiento motor = col.GetComponent<MotorMovimiento>() ?? col.GetComponentInParent<MotorMovimiento>();
        if (motor != null && !motoresAfectados.ContainsKey(motor))
        {
            ModificadorVelocidadHumo mod = new ModificadorVelocidadHumo(Mathf.Lerp(0.5f, 1f, nivelExpansion));
            motor.AgregarModificador(mod);
            motoresAfectados[motor] = mod;
        }
    }

    protected override void AlSalirObjetivo(Collider col, IDanable objetivo)
    {
        MotorMovimiento motor = col.GetComponent<MotorMovimiento>() ?? col.GetComponentInParent<MotorMovimiento>();
        if (motor != null && motoresAfectados.TryGetValue(motor, out ModificadorVelocidadHumo mod))
        {
            motor.QuitarModificador(mod);
            motoresAfectados.Remove(motor);
        }
    }

    protected override void AplicarEfectoPeligro(IDanable objetivo, float deltaTime)
    {
        float factorPuerta = (puertaContencion != null && puertaContencion.EstaCerrada) ? 0.45f : 1f;
        float dano = danoHumoPorSegundo * factorPuerta * deltaTime;
        objetivo.RecibirDano(new InfoDano(dano, TipoDano.Humo, gameObject));
    }

    void LimpiarModificadoresVelocidad()
    {
        foreach (var par in motoresAfectados)
        {
            if (par.Key != null && par.Value != null)
            {
                par.Key.QuitarModificador(par.Value);
            }
        }
        motoresAfectados.Clear();
    }
}
