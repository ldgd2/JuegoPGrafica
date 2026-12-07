using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Objeto del escenario: Extintor portátil que el jugador recoge pulsando [E].
/// </summary>
public class ExtintorItem : ObjetoInteractuableBase
{
    [Header("Datos del Extintor")]
    [SerializeField] float cargaAgente = 100f;
    [SerializeField] ParticleSystem particulasEspumaExistentes;

    void Reset()
    {
        verboAccion = "Recoger";
        nombreObjeto = "extintor de incendios";
        usoUnico = true;
    }

    protected override void EjecutarInteraccion(InteractorJugador interactor)
    {
        if (interactor == null)
        {
            return;
        }

        ControladorExtintor controladorExtintor = interactor.ObtenerOCrearControladorExtintor();
        controladorExtintor.EquiparExtintor(cargaAgente, particulasEspumaExistentes);

        GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
            "Extintor equipado. Mantén [Clic Izquierdo] apuntando a fuegos pequeños para apagarlos.",
            TipoIndicacion.InstruccionControl,
            4.5f);

        gameObject.SetActive(false);
    }
}

/// <summary>
/// Requerimiento 4.1: Controla el uso del extintor en primera persona con Raycast y partículas
/// para apagar fuegos pequeños (<see cref="Fuego.RecibirAgenteExtintor"/>).
/// Aplica un <see cref="ModificadorVelocidadCarga"/> mientras se dispara para integrarse con <see cref="MotorMovimiento"/>.
/// </summary>
public class ControladorExtintor : MonoBehaviour
{
    [Header("Parámetros de Extinción")]
    [SerializeField] float alcanceRaycast = 5.5f;
    [SerializeField] float radioChorro = 0.45f;
    [SerializeField] float potenciaExtincionPorSegundo = 55f;
    [SerializeField] float consumoCargaPorSegundo = 14f;
    [SerializeField] LayerMask capasFuego = ~0;
    [SerializeField] InputActionReference accionDisparar;

    [Header("Efectos Opcionales (se autogeneran si faltan)")]
    [SerializeField] ParticleSystem particulasChorro;
    [SerializeField] AudioSource sonidoDescarga;

    Transform camaraJugador;
    MotorMovimiento motorJugador;
    ModificadorVelocidadCarga modificadorDisparo;
    GameObject modeloEnMano;

    float cargaMaxima = 100f;
    float cargaActual;
    bool equipado;
    bool disparando;

    public bool TieneExtintor => equipado;
    public float CargaActual => cargaActual;
    public float PorcentajeCarga => cargaMaxima > 0f ? Mathf.Clamp01(cargaActual / cargaMaxima) : 0f;

    void Awake()
    {
        motorJugador = GetComponent<MotorMovimiento>();
        ControladorPrimeraPersona fp = GetComponent<ControladorPrimeraPersona>();
        if (fp != null && fp.Camara != null)
        {
            camaraJugador = fp.Camara;
        }
        else if (Camera.main != null)
        {
            camaraJugador = Camera.main.transform;
        }

        modificadorDisparo = new ModificadorVelocidadCarga(0.78f, permiteSprint: false);
    }

    void OnEnable()
    {
        accionDisparar?.action?.Enable();
    }

    public void EquiparExtintor(float nuevaCarga, ParticleSystem particulasExternas = null)
    {
        equipado = true;
        cargaMaxima = Mathf.Max(10f, nuevaCarga);
        cargaActual = Mathf.Min(cargaMaxima, cargaActual + nuevaCarga);

        if (camaraJugador == null && Camera.main != null)
        {
            camaraJugador = Camera.main.transform;
        }

        AsegurarVisualYParticulasEnMano(particulasExternas);
    }

    void Update()
    {
        if (!equipado)
        {
            return;
        }

        bool quiereDisparar = LeerEntradaDisparo() && cargaActual > 0.05f;
        ActualizarEstadoDisparo(quiereDisparar);

        if (disparando)
        {
            cargaActual = Mathf.Max(0f, cargaActual - consumoCargaPorSegundo * Time.deltaTime);
            AplicarRaycastExtincion(Time.deltaTime);

            if (cargaActual <= 0.01f)
            {
                ActualizarEstadoDisparo(false);
                GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                    "El extintor se ha quedado sin carga.",
                    TipoIndicacion.Advertencia,
                    3.5f);
            }
        }
    }

    bool LeerEntradaDisparo()
    {
        // No disparar si el cursor está libre (ej. en pantalla de resultados)
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            return false;
        }

        if (accionDisparar != null && accionDisparar.action != null && accionDisparar.action.IsPressed())
        {
            return true;
        }

        return Mouse.current != null && Mouse.current.leftButton.isPressed;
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

    void AplicarRaycastExtincion(float deltaTime)
    {
        if (camaraJugador == null)
        {
            return;
        }

        Ray rayo = new Ray(camaraJugador.position, camaraJugador.forward);
        RaycastHit[] impactos = Physics.SphereCastAll(
            rayo,
            radioChorro,
            alcanceRaycast,
            capasFuego,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < impactos.Length; i++)
        {
            Collider col = impactos[i].collider;
            if (col == null) continue;

            Fuego fuego = col.GetComponent<Fuego>() ?? col.GetComponentInParent<Fuego>();
            if (fuego != null && fuego.Encendido)
            {
                fuego.RecibirAgenteExtintor(potenciaExtincionPorSegundo * deltaTime);
            }
        }
    }

    void AsegurarVisualYParticulasEnMano(ParticleSystem particulasExternas)
    {
        if (camaraJugador == null)
        {
            return;
        }

        if (modeloEnMano == null)
        {
            modeloEnMano = new GameObject("Extintor_EnMano");
            modeloEnMano.transform.SetParent(camaraJugador, false);
            modeloEnMano.transform.localPosition = new Vector3(0.32f, -0.30f, 0.48f);

            GameObject cilindro = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cilindro.name = "TanqueRojo";
            cilindro.transform.SetParent(modeloEnMano.transform, false);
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
        }

        if (particulasExternas != null && particulasChorro == null)
        {
            particulasChorro = Instantiate(particulasExternas, modeloEnMano.transform);
            particulasChorro.transform.localPosition = new Vector3(0f, 0.18f, 0.12f);
            particulasChorro.transform.localRotation = Quaternion.identity;
            particulasChorro.Stop();
        }

        if (particulasChorro == null)
        {
            GameObject objParticulas = new GameObject("ParticulasEspumaCO2");
            objParticulas.transform.SetParent(modeloEnMano.transform, false);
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
