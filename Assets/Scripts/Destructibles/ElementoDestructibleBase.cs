using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Clase base polimórfica para todos los elementos destructibles del escenario
/// (ventanas, vidrios de puertas atascadas, barricadas, tablones o escombros).
/// Hereda de <see cref="SaludBase"/> para reutilizar el mismo sistema modular de vida/daño/muerte
/// que usan el jugador y los NPCs, e implementa <see cref="IInteractuable"/> para guiar al jugador.
/// </summary>
public abstract class ElementoDestructibleBase : SaludBase, IInteractuable
{
    [Header("Propiedades Destructibles")]
    [SerializeField] protected string nombreElemento = "Elemento destructible";
    [SerializeField] protected bool requiereHerramientaContundente = true;
    [SerializeField] protected int cantidadFragmentos = 10;
    [SerializeField] protected Color colorFragmento = new Color(0.55f, 0.85f, 0.95f, 0.65f);
    [SerializeField] protected Vector3 tamanoFragmento = new Vector3(0.18f, 0.18f, 0.04f);
    [SerializeField] protected float fuerzaExplosionFragmentos = 4.2f;
    [SerializeField] protected AudioSource sonidoImpactoORotura;

    Vector3 ultimoPuntoImpacto;
    Vector3 ultimaDireccionImpacto = Vector3.forward;
    Vector3 posLocalOriginal;
    float tiempoSacudida;

    protected override void Awake()
    {
        base.Awake();
        posLocalOriginal = transform.localPosition;
    }

    /// <summary>
    /// Configura el elemento cuando se crea por código (AddComponent no llama a Reset()).
    /// </summary>
    public void ConfigurarDestructible(string nombre, float vida, Color color, Vector3 tamanoFrag, int fragmentos)
    {
        nombreElemento = nombre;
        vidaMaxima = Mathf.Max(1f, vida);
        this.vida = vidaMaxima;
        colorFragmento = color;
        tamanoFragmento = tamanoFrag;
        cantidadFragmentos = fragmentos;
        posLocalOriginal = transform.localPosition;
    }

    protected override void Update()
    {
        base.Update();

        if (EstaVivo && tiempoSacudida > 0f)
        {
            tiempoSacudida -= Time.deltaTime;
            if (tiempoSacudida <= 0f)
            {
                transform.localPosition = posLocalOriginal;
            }
            else
            {
                transform.localPosition = posLocalOriginal + Random.insideUnitSphere * 0.025f;
            }
        }
    }

    protected override float CalcularDanoFinal(InfoDano info)
    {
        if (info.PuntoImpacto != Vector3.zero)
        {
            ultimoPuntoImpacto = info.PuntoImpacto;
        }
        else
        {
            ultimoPuntoImpacto = transform.position;
        }

        if (info.DireccionImpacto != Vector3.zero)
        {
            ultimaDireccionImpacto = info.DireccionImpacto.normalized;
        }

        if (requiereHerramientaContundente &&
            info.Tipo != TipoDano.Contundente &&
            info.Tipo != TipoDano.Derrumbe)
        {
            return 0f;
        }

        return base.CalcularDanoFinal(info);
    }

    protected override void AlProcesarDano(InfoDano info, float danoAplicado)
    {
        if (EstaVivo)
        {
            tiempoSacudida = 0.18f;
            if (sonidoImpactoORotura != null)
            {
                sonidoImpactoORotura.Play();
            }
        }
    }

    protected override void AlMorir(TipoDano causa)
    {
        transform.localPosition = posLocalOriginal;

        if (sonidoImpactoORotura != null)
        {
            sonidoImpactoORotura.Play();
        }

        GenerarFragmentosFisicos();

        // Desactiva colisiones y bloqueo de NavMesh para abrir paso tanto al jugador como a los NPCs
        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.enabled = false;
        }

        NavMeshObstacle obstaculo = GetComponent<NavMeshObstacle>();
        if (obstaculo != null)
        {
            obstaculo.enabled = false;
        }

        foreach (Renderer rend in GetComponentsInChildren<Renderer>())
        {
            rend.enabled = false;
        }

        AlRomperseCompletamente(causa);
    }

    protected virtual void GenerarFragmentosFisicos()
    {
        Bounds limites = CalcularBoundsAproximados();
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor("_BaseColor", colorFragmento);
        mpb.SetColor("_Color", colorFragmento);

        for (int i = 0; i < cantidadFragmentos; i++)
        {
            GameObject frag = GameObject.CreatePrimitive(PrimitiveType.Cube);
            frag.name = $"Fragmento_{nombreElemento}_{i}";

            Vector3 posAleatoria = new Vector3(
                Random.Range(limites.min.x, limites.max.x),
                Random.Range(limites.min.y, limites.max.y),
                Random.Range(limites.min.z, limites.max.z));

            frag.transform.position = posAleatoria;
            frag.transform.rotation = Random.rotation;
            frag.transform.localScale = Vector3.Scale(
                tamanoFragmento,
                new Vector3(Random.Range(0.6f, 1.4f), Random.Range(0.6f, 1.4f), Random.Range(0.8f, 1.2f)));

            Renderer r = frag.GetComponent<Renderer>();
            if (r != null)
            {
                r.SetPropertyBlock(mpb);
            }

            Rigidbody rb = frag.AddComponent<Rigidbody>();
            rb.mass = 0.25f;
            Vector3 dirImpulso = (ultimaDireccionImpacto + Random.insideUnitSphere * 0.55f).normalized;
            rb.AddForce(dirImpulso * fuerzaExplosionFragmentos, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 6f, ForceMode.Impulse);

            Destroy(frag, 4.5f);
        }
    }

    Bounds CalcularBoundsAproximados()
    {
        Renderer rend = GetComponentInChildren<Renderer>();
        if (rend != null)
        {
            return rend.bounds;
        }
        Collider col = GetComponentInChildren<Collider>();
        if (col != null)
        {
            return col.bounds;
        }
        return new Bounds(transform.position, Vector3.one * 0.8f);
    }

    public virtual string ObtenerTextoIndicacion(InteractorJugador interactor)
    {
        if (!EstaVivo)
        {
            return string.Empty;
        }

        if (JugadorTieneTuboEnMano(interactor))
        {
            return $"[Clic Izq.] Romper {nombreElemento} con tubo de acero";
        }

        return $"[E] {nombreElemento} (requiere tubo metálico para romper)";
    }

    public virtual bool PuedeInteractuar(InteractorJugador interactor)
    {
        return EstaVivo;
    }

    public virtual void Interactuar(InteractorJugador interactor)
    {
        if (!EstaVivo)
        {
            return;
        }

        if (JugadorTieneTuboEnMano(interactor))
        {
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"Usa [Clic Izquierdo] para golpear y romper {nombreElemento} con el tubo.",
                TipoIndicacion.InstruccionControl,
                3f);
        }
        else
        {
            tiempoSacudida = 0.14f;
            GestorIndicaciones.ObtenerOCrear().MostrarIndicacion(
                $"No puedes romper {nombreElemento} con las manos. Busca un tubo metálico en la pared y arráncalo manteniendo [E].",
                TipoIndicacion.Advertencia,
                4.2f);
        }
    }

    protected bool JugadorTieneTuboEnMano(InteractorJugador interactor)
    {
        if (interactor == null) return false;
        GestorHerramientasJugador gestor = interactor.GetComponent<GestorHerramientasJugador>();
        return gestor != null && gestor.HerramientaActiva is HerramientaContundente;
    }

    protected abstract void AlRomperseCompletamente(TipoDano causa);
}
