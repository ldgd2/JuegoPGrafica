using System.Collections.Generic;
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

    /// <summary>
    /// Permite que el ensamblador del edificio FICCT registre automáticamente todas las luminarias
    /// normales y luces de emergencia de los 4 pisos conservando las que ya existieran en el Inspector.
    /// </summary>
    public void RegistrarLucesAdicionales(
        IList<Light> nuevasEmergencia,
        IList<Light> nuevasNormales,
        IList<Renderer> panelesEmisivosNormales = null)
    {
        if (nuevasEmergencia != null && nuevasEmergencia.Count > 0)
        {
            List<Light> combinadas = luces != null ? new List<Light>(luces) : new List<Light>();
            for (int i = 0; i < nuevasEmergencia.Count; i++)
            {
                Light l = nuevasEmergencia[i];
                if (l != null && !combinadas.Contains(l))
                {
                    l.enabled = activas;
                    combinadas.Add(l);
                }
            }
            luces = combinadas.ToArray();
        }

        if (nuevasNormales != null && nuevasNormales.Count > 0)
        {
            List<Light> combinadasNorm = lucesNormalesEdificio != null
                ? new List<Light>(lucesNormalesEdificio)
                : new List<Light>();
            for (int i = 0; i < nuevasNormales.Count; i++)
            {
                Light l = nuevasNormales[i];
                if (l != null && !combinadasNorm.Contains(l))
                {
                    l.enabled = !activas;
                    combinadasNorm.Add(l);
                }
            }
            lucesNormalesEdificio = combinadasNorm.ToArray();
        }

        if (panelesEmisivosNormales != null && panelesEmisivosNormales.Count > 0)
        {
            panelesNormalesRegistrados.AddRange(panelesEmisivosNormales);
            if (activas)
            {
                ApagarBrilloPanelesNormales();
            }
        }
    }

    readonly List<Renderer> panelesNormalesRegistrados = new List<Renderer>();

    void ApagarBrilloPanelesNormales()
    {
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        Color apagado = new Color(0.18f, 0.19f, 0.21f, 1f);
        mpb.SetColor("_BaseColor", apagado);
        mpb.SetColor("_Color", apagado);
        mpb.SetColor("_EmissionColor", Color.black);

        for (int i = 0; i < panelesNormalesRegistrados.Count; i++)
        {
            if (panelesNormalesRegistrados[i] != null)
            {
                panelesNormalesRegistrados[i].SetPropertyBlock(mpb);
            }
        }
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

        ApagarBrilloPanelesNormales();

        if (sol != null)
        {
            sol.intensity = Mathf.Min(sol.intensity, intendidadSolEmergencia); // de noche no "prende" la luna
        }

        RenderSettings.ambientIntensity = Mathf.Min(RenderSettings.ambientIntensity, intensidadCieloEmergencia);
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
