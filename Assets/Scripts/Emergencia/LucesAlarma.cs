using UnityEngine;

/// <summary>
/// Requerimiento 4.4: Al empezar la emergencia se cortan las luces normales del edificio
/// y quedan encendidas únicamente las luces de emergencia parpadeantes.
/// Mantiene 100% de compatibilidad con los campos serializados de Escenario.unity.
/// </summary>
public class LucesAlarma : MonoBehaviour
{
    [Header("Luces de Emergencia y Ambiente (Compatible con Escenario.unity)")]
    [SerializeField] Light[] luces;
    [SerializeField] Light sol;
    [SerializeField] float intensidadMaxima = 4f;
    [SerializeField] float velocidad = 2f;
    [SerializeField] float intendidadSolEmergencia = 0.4f;
    [SerializeField] float intensidadCieloEmergencia = 0.3f;

    [Header("Corte de Iluminación Normal (Parcial 2)")]
    [Tooltip("Luces normales de aulas, laboratorio y pasillos que se apagan al sonar la alarma.")]
    [SerializeField] Light[] lucesNormalesEdificio;
    [SerializeField] GameObject[] objetosEmisivosNormales;

    bool activas;

    void Awake()
    {
        if (luces != null)
        {
            foreach (Light luz in luces)
            {
                if (luz != null) luz.enabled = false;
            }
        }
    }

    void OnEnable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal += Activar;
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= Activar;
    }

    public void Activar()
    {
        if (activas)
        {
            return;
        }

        activas = true;

        // Corta las luces normales del edificio
        if (lucesNormalesEdificio != null)
        {
            for (int i = 0; i < lucesNormalesEdificio.Length; i++)
            {
                if (lucesNormalesEdificio[i] != null)
                {
                    lucesNormalesEdificio[i].enabled = false;
                }
            }
        }

        if (objetosEmisivosNormales != null)
        {
            for (int i = 0; i < objetosEmisivosNormales.Length; i++)
            {
                if (objetosEmisivosNormales[i] != null)
                {
                    objetosEmisivosNormales[i].SetActive(false);
                }
            }
        }

        if (sol != null)
        {
            sol.intensity = intendidadSolEmergencia;
        }

        RenderSettings.ambientIntensity = intensidadCieloEmergencia;
        DynamicGI.UpdateEnvironment();

        if (luces != null)
        {
            foreach (Light luz in luces)
            {
                if (luz != null) luz.enabled = true;
            }
        }
    }

    void Update()
    {
        if (!activas || luces == null)
        {
            return;
        }

        float latido = Mathf.PingPong(Time.time * velocidad, 1f);
        foreach (Light luz in luces)
        {
            if (luz != null)
            {
                luz.intensity = latido * intensidadMaxima;
            }
        }
    }
}
