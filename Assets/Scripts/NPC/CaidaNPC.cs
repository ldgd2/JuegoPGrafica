using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Caídas de los NPC:
/// - Si el piso desaparece bajo sus pies (losa rota, sin NavMesh), caen con física.
/// - Al aterrizar reciben daño según la altura (puede ser mortal).
/// - Si sobreviven, se levantan y vuelven al NavMesh del piso donde cayeron.
/// </summary>
[RequireComponent(typeof(NPCBase))]
public class CaidaNPC : MonoBehaviour
{
    const float CaidaSegura = 3.2f;
    const float DanoPorMetro = 19f;

    NPCBase npc;
    NavMeshAgent agente;
    Rigidbody rb;
    bool cayendo;
    float alturaInicio;
    float quietoDesde = -1f;
    float proximaRevision;

    public bool Cayendo => cayendo;

    void Awake()
    {
        npc = GetComponent<NPCBase>();
        agente = GetComponent<NavMeshAgent>();
        rb = GetComponent<Rigidbody>();
    }

    /// <summary>Empieza a caer con física (el piso cedió o lo empujó una explosión).</summary>
    public void Caer(Vector3 impulso = default)
    {
        if (npc == null || !npc.EstaVivo) return;
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        if (agente != null) agente.enabled = false;
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.mass = 70f;
        rb.constraints = RigidbodyConstraints.None;
        rb.linearVelocity = impulso;
        PersonaAnimada.De(this)?.RecibirGolpe();
        cayendo = true;
        alturaInicio = transform.position.y;
        quietoDesde = -1f;
        npc.BajoOrdenes = true;
    }

    void Update()
    {
        if (npc == null || !npc.EstaVivo)
        {
            cayendo = false;
            return;
        }

        // ¿Se quedó parado sobre la nada? (losa rota bajo un agente en el NavMesh)
        if (!cayendo && Time.time >= proximaRevision && agente != null && agente.enabled)
        {
            proximaRevision = Time.time + 0.4f;
            bool haySuelo = Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, 1.4f, ~0, QueryTriggerInteraction.Ignore);
            if (!haySuelo)
            {
                Caer();
            }
        }

        if (!cayendo) return;

        alturaInicio = Mathf.Max(alturaInicio, transform.position.y);
        if (rb != null && rb.linearVelocity.sqrMagnitude < 0.25f)
        {
            if (quietoDesde < 0f) quietoDesde = Time.time;
            if (Time.time - quietoDesde > 1.2f) Levantarse();
        }
        else
        {
            quietoDesde = -1f;
        }
    }

    void OnCollisionEnter(Collision col)
    {
        if (!cayendo || npc == null || !npc.EstaVivo) return;
        if (col.relativeVelocity.y < 4f) return;

        float caida = alturaInicio - transform.position.y;
        alturaInicio = transform.position.y;
        if (caida > CaidaSegura && npc.Salud != null)
        {
            float dano = Caidas.Dano(caida, (caida - CaidaSegura) * DanoPorMetro, npc.Salud.VidaActual);
            if (dano > 0f) npc.Salud.RecibirDano(new InfoDano(dano, TipoDano.Caida, null, true) { AlturaCaida = caida });
        }
    }

    void Levantarse()
    {
        cayendo = false;
        if (npc == null || !npc.EstaVivo) return;

        if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 3f, NavMesh.AllAreas))
        {
            rb.isKinematic = true;
            rb.useGravity = false;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            transform.position = hit.position;
            if (agente != null)
            {
                agente.enabled = true;
                agente.Warp(hit.position);
            }
            // Si no estaba recibiendo órdenes del jugador, retoma la evacuación.
            if (npc.GetComponent<AyudanteNPC>() == null)
            {
                npc.EvacuarPorSuCuenta(true);
            }
        }
        else
        {
            // No hay dónde caminar: queda tirado esperando ayuda.
            quietoDesde = -1f;
            cayendo = true;
        }
    }
}
