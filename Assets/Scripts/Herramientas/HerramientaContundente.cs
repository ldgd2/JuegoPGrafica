using UnityEngine;

/// <summary>
/// Herramienta contundente polimórfica (ej. Tubo de acero arrancado de la pared) que permite golpear
/// con fuerza para romper vidrios de puertas atascadas, ventanas y barricadas o escombros destructibles.
/// </summary>
public class HerramientaContundente : HerramientaManoBase
{
    [Header("Parámetros de Golpe Contundente")]
    [SerializeField] float danoContundente = 60f;
    [SerializeField] float alcanceGolpe = 2.5f;
    [SerializeField] float radioImpacto = 0.28f;
    [SerializeField] float tiempoEntreGolpes = 0.48f;
    [SerializeField] float costoEstaminaPorGolpe = 10f;
    [SerializeField] LayerMask capasGolpeables = ~0;
    [SerializeField] AudioSource sonidoGolpe;

    ModificadorVelocidadCarga modificadorPesoTubo;
    float enfriamientoRestante;
    float faseAnimacionGolpe = -1f;

    Vector3 posReposo = new Vector3(0.34f, -0.28f, 0.52f);
    Quaternion rotReposo = Quaternion.Euler(14f, -12f, 18f);

    public override string NombreHerramienta => "Tubo de Acero";
    public override int RanuraPreferida => 2;

    protected override void Awake()
    {
        base.Awake();
        modificadorPesoTubo = new ModificadorVelocidadCarga(0.93f, permiteSprint: true);
    }

    public void AdquirirTubo()
    {
        EstaPoseida = true;
        ResolverReferenciasJugador();
        AsegurarModeloTuboEnMano();

        GestorHerramientasJugador gestor = GestorHerramientasJugador.ObtenerOCrear(gameObject);
        gestor.RegistrarYEquipar(this);
    }

    public override void AlEquiparEnMano()
    {
        AsegurarModeloTuboEnMano();
        base.AlEquiparEnMano();
        if (motorJugador != null)
        {
            motorJugador.AgregarModificador(modificadorPesoTubo);
        }
    }

    public override void AlGuardarDeMano()
    {
        base.AlGuardarDeMano();
        if (motorJugador != null)
        {
            motorJugador.QuitarModificador(modificadorPesoTubo);
        }
    }

    public override string ObtenerTextoEstadoHUD()
    {
        return "Tubo de Acero [Clic Izq. romper vidrios/obstáculos]";
    }

    public override void ActualizarUsoActivo(bool botonPrincipalPresionado, bool botonPrincipalRecienPulsado, float deltaTime)
    {
        if (enfriamientoRestante > 0f)
        {
            enfriamientoRestante -= deltaTime;
        }

        if (botonPrincipalRecienPulsado && enfriamientoRestante <= 0f)
        {
            EjecutarGolpe();
        }

        ActualizarAnimacionSwing(deltaTime);
    }

    void EjecutarGolpe()
    {
        enfriamientoRestante = tiempoEntreGolpes;
        faseAnimacionGolpe = 0f;

        if (motorJugador != null && motorJugador.Estamina != null)
        {
            // Un golpe fuerte con el tubo consume un poco de resistencia física
            motorJugador.Estamina.Consumir(1f, costoEstaminaPorGolpe / 22f);
        }

        if (sonidoGolpe != null)
        {
            sonidoGolpe.Play();
        }

        if (camaraJugador == null)
        {
            return;
        }

        Ray rayo = new Ray(camaraJugador.position, camaraJugador.forward);
        bool golpeoAlgo = Physics.SphereCast(
            rayo,
            radioImpacto,
            out RaycastHit impacto,
            alcanceGolpe,
            capasGolpeables,
            QueryTriggerInteraction.Collide);

        if (!golpeoAlgo || impacto.collider == null)
        {
            return;
        }

        // Busca primero cualquier objeto destructible o dañable (vidrio de puerta atascada, ventana, escombro, puerta trabada)
        IDanable objetivo = impacto.collider.GetComponent<IDanable>() ?? impacto.collider.GetComponentInParent<IDanable>();
        if (objetivo != null)
        {
            InfoDano info = new InfoDano(
                danoContundente,
                TipoDano.Contundente,
                gameObject,
                ignoraMitigacion: false,
                puntoImpacto: impacto.point,
                direccionImpacto: rayo.direction);
            objetivo.RecibirDano(info);
        }

        if (impacto.rigidbody != null && !impacto.rigidbody.isKinematic)
        {
            impacto.rigidbody.AddForceAtPosition(rayo.direction * 9f, impacto.point, ForceMode.Impulse);
        }
    }

    void ActualizarAnimacionSwing(float deltaTime)
    {
        if (modeloVisualMano == null)
        {
            return;
        }

        if (faseAnimacionGolpe >= 0f)
        {
            faseAnimacionGolpe += deltaTime / 0.32f;
            if (faseAnimacionGolpe >= 1f)
            {
                faseAnimacionGolpe = -1f;
                modeloVisualMano.transform.localPosition = posReposo;
                modeloVisualMano.transform.localRotation = rotReposo;
            }
            else
            {
                // Arco de golpe contundente hacia el centro y regreso
                float curva = Mathf.Sin(faseAnimacionGolpe * Mathf.PI);
                Vector3 offsetGolpe = new Vector3(-0.22f * curva, -0.06f * curva, 0.24f * curva);
                Quaternion rotGolpe = Quaternion.Euler(58f * curva, -38f * curva, -32f * curva);
                modeloVisualMano.transform.localPosition = posReposo + offsetGolpe;
                modeloVisualMano.transform.localRotation = rotReposo * rotGolpe;
            }
        }
        else
        {
            modeloVisualMano.transform.localPosition = Vector3.Lerp(modeloVisualMano.transform.localPosition, posReposo, deltaTime * 12f);
            modeloVisualMano.transform.localRotation = Quaternion.Slerp(modeloVisualMano.transform.localRotation, rotReposo, deltaTime * 12f);
        }
    }

    void AsegurarModeloTuboEnMano()
    {
        if (camaraJugador == null || modeloVisualMano != null)
        {
            return;
        }

        modeloVisualMano = new GameObject("TuboAcero_EnMano");
        modeloVisualMano.transform.SetParent(camaraJugador, false);
        modeloVisualMano.transform.localPosition = posReposo;
        modeloVisualMano.transform.localRotation = rotReposo;

        GameObject barra = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        barra.name = "CuerpoTubo";
        barra.transform.SetParent(modeloVisualMano.transform, false);
        barra.transform.localScale = new Vector3(0.048f, 0.42f, 0.048f);
        Destroy(barra.GetComponent<Collider>());

        GameObject codo = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        codo.name = "BridaSuperior";
        codo.transform.SetParent(modeloVisualMano.transform, false);
        codo.transform.localPosition = new Vector3(0f, 0.36f, 0f);
        codo.transform.localScale = new Vector3(0.075f, 0.045f, 0.075f);
        Destroy(codo.GetComponent<Collider>());

        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor("_BaseColor", new Color(0.45f, 0.48f, 0.52f));
        mpb.SetColor("_Color", new Color(0.45f, 0.48f, 0.52f));

        foreach (Renderer r in modeloVisualMano.GetComponentsInChildren<Renderer>())
        {
            r.SetPropertyBlock(mpb);
        }
    }
}
