using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Objeto del escenario: Extintor portátil con nivel de combustible (agente extintor en litros)
/// individual y utilizable. Puede estar lleno, parcialmente usado o casi vacío según la emergencia.
/// </summary>
public class ExtintorItem : ObjetoInteractuableBase
{
    [Header("Combustible / Agente Utilizable")]
    [SerializeField] float capacidadMaximaLitros = 6.0f;
    [SerializeField] [Range(0.1f, 1f)] float nivelCombustibleInicial = 1.0f;
    [SerializeField] ParticleSystem particulasEspumaExistentes;

    float litrosRestantes;
    bool inicializado;

    public float LitrosRestantes => inicializado ? litrosRestantes : capacidadMaximaLitros * nivelCombustibleInicial;
    public float CapacidadMaximaLitros => capacidadMaximaLitros;
    public float PorcentajeCombustible => capacidadMaximaLitros > 0f ? Mathf.Clamp01(LitrosRestantes / capacidadMaximaLitros) : 0f;

    void Reset()
    {
        verboAccion = "Recoger";
        nombreObjeto = "extintor";
        usoUnico = false;
    }

    void Awake()
    {
        AsegurarInicializado();
    }

    void AsegurarInicializado()
    {
        if (!inicializado)
        {
            litrosRestantes = Mathf.Clamp(capacidadMaximaLitros * nivelCombustibleInicial, 0f, capacidadMaximaLitros);
            inicializado = true;
        }
    }

    public void ConfigurarNivelCombustible(float capacidadLitros, float porcentajeInicial)
    {
        capacidadMaximaLitros = Mathf.Max(1f, capacidadLitros);
        nivelCombustibleInicial = Mathf.Clamp01(porcentajeInicial);
        litrosRestantes = capacidadMaximaLitros * nivelCombustibleInicial;
        inicializado = true;
    }

    public override string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        AsegurarInicializado();
        int pct = Mathf.RoundToInt(PorcentajeCombustible * 100f);

        if (interactor != null && interactor.ExtintorJugador != null && interactor.ExtintorJugador.TieneExtintor)
        {
            int pctActual = Mathf.RoundToInt(interactor.ExtintorJugador.PorcentajeCarga * 100f);
            if (litrosRestantes <= interactor.ExtintorJugador.CombustibleActualLitros + 0.05f)
            {
                return $"Extintor ({pct}% - {litrosRestantes:0.1} L) — El tuyo tiene más carga ({pctActual}%)";
            }
            return $"[E] Cambiar por extintor con más combustible ({pct}% - {litrosRestantes:0.1} L)";
        }

        return $"[E] Recoger extintor (Combustible: {pct}% - {litrosRestantes:0.1} L)";
    }

    protected override bool CondicionAdicionalInteraccion(InteractorJugador interactor)
    {
        AsegurarInicializado();
        if (litrosRestantes <= 0.02f)
        {
            return false;
        }

        if (interactor != null && interactor.ExtintorJugador != null && interactor.ExtintorJugador.TieneExtintor)
        {
            return litrosRestantes > interactor.ExtintorJugador.CombustibleActualLitros + 0.05f;
        }

        return true;
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        if (interactor == null)
        {
            return;
        }

        AsegurarInicializado();
        ControladorExtintor controladorExtintor = interactor.ObtenerOCrearControladorExtintor();

        float litrosPreviosJugador = controladorExtintor.TieneExtintor ? controladorExtintor.CombustibleActualLitros : 0f;
        bool teniaOtro = controladorExtintor.TieneExtintor && litrosPreviosJugador > 0.05f;

        controladorExtintor.EquiparExtintorConLitros(litrosRestantes, capacidadMaximaLitros, particulasEspumaExistentes);

        int pctNuevo = Mathf.RoundToInt(controladorExtintor.PorcentajeCarga * 100f);
        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            $"Extintor equipado ({pctNuevo}% combustible — {litrosRestantes:0.1} L). Mantén [Clic Izq.] sobre fuegos pequeños.",
            TipoIndicacion.InstruccionControl,
            4.5f);

        if (teniaOtro)
        {
            // Deja el extintor anterior con su combustible remanente en este soporte
            litrosRestantes = litrosPreviosJugador;
        }
        else
        {
            litrosRestantes = 0f;
            gameObject.SetActive(false);
        }
    }
}

/// <summary>
/// Controla el extintor como <see cref="HerramientaManoBase"/> polimórfica (Ranura [1]),
/// gestionando su nivel real de combustible en litros, manómetro de presión, Raycast y partículas.
/// </summary>
public class ControladorExtintor : HerramientaManoBase
{
    [Header("Parámetros de Extinción y Combustible")]
    [SerializeField] float alcanceRaycast = 5.8f;
    [SerializeField] float radioChorro = 0.48f;
    [SerializeField] float potenciaExtincionPorSegundo = 58f;
    [Tooltip("Litros de agente químico consumidos por segundo de descarga continua.")]
    [SerializeField] float consumoLitrosPorSegundo = 0.55f;
    [SerializeField] LayerMask capasFuego = ~0;
    [SerializeField] InputActionReference accionDisparar;

    [Header("Efectos Opcionales (se autogeneran si faltan)")]
    [SerializeField] ParticleSystem particulasChorro;
    [SerializeField] AudioSource sonidoDescarga;

    ModificadorVelocidadCarga modificadorDisparo;
    Transform barraCombustibleVisualTanque;

    float capacidadMaximaLitros = 6.0f;
    float combustibleLitros;
    bool disparando;

    public override string NombreHerramienta => "Extintor";
    public override int RanuraPreferida => 1;

    public bool TieneExtintor => EstaPoseida;
    public float CombustibleActualLitros => combustibleLitros;
    public float CapacidadMaximaLitros => capacidadMaximaLitros;
    public float PorcentajeCarga => capacidadMaximaLitros > 0f ? Mathf.Clamp01(combustibleLitros / capacidadMaximaLitros) : 0f;

    protected override void Awake()
    {
        base.Awake();
        modificadorDisparo = new ModificadorVelocidadCarga(0.78f, permiteSprint: false);
    }

    void OnEnable()
    {
        accionDisparar?.action?.Enable();
    }

    /// <summary>Compatibilidad con llamadas previas basadas en porcentaje 0..100.</summary>
    public void EquiparExtintor(float cargaPorcentual, ParticleSystem particulasExternas = null)
    {
        float frac = Mathf.Clamp01(cargaPorcentual / 100f);
        EquiparExtintorConLitros(6.0f * frac, 6.0f, particulasExternas);
    }

    public void EquiparExtintorConLitros(float litrosDisponibles, float capacidadLitros, ParticleSystem particulasExternas = null)
    {
        EstaPoseida = true;
        capacidadMaximaLitros = Mathf.Max(1f, capacidadLitros);
        combustibleLitros = Mathf.Clamp(litrosDisponibles, 0f, capacidadMaximaLitros);

        ResolverReferenciasJugador();
        AsegurarVisualYParticulasEnMano(particulasExternas);
        ActualizarIndicadorVisualTanque();

        GestorHerramientasJugador gestor = GestorHerramientasJugador.ObtenerOCrear(gameObject);
        gestor.RegistrarYEquipar(this);
    }

    public override string ObtenerTextoEstadoHUD()
    {
        int pct = Mathf.RoundToInt(PorcentajeCarga * 100f);
        string alerta = combustibleLitros <= 0.02f ? " [VACÍO]" : (PorcentajeCarga < 0.25f ? " [BAJO]" : "");
        return $"Extintor: {pct}% ({combustibleLitros:0.1}/{capacidadMaximaLitros:0.0} L){alerta}";
    }

    public override void ActualizarUsoActivo(bool botonPrincipalPresionado, bool botonPrincipalRecienPulsado, float deltaTime)
    {
        bool inputAccion = accionDisparar != null && accionDisparar.action != null && accionDisparar.action.IsPressed();
        bool quiereDisparar = (botonPrincipalPresionado || inputAccion) && combustibleLitros > 0.02f;

        ActualizarEstadoDisparo(quiereDisparar);

        if (disparando)
        {
            combustibleLitros = Mathf.Max(0f, combustibleLitros - consumoLitrosPorSegundo * deltaTime);
            ActualizarIndicadorVisualTanque();

            // A poca presión (<20% de combustible), el alcance y potencia bajan ligeramente de forma realista
            float factorPresion = PorcentajeCarga < 0.2f ? Mathf.Lerp(0.55f, 1f, PorcentajeCarga / 0.2f) : 1f;
            AplicarRaycastExtincion(deltaTime, factorPresion);

            if (combustibleLitros <= 0.01f)
            {
                combustibleLitros = 0f;
                ActualizarEstadoDisparo(false);
                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    "¡Extintor agotado (0.0 L)! Busca otro extintor con carga en el piso o evacúa.",
                    TipoIndicacion.Advertencia,
                    4f);
            }
        }
    }

    protected override void DetenerUsoInmediato()
    {
        ActualizarEstadoDisparo(false);
    }

    void ActualizarEstadoDisparo(bool activo)
    {
        if (disparando == activo)
        {
            return;
        }

        disparando = activo;

        if (motorJugador != null)
        {
            if (disparando) motorJugador.AgregarModificador(modificadorDisparo);
            else motorJugador.QuitarModificador(modificadorDisparo);
        }

        if (particulasChorro != null)
        {
            if (disparando && !particulasChorro.isPlaying) particulasChorro.Play();
            else if (!disparando && particulasChorro.isPlaying) particulasChorro.Stop();
        }

        if (sonidoDescarga != null)
        {
            if (disparando && !sonidoDescarga.isPlaying) sonidoDescarga.Play();
            else if (!disparando && sonidoDescarga.isPlaying) sonidoDescarga.Stop();
        }
    }

    void AplicarRaycastExtincion(float deltaTime, float factorPresion)
    {
        if (camaraJugador == null)
        {
            return;
        }

        Ray rayo = new Ray(camaraJugador.position, camaraJugador.forward);
        RaycastHit[] impactos = Physics.SphereCastAll(
            rayo,
            radioChorro,
            alcanceRaycast * factorPresion,
            capasFuego,
            QueryTriggerInteraction.Collide);

        HashSet<SaludNPC> rociados = null;
        for (int i = 0; i < impactos.Length; i++)
        {
            Collider col = impactos[i].collider;
            if (col == null) continue;

            // Echarle el chorro de CO₂/polvo a una persona en la cara la asfixia.
            SaludNPC persona = col.GetComponentInParent<SaludNPC>();
            if (persona != null)
            {
                if (rociados == null) rociados = new HashSet<SaludNPC>();
                if (persona.EstaVivo && rociados.Add(persona))
                {
                    persona.RecibirDano(new InfoDano(24f * factorPresion * deltaTime, TipoDano.Asfixia, gameObject, true,
                        impactos[i].point, rayo.direction));
                    PersonaAnimada pa = PersonaAnimada.De(persona);
                    if (pa != null && Random.value < 4f * deltaTime) pa.Toser();
                }
                continue;
            }

            Fuego fuego = col.GetComponent<Fuego>() ?? col.GetComponentInParent<Fuego>();
            if (fuego != null && fuego.Encendido)
            {
                fuego.RecibirAgenteExtintor(potenciaExtincionPorSegundo * factorPresion * deltaTime);
            }
        }
    }

    void ActualizarIndicadorVisualTanque()
    {
        if (barraCombustibleVisualTanque == null)
        {
            return;
        }

        float p = PorcentajeCarga;
        barraCombustibleVisualTanque.localScale = new Vector3(0.032f, Mathf.Max(0.005f, 0.16f * p), 0.02f);
        barraCombustibleVisualTanque.localPosition = new Vector3(-0.075f, -0.14f + 0.16f * p, -0.03f);

        Renderer rend = barraCombustibleVisualTanque.GetComponent<Renderer>();
        if (rend != null)
        {
            Color col = Color.Lerp(new Color(0.95f, 0.2f, 0.1f), new Color(0.15f, 0.95f, 0.35f), p);
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            mpb.SetColor("_BaseColor", col);
            mpb.SetColor("_Color", col);
            rend.SetPropertyBlock(mpb);
        }
    }

    static Material matChorro;

    /// <summary>Material del chorro: polvo/CO₂ blanco (sin material las partículas salían lilas).</summary>
    static Material MaterialChorro()
    {
        if (matChorro == null)
        {
            matChorro = new Material(FuegoVisual.MaterialHumo) { name = "Extintor_Chorro" };
            if (matChorro.HasProperty("_BaseColor")) matChorro.SetColor("_BaseColor", Color.white);
            if (matChorro.HasProperty("_Color")) matChorro.SetColor("_Color", Color.white);
            if (matChorro.HasProperty("_TintColor")) matChorro.SetColor("_TintColor", Color.white);
        }
        return matChorro;
    }

    void AsegurarVisualYParticulasEnMano(ParticleSystem particulasExternas)
    {
        if (camaraJugador == null)
        {
            return;
        }
        AsegurarVisualYParticulasEnManoInterno(particulasExternas);
        if (particulasChorro != null)
        {
            foreach (ParticleSystemRenderer pr in particulasChorro.GetComponentsInChildren<ParticleSystemRenderer>(true))
            {
                pr.sharedMaterial = MaterialChorro();
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            ParticleSystem.MainModule m = particulasChorro.main;
            m.startColor = new Color(0.96f, 0.97f, 1f, 0.8f);
            ParticleSystem.SizeOverLifetimeModule sz = particulasChorro.sizeOverLifetime;
            sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 2.6f)));
        }
    }

    void AsegurarVisualYParticulasEnManoInterno(ParticleSystem particulasExternas)
    {

        if (modeloVisualMano == null)
        {
            modeloVisualMano = new GameObject("Extintor_EnMano");
            modeloVisualMano.transform.SetParent(camaraJugador, false);
            modeloVisualMano.transform.localPosition = new Vector3(0.32f, -0.30f, 0.48f);

            GameObject cilindro = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cilindro.name = "TanqueRojo";
            cilindro.transform.SetParent(modeloVisualMano.transform, false);
            cilindro.transform.localScale = new Vector3(0.14f, 0.22f, 0.14f);
            Destroy(cilindro.GetComponent<Collider>());

            Renderer rend = cilindro.GetComponent<Renderer>();
            if (rend != null)
            {
                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                mpb.SetColor("_BaseColor", new Color(0.82f, 0.10f, 0.10f));
                mpb.SetColor("_Color", new Color(0.82f, 0.10f, 0.10f));
                rend.SetPropertyBlock(mpb);
            }

            // Medidor lateral visual del nivel de combustible en el propio tanque
            GameObject medidor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            medidor.name = "MedidorCombustible";
            medidor.transform.SetParent(modeloVisualMano.transform, false);
            Destroy(medidor.GetComponent<Collider>());
            barraCombustibleVisualTanque = medidor.transform;
        }

        if (particulasExternas != null && particulasChorro == null)
        {
            particulasChorro = Instantiate(particulasExternas, modeloVisualMano.transform);
            particulasChorro.transform.localPosition = new Vector3(0f, 0.18f, 0.12f);
            particulasChorro.transform.localRotation = Quaternion.identity;
            particulasChorro.Stop();
        }

        if (particulasChorro == null)
        {
            GameObject objParticulas = new GameObject("ParticulasEspumaCO2");
            objParticulas.transform.SetParent(modeloVisualMano.transform, false);
            objParticulas.transform.localPosition = new Vector3(0f, 0.16f, 0.10f);
            objParticulas.transform.localRotation = Quaternion.identity;

            particulasChorro = objParticulas.AddComponent<ParticleSystem>();
            particulasChorro.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = particulasChorro.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = 0.55f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(7.5f, 10.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.45f);
            main.startColor = new Color(0.94f, 0.96f, 1f, 0.78f);
            main.maxParticles = 300;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emision = particulasChorro.emission;
            emision.rateOverTime = 95f;

            var forma = particulasChorro.shape;
            forma.shapeType = ParticleSystemShapeType.Cone;
            forma.angle = 11f;
            forma.radius = 0.04f;
        }
    }
}
