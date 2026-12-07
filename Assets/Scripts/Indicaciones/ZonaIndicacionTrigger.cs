using UnityEngine;

/// <summary>
/// Volumen disparador para mostrar indicaciones contextuales al jugador al entrar en zonas clave
/// de la FICCT (escaleras, laboratorios, pasillos con humo, salidas de emergencia).
/// </summary>
[RequireComponent(typeof(Collider))]
public class ZonaIndicacionTrigger : MonoBehaviour
{
    [TextArea(2, 4)]
    [SerializeField] string mensaje = "Sigue las señales verdes hacia la escalera de emergencia.";
    [SerializeField] TipoIndicacion tipo = TipoIndicacion.Informativa;
    [SerializeField] float duracion = 4.5f;
    [SerializeField] bool mostrarSoloUnaVez = true;
    [SerializeField] bool soloDuranteEmergencia = false;

    bool mostrada;

    void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.isTrigger = true;
        }
    }

    void OnTriggerEnter(Collider otro)
    {
        if (mostrarSoloUnaVez && mostrada)
        {
            return;
        }

        if (soloDuranteEmergencia && (GestorEmergencia.Instancia == null || !GestorEmergencia.Instancia.EmergenciaIniciada))
        {
            return;
        }

        if (otro.GetComponent<ControladorPrimeraPersona>() == null && otro.GetComponent<SaludJugador>() == null)
        {
            return;
        }

        mostrada = true;
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(mensaje, tipo, duracion);
    }
}
