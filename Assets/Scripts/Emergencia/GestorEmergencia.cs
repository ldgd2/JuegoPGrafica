using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Dispara el inicio de la emergencia (por temporizador o anticipadamente mediante <see cref="PulsadorAlarma"/>).
/// Conserva total compatibilidad con Escenario.unity (segundosAntesDeEmpezar y alIniciarEmergencia)
/// y publica un evento global para que NPCs, luces, señales, bloqueos y propagadores reaccionen modularmente.
/// </summary>
public class GestorEmergencia : MonoBehaviour
{
    public static GestorEmergencia Instancia { get; private set; }
    public static event Action AlIniciarEmergenciaGlobal;

    [Header("Configuración de Inicio")]
    [SerializeField] float segundosAntesDeEmpezar = 5f;
    [Tooltip("Si se desmarca, la emergencia solo empezará cuando el jugador active un PulsadorAlarma.")]
    [SerializeField] bool iniciarAutomaticamenteConTemporizador = true;
    [SerializeField] AudioSource sonidoAlarmaGeneral;
    [SerializeField] UnityEvent alIniciarEmergencia;

    public bool EmergenciaIniciada { get; private set; }

    /// <summary>
    /// Si es true (lo activa el modo historia), la emergencia no arranca sola por temporizador:
    /// la dispara el DirectorHistoriaFICCT en el momento de la catástrofe o un pulsador manual.
    /// </summary>
    public static bool SuprimirInicioAutomatico { get; set; }

    void Awake()
    {
        Instancia = this;

        // Asegura que el GestorSimulacro y el GestorIndicaciones estén presentes en la escena.
        GestorSimulacro.ObtenerOCrear();
        GestorIndicaciones.ObtenerOCrear();
    }

    void OnDestroy()
    {
        if (Instancia == this)
        {
            Instancia = null;
        }
    }

    void Start()
    {
        if (!SuprimirInicioAutomatico && iniciarAutomaticamenteConTemporizador && segundosAntesDeEmpezar >= 0f)
        {
            Invoke(nameof(IniciarEmergencia), segundosAntesDeEmpezar);
        }
    }

    public void IniciarEmergencia()
    {
        if (EmergenciaIniciada)
        {
            return;
        }

        CancelInvoke(nameof(IniciarEmergencia));
        EmergenciaIniciada = true;

        if (sonidoAlarmaGeneral != null && !sonidoAlarmaGeneral.isPlaying)
        {
            sonidoAlarmaGeneral.Play();
        }

        Debug.Log("¡Empezó la emergencia en la FICCT!");
        alIniciarEmergencia?.Invoke();
        AlIniciarEmergenciaGlobal?.Invoke();

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "¡ALARMA DE INCENDIO! Ayuda a las personas atrapadas y evacúa al Punto de Encuentro (Patio).",
            TipoIndicacion.PeligroCritico,
            6f);
    }
}
