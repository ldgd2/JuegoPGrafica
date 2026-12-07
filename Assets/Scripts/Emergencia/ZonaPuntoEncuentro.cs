using UnityEngine;

/// <summary>
/// Zona segura ubicada en el Patio de la FICCT (Punto de Encuentro).
/// Registra automáticamente a cada NPC que llega y evalúa el fin del simulacro cuando entra el jugador.
/// </summary>
[RequireComponent(typeof(Collider))]
public class ZonaPuntoEncuentro : MonoBehaviour
{
    [Header("Configuración del Punto de Encuentro")]
    [Tooltip("Si es true, si el jugador entra al patio sin haber rescatado aún a todas las personas requeridas, recibe primero una advertencia y puede volver o pulsar [E] en la zona / esperar para finalizar.")]
    [SerializeField] bool advertirSiFaltanRescates = false;

    bool advertenciaMostrada;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    void Awake()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    void OnTriggerEnter(Collider otro)
    {
        ProcesarEntrada(otro);
    }

    void OnTriggerStay(Collider otro)
    {
        ProcesarEntrada(otro);
    }

    void ProcesarEntrada(Collider otro)
    {
        if (otro == null)
        {
            return;
        }

        GestorSimulacro sim = GestorSimulacro.ObtenerOCrear();
        if (!sim.EmergenciaActiva || sim.SimulacroFinalizado)
        {
            return;
        }

        NPCBase npc = otro.GetComponent<NPCBase>() ?? otro.GetComponentInParent<NPCBase>();
        if (npc != null)
        {
            npc.MarcarASalvo();
            return;
        }

        ControladorPrimeraPersona jugador = otro.GetComponent<ControladorPrimeraPersona>();
        if (jugador != null)
        {
            if (advertirSiFaltanRescates && !advertenciaMostrada && sim.PersonasEspecialesSalvadas < sim.MetaPersonasASalvar)
            {
                advertenciaMostrada = true;
                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    $"Aún faltan personas por rescatar ({sim.PersonasEspecialesSalvadas}/{sim.MetaPersonasASalvar}). ¡Vuelve por ellas!",
                    TipoIndicacion.Advertencia,
                    5f);
                return;
            }

            sim.FinalizarPorLlegadaJugador();
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.1f, 0.9f, 0.35f, 0.35f);
        Collider col = GetComponent<Collider>();
        if (col is BoxCollider box)
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawCube(box.center, box.size);
            Gizmos.color = new Color(0.1f, 1f, 0.4f, 0.9f);
            Gizmos.DrawWireCube(box.center, box.size);
        }
        else
        {
            Gizmos.DrawWireSphere(transform.position, 3.5f);
        }
    }
}
