using UnityEngine;

/// <summary>
/// Salud polimórfica para NPCs del simulacro.
/// A medida que reciben daño por humo o fuego se vuelven más lentos (<see cref="ModificadorVelocidadHerido"/>),
/// y si su vida llega a 0 caen incapacitados y se registran como bajas en el simulacro.
/// </summary>
public class SaludNPC : SaludBase
{
    [Header("Efectos en NPC")]
    [SerializeField] MotorMovimiento motorMovimiento;
    [SerializeField] float umbralHerida = 0.65f;
    [SerializeField] bool inclinarCuerpoAlCaer = true;

    ModificadorVelocidadHerido modificadorHerida;
    bool modificadorActivo;

    protected override void Awake()
    {
        base.Awake();
        if (motorMovimiento == null)
        {
            motorMovimiento = GetComponent<MotorMovimiento>();
        }
        modificadorHerida = new ModificadorVelocidadHerido(0f, bloquearSprintEnCritico: true);
    }

    protected override void AlProcesarDano(InfoDano info, float danoAplicado)
    {
        ActualizarPenalizacionHerida();

        // Reacción visible a golpes fuertes (escombros, caídas, explosiones).
        if (danoAplicado >= 6f && EstaVivo &&
            (info.Tipo == TipoDano.Contundente || info.Tipo == TipoDano.Derrumbe || info.Tipo == TipoDano.Caida))
        {
            PersonaAnimada.De(this)?.RecibirGolpe();
        }
    }

    public override void Curar(float cantidad)
    {
        base.Curar(cantidad);
        ActualizarPenalizacionHerida();
    }

    void ActualizarPenalizacionHerida()
    {
        if (motorMovimiento == null)
        {
            return;
        }

        if (PorcentajeVida < umbralHerida)
        {
            float severidad = 1f - (PorcentajeVida / Mathf.Max(0.05f, umbralHerida));
            modificadorHerida.EstablecerSeveridad(severidad);
            if (!modificadorActivo)
            {
                motorMovimiento.AgregarModificador(modificadorHerida);
                modificadorActivo = true;
            }
        }
        else if (modificadorActivo)
        {
            motorMovimiento.QuitarModificador(modificadorHerida);
            modificadorActivo = false;
        }
    }

    protected override float CalcularDanoFinal(InfoDano info)
    {
        // Los NPC caminan agachados/tapándose: el humo les afecta algo menos que al jugador de pie.
        return info.Tipo == TipoDano.Humo ? info.Cantidad * 0.6f : info.Cantidad;
    }

    protected override void AlMorir(TipoDano causa)
    {
        if (motorMovimiento != null)
        {
            motorMovimiento.Detener();
            motorMovimiento.enabled = false;
        }

        NPCBase npc = GetComponent<NPCBase>();
        if (npc != null)
        {
            npc.BajoOrdenes = false;
            npc.NotificarIncapacitado(causa);
        }

        UnityEngine.AI.NavMeshAgent agente = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agente != null)
        {
            agente.enabled = false;
        }

        // Cae de verdad: el cuerpo pasa a ser físico y se desploma.
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb == null) rb = gameObject.AddComponent<Rigidbody>();
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.mass = 70f;
        rb.angularDamping = 1.5f;

        PersonaAnimada persona = PersonaAnimada.De(this);
        if (persona != null)
        {
            // Modelo animado: se desploma con su animación; el cuerpo físico sigue de pie (sin volcarse)
            // para que caiga con el piso si este cede, pero el colisionador queda bajo, a ras del suelo.
            persona.Morir(causa, RegistroBajas.ArmaDe(UltimoDano));
            persona.Apagar(0.45f);
            rb.constraints = RigidbodyConstraints.FreezeRotation;
            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            CapsuleCollider cap = GetComponentInChildren<CapsuleCollider>();
            if (cap != null && cap.direction == 1)
            {
                float base_ = cap.center.y - cap.height * 0.5f;   // se conserva la base (pies)
                cap.height = Mathf.Max(cap.radius * 2f, cap.height * 0.33f);
                cap.center = new Vector3(cap.center.x, base_ + cap.height * 0.5f, cap.center.z);
            }
        }
        else
        {
            rb.AddForceAtPosition(transform.forward * Random.Range(-60f, 60f) + transform.right * Random.Range(-60f, 60f),
                transform.position + Vector3.up * 1.6f, ForceMode.Impulse);
            if (!inclinarCuerpoAlCaer)
            {
                rb.constraints = RigidbodyConstraints.FreezeRotation;
            }
        }

        // Se apaga el color (piel/ropa grisácea).
        foreach (Renderer r in persona != null ? new Renderer[0] : GetComponentsInChildren<Renderer>())
        {
            MaterialPropertyBlock mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            Color c = mpb.GetColor("_BaseColor");
            if (c == Color.clear) c = Color.gray;
            Color apagado = Color.Lerp(c, new Color(0.18f, 0.17f, 0.17f), 0.65f);
            mpb.SetColor("_BaseColor", apagado);
            mpb.SetColor("_Color", apagado);
            r.SetPropertyBlock(mpb);
        }

        // Se registra en silencio: la lista de víctimas se revela al final.
        IdentidadPersona idMuerto = GetComponent<IdentidadPersona>();
        RegistroBajas.Completar(RegistroBajas.Registrar(idMuerto, causa, false), UltimoDano);

        // Su cuerpo conserva lo que llevaba: el jugador puede revisarlo con [E].
        InventarioPersona invMuerto = GetComponent<InventarioPersona>();
        if (invMuerto != null && !invMuerto.EstaVacio)
        {
            CuerpoSaqueable.Crear(gameObject, idMuerto != null ? idMuerto.Nombre : gameObject.name, invMuerto);
        }
        string quien = npc != null ? npc.NombreVisible : gameObject.name;
        string motivo = causa switch
        {
            TipoDano.Humo => "por inhalar humo",
            TipoDano.Asfixia => "asfixiado",
            TipoDano.Fuego => "por las llamas",
            TipoDano.Derrumbe => "aplastado por escombros",
            TipoDano.Contundente => "por un golpe",
            TipoDano.Caida => "por una caída",
            _ => "por sus heridas",
        };
        Debug.Log($"{quien} murió {motivo}.");

        if (GestorSimulacro.Instancia != null)
        {
            GestorSimulacro.Instancia.RegistrarBajaNPC(npc);
        }
    }
}
