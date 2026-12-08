using UnityEngine;

public enum EstadoSenalSalida
{
    Normal = 0,
    Emergencia = 1,
    SalidaBloqueada = 2
}

/// <summary>
/// Requerimiento 4.4: Controla las señales luminosas de salida cuyo material hecho en Shader Graph
/// cambia de color o parpadea según el estado (0 = Normal, 1 = Emergencia, 2 = Salida Bloqueada).
/// Expone propiedades estándar para Shader Graph (_EstadoSenal, _ColorSenal, _VelocidadParpadeo, _IntensidadEmision)
/// y también actualiza _BaseColor / _EmissionColor como respaldo inmediato.
/// </summary>
public class ControladorSenalSalida : MonoBehaviour
{
    [Header("Renderizador de la Señal")]
    [SerializeField] Renderer renderizadorSenal;
    [SerializeField] Light luzPuntualOpcional;
    [SerializeField] EstadoSenalSalida estadoInicial = EstadoSenalSalida.Normal;

    [Header("Colores por Estado")]
    [SerializeField] Color colorNormal = new Color(0.10f, 0.55f, 0.22f);
    [SerializeField] Color colorEmergencia = new Color(0.10f, 1.00f, 0.35f);
    [SerializeField] Color colorBloqueada = new Color(1.00f, 0.12f, 0.10f);

    [Header("Parpadeo y Emisión (Shader Graph)")]
    [SerializeField] float frecuenciaParpadeoEmergencia = 3.0f;
    [SerializeField] float frecuenciaParpadeoBloqueada = 7.0f;
    [SerializeField] float intensidadEmisionEmergencia = 2.8f;

    static readonly int IDEstadoSenal = Shader.PropertyToID("_EstadoSenal");
    static readonly int IDColorSenal = Shader.PropertyToID("_ColorSenal");
    static readonly int IDVelocidadParpadeo = Shader.PropertyToID("_VelocidadParpadeo");
    static readonly int IDIntensidadEmision = Shader.PropertyToID("_IntensidadEmision");
    static readonly int IDBaseColor = Shader.PropertyToID("_BaseColor");
    static readonly int IDEmissionColor = Shader.PropertyToID("_EmissionColor");

    MaterialPropertyBlock bloquePropiedades;
    public EstadoSenalSalida EstadoActual { get; private set; }

    void Awake()
    {
        if (renderizadorSenal == null)
        {
            renderizadorSenal = GetComponentInChildren<Renderer>();
        }
        UsarMaterialShaderGraph();
        bloquePropiedades = new MaterialPropertyBlock();
        CambiarEstado(estadoInicial);
    }

    static Material materialSG;
    static bool materialBuscado;

    /// <summary>
    /// Si existe Assets/Resources/SenalSalida_SG.mat (material hecho con el Shader Graph de la señal), se usa en
    /// lugar del material del modelo. El script le pasa _EstadoSenal, _ColorSenal, _VelocidadParpadeo e _IntensidadEmision.
    /// </summary>
    void UsarMaterialShaderGraph()
    {
        if (!materialBuscado)
        {
            materialBuscado = true;
            materialSG = Resources.Load<Material>("SenalSalida_SG");
            if (materialSG == null) Debug.LogWarning("ControladorSenalSalida: falta Assets/Resources/SenalSalida_SG.mat (material del Shader Graph); se usa el material del modelo.");
        }
        if (materialSG == null || renderizadorSenal == null) return;
        Material[] mats = renderizadorSenal.sharedMaterials;
        bool cambio = false;
        for (int i = 0; i < mats.Length; i++)
        {
            if (mats[i] != null && mats[i].name.Contains("Senal")) { mats[i] = materialSG; cambio = true; }
        }
        if (!cambio && mats.Length > 0) { mats[0] = materialSG; }
        renderizadorSenal.sharedMaterials = mats;
    }

    void OnEnable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal += PasarAModoEmergencia;
    }

    void OnDisable()
    {
        GestorEmergencia.AlIniciarEmergenciaGlobal -= PasarAModoEmergencia;
    }

    void Start()
    {
        if (GestorEmergencia.Instancia != null && GestorEmergencia.Instancia.EmergenciaIniciada &&
            EstadoActual == EstadoSenalSalida.Normal)
        {
            PasarAModoEmergencia();
        }
    }

    void PasarAModoEmergencia()
    {
        // Si ya fue marcada como SalidaBloqueada, conserva el estado bloqueado.
        if (EstadoActual != EstadoSenalSalida.SalidaBloqueada)
        {
            CambiarEstado(EstadoSenalSalida.Emergencia);
        }
    }

    public void CambiarEstado(EstadoSenalSalida nuevoEstado)
    {
        EstadoActual = nuevoEstado;
        AplicarPropiedadesMaterial(1f);
    }

    void Update()
    {
        if (EstadoActual == EstadoSenalSalida.Normal)
        {
            return;
        }

        float freq = EstadoActual == EstadoSenalSalida.SalidaBloqueada
            ? frecuenciaParpadeoBloqueada
            : frecuenciaParpadeoEmergencia;

        float pulso = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.time * freq * Mathf.PI));
        AplicarPropiedadesMaterial(pulso);
    }

    void AplicarPropiedadesMaterial(float factorPulso)
    {
        Color colorBase = colorNormal;
        float velParpadeo = 0f;
        float emision = 0.6f;

        switch (EstadoActual)
        {
            case EstadoSenalSalida.Normal:
                colorBase = colorNormal;
                velParpadeo = 0f;
                emision = 0.8f;
                break;
            case EstadoSenalSalida.Emergencia:
                colorBase = colorEmergencia;
                velParpadeo = frecuenciaParpadeoEmergencia;
                emision = intensidadEmisionEmergencia;
                break;
            case EstadoSenalSalida.SalidaBloqueada:
                colorBase = colorBloqueada;
                velParpadeo = frecuenciaParpadeoBloqueada;
                emision = intensidadEmisionEmergencia * 1.2f;
                break;
        }

        if (renderizadorSenal != null)
        {
            renderizadorSenal.GetPropertyBlock(bloquePropiedades);

            // Propiedades dedicadas para el Shader Graph de Señal de Salida
            bloquePropiedades.SetFloat(IDEstadoSenal, (int)EstadoActual);
            bloquePropiedades.SetColor(IDColorSenal, colorBase);
            bloquePropiedades.SetFloat(IDVelocidadParpadeo, velParpadeo * 2f * Mathf.PI); // el grafo hace sin(tiempo × velocidad): en Hz
            bloquePropiedades.SetFloat(IDIntensidadEmision, emision);

            // Respaldo compatible con URP Lit / Unlit mientras se asigna el material Shader Graph
            Color colorPulsante = colorBase * Mathf.Lerp(0.5f, 1.25f, factorPulso);
            colorPulsante.a = 1f;
            bloquePropiedades.SetColor(IDBaseColor, colorPulsante);
            bloquePropiedades.SetColor(IDEmissionColor, colorBase * (emision * factorPulso));

            renderizadorSenal.SetPropertyBlock(bloquePropiedades);
        }

        if (luzPuntualOpcional != null)
        {
            luzPuntualOpcional.color = colorBase;
            luzPuntualOpcional.intensity = (EstadoActual == EstadoSenalSalida.Normal) ? 0.5f : (1.8f * factorPulso);
        }
    }
}
