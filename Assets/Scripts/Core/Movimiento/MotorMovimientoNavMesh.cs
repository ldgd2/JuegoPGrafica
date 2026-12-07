using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Implementación polimórfica de <see cref="MotorMovimiento"/> para NPCs basados en <see cref="NavMeshAgent"/>.
/// Reutiliza toda la lógica de correr, estamina y modificadores situacionales (herido, humo, pánico)
/// y añade animación procedural de pasos y recálculo ante obstáculos dinámicos.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public class MotorMovimientoNavMesh : MotorMovimiento
{
    [Header("Animación Procedural de Pasos")]
    [SerializeField] Transform cuerpoVisual;
    [SerializeField] float alturaRebote = 0.12f;
    [SerializeField] float pasosPorSegundo = 3f;

    NavMeshAgent agente;
    Vector3 posicionLocalInicialCuerpo;
    bool tieneCuerpo;
    float fasePasos;

    public NavMeshAgent Agente => agente;
    public override float VelocidadRealActual => agente != null ? agente.velocity.magnitude : 0f;

    public bool HaLlegadoADestino
    {
        get
        {
            if (agente == null || !agente.isOnNavMesh || agente.pathPending)
            {
                return false;
            }
            return agente.remainingDistance <= agente.stoppingDistance + 0.15f;
        }
    }

    public bool RutaBloqueadaOInvalida
    {
        get
        {
            if (agente == null || !agente.isOnNavMesh || agente.pathPending)
            {
                return false;
            }
            return agente.pathStatus == NavMeshPathStatus.PathPartial ||
                   agente.pathStatus == NavMeshPathStatus.PathInvalid;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        agente = GetComponent<NavMeshAgent>();
        InicializarCuerpoVisual(cuerpoVisual, alturaRebote, pasosPorSegundo);
    }

    public void InicializarCuerpoVisual(Transform cuerpo, float rebote, float frecuenciaPasos)
    {
        if (cuerpo != null)
        {
            cuerpoVisual = cuerpo;
            alturaRebote = rebote;
            pasosPorSegundo = frecuenciaPasos;
            posicionLocalInicialCuerpo = cuerpoVisual.localPosition;
            tieneCuerpo = true;
        }
    }

    void Update()
    {
        if (agente == null || !agente.enabled || !agente.isOnNavMesh)
        {
            return;
        }

        bool deseaAvanzar = !agente.isStopped && agente.hasPath && agente.remainingDistance > agente.stoppingDistance;
        float velocidadFinal = EvaluarVelocidadYCorrer(deseaAvanzar, Time.deltaTime);
        agente.speed = Mathf.Max(0.05f, velocidadFinal);

        ActualizarRebotePasos();
    }

    public bool IrADestino(Vector3 destino, float distanciaParada = 0.6f)
    {
        if (agente == null || !agente.enabled || !agente.isOnNavMesh)
        {
            return false;
        }

        agente.isStopped = false;
        agente.stoppingDistance = distanciaParada;
        return agente.SetDestination(destino);
    }

    public override void Detener()
    {
        EstablecerIntencionCorrer(false);
        if (agente != null && agente.enabled && agente.isOnNavMesh)
        {
            agente.isStopped = true;
            agente.ResetPath();
        }
    }

    void ActualizarRebotePasos()
    {
        if (!tieneCuerpo || cuerpoVisual == null)
        {
            return;
        }

        float velReferencia = Mathf.Max(0.5f, velocidadCaminar);
        float rapidezRelativa = Mathf.Clamp(VelocidadRealActual / velReferencia, 0f, 1.8f);

        if (rapidezRelativa > 0.05f)
        {
            fasePasos += Time.deltaTime * pasosPorSegundo * Mathf.Lerp(0.8f, 1.45f, rapidezRelativa * 0.5f) * Mathf.PI;
            float rebote = Mathf.Abs(Mathf.Sin(fasePasos)) * alturaRebote * Mathf.Clamp01(rapidezRelativa);
            cuerpoVisual.localPosition = posicionLocalInicialCuerpo + Vector3.up * rebote;
        }
        else
        {
            cuerpoVisual.localPosition = Vector3.Lerp(cuerpoVisual.localPosition, posicionLocalInicialCuerpo, Time.deltaTime * 10f);
        }
    }
}
